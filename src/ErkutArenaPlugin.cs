using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using ErkutArena.Arena;
using ErkutArena.Bots;
using ErkutArena.Commands;
using ErkutArena.Localization;
using ErkutArena.Match;
using ErkutArena.Config;
using ErkutArena.Data;
using ErkutArena.Players;
using ErkutArena.Rounds;
using ErkutArena.Stats;
using Microsoft.Extensions.Logging;

namespace ErkutArena;

/// <summary>
/// Eklentinin giris noktasi.
///
/// Burasi bilerek ince tutuldu: is yapan siniflar ayri (ArenaDetector,
/// ArenaLadder, ArenaDatabase, PlayerRegistry). Bu dosya sadece motorun
/// olaylarini o bilesenlere baglayan kablo.
/// </summary>
public sealed class ErkutArenaPlugin : BasePlugin, IPluginConfig<ArenaConfig>
{
    public override string ModuleName => "Erkut's Arena";
    public override string ModuleVersion => "0.2.0";
    public override string ModuleAuthor => "Erkut Tekoglu";
    public override string ModuleDescription => "Coklu arena 1v1 ladder modu.";

    public ArenaConfig Config { get; set; } = new();

    private readonly Random _random = new();
    private readonly PlayerRegistry _players = new();
    private readonly List<Arena.Arena> _arenas = [];
    private readonly Queue<ArenaPlayer> _waiting = new();

    private ArenaLadder _ladder = new(new LadderOptions());
    private BotGuard _bots = null!;
    private ArenaDatabase? _database;
    private StatsTracker _stats = new(new StatsOptions(), null);
    private ArenaSeating _seating = null!;
    private GeoLocator? _geo;
    private TeamChanges _teams = null!;
    private AfkService _afk = null!;
    private Chat _chat = null!;
    private MatchWatcher _match = null!;
    private WarmupDirector _warmup = null!;
    private readonly NoScopeGuard _noScope = new();
    private readonly RoundConvars _roundConvars = new();
    private NameTags _names = null!;
    private readonly OriginalNames _originalNames = new();
    private SteamNames _steamNames = null!;

    /// <summary>Siralama pozisyonlarinin en son tazelendigi an.</summary>
    private float _positionsRefreshed;
    private string _currentMap = "";

    /// <summary>
    /// Round'u bitirme istegi gonderildi mi.
    ///
    /// Bitirme bir sonraki dunya guncellemesine erteleniyor ve o ana kadar
    /// baska olumler gelebiliyor; bayrak olmadan ayni round icin birden fazla
    /// bitirme cagrisi yapiliyor ve motor round sayacini birden fazla
    /// ilerletiyor.
    /// </summary>
    private bool _roundEnding;

    /// <summary>
    /// Motorun round bitirme cagrisi bu kurulumda calisiyor mu.
    ///
    /// CCSGameRules.TerminateRound sanal bir fonksiyon cagrisi ve
    /// CounterStrikeSharp'in imza tablosuna bagli. Imza guncel CS2 yapisiyla
    /// uyusmazsa "Invalid function pointer" atiyor -- canli sunucuda tam
    /// olarak bu oldu ve sonucu roundun ancak mp_roundtime dolunca bitmesiydi:
    /// olen oyuncu doksan saniye olu bekliyordu.
    ///
    /// Ilk basarisizliktan sonra bir daha denenmiyor. Her olumde ayni
    /// istisnayi atmak log'u doldurup gercek hatalari gizliyor, ve cagri
    /// zaten bir daha calismayacak.
    /// </summary>
    private bool _canTerminateRound = true;

    /// <summary>
    /// Son tur cevirmenin ani.
    ///
    /// Iki kaynak birden tetikleyebiliyor -- nabiz ve round basi olayi -- ve
    /// warmup gecislerinde ikisi ayni saniyeye dusuyor. Guard olmadan herkes
    /// iki kez yerlestiriliyor ve silahi iki kez seciliyor.
    /// </summary>
    private float _lastAdvance;

    /// <summary>Arena bulunamadi uyarisinin basildigi harita; tekrari onluyor.</summary>
    private string _arenaWarningMap = "";

    /// <summary>
    /// Oyun kurallari nesnesi -- warmup durumu ve round bitirme buradan.
    /// </summary>
    private static CCSGameRules? GameRules =>
        Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules")
            .FirstOrDefault()?.GameRules;

    private bool InWarmup => GameRules?.WarmupPeriod ?? false;

    /// <summary>
    /// Oynayabilecek durumda olan gercek oyuncu sayisi.
    /// Warmup karari ve round bitisi bu sayiya bakiyor -- AFK olan biri
    /// sunucuda olsa da masada degil.
    /// </summary>
    private int ActivePlayerCount => _players.Humans.Count(p => !p.IsAfk);

    public void OnConfigParsed(ArenaConfig config)
    {
        Config = config;
        _ladder = new ArenaLadder(config.Ladder);

        var unknown = RoundCatalog.ApplyWeights(config.Rounds.Weights);
        if (unknown.Count > 0)
            Logger.LogWarning(
                "Yapilandirmada taninmayan round adlari yok sayildi: {0}. " +
                "Gecerli adlar: {1}.",
                string.Join(", ", unknown),
                string.Join(", ", RoundCatalog.All.Select(r => r.Name)));
    }

    public override void Load(bool hotReload)
    {
        _bots = new BotGuard(Logger);

        if (Config.Database.Enabled)
        {
            _database = new ArenaDatabase(Config.Database, Logger);
            Task.Run(async () => await _database.InitialiseAsync());
        }

        _stats = new StatsTracker(Config.Stats, _database);
        _chat = new Chat(Localizer);

        // Veritabani eklentinin kendi klasorunde aranir; yoksa ulke ve dil
        // tespiti sessizce devre disi kalir.
        _geo = new GeoLocator(Path.Combine(ModuleDirectory, "GeoLite2-Country.mmdb"), Logger);

        _afk = new AfkService(_chat, Config.Commands.Afk.FirstOrDefault() ?? "afk")
        {
            Bench = BenchAndForfeit,
            Enqueue = EnqueueWaiting,

            // AFK isareti adin basinda duruyor, dolayisiyla her gecişte
            // yeniden yazilmasi gerekiyor.
            Changed = p => _names.Apply(p),
        };

        _names = new NameTags(_chat);
        _steamNames = new SteamNames(Config.Names.SteamApiKey, Logger);

        if (_steamNames.IsEnabled)
            Logger.LogInformation("Steam ad sorgusu acik: ham adlar Steam profilinden alinacak.");
        _teams = new TeamChanges(_players, _afk);
        _seating = new ArenaSeating(this, _chat);
        _match = new MatchWatcher(Config.Match, _chat, Logger);
        _warmup = new WarmupDirector(Config.Warmup, _chat, Logger);

        var menus = new PreferencesMenu(_chat, SavePreferences);

        new ArenaCommands(
            this, Config.Commands, _chat, _players, _database, Config.Stats,
            QueuePositionOf, p => FindArenaOf(p)?.DisplayNumber, menus, _afk)
            .Register();

        new QuickGunCommands(this, Config.Commands, _chat, _players, SavePreferences)
            .Register();

        Logger.LogInformation("Yukleniyor (hotReload={0}). Harita: '{1}'.", hotReload, Server.MapName);

        // Durbunsuz roundlarin tek uygulanma yolu her tikte yakinlastirmayi
        // sifirlamak. Izlenen liste tur basina kuruluyor, bu yuzden durbunsuz
        // round yokken tik bedava donuyor.
        RegisterListener<Listeners.OnTick>(_noScope.Tick);

        RegisterListener<Listeners.OnMapStart>(OnMapStart);
        RegisterListener<Listeners.OnClientPutInServer>(OnClientPutInServer);
        RegisterListener<Listeners.OnClientDisconnect>(OnClientDisconnect);

        // Nabiz: warmup karari, bot temizligi ve warmup icindeki arena
        // dongusu buradan surur.
        //
        // Bu isler eskiden DOGUS OLAYINDAN suruluyordu ve sunucuyu
        // kilitliyordu: warmup'ta oyuncular saniyede birkac kez yeniden
        // doguyor, her dogus butun hesabi bastan yaptiriyordu. Sabit araliklı
        // bir zamanlayici, yuku oyuncu sayisindan ve dogus sikligindan
        // bagimsiz kiliyor.
        //
        // Zamanlayici Load icinde kuruluyor, OnMapStart icinde degil: harita
        // basinda kurulan zamanlayicilar harita gecisinde iptal ediliyor.
        AddTimer(2.0f, Heartbeat, TimerFlags.REPEAT);

        if (hotReload)
        {
            _currentMap = Server.MapName;
            BuildArenas();
            foreach (var controller in Utilities.GetPlayers().Where(IsHuman))
                Register(controller);
        }
    }

