using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Entities.Constants;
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
    public override string ModuleVersion => "0.1.0";
    public override string ModuleAuthor => "Erkut Tekoglu";
    public override string ModuleDescription => "Coklu arena 1v1 ladder modu.";

    public ArenaConfig Config { get; set; } = new();

    private readonly Random _random = new();
    private readonly PlayerRegistry _players = new();
    private readonly List<Arena.Arena> _arenas = [];
    private readonly Queue<ArenaPlayer> _waiting = new();

    private ArenaLadder _ladder = new(new LadderOptions());
    private BotManager _bots = new(new BotOptions(), null!);
    private ArenaDatabase? _database;
    private StatsTracker _stats = new(new StatsOptions(), null);
    private ArenaSeating _seating = null!;
    private GeoLocator? _geo;
    private TeamChanges _teams = null!;
    private Chat _chat = null!;
    private MatchWatcher _match = null!;
    private string _currentMap = "";

    /// <summary>Arena bulunamadi uyarisinin basildigi harita; tekrari onluyor.</summary>
    private string _arenaWarningMap = "";

    /// <summary>
    /// Sunucu warmup'ta mi. Bot yonetimi bu bilgiye gore duruyor.
    /// </summary>
    private bool InWarmup =>
        Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules")
            .FirstOrDefault()?.GameRules?.WarmupPeriod ?? false;

    public void OnConfigParsed(ArenaConfig config)
    {
        Config = config;
        _ladder = new ArenaLadder(config.Ladder);
    }

    public override void Load(bool hotReload)
    {
        _bots = new BotManager(Config.Bots, Logger);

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
        _teams = new TeamChanges(_players, _chat, Config.Commands.Afk.FirstOrDefault() ?? "afk");
        _seating = new ArenaSeating(this, _chat, () => _arenas.Count);
        _match = new MatchWatcher(Config.Match, _chat, Logger);

        var menus = new PreferencesMenu(_chat, SavePreferences);

        new ArenaCommands(
            this, Config.Commands, _chat, _players, _database, Config.Stats,
            QueuePositionOf, menus)
            .Register();

        Logger.LogInformation("Yukleniyor (hotReload={0}). Harita: '{1}'.", hotReload, Server.MapName);

        RegisterListener<Listeners.OnMapStart>(OnMapStart);
        RegisterListener<Listeners.OnClientPutInServer>(OnClientPutInServer);
        RegisterListener<Listeners.OnClientDisconnect>(OnClientDisconnect);

        if (hotReload)
        {
            _currentMap = Server.MapName;
            BuildArenas();
            foreach (var controller in Utilities.GetPlayers().Where(IsHuman))
                Register(controller);
        }
    }

    // ---- harita yasam dongusu -------------------------------------------

    private void OnMapStart(string mapName)
    {
        Logger.LogInformation("OnMapStart: {0}", mapName);
        _currentMap = mapName;
        _arenas.Clear();
        _waiting.Clear();
        _players.Clear();
        _bots.OnMapStart();
        _match.OnMapStart();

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

        // Round temposu: 1v1'de bir round saniyeler suruyor, dakikalar degil.
        // Uzun roundtime, kazanan belli olduktan sonra bos bekleme demek.
        Server.ExecuteCommand("mp_roundtime 1.5");
        Server.ExecuteCommand("mp_roundtime_defuse 1.5");
        Server.ExecuteCommand("mp_round_restart_delay 1");
        Server.ExecuteCommand("mp_warmuptime 300");
        Server.ExecuteCommand("mp_autokick 0");
        Server.ExecuteCommand("mp_teamcashawards 0");
        Server.ExecuteCommand("mp_playercashawards 0");
        Server.ExecuteCommand("sv_disable_radar 1");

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
    private void SyncPlayers()
    {
        int removed = _players.RemoveStale();
        if (removed > 0)
            Logger.LogInformation("{0} gecersiz oyuncu kaydi temizlendi.", removed);

        foreach (var controller in Utilities.GetPlayers())
        {
            if (controller is not { IsValid: true, IsHLTV: false })
                continue;

            if (controller.Connected != PlayerConnectedState.Connected)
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
            if (!known.ProfileLoaded)
                BeginLoadProfile(known);
        }
    }

    private void Register(CCSPlayerController controller)
    {
        var player = _players.Add(controller);
        _waiting.Enqueue(player);

        if (!controller.IsBot)
            ApplyGeoLocation(player);


        BeginLoadProfile(player);

        ReconcileBots();
    }

    /// <summary>
    /// Bot sayisini gozden gecirir. Bir kare bekliyoruz: baglanma ve ayrilma
    /// olaylari sirasinda kayit henuz guncellenmemis olabiliyor ve yanlis
    /// sayimla bot ekleyip hemen geri cekmeye yol aciyor.
    /// </summary>
    private void ReconcileBots() =>
        Server.NextFrame(() => _bots.Reconcile(_players.All, InWarmup));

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
        string name = player.Name;
        string map = _currentMap;

        Task.Run(async () => await LoadProfileAsync(player, id, name, map));
    }

    private void ApplyProfile(ArenaPlayer player, PlayerProfile profile)
    {
        if (!player.IsValid || player.ProfileLoaded)
            return;

        player.ProfileLoaded = true;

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

        _players.Remove(controller);
        ReconcileBots();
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
    /// Yalnizca dogus olayina ve zamanlayiciya guvenmek yetmiyordu: bot ilk
    /// round karsiya geliyor, oldukten sonraki roundlarda haritanin baska bir
    /// yerinde beliriyordu. Dogus olayi round atamasindan once gelebiliyor
    /// (o anda arena henuz yok) ve atamadan sonraki zamanlayici da her zaman
    /// dogru ani yakalamiyor.
    ///
    /// Round basi kesin bir nokta: atama yapilmis, oyuncular dogmus. Burada
    /// yeniden yerlestirmek her iki bosluğu da kapatiyor.
    /// </summary>
    [GameEventHandler(HookMode.Post)]
    public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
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
        if (!EnsureArenas())
            return HookResult.Continue;

        SyncPlayers();

        // Sonuclar round boyunca olum olaylarindan birikti; olum olmayan
        // arenalar burada tamamlaniyor (berabere ya da rakipsiz).
        var results = _arenas.Select(a => a.FinaliseResult()).ToList();

        foreach (var result in results.Where(r => r.Outcome == ArenaOutcome.Decided))
        {
            _stats.RecordRound(result.Winner, result.Loser);

            if (result.Winner is not null)
            {
                result.Winner.Score++;
                result.Winner.Mvps++;
            }
        }

        _match.CheckScores(_players.All);
        _stats.Flush();

        var ranking = _ladder.BuildRanking(results, DrainWaiting());
        RestoreSavedPlacements(ranking);


        foreach (var arena in _arenas)
            arena.Clear();

        AssignToArenas(ranking);
        _bots.Reconcile(_players.All, InWarmup);


        return HookResult.Continue;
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
    /// Oyuncuyu izleyiciye alir: arena disinda kalanlar haritada basibos
    /// dolasmasin. Zaten izleyicideyse dokunmuyoruz -- gereksiz takim
    /// degisimi ekranda titremeye yol aciyor.
    /// </summary>
    private static void Benchme(ArenaPlayer player)
    {
        if (!player.IsValid || player.Controller.Team == CsTeam.Spectator)
            return;

        player.Controller.ChangeTeam(CsTeam.Spectator);
    }

    private void Announce(Arena.Arena arena, ArenaPlayer? player, ArenaPlayer? opponent, RoundType roundType)
    {
        if (player is null || !player.IsValid || player.IsBot)
            return;

        string roundName = _chat.Text(player.Controller, roundType.TranslationKey);

        if (opponent is null)
        {
            _chat.Send(player, "arena.no_opponent");
            return;
        }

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

        while (_waiting.Count > 0)
        {
            var p = _waiting.Dequeue();

            if (!p.IsValid)
                continue;

            if (p.IsAfk)
                stillWaiting.Add(p);
            else
                ready.Add(p);
        }

        foreach (var p in stillWaiting)
            _waiting.Enqueue(p);

        return ready;
    }

    private void AssignToArenas(List<ArenaPlayer> ranking)
    {
        var queue = new Queue<ArenaPlayer>(ranking);

        foreach (var arena in _arenas)
        {
            if (queue.Count == 0)
                break;

            queue.TryDequeue(out var a);
            queue.TryDequeue(out var b);

            var roundType = RoundCatalog.Pick(a?.EnabledRounds, b?.EnabledRounds, _random);
            arena.Assign(a, b, roundType);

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

        // Arenaya sigmayanlar bekleme sirasina. Ayrica izleyiciye aliniyorlar:
        // aksi halde haritada canli duruyorlar ve baskalarinin arenasina girip
        // rounda mudahale edebiliyorlar.
        while (queue.Count > 0)
        {
            var leftover = queue.Dequeue();
            _waiting.Enqueue(leftover);
            Benchme(leftover);
        }

        foreach (var afk in _waiting.Where(p => p.IsAfk))
            Benchme(afk);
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

    [GameEventHandler(HookMode.Post)]
    public HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
    {
        var victimController = @event.Userid;
        if (victimController is null || !victimController.IsValid)
            return HookResult.Continue;

        var victim = _players.Find(victimController);
        if (victim is null)
            return HookResult.Continue;

        _stats.RecordDeath(_players.Find(@event.Attacker), victim);

        FindArenaOf(victim)?.MarkDeath(victim);

        return HookResult.Continue;
    }
}