    /// <summary>
    /// Eklenti bosaltilirken oyuncularin adlarini eski haline getirir.
    ///
    /// Rutbe adin ICINDE duruyor. Temizlemeden cikarsak suslenmis ad sunucuda
    /// kalir ve bir sonraki yukleme onu ham ad sanar -- her yuklemede bir kat
    /// daha birikirdi. Metinden geri cikarmak da mumkun ama tahmine dayaniyor;
    /// burada temizlemek o tahmini gereksiz kiliyor.
    /// </summary>
    public override void Unload(bool hotReload)
    {
        _names.RestoreAll(_players.All);
        base.Unload(hotReload);
    }

    // ---- harita yasam dongusu -------------------------------------------

    private void OnMapStart(string mapName)
    {
        Logger.LogInformation("OnMapStart: {0}", mapName);
        _currentMap = mapName;
        _arenas.Clear();
        _waiting.Clear();
        _players.Clear();
        _noScope.Clear();
        _originalNames.Clear();
        _roundConvars.OnMapStart();
        _bots.OnMapStart();
        _match.OnMapStart();
        _warmup.OnMapStart();
        _roundEnding = false;

        // Arenalar burada KURULMUYOR, yalnizca sifirlaniyor.
        //
        // Harita basinda varliklar henuz hazir olmadigi icin tespit bos doner,
        // ve gecikmeli calistirmak da ise yaramiyor: OnMapStart icinde kurulan
        // zamanlayicilar harita gecisinde iptal ediliyor (0.1 ve 2 saniye
        // denendi, ikisi de hic tetiklenmedi). Bunun yerine arenalar ilk
        // ihtiyac aninda, oyun olaylarindan kuruluyor -- olaylar guvenilir
        // sekilde calisiyor ve o noktada varliklar kesinlikle hazir.
    }

    /// <summary>
    /// Arenalarin kurulu oldugundan emin olur; degilse kurmayi dener.
    /// Oyun olaylarinin basinda cagriliyor.
    /// </summary>
    private bool EnsureArenas()
    {
        if (_arenas.Count > 0)
            return true;

        BuildArenas();
        return _arenas.Count > 0;
    }

    private void BuildArenas()
    {
        // Zamanlayici geri cagrisinda atilan bir istisna sessizce yutuluyor:
        // arena kurulmuyor, log da cikmiyor ve sebep gorunmez oluyor.
        try
        {
            BuildArenasCore();
        }
        catch (Exception ex)
        {
            Logger.LogError("Arena kurulumu basarisiz: {0}\n{1}", ex.Message, ex.StackTrace);
        }
    }

    private void BuildArenasCore()
    {
        var detection = ArenaDetector.Detect();

        _arenas.Clear();
        for (int i = 0; i < detection.Pairs.Count; i++)
            _arenas.Add(new Arena.Arena(i, detection.Pairs[i]));

        if (_arenas.Count == 0)
        {
            // Her olayda tekrar denenecegi icin log'u bir kez basiyoruz;
            // aksi halde saniyede birkac kez ayni satir yaziliyor.
            if (_arenaWarningMap != _currentMap)
            {
                _arenaWarningMap = _currentMap;
                Logger.LogError(
                    "{0}: arena bulunamadi ({1}). Sonraki roundda tekrar denenecek.",
                    _currentMap, detection.Source);
            }

            return;
        }

        Logger.LogInformation(
            "{0}: {1} arena kuruldu ({2}).", _currentMap, _arenas.Count, detection.Source);

        LogPairGeometry();

        ApplyServerSettings();
    }

    /// <summary>
    /// Eslestirmenin dogrulugunu olcer.
    ///
    /// Beklenen: arena ICI mesafe (iki taraf arasi) kucuk, arenalar ARASI
    /// mesafe buyuk. Ici disindan buyukse eslestirme yanlis demektir ve
    /// oyuncular ayni arenaya atansa bile haritanin farkli koselerine duser.
    /// </summary>
    private void LogPairGeometry()
    {
        if (_arenas.Count < 2)
            return;

        var inside = _arenas.Select(a => Distance(a.Spawns.SideA, a.Spawns.SideB)).ToList();

        // Arenalar arasi: her arenanin A tarafinin en yakin komsu arenaya olan
        // mesafesi.
        var between = new List<float>();
        for (int i = 0; i < _arenas.Count; i++)
        {
            float best = float.MaxValue;
            for (int j = 0; j < _arenas.Count; j++)
            {
                if (i == j) continue;
                best = Math.Min(best, Distance(_arenas[i].Spawns.SideA, _arenas[j].Spawns.SideA));
            }
            between.Add(best);
        }

        Logger.LogInformation(
            "Eslestirme olcumu -- arena ici: min {0:F0} ort {1:F0} max {2:F0} | arenalar arasi: min {3:F0} ort {4:F0}",
            inside.Min(), inside.Average(), inside.Max(), between.Min(), between.Average());

        if (inside.Max() > between.Min())
            Logger.LogWarning(
                "Arena ici mesafe, arenalar arasi mesafeden buyuk. Eslestirme " +
                "guvenilir degil: oyuncular ayni arenaya atansa bile uzak " +
                "noktalara dusebilir.");
    }

    private static float Distance(CounterStrikeSharp.API.Modules.Utils.Vector a,
                                  CounterStrikeSharp.API.Modules.Utils.Vector b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// Modun dogru calismasi icin gereken convar'lar.
    ///
    /// mp_timelimit ve mp_maxrounds AYNI ANDA sifir olamaz: o durumda CS2 macin
    /// hicbir bitis kosulu olmadigini gorup maci basta bitmis sayiyor ve sunucu
    /// kalici "game over"a dusuyor (bot eklenemiyor, oyuncu donuyor).
    /// </summary>
    private void ApplyServerSettings()
    {
        Server.ExecuteCommand("mp_autoteambalance 0");
        Server.ExecuteCommand("mp_limitteams 0");
        Server.ExecuteCommand("mp_maxrounds 0");
        Server.ExecuteCommand("mp_timelimit 60");
        Server.ExecuteCommand("mp_match_end_restart 1");
        Server.ExecuteCommand("mp_match_end_changelevel 0");
        Server.ExecuteCommand("mp_freezetime 0");

        // Takim tanitimi sinematigi KAPALI.
        //
        // CS2 her round basinda ajanlari tanitan kisa bir sinematik oynuyor ve
        // o sure boyunca oyuncu dogus noktasinda duruyor: hareket edemiyor,
        // ates edemiyor. Normal bir macta mac basinda bir kez oynadigi icin
        // kimse fark etmiyor. Arena modunda roundlar saniyeler icinde dondugu
        // icin her round yeniden tetikleniyor ve sonucu kalici donma oluyor.
        //
        // Varsayilan 6.5 saniye; bir arena roundu genellikle daha kisa surer.
        Server.ExecuteCommand("mp_team_intro_time 0");

        // Warmup sayaci ASLA DONDURULMUS BIRAKILMAMALI.
        //
        // mp_warmup_pausetimer 1 CS2'de oyunculari da donduruyor -- dogus
        // noktasinda kalip hareket ve ates edemiyorlar. Eklenti artik bu
        // komutu hic kullanmiyor, ama convar kalici: daha onceki bir surumun
        // ya da baska bir eklentinin biraktigi deger sunucuda oldugu gibi
        // duruyor ve eklentiyi durdurmak onu geri almiyor. Acilista bir kez
        // sifirlamak, o mirasi temizliyor.
        Server.ExecuteCommand("mp_warmup_pausetimer 0");

        // Dogus dokunulmazligi kapali.
        //
        // CS2 dogan oyuncuya birkac saniyelik hasar korumasi veriyor ve bu
        // warmup'ta her dogusta yeniden basliyor. 1v1'de kavganin ilk
        // saniyeleri her seyi belirledigi icin, vurusun islememesi roundu
        // dogrudan bozuyor -- ve karsi taraf da ayni korumaya sahip oldugu
        // icin ikisi de birbirine zarar veremeden bakisiyor.
        Server.ExecuteCommand("mp_respawn_immunitytime 0");

        // El bombasi tasima sinirlari. Varsayilanlar tur basina bir adet;
        // sadece-bomba roundunda uc patlayici verebilmek icin yukseltiliyor.
        // Sinir asilirsa fazla GiveNamedItem cagrisi sessizce yok sayiliyor --
        // yani oyuncu eksik bombayla doguyor ve sebebi gorunmuyor.
        Server.ExecuteCommand("ammo_grenade_limit_total 6");
        Server.ExecuteCommand("ammo_grenade_limit_default 3");
        Server.ExecuteCommand("ammo_grenade_limit_flashbang 2");

        // Sinirsiz turlerde bomba atildikca yenisi veriliyor; tasima siniri
        // dolu oldugu icin yenileme ancak elindeki bittiginde tutuyor.
        // Molotof ve sis icin sinirin bir olmasi tam istenen sey: at, bitsin,
        // yenisi gelsin.
        Server.ExecuteCommand("ammo_grenade_limit_smokegrenade 1");

        // Round temposu: 1v1'de bir round saniyeler suruyor, dakikalar degil.
        // Uzun roundtime, kazanan belli olduktan sonra bos bekleme demek.
        Server.ExecuteCommand("mp_roundtime 1.5");
        Server.ExecuteCommand("mp_roundtime_defuse 1.5");
        Server.ExecuteCommand("mp_round_restart_delay 1");
        Server.ExecuteCommand("mp_autokick 0");
        Server.ExecuteCommand("mp_teamcashawards 0");
        Server.ExecuteCommand("mp_playercashawards 0");
        Server.ExecuteCommand("sv_disable_radar 1");

        // mp_warmuptime burada YAZILMIYOR: warmup suresinin sahibi
        // WarmupDirector ve oyuncu sayisina gore degistiriyor. Iki yerden
        // yazmak, sunucu doluyken bile sonsuz warmup'ta takilmak demek.

        // Olen oyuncunun silahi yere dusmesin. Coklu arenada arenalar birbirine
        // yakin ve yere dusen bir silah komsu arenaya yuvarlanip o roundun
        // techizat dengesini bozabiliyor -- tabanca roundunda AWP bulmak gibi.
        Server.ExecuteCommand("mp_death_drop_gun 0");
        Server.ExecuteCommand("mp_death_drop_grenade 0");
        Server.ExecuteCommand("mp_death_drop_defuser 0");

        // Bu sunucuda bot yok. Kotayi burada da yaziyoruz ki arena kurulur
        // kurulmaz gecerli olsun; surekliligi BotGuard sagliyor.
        Server.ExecuteCommand("bot_quota_mode normal");
        Server.ExecuteCommand("bot_quota 0");
        Server.ExecuteCommand("bot_kick");

        // Sohbet ve sesli konusma herkese acik: olu, izleyici, karsi takim --
        // ayrim yok. Coklu arenada "takim" yalnizca motorun hasar kurallarini
        // isletmesi icin var; sosyal olarak herkes ayni sunucuda ve birbirini
        // duymali. Ayrimi korumak, 1v1 sirasi bekleyen oyuncularin sohbetten
        // kopmasi demek.
        Server.ExecuteCommand("sv_full_alltalk 1");
        Server.ExecuteCommand("sv_talk_enemy_dead 1");
        Server.ExecuteCommand("sv_talk_enemy_living 1");
        Server.ExecuteCommand("sv_deadtalk 1");
        Server.ExecuteCommand("sv_alltalk 1");
    }

    // ---- oyuncu yasam dongusu -------------------------------------------

    private static bool IsHuman(CCSPlayerController? p) =>
        p is { IsValid: true, IsBot: false, IsHLTV: false }
        && p.Connected == PlayerConnectedState.Connected;

    private void OnClientPutInServer(int slot)
    {
        var controller = Utilities.GetPlayerFromSlot(slot);
        if (controller is null || !controller.IsValid)
            return;

        // HAM ADI ONCE KAYDET, sonra kaydi olustur. Bu, eklentinin adi
        // degistirmeden once gordugu tek an; buradan sonra motordaki ad
        // rutbeyi tasiyor ve geri cikarmak tahmine kalir.
        _originalNames.Capture(slot, controller.PlayerName);

        Register(controller);
    }

    /// <summary>
    /// Sunucudaki oyuncularla kaydi esitler.
    ///
    /// Baglanma olayina guvenmek yetmiyor: Listeners.OnClientPutInServer
    /// BOTLAR ICIN HIC TETIKLENMIYOR, dolayisiyla bot kayda girmiyor, arenaya
    /// atanmiyor ve haritanin rastgele bir noktasinda kaliyor. Bu tam olarak
    /// yasandi -- oyuncu arenada, bot bambaska yerde.
    ///
    /// Hangi olayin tetiklenip tetiklenmedigini tahmin etmek yerine her round
    /// basinda gercek listeyle karsilastiriyoruz. Kendi kendini onaran bir
    /// yaklasim: kacirilan her baglanma bir sonraki roundda toparlaniyor.
    /// </summary>
    /// <param name="retryProfiles">
    /// Eksik kalan profil yuklemeleri tekrar denensin mi. Round basinda evet,
    /// nabizda hayir: nabiz iki saniyede bir calisiyor ve profili bir sebeple
    /// hic tamamlanamayan tek bir oyuncu, surekli veritabani sorgusuna yol
    /// acardi.
    /// </param>
    private void SyncPlayers(bool retryProfiles = true)
    {
        int removed = _players.RemoveStale();
        if (removed > 0)
            Logger.LogInformation("{0} gecersiz oyuncu kaydi temizlendi.", removed);

        foreach (var controller in Utilities.GetPlayers())
        {
            // Bot kayda hic girmiyor. Sunucuda bot olmamasi gerekiyor ve
            // BotGuard onlari atiyor; ikisi arasinda gecen birkac karede
            // ortaya cikan bir botu arenaya oturtmanin anlami yok.
            if (!IsHuman(controller))
                continue;

            if (_players.Find(controller) is null)
            {
                Register(controller);
                continue;
            }

            // Profil yuklemesi baglanma aninda basarisiz olmus olabilir: o an
            // Steam dogrulamasi bitmemis oluyor ve SteamID null donuyor,
            // fonksiyon sessizce cikiyor. Sonuc, oyuncunun kaydedilmis
            // tercihlerinin hic uygulanmamasi -- kaydediliyor ama geri
            // gelmiyor. Her round basinda eksik kalanlari tamamliyoruz.
            var known = _players.Find(controller)!;

            // Steam sorgusu profil yuklemesinden bagimsiz: veritabani kapali
            // olsa bile ham adin dogrusu isteniyor.
            BeginSteamNameLookup(known);

            if (!retryProfiles)
                continue;

            if (!known.ProfileLoaded)
                BeginLoadProfile(known);
        }
    }

    private void Register(CCSPlayerController controller)
    {
        // Baglanti durumuna BAKILMIYOR: bu metot baglanma olayindan da
        // cagriliyor ve o anda durum henuz "Connected" olmayabiliyor. Kaydi
        // orada reddetmek, oyuncunun ilk roundu kacirmasi demek. Bot ve HLTV
        // suzgeci ise kesin -- ikisi de hicbir zaman arenaya girmemeli.
        if (controller.IsBot || controller.IsHLTV)
            return;

        var player = _players.Add(controller);

        // Kayit yenilenmis olabilir (bkz. SyncPlayers); ham ad oturum
        // kaydindan geliyor, motordaki suslu addan degil.
        player.BaseName = _originalNames.Get(controller.Slot) ?? NameTags.Strip(controller.PlayerName);

        _waiting.Enqueue(player);

        ApplyGeoLocation(player);
        BeginLoadProfile(player);
        Welcome(player);

        // Warmup karari oyuncu sayisina bagli ve bu az once degisti. Bir kare
        // bekleniyor: baglanma aninda kayit henuz tamamlanmamis olabiliyor ve
        // eksik sayimla sonsuz warmup'a girip hemen cikmak, iki tarafi da
        // gereksiz duyuruya bogar.
        Server.NextFrame(ReviewWarmup);
    }

    /// <summary>
    /// Bekleme kuyruguna ekler. Ayni oyuncuyu iki kez eklemek, ona bir roundda
    /// iki arena ayrilmasi demek -- ikincisi birincinin yerini ezer ve oyuncu
    /// rakibinin gormedigi bir arenada kalir.
    /// </summary>
    private void EnqueueWaiting(ArenaPlayer player)
    {
        if (!player.IsValid || _waiting.Contains(player))
            return;

        _waiting.Enqueue(player);
    }

    /// <summary>
    /// Ham adi Steam'den sorar -- oyuncu basina BIR KEZ.
    ///
    /// STEAM BIRINCIL KAYNAK. Oturum kaydi ve veritabani ara degerler:
    /// birincisi motordaki addan geliyor (suslenmis olabilir), ikincisi gecen
    /// oturumdan (oyuncu adini degistirmis olabilir). CS2'de oyun ici ad zaten
    /// Steam profil adi, yani dogru cevap her zaman orada.
    ///
    /// Cagri SteamID dogrulanir dogrulanmaz yapiliyor. Baglanma aninda SteamID
    /// henuz hazir olmayabildigi icin deneme her nabizda tekrarlaniyor;
    /// bayrak, ayni oyuncu icin ikinci bir istek gonderilmesini onluyor.
    /// </summary>
    private void BeginSteamNameLookup(ArenaPlayer player)
    {
        if (!_steamNames.IsEnabled || player.SteamNameChecked)
            return;

        if (player.SteamId is not { } steamId)
            return;

        player.SteamNameChecked = true;

        ulong id = steamId.SteamId64;
        int slot = player.Controller.Slot;

        _ = Task.Run(async () =>
        {
            string? name = await _steamNames.LookupAsync(id);
            if (name is null)
                return;

            Server.NextFrame(() =>
            {
                if (!player.IsValid)
                    return;

                // Oturum kaydina da yaziliyor: ayni oyuncunun kaydi tekrar
                // yenilenirse Steam'e bir daha sormaya gerek kalmasin.
                // Oturum kaydinin uzerine yaziliyor: Steam'in cevabi
                // baglanma aninda okunan addan daha guvenilir.
                _originalNames.Set(slot, name);

                player.BaseName = name;
                _names.Apply(player);
            });
        });
    }

    private void ReviewWarmup()
    {
        if (Config.Warmup.Enabled)
            _warmup.Evaluate(ActivePlayerCount, GameRules);
    }

    /// <summary>
    /// Yeni gelene modu ve komutlari anlatir.
    ///
    /// GECIKME KASITLI. Baglanma anindaki sohbet, motorun kendi katilma
    /// duyurulari ve varsa diger eklentilerin mesajlariyla dolu; oraya
    /// yazilan bir metin okunmadan yukari kayiyor. Birkac saniye beklemek,
    /// mesajin oyuncu haritayi gordukten sonra gelmesini sagliyor.
    ///
    /// Komut adlari yapilandirmadan okunuyor, metne gomulmuyor: sunucu
    /// yoneticisi bir komudun adini degistirdiginde hos geldin metni yanlis
    /// komutu ogretmeye devam ederse hicbir sey ogretmemekten kotu olur.
    /// </summary>
    private void Welcome(ArenaPlayer player)
    {
        AddTimer(6.0f, () =>
        {
            if (!player.IsValid || player.IsBot)
                return;

            _chat.Send(player, "welcome.header");
            _chat.Send(player, "welcome.guns", First(Config.Commands.Guns, "guns"));
            _chat.Send(player, "welcome.rounds",
                First(Config.Commands.Rounds, "rounds"),
                First(Config.Commands.Queue, "queue"),
                First(Config.Commands.Afk, "afk"));
            _chat.Send(player, "welcome.stats",
                First(Config.Commands.Top, "top"),
                First(Config.Commands.Stats, "stats"));
        });
    }

    private static string First(string[] names, string fallback) =>
        names.FirstOrDefault() ?? fallback;

    /// <summary>
    /// Oyuncunun ulkesini bulur, dilini ayarlar ve girisini duyurur.
    ///
    /// Dil ayari CounterStrikeSharp'in kendi kaydina yaziliyor, yani yalnizca
    /// bu eklentinin degil ForPlayer kullanan HER eklentinin metinlerini
    /// etkiliyor. Oyuncu isterse !lang ile ustune yazabilir -- otomatik tespit
    /// bir varsayim, tercih degil.
    /// </summary>
    private void ApplyGeoLocation(ArenaPlayer player)
    {
        if (_geo is not { IsReady: true })
            return;

        var geo = _geo.Locate(player.Controller.IpAddress);
        if (geo is null)
            return;

        _chat.Broadcast("player.joined_from", player.Name, geo.CountryName);

        string? language = CountryLanguages.For(geo.IsoCode);
        if (language is null || player.SteamId is not { } steamId)
            return;

        if (PlayerLanguages.TrySetLanguage(steamId, language, Logger))
            Logger.LogInformation("{0}: {1} -> dil {2}", player.Name, geo.IsoCode, language);
    }

    /// <summary>
    /// Oyuncunun kalici kaydini yukler.
    ///
    /// SteamID ve isim PARAMETRE olarak geciliyor, icerde okunmuyor. Sebebi:
    /// bu metot arka planda calisiyor ve oyun bellegine oyun thread'i disindan
    /// erismek guvenilir degil -- AuthorizedSteamID orada null donuyor ve
    /// fonksiyon sessizce cikiyordu. Belirtisi, oyuncularin kaydedilen
    /// tercihlerinin hicbir zaman geri gelmemesi ve ea_players tablosunun bos
    /// kalmasiydi; tek bir hata satiri bile cikmiyordu.
    ///
    /// Degerler cagiran tarafta, oyun thread'inde okunuyor.
    /// </summary>
    private async Task LoadProfileAsync(ArenaPlayer player, ulong steamId, string name, string map)
    {
        if (_database is null)
            return;

        await _database.TouchPlayerAsync(steamId, name);

        var profile = await _database.LoadProfileAsync(steamId, map);
        if (profile is null)
            return;

        Server.NextFrame(() => ApplyProfile(player, profile));
    }

    /// <summary>
    /// Profil yuklemesini oyun thread'inden guvenle baslatir.
    /// </summary>
    private void BeginLoadProfile(ArenaPlayer player)
    {
        if (_database is null || player.IsBot || player.SteamId is not { } steamId)
            return;

        ulong id = steamId.SteamId64;

        // Ad her ihtimale karsi temizlenerek yaziliyor. Karsilastirma zaten
        // SteamID uzerinden -- butun tablolarin birincil anahtari o -- ama
        // gorunen ad da ham olmali: suslenmis bir ad kaydetmek, oyuncunun
        // adini leaderboard'da her rutbe atlayisinda degismis gosterirdi.
        string name = NameTags.Strip(player.Name);
        string map = _currentMap;

        Task.Run(async () => await LoadProfileAsync(player, id, name, map));
    }

    private void ApplyProfile(ArenaPlayer player, PlayerProfile profile)
    {
        if (!player.IsValid || player.ProfileLoaded)
            return;

        player.ProfileLoaded = true;

        // Kalici puan: rutbenin dayanagi. Bellekte tutuluyor ve round basina
        // guncelleniyor; buradan yalnizca baslangic degeri geliyor.
        //
        // TOPLANMIYOR, ATANIYOR. Profil gec gelebiliyor ve o sirada oyuncu
        // birkac round oynamis olabilir; uzerine eklemek o roundlarin puanini
        // ikilerdi. Yuklenen deger zaten veritabanindaki toplam.
        if (profile.Points is { } points)
            player.Points = Math.Max(player.Points, points);

        // Veritabanindaki ad, Steam cevabi gelene kadarki ara deger. Oturum
        // kaydi motordaki addan geliyor ve o ad suslenmis olabilir; kalici
        // kayit en azindan ham.
        if (!player.SteamNameChecked && !string.IsNullOrWhiteSpace(profile.Name))
        {
            player.BaseName = profile.Name;
            _names.Apply(player);
        }

        if (!string.IsNullOrWhiteSpace(profile.EnabledRounds))
        {
            var ids = profile.EnabledRounds
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => int.TryParse(s, out int id) ? id : -1)
                .Where(id => RoundCatalog.Find(id) is not null)
                .ToHashSet();

            if (ids.Count > 0)
            {
                player.EnabledRounds.Clear();
                foreach (int id in ids)
                    player.EnabledRounds.Add(id);
            }
        }

        if (!string.IsNullOrWhiteSpace(profile.Weapons))
        {
            // Bicim: "0=AK47;1=Glock". Bozuk parcalar sessizce atlaniyor --
            // eski bir surumden kalma bir kayit yuzunden profil yuklemesinin
            // tamamen basarisiz olmasi, tercih kaybetmekten kotu.
            foreach (string entry in profile.Weapons.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = entry.Split('=', 2);
                if (parts.Length == 2 && int.TryParse(parts[0], out int roundId))
                    player.WeaponPreferences[roundId] = parts[1];
            }
        }

        // Kaydedilmis arena sirasi yalnizca ayni haritada ve TTL icindeyse
        // anlamli; bir hafta oncesinin sirasiyla tepeye donmek adaletsiz.
        if (Config.Ladder.PersistPlacement
            && profile.SavedPlacement is { } placement
            && profile.SavedMap == _currentMap
            && profile.SavedAt is { } savedAt
            && (DateTime.UtcNow - savedAt).TotalMinutes <= Config.Ladder.PlacementTtlMinutes)
        {
            player.PendingPlacement = placement;
            Logger.LogInformation("{0} kaydedilmis sirasina donuyor: arena {1}.", player.Name, placement + 1);
        }
    }

    private void OnClientDisconnect(int slot)
    {
        var controller = Utilities.GetPlayerFromSlot(slot);
        if (controller is null)
            return;

        var player = _players.Find(controller);
        if (player is null)
            return;

        if (Config.Ladder.PersistPlacement
            && _database is not null
            && player.SteamId is { } steamId
            && player.Placement is { } placement)
        {
            ulong id = steamId.SteamId64;
            string map = _currentMap;
            Task.Run(async () => await _database.SavePlacementAsync(id, map, placement));
        }

        // KAVGAYI BIRAKMAK KAYBETMEKTIR -- ve kayit silinmeden once
        // isaretlenmeli, cunku FindArenaOf gecerli bir kayit istiyor.
        //
        // Bu satir olmadan ayrilan oyuncu arenada hayalet olarak kaliyordu:
        // arena "ne dovusuyor ne sonuclandi" durumuna dusuyor, nabiz yeni tur
        // kurmak icin bir sebep gormuyor ve kalan oyuncu rakipsiz bir arenada
        // bekliyordu. Motorun round bitirme cagrisi da calismadigi icin onu
        // oradan cikaracak hicbir sey yoktu.
        //
        // Rakibin galip sayilmasi !afk ile ayni davranis: masadan kalkan
        // kaybeder.
        FindArenaOf(player)?.MarkDeath(player);

        _players.Remove(controller);
        _originalNames.Forget(controller.Slot);

        Server.NextFrame(() =>
        {
            ReviewWarmup();
            TerminateRoundIfPossible();
        });
    }


    /// <summary>
    /// Takim degisim mesajlarini bastirir ve izleyiciye gecisi AFK sayar.
    ///
    /// Bastirma sart: ladder her round herkesi yeniden atiyor ve motor her
    /// atama icin "X takima katildi" yayinliyor. 16 arenada bu sohbeti
    /// tamamen boguyor.
    /// </summary>
    [GameEventHandler(HookMode.Pre)]
    public HookResult OnPlayerTeam(EventPlayerTeam @event, GameEventInfo info)
    {
        info.DontBroadcast = true;

        return _teams.Handle(@event.Userid, (CsTeam)@event.Oldteam, (CsTeam)@event.Team);
    }

    /// <summary>
    /// Motorun kendi MVP secimini engeller.
    ///
    /// Motor tum round'a bakip tek bir MVP seciyor. Coklu arenada bunun bir
    /// karsiligi yok -- ayni anda on alti kavga bitiyor ve her birinin kendi
    /// kazanani var. Yildizlar arena sonuclarindan veriliyor.
    /// </summary>
    [GameEventHandler(HookMode.Pre)]
    public HookResult OnRoundMvp(EventRoundMvp @event, GameEventInfo info)
    {
        info.DontBroadcast = true;
        return HookResult.Handled;
    }

    /// <summary>Takim degisim duyurusunu tamamen bastirir.</summary>
    [GameEventHandler(HookMode.Pre)]
    public HookResult OnSwitchTeam(EventSwitchTeam @event, GameEventInfo info)
    {
        info.DontBroadcast = true;
        return HookResult.Changed;
    }

    // ---- round dongusu ---------------------------------------------------

    /// <summary>
    /// Round basladiginda herkesi arenasina yerlestirir.
    ///
    /// Yalnizca dogus olayina ve zamanlayiciya guvenmek yetmiyordu: oyuncular
    /// ilk round karsiya geliyor, oldukten sonraki roundlarda haritanin baska
    /// bir yerinde beliriyordu. Dogus olayi round atamasindan once gelebiliyor
    /// (o anda arena henuz yok) ve atamadan sonraki zamanlayici da her zaman
    /// dogru ani yakalamiyor.
    ///
    /// Round basi kesin bir nokta: atama yapilmis, oyuncular dogmus. Burada
    /// yeniden yerlestirmek her iki bosluğu da kapatiyor.
    /// </summary>
    [GameEventHandler(HookMode.Post)]
    public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
        // Round gercekten basladi: onceki round'un bitirme istegi kapandi.
        // Prestart'ta da sifirlaniyor; ikisi birlikte, prestart'in kacirildigi
        // durumlarda round'un kalici olarak "bitiyor" durumunda takilmasini
        // engelliyor.
        _roundEnding = false;

        foreach (var arena in _arenas)
        {
            foreach (var player in arena.Players)
            {
                var target = arena;
                var who = player;
                Server.NextFrame(() => ArenaSeating.PlaceAndEquip(who, target));
            }
        }

        return HookResult.Continue;
    }


    /// <summary>
    /// Yeni mac basladiginda oturum durumunu sifirlar.
    ///
    /// Skor limitine ulasildiginda harita degismiyor, mac yeniden basliyor.
    /// Skorlari ve esik bayragini burada sifirlamazsak ikinci mac ilk roundda
    /// yine bitmis sayilir.
    /// </summary>
    [GameEventHandler(HookMode.Post)]
    public HookResult OnMatchStart(EventRoundAnnounceMatchStart @event, GameEventInfo info)
    {
        _match.OnMatchRestart();

        // Mac yeniden basladiginda oyun modu configi tekrar calisiyor ve
        // bot_quota'yi kendi degerine cekiyor. Bayragi indirip bir sonraki
        // nabizda convar'lari yeniden yazdiriyoruz.
        _bots.Rearm();

        foreach (var player in _players.All)
        {
            player.Score = 0;
            player.Mvps = 0;
        }

        return HookResult.Continue;
    }


    [GameEventHandler(HookMode.Post)]
    public HookResult OnRoundPreStart(EventRoundPrestart @event, GameEventInfo info)
    {
        try { return RoundPreStartCore(); }
        catch (Exception ex)
        {
            // Olay isleyicisinde atilan istisna CounterStrikeSharp tarafindan
            // yutuluyor: atama yapilmiyor, duyuru cikmiyor, oyuncular oldugu
            // yerde kaliyor ve logda tek satir hata yok. Yakalayip yazmak,
            // sessiz basarisizligi gorunur kiliyor.
            Logger.LogError("Round basi hatasi: {0}\n{1}", ex.Message, ex.StackTrace);
            return HookResult.Continue;
        }
    }

    private HookResult RoundPreStartCore()
    {
        // Yeni round basliyor: bitirme bayragi serbest.
        _roundEnding = false;

        if (!EnsureArenas())
            return HookResult.Continue;

        AdvanceRound();

        return HookResult.Continue;
    }

    /// <summary>
    /// Biten turu kapatir, siralamayi kurar ve herkesi yeni arenasina oturtur.
    ///
    /// Iki yerden cagriliyor: gercek round basindan ve warmup nabzindan.
    /// Ayni kodun iki yolu birden surmesi bilincli -- "warmup klasik 1v1
    /// multi arenanin aynisi olacak" sartinin tek gercek karsiligi bu. Warmup
    /// icin ayri, basitlestirilmis bir yol yazmak kacinilmaz olarak iki farkli
    /// davranis uretir: oyuncular isinirken bir moda, mac baslayinca baska bir
    /// moda aliskin olur.
    ///
    /// Warmup'ta ATLANAN tek sey defter tutmak: skor, istatistik ve mac bitis
    /// esigi. Isinma turlarinin leaderboard'a yazilmasi ya da maci bitirmesi
    /// istenmiyor.
    /// </summary>
    private void AdvanceRound()
    {
        float now = Server.CurrentTime;
        if (_lastAdvance > 0 && now - _lastAdvance < 0.5f)
            return;

        _lastAdvance = now;

        SyncPlayers();

        bool warmup = InWarmup;

        // Sonuclar round boyunca olum olaylarindan birikti; olum olmayan
        // arenalar burada tamamlaniyor (berabere ya da rakipsiz).
        var results = _arenas.Select(a => a.FinaliseResult()).ToList();

        if (!warmup)
            RecordResults(results);

        var ranking = _ladder.BuildRanking(results, DrainWaiting());
        RestoreSavedPlacements(ranking);
        BenchAfk(ranking);

        // Rakipsiz koltugunu dondurmek en sona birakiliyor: yukaridaki iki
        // adim siralamanin uzunlugunu degistirebiliyor ve kimin sonda
        // kalacagi ancak burada kesinlesiyor.
        ArenaLadder.RotateLoneSlot(ranking, p => p.HadNoOpponent);

        foreach (var arena in _arenas)
            arena.Clear();

        AssignToArenas(ranking, PickServerRound());
    }

    /// <summary>
    /// Skor, istatistik ve mac bitis esigi -- yani defter tutma.
    ///
    /// AYRI BIR try/catch ICINDE, cunku defter tutmak oyunu durdurmamali.
    /// Burasi eskiden AdvanceRound'un govdesindeydi ve icinden atilan bir
    /// istisna metodu yarida kesiyordu: siralama kurulmuyor, AssignToArenas
    /// hic cagrilmiyor ve oyuncular arenasiz kaliyordu. Yani istatistik
    /// katmanindaki bir hata butun modu durduruyordu.
    ///
    /// Canli sunucuda tam olarak bu yasandi: ayrilmis bir oyuncunun
    /// varligindan SteamID okumak her round istisna atiyor, round basi
    /// isleyicisi orada kesiliyor ve kimse arenaya oturtulmuyordu. Asil sebep
    /// ArenaPlayer tarafinda giderildi; buradaki kusak, bir sonraki benzer
    /// hatanin da modu durdurmamasi icin.
    /// </summary>
    private void RecordResults(List<ArenaResult> results)
    {
        try
        {
            foreach (var result in results.Where(r => r.Outcome == ArenaOutcome.Decided))
            {
                _stats.RecordRound(result.Winner, result.Loser);
                AwardPoints(result.Winner, result.Loser);
            }

            _match.CheckScores(_players.All);
            _stats.Flush();
        }
        catch (Exception ex)
        {
            Logger.LogError("Sonuclar kaydedilemedi: {0}\n{1}", ex.Message, ex.StackTrace);
        }
    }

    /// <summary>
    /// Round galibine puanini ve serisini yazar.
    ///
    /// Seri ONCE artiriliyor: seri odulu "kacinci galibiyet" sorusuna bakiyor
    /// ve bu roundun kendisi de sayiya dahil. Kaybeden serisini kaybediyor
    /// ama puan kaybetmiyor.
    /// </summary>
    private void AwardPoints(ArenaPlayer? winner, ArenaPlayer? loser)
    {
        if (loser is not null)
            loser.WinStreak = 0;

        if (winner is null)
            return;

        winner.Score++;
        winner.Mvps++;
        winner.WinStreak++;

        int points = Scoring.ForWin(winner, loser, Config.Scoring);
        if (points == 0)
            return;

        // Bellekteki toplam hemen guncelleniyor: rutbe etiketi bu roundun
        // sonunda yeniden yaziliyor ve veritabanina gidip gelmeyi bekleyemez.
        // Veritabani yazmasi tamponlu.
        winner.Points += points;
        _stats.RecordPoints(winner, points);

        // Rutbe adin icinde: puan degistiyse ad da degismis olabilir.
        _names.Apply(winner);
    }

    /// <summary>
    /// Bu roundun sunucu geneli turunu secer ve log'a yazar.
    ///
    /// Log satiri bilerek var: agirliklarin calisip calismadigi ancak
    /// secimlerin kaydina bakilarak anlasilabiliyor. Oyun icinden bakildiginda
    /// agirlikli secim ile duz rastgele secim ayni gorunuyor -- tek fark
    /// uzun vadeli dagilim, ve onu goze gore degerlendirmek mumkun degil.
    /// </summary>
    private RoundType PickServerRound()
    {
        var round = RoundCatalog.PickForServer(_random);

        Logger.LogInformation(
            "Round turu: {0} (agirlik {1}/{2}).",
            round.Name, RoundCatalog.WeightOf(round), RoundCatalog.TotalWeight);

        return round;
    }

    /// <summary>
    /// AFK oyunculari siralamadan cikarip kuyruga alir.
    ///
    /// Siralama round SONUCLARINDAN kuruluyor ve bir oyuncu round ortasinda
    /// AFK'ya gecmis olabilir -- o round boyunca hala arenadaydi, dolayisiyla
    /// sonuclarda gorunuyor. Filtrelemezsek bir sonraki round da ona arena
    /// ayrilir; rakibi karsisinda hareketsiz bir hedef bulur ve ladder
    /// oynamayan biri yuzunden bozulur.
    /// </summary>
    private void BenchAfk(List<ArenaPlayer> ranking)
    {
        foreach (var player in ranking.Where(p => p.IsAfk).ToList())
        {
            ranking.Remove(player);
            EnqueueWaiting(player);
            Benchme(player);
        }
    }


    /// <summary>
    /// Oyuncuyu izleyiciye alir: arena disinda kalanlar haritada basibos
    /// dolasmasin. Zaten izleyicideyse dokunmuyoruz -- gereksiz takim
    /// degisimi ekranda titremeye yol aciyor.
    /// </summary>
    private static void Benchme(ArenaPlayer player)
    {
        if (!player.IsValid || player.Controller.Team == CsTeam.Spectator)
            return;

        // Bu tasima eklentiden geliyor. Bayraksiz birakmak, olayi isleyen
        // tarafin bunu "oyuncu izleyiciye gecti" diye okuyup AFK isaretlemesi
        // demek -- ve AFK oyuncu bir daha arenaya atanmadigi icin sirasi
        // gelmeyen oyuncu kalici olarak oyun disinda kalirdi.
        player.TeamChangeByPlugin = true;
        player.Controller.ChangeTeam(CsTeam.Spectator);
        Server.NextFrame(() => player.TeamChangeByPlugin = false);
    }

    /// <summary>
    /// Oyuncuya hangi arenada, kime karsi, hangi roundu oynadigini bildirir.
    ///
    /// Metin oyuncu basina uretiliyor: round adi ve "rakip yok" mesaji
    /// okuyanin dilinde cikiyor. Rakibin ADI cevrilmiyor tabii, ama etrafindaki
    /// cumle ceviriliyor.
    ///
    /// Hem sohbete hem ekranin ortasina yaziliyor. Ortadaki panel round
    /// basinda goze carpiyor ama kayboluyor; sohbet kaydi geriye donup
    /// bakilabilir olmasini sagliyor.
    /// </summary>
    /// <summary>
    /// AFK'ya gecen oyuncuyu masadan kaldirir.
    ///
    /// Izleyiciye almak tek basina yetmiyor: oyuncu arenasinda gecerli bir
    /// oyuncu olarak durmaya devam ediyor ve izleyici olarak olemedigi icin o
    /// arena hicbir zaman sonuc uretmiyor. Round bitis kosulu devam eden
    /// kavga kalmamasina bakiyor, dolayisiyla tek bir !afk butun sunucuyu
    /// round suresi dolana kadar bekletebiliyordu.
    ///
    /// Kavgayi birakmak kaybetmektir: rakip galip sayiliyor.
    /// </summary>
    private void BenchAndForfeit(ArenaPlayer player)
    {
        Benchme(player);

        FindArenaOf(player)?.MarkDeath(player);
        Server.NextFrame(TerminateRoundIfPossible);
    }

    private void Announce(Arena.Arena arena, ArenaPlayer? player, ArenaPlayer? opponent, RoundType roundType)
    {
        if (player is null || !player.IsValid || player.IsBot)
            return;

        // DUYURU YALNIZCA RAKIP DEGISTIGINDE SOHBETE GIDIYOR.
        //
        // Turler artik kavgalarin temposuyla donuyor -- bes on saniyede bir --
        // ve her turda sohbete satir basmak, oyuncunun konusmasini imkansiz
        // kilan bir akis uretiyor. Ozellikle rakipsiz kalan oyuncu ayni
        // "rakip yok" mesajini saniyeler arayla tekrar tekrar aliyordu.
        //
        // Ekranin ortasindaki panel her turda cikmaya devam ediyor: round
        // turunu ve rakibi orada gormek zaten yeterli, ve kayboldugu icin
        // birikmiyor.
        string? previous = player.LastOpponent;
        bool firstTime = !player.HasAnnounced;

        player.LastOpponent = opponent?.Name;
        player.HasAnnounced = true;

        if (opponent is null)
        {
            if (firstTime || previous is not null)
                _chat.Send(player, "arena.no_opponent");

            return;
        }

        string roundName = _chat.Text(player.Controller, roundType.TranslationKey);

        if (firstTime || previous != opponent.Name)
            _chat.Send(player, "arena.round_start", arena.DisplayNumber, opponent.Name, roundName);

        _chat.SendHud(player.Controller, "arena.round_start_hud",
            arena.DisplayNumber, roundName, opponent.Name);
    }

    /// <summary>
    /// Geri donen oyunculari kaydedilmis siralarina yerlestirir.
    ///
    /// Siralama kurulduktan SONRA calisiyor: once herkes normal kurallara gore
    /// diziliyor, sonra donen oyuncular kendi yerlerine sokuluyor. Ters sirada
    /// yapilsaydi round sonuclari donen oyuncuyu tekrar asagi itebilirdi.
    ///
    /// Kuyrugun ortasina birini sokmak aradakileri bir basamak asagi kaydiriyor.
    /// Bu kabul edilebilir: alternatif, baglantisi kopan birinin en dibe
    /// dusmesi -- daha adaletsiz ve oyuncuyu geri gelmekten cayindiriyor.
    /// </summary>
    private void RestoreSavedPlacements(List<ArenaPlayer> ranking)
    {
        foreach (var player in ranking.Where(p => p.PendingPlacement is not null).ToList())
        {
            int saved = player.PendingPlacement!.Value;
            player.PendingPlacement = null;

            ArenaLadder.Reinsert(ranking, player, saved);
        }
    }

    /// <summary>
    /// Bekleme sirasini bosaltir ve oynayabilecek olanlari dondurur.
    ///
    /// AFK olanlar siraya GERI konuyor. Ilk surumde kuyruktan cikarilip
    /// hicbir yere yazilmiyorlardi: !afk ile geri donen oyuncu ne kuyrukta ne
    /// arenada kaliyor ve yeniden baglanana kadar bir daha oynayamiyordu.
    /// Gecersiz olanlar (kopmus baglanti) elenmeye devam ediyor.
    /// </summary>
    private List<ArenaPlayer> DrainWaiting()
    {
        var ready = new List<ArenaPlayer>();
        var stillWaiting = new List<ArenaPlayer>();

        // Kuyruktan atmanin olcutu KAYITTAN DUSMUS OLMAK, "su an gecerli
        // degil" degil.
        //
        // Yeni baglanan oyuncu kuyruga giriyor ama haritayi yuklerken bir
        // sure "bagli" sayilmiyor, yani IsValid false donuyor. Gecerliligi
        // olcut alan onceki surum onu kuyruktan atiyordu -- ve kayitta zaten
        // durdugu icin bir daha hicbir yere eklenmiyordu: oyuncu sunucuda
        // gorunuyor ama hicbir zaman arena almiyordu. Turlar artik birkac
        // saniyede bir dondugu icin bu, giren neredeyse herkesin basina
        // gelecek bir zamanlama.
        var known = _players.All;

        while (_waiting.Count > 0)
        {
            var p = _waiting.Dequeue();

            if (!known.Contains(p))
                continue;

            if (p.IsValid && !p.IsAfk)
                ready.Add(p);
            else
                stillWaiting.Add(p);
        }

        foreach (var p in stillWaiting)
            _waiting.Enqueue(p);

        return ready;
    }

    private void AssignToArenas(List<ArenaPlayer> ranking, RoundType serverRound)
    {
        var queue = new Queue<ArenaPlayer>(ranking);

        foreach (var arena in _arenas)
        {
            if (queue.Count == 0)
                break;

            queue.TryDequeue(out var a);
            queue.TryDequeue(out var b);

            var roundType = Config.Rounds.ServerWide
                ? RoundCatalog.PickWithDefault(a?.EnabledRounds, b?.EnabledRounds, serverRound, _random)
                : RoundCatalog.Pick(a?.EnabledRounds, b?.EnabledRounds, _random);

            arena.Assign(a, b, roundType);

            // Rakipsiz kalani isaretle: bir sonraki roundda sira ona
            // gelmeli, yoksa siralamanin dibindeki oyuncu hicbir zaman
            // oynayamiyor.
            if (a is not null) a.HadNoOpponent = b is null;
            if (b is not null) b.HadNoOpponent = false;

            _seating.Seat(arena);

            // Duyuru bir kare geciktiriliyor: prestart aninda ekran gecis
            // halinde ve mesaj kaybolabiliyor.
            var (arenaRef, first, second, type) = (arena, a, b, roundType);
            Server.NextFrame(() =>
            {
                Announce(arenaRef, first, second, type);
                Announce(arenaRef, second, first, type);
            });
        }

        // Sunucu geneli turun ayarlari (ornegin sessiz roundda ayak sesleri).
        // Ilk arenanin turu sunucu genelini temsil ediyor; hepsi ayni olmasa
        // bile ayar sunucu geneli oldugu icin tek bir karar verilebilir.
        _roundConvars.Apply(_arenas.FirstOrDefault(a => a.HasPlayers)?.RoundType);

        // Durbunsuz roundda oynayanlari topla; tik bunlari kapali tutacak.
        _noScope.Watch(_arenas
            .Where(a => a.RoundType is { NoScope: true })
            .SelectMany(a => a.Players));

        foreach (var player in _arenas.SelectMany(a => a.Players))
            _names.Apply(player);

        LogAssignments();

        // Arenaya sigmayanlar bekleme sirasina. Ayrica izleyiciye aliniyorlar:
        // aksi halde haritada canli duruyorlar ve baskalarinin arenasina girip
        // rounda mudahale edebiliyorlar.
        while (queue.Count > 0)
        {
            var leftover = queue.Dequeue();
            EnqueueWaiting(leftover);
            Benchme(leftover);
        }

        foreach (var afk in _waiting.Where(p => p.IsAfk))
            Benchme(afk);
    }

    /// <summary>
    /// Kimin hangi arenada oldugunu log'a yazar.
    ///
    /// Oyun ici duyuru oyuncunun sohbetine gidiyor ve sunucu logunda izi
    /// kalmiyor; bir sikayet geldiginde "gercekten ayni arenaya mi atanmislar"
    /// sorusunu cevaplayacak hicbir kayit yoktu. Tek satir, bos arenalari
    /// atlayarak.
    /// </summary>
    private void LogAssignments()
    {
        var busy = _arenas.Where(a => a.HasPlayers).ToList();
        if (busy.Count == 0)
            return;

        string summary = string.Join(" | ", busy.Select(a =>
            $"{a.DisplayNumber}: {a.SideA?.Name ?? "-"} vs {a.SideB?.Name ?? "-"}"));

        Logger.LogInformation("Atama -- {0}", summary);
    }

    [GameEventHandler(HookMode.Post)]
    public HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo info)
    {
        var controller = @event.Userid;
        if (controller is null || !controller.IsValid)
            return HookResult.Continue;

        var player = _players.Find(controller);
        var arena = player is null ? null : FindArenaOf(player);
        if (player is null || arena is null)
            return HookResult.Continue;

        // ISINLAMA HEMEN YAPILIYOR, bir kare ertelenmiyor.
        //
        // Erteleme denendi ve oyuncular yanlis yerlerde belirdi: dogus olayi
        // ile bir sonraki kare arasinda motor ya da harita oyuncuyu baska bir
        // yere koyabiliyor ve gec gelen isinlama ya etkisiz kaliyor ya da
        // yanlis ani yakaliyor. Calisan diger arena modlari da bu isi olayin
        // icinde, aninda yapiyor.
        ArenaSeating.PlaceAndEquip(player, arena);

        // Ikinci gecis emniyet kemeri: ilk isinlama bir sebeple tutmazsa
        // bir kare sonra tekrar deniyor. Ayni yere iki kez isinlamak zararsiz.
        Server.NextFrame(() => ArenaSeating.PlaceAndEquip(player, arena));

        return HookResult.Continue;
    }

    /// <summary>
    /// Oyuncunun bekleme sirasindaki yeri. Arenada oynuyorsa null.
    /// Queue bir kuyruk oldugu icin indeks aramak listeye cevirmeyi gerektiriyor;
    /// komut nadiren cagrildigi icin sorun degil.
    /// </summary>
    private int? QueuePositionOf(ArenaPlayer player)
    {
        int index = _waiting.ToList().IndexOf(player);
        return index < 0 ? null : index;
    }

    /// <summary>
    /// Oyuncunun tercihlerini veritabanina yazar.
    ///
    /// Menude her secimde cagriliyor, yani sik. Yazma asenkron ve hatasi
    /// yutuluyor: tercih kaydedilemese bile oyun icindeki secim gecerli
    /// kaliyor, sadece bir sonraki oturuma tasinmiyor.
    /// </summary>
    private void SavePreferences(ArenaPlayer player)
    {
        if (_database is null || player.SteamId is not { } steamId)
            return;

        ulong id = steamId.SteamId64;
        string rounds = string.Join(',', player.EnabledRounds.Order());
        string weapons = string.Join(';', player.WeaponPreferences.Select(kv => $"{kv.Key}={kv.Value}"));

        _ = Task.Run(async () => await _database.SavePreferencesAsync(id, rounds, weapons));
    }

    private Arena.Arena? FindArenaOf(ArenaPlayer player) =>
        _arenas.FirstOrDefault(a => ReferenceEquals(a.SideA, player) || ReferenceEquals(a.SideB, player));

    /// <summary>
    /// Sinirsiz turlerde atilan el bombasinin yerine yenisini koyar.
    ///
    /// Bir kare bekleniyor: bomba olay aninda henuz oyuncunun elinden
    /// ayrilmamis oluyor ve hemen yenisini vermek tasima sinirina takilip
    /// sessizce yok sayiliyor.
    /// </summary>
    [GameEventHandler(HookMode.Post)]
    public HookResult OnGrenadeThrown(EventGrenadeThrown @event, GameEventInfo info)
    {
        var controller = @event.Userid;
        if (controller is null || !controller.IsValid)
            return HookResult.Continue;

        var player = _players.Find(controller);
        if (player is null)
            return HookResult.Continue;

        var arena = FindArenaOf(player);
        if (arena?.RoundType is not { Infinite: true } roundType)
            return HookResult.Continue;

        Server.NextFrame(() =>
        {
            if (!player.IsValid || !player.Controller.PawnIsAlive)
                return;

            // YALNIZCA EL BOMBALARI yenileniyor. Zeus da bir "ek esya" ama
            // her atista yenilenen bir Zeus, her isabetin kesin olum oldugu
            // bir turde sinirsiz kesin olum demek -- tur oynanamaz hale
            // gelirdi. Yenilenen sey atilan seyin turu: bomba.
            foreach (var item in roundType.Items.Where(ArenaSeating.IsGrenade))
                player.Controller.GiveNamedItem(
                    ArenaSeating.ForTeam(item, player.Controller.Team));
        });

        return HookResult.Continue;
    }

    [GameEventHandler(HookMode.Post)]
    public HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
    {
        var victimController = @event.Userid;
        if (victimController is null || !victimController.IsValid)
            return HookResult.Continue;

        var victim = _players.Find(victimController);
        if (victim is null)
            return HookResult.Continue;

        // Warmup bir isinma turu: olumleri leaderboard'a yazmiyoruz.
        if (!InWarmup)
            _stats.RecordDeath(_players.Find(@event.Attacker), victim);

        FindArenaOf(victim)?.MarkDeath(victim);

        // Bu olum son kavgayi da bitirmis olabilir. Yarim saniye bekliyoruz:
        // ayni anda birden fazla arena sonuclanabiliyor ve her biri icin ayri
        // bir bitirme cagrisi yapmak yerine hepsinin kaydedilmesini
        // bekliyoruz.
        AddTimer(0.5f, TerminateRoundIfPossible);

        return HookResult.Continue;
    }

    /// <summary>
    /// Butun kavgalar bittiyse round'u bitirir.
    ///
    /// BU OLMADAN OYUN KILITLENIYOR. Motorun round bitis kosulu tek bir
    /// takimin tumuyle elenmesi; coklu arenada bu neredeyse hic olmuyor.
    /// 1. arenayi T tarafi, 2. arenayi CT tarafi kazandiginda her iki takimda
    /// da hayatta oyuncu kaliyor ve motor round'u devam ettiriyor. Sonuc,
    /// kavgalari saniyeler icinde biten oyuncularin round suresi dolana kadar
    /// bos beklemesi -- disaridan bakildiginda sunucunun donmus gorunmesi.
    ///
    /// Tek oyuncusu olan arena beklenmiyor: rakipsiz oyuncu olmedigi icin
    /// hicbir zaman sonuc uretmez ve onu beklemek ayni kilitlenmeyi geri
    /// getirir.
    /// </summary>
    private void TerminateRoundIfPossible()
    {
        // Warmup'in kendi dongusu var: orada round bitirmek yerine arenalar
        // nabizdan yeniden kuruluyor. Motorun warmup round'unu bitirmek,
        // warmup'i erken sonlandirip maci baslatirdi.
        if (_roundEnding || !_canTerminateRound || InWarmup)
            return;

        if (!_arenas.Any(a => a.HasPlayers) || _arenas.Any(a => a.IsFighting))
            return;

        if (GameRules is not { } gameRules)
            return;

        _roundEnding = true;

        var assigned = _arenas.SelectMany(a => a.Players).Where(p => p.IsValid).ToList();

        int terrorists = assigned.Count(p => IsAliveOn(p, CsTeam.Terrorist));
        int counterTerrorists = assigned.Count(p => IsAliveOn(p, CsTeam.CounterTerrorist));

        // Motor bir kazanan takim istiyor. Coklu arenada bunun karsiligi yok --
        // her arenanin kendi kazanani var -- o yuzden ayakta kalan sayisina
        // bakiyoruz. Bu deger yalnizca skor tablosunun ust satirini etkiliyor;
        // ladder ve istatistik arena sonuclarindan geliyor.
        var reason =
            terrorists > counterTerrorists ? RoundEndReason.TerroristsWin :
            counterTerrorists > terrorists ? RoundEndReason.CTsWin :
            RoundEndReason.RoundDraw;

        Server.NextWorldUpdate(() =>
        {
            try
            {
                gameRules.TerminateRound(1.0f, reason);
            }
            catch (Exception ex)
            {
                _roundEnding = false;

                // Imza uyusmuyor: bir daha denemenin anlami yok. Turleri
                // nabiz cevirecek; mod calismaya devam eder, yalnizca motorun
                // kendi round sayaci ilerlemez.
                _canTerminateRound = false;
                Logger.LogWarning(
                    "Motorun round bitirme cagrisi kullanilamiyor ({0}). " +
                    "Turleri bundan sonra eklenti cevirecek.", ex.Message);
            }
        });
    }

    private static bool IsAliveOn(ArenaPlayer player, CsTeam team) =>
        player.Controller.Team == team && player.Controller.PawnIsAlive;

    // ---- nabiz ------------------------------------------------------------

    /// <summary>
    /// Iki saniyede bir calisir: warmup karari, bot temizligi ve warmup
    /// icindeki arena dongusu.
    /// </summary>
    private void Heartbeat()
    {
        // Zamanlayici geri cagrisinda atilan istisna CounterStrikeSharp
        // tarafindan yutuluyor ve zamanlayici sessizce olebiliyor. Bunun
        // bedeli buyuk: warmup bir daha hic degerlendirilmez ve sunucu
        // sonsuza kadar isinmada kalir.
        try
        {
            HeartbeatCore();
        }
        catch (Exception ex)
        {
            Logger.LogError("Nabiz hatasi: {0}\n{1}", ex.Message, ex.StackTrace);
        }
    }

    private void HeartbeatCore()
    {
        _bots.Enforce();

        // Kayit warmup kararinin girdisi, dolayisiyla once tazeleniyor.
        //
        // Round basini beklemek burada calismiyor: sonsuz warmup'ta round
        // basi diye bir an yok. Baglanma olayi bir sebeple kacirilirsa --
        // harita gecisinde oluyor -- kayit bos kalir, aktif oyuncu sayisi
        // sifir gorunur ve sunucuda oyuncular varken sonsuza kadar isinmada
        // takilir.
        SyncPlayers(retryProfiles: false);

        RefreshRankPositions();

        var gameRules = GameRules;
        if (Config.Warmup.Enabled)
            _warmup.Evaluate(ActivePlayerCount, gameRules);

        if (!EnsureArenas())
            return;

        if (gameRules?.WarmupPeriod != true)
        {
            // CANLI ROUND. Normalde turu motorun round bitisi ceviriyor. O
            // cagri kullanilamiyorsa turleri burada ceviriyoruz -- aksi halde
            // kavgasi biten herkes round suresi dolana kadar bekliyor ve olen
            // oyuncu doksan saniye olu kaliyor.
            if (!_canTerminateRound && NeedsNewRound())
                AdvanceRound();

            return;
        }

        // Warmup'ta round_prestart tekrarlamiyor: motor warmup'i tek bir uzun
        // round olarak isletiyor ve oyunculari kendiliginden yeniden
        // doguruyor. Yeni turlari bu yuzden biz suruyoruz -- aksi halde
        // warmup'ta yapilan tek atama sonsuza kadar duruyor ve ilk kavga
        // bittikten sonra kimse yeni rakip bulamiyor.
        if (NeedsNewRound())
        {
            AdvanceRound();
            return;
        }

        // Yeni tur gerekmiyorsa mevcut atamalar tazeleniyor.
        //
        // Bir kez oturtmak warmup'ta yetmiyor: atama aninda hala yukleme
        // ekraninda olan oyuncuya takim vermek sessizce etkisiz kaliyor ve o
        // oyuncu takim secme ekraninda takilip hicbir zaman dogmuyor. Gercek
        // roundlarda bunu round basi duzeltiyor; warmup'ta ise yeni tur ancak
        // biri oldugunde kuruluyor, yani kimse dovusmezse hicbir sey
        // degismiyor -- ve kimse dogmadigi icin kimse dovusemiyor.
        foreach (var arena in _arenas)
        {
            if (arena.HasPlayers)
                _seating.Refresh(arena);
        }
    }

    /// <summary>
    /// Kalici siralama pozisyonlarini tazeler -- yarim dakikada bir.
    ///
    /// Pozisyon yalnizca baska oyuncular puan aldikca degisiyor, yani hizli
    /// degismesi gereken bir sey degil. Round basina sormak, oyun dongusune
    /// dakikada yuzlerce gereksiz sorgu koymak olurdu.
    /// </summary>
    private void RefreshRankPositions()
    {
        if (_database is not { IsReady: true })
            return;

        float now = Server.CurrentTime;
        if (_positionsRefreshed > 0 && now - _positionsRefreshed < 30f)
            return;

        _positionsRefreshed = now;

        var ids = _players.Humans
            .Where(p => p.SteamId is not null)
            .ToDictionary(p => p.SteamId!.SteamId64);

        if (ids.Count == 0)
            return;

        var keys = ids.Keys.ToList();

        _ = Task.Run(async () =>
        {
            var positions = await _database.GetRankPositionsAsync(keys);

            Server.NextFrame(() =>
            {
                foreach (var (id, position) in positions)
                {
                    if (!ids.TryGetValue(id, out var player) || !player.IsValid)
                        continue;

                    player.RankPosition = position;
                    _names.Apply(player);
                }
            });
        });
    }

    /// <summary>
    /// Yeni bir tur kurulmali mi -- hem warmup hem canli round icin.
    /// </summary>
    private bool NeedsNewRound()
    {
        var active = _arenas.Where(a => a.HasPlayers).ToList();

        // Hic atama yoksa ve oynayacak biri varsa: ilk turu kur.
        if (active.Count == 0)
            return _players.Humans.Any(p => !p.IsAfk);

        // Bos yer varken bekleyen biri varsa hemen yeni tur.
        //
        // Kavgalarin bitmesini beklemek burada yetmiyor: sonsuz warmup'ta tek
        // oyuncu rakipsizdir, hic olmez ve hicbir sonuc uretmez -- ikinci
        // oyuncu geldiginde onu arenaya sokacak an kendiliginden asla gelmez.
        bool hasFreeSlot = _arenas.Any(
            a => a.SideA is not { IsValid: true } || a.SideB is not { IsValid: true });

        if (hasFreeSlot && _waiting.Any(p => p.IsValid && !p.IsAfk))
            return true;

        // Normal durum: en az bir kavga sonuclandi ve devam eden kavga kalmadi.
        //
        // "Bitmis kavga var mi" sartinin varligi onemli. Yalnizca "devam eden
        // kavga yok" demek, rakipsiz oyuncunun arenasini daima bitmis
        // sayacagi icin tek oyuncu varken her iki saniyede bir yeniden dizilim
        // yapardi: oyuncu surekli isinlanir, her seferinde yeni bir "rakip
        // yok" mesaji alir ve sunucu isinmayi bir turlu birakmazdi.
        bool anyResolved = active.Any(a => a.LastResult.Outcome != ArenaOutcome.Empty);
        bool stillFighting = active.Any(a => a.IsFighting);

        return anyResolved && !stillFighting;
    }
}

