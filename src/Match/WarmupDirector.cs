using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using ErkutArena.Config;
using ErkutArena.Localization;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Match;

/// <summary>Sunucunun warmup durumu.</summary>
public enum WarmupMode
{
    /// <summary>Henuz karar verilmedi (harita basi).</summary>
    Unknown,

    /// <summary>Yeterli oyuncu yok; warmup sayaci durduruldu.</summary>
    Endless,

    /// <summary>Yeterli oyuncu toplandi; sayac isliyor.</summary>
    Countdown,

    /// <summary>Warmup bitti, mac oynaniyor.</summary>
    Live,
}

/// <summary>
/// Warmup'i oyuncu sayisina gore yonetir.
///
/// Kural iki cumle:
///   * Sunucuda tek oyuncu (ya da hic) varsa warmup SONSUZ surer.
///   * Ikinci oyuncu geldigi anda bes dakikalik sayac basar; bitince mac baslar.
///
/// Sonsuz warmup'in sebebi, tek oyuncunun oynayacak kimsesi olmamasi. Maci
/// baslatmak o durumda ladder'i bos sonuclarla ilerletiyor, skor tablosunu
/// anlamsizca sisiriyor ve ikinci oyuncu geldiginde onu yarisi oynanmis bir
/// macin ortasina birakiyor. Sayaci durdurup arenalari acik tutmak, tek
/// oyuncunun isinmasina izin verirken maci gercekten iki kisi varken
/// basliyor.
///
/// SONSUZLUK COK UZUN BIR SURE ILE saglaniyor, sayaci dondurarak degil.
///
/// mp_warmup_pausetimer 1 ilk akla gelen yol ve gorunuste tam olarak istenen
/// seyi yapiyor -- ama CS2'de warmup sayacini dondurmak OYUNCULARI DA
/// donduruyor: dogus noktasinda kaliyorlar, hareket edemiyor, ates
/// edemiyorlar. Canli sunucuda bu saatlerce surdu ve sebebi bulunana kadar
/// spawn koordinatlarindan donma suresine kadar bes ayri yer arandi.
/// Olcumle kesinlesti: eklenti kapali -> hareket var; eklenti acik, warmup
/// yonetimi kapali -> hareket var; warmup yonetimi acik -> hareket yok.
///
/// Bunun yerine sonsuz warmup, saatlik bir mp_warmuptime ile kuruluyor.
/// Sayac isliyor ama pratikte hic bitmiyor, ve ikinci oyuncu geldiginde
/// mp_warmup_start ile bes dakikaya indiriliyor.
///
/// mp_warmup_pausetimer ARTIK HIC KULLANILMIYOR; degeri kalici oldugu icin
/// (eklentiyi durdurmak geri almiyor) acilista bir kez sifirlaniyor.
///
/// Convar'lar YALNIZCA DURUM DEGISTIGINDE yaziliyor. Bu bir uslup tercihi
/// degil: onceki kurulumda warmup mantigi her oyuncu dogusunda calisiyordu ve
/// warmup sirasinda oyuncular surekli yeniden dogdugu icin sunucu yarim
/// saniyelik donmalarla kitleniyordu.
/// </summary>
public sealed class WarmupDirector(WarmupOptions options, Chat chat, ILogger logger)
{
    /// <summary>
    /// Sonsuz warmup'in gercek uzunlugu. Bir saat, pratikte "bitmez".
    /// </summary>
    private const int EndlessSeconds = 3600;

    private WarmupMode _mode = WarmupMode.Unknown;

    /// <summary>Gecise aday durum ve ne zamandan beri isteniyor.</summary>
    private WarmupMode _wanted = WarmupMode.Unknown;
    private float _wantedSince;

    /// <summary>Warmup'in en son yeniden baslatildigi an.</summary>
    private float _lastWarmupStart;

    /// <summary>Warmup'i zorla bitirme komutunun en son yazildigi an.</summary>
    private float _lastForcedEnd;

    public WarmupMode Mode => _mode;

    /// <summary>Mac gercekten oynaniyor mu (warmup degil).</summary>
    public bool IsLive => _mode == WarmupMode.Live;

    public void OnMapStart()
    {
        _mode = WarmupMode.Unknown;
        _lastForcedEnd = 0;
        _lastWarmupStart = 0;
        _wanted = WarmupMode.Unknown;
        _wantedSince = 0;
    }

    /// <summary>
    /// Durumu gozden gecirir.
    /// </summary>
    /// <param name="activePlayers">AFK olmayan, gecerli gercek oyuncu sayisi.</param>
    /// <param name="gameRules">Motorun oyun kurallari nesnesi.</param>
    public void Evaluate(int activePlayers, CCSGameRules? gameRules)
    {
        if (gameRules is null)
            return;

        bool inWarmup = gameRules.WarmupPeriod;
        int needed = Math.Max(2, options.MinimumPlayers);

        if (activePlayers < needed)
        {
            if (_mode == WarmupMode.Endless)
            {
                // Zaten sonsuz warmup'tayiz. Motor warmup'ta degilse komutlar
                // tutmamis demektir ve yeniden yazilmasi gerekiyor -- ama
                // SEYREK ve GORUNUR sekilde.
                //
                // Bu satirin korumasiz hali her nabizda kosuyor ve
                // mp_warmup_start yaziyordu. Motor bir sebeple warmup'a
                // girmediginde sonucu iki saniyede bir round yeniden
                // baslatmakti: oyuncular surekli dogus noktasina cekilip
                // donduruluyordu. Log'da iz yoktu, cunku duyuru yalnizca
                // durum degisiminde basiliyordu -- sessiz bir dongu.
                if (!inWarmup)
                    ReapplyEndless();

                ClearSettle();
                return;
            }

            // Oyuncu sayimi kisa sureligine yaniltiyor: baglanan oyuncu
            // haritayi yuklerken "bagli" sayilmiyor, ayrilanin kaydi birkac
            // kare gec siliniyor. Sayim 2 ile 1 arasinda gidip geliyor ve her
            // gidis gelis warmup durumunu degistiriyordu -- canli sunucuda
            // kirk saniyede uc kez. Her degisim bir round yeniden baslatma
            // demek. Durumun once oturmasini bekliyoruz.
            if (!Settled(WarmupMode.Endless))
                return;

            _mode = WarmupMode.Endless;
            ApplyEndless();

            chat.Broadcast("warmup.endless", needed);
            logger.LogInformation(
                "Sonsuz warmup: {0} aktif oyuncu var, {1} gerekiyor.", activePlayers, needed);

            return;
        }

        switch (_mode)
        {
            case WarmupMode.Unknown:
            case WarmupMode.Endless:
                if (!Settled(WarmupMode.Countdown))
                    break;

                EnterCountdown();
                break;

            case WarmupMode.Countdown:
                // Sayac bittiginde motor warmup'tan cikiyor. Bunu ancak
                // motora sorarak anlayabiliyoruz -- warmup bitisi icin
                // guvenilir bir olay yok.
                if (!inWarmup)
                {
                    _mode = WarmupMode.Live;
                    logger.LogInformation("Warmup bitti, mac basladi.");
                    break;
                }

                ForceEndIfOverdue(gameRules);
                break;

            case WarmupMode.Live:
                // Mac sirasinda sunucu warmup'a geri donerse (mp_restartgame,
                // skor limiti sonrasi yeniden baslatma) sayaci yeniden kur.
                // Aksi halde Live'da takilir kalir ve o warmup hic bitmez.
                if (inWarmup)
                    EnterCountdown();
                break;
        }
    }

    /// <summary>
    /// Suresi dolmus warmup'i zorla bitirir.
    ///
    /// CS2 sayac dolduğu halde warmup'tan cikmayabiliyor. Canli sunucuda tam
    /// olarak bu yasandi: bes dakikalik sayac 12:16'da baslatildi, 12:21'de
    /// dolmasi gerekiyordu ve mac hic baslamadi -- oyuncular isinmada takildi
    /// kaldi. Sebebi buyuk ihtimalle sayacin daha once dondurulmus olmasi;
    /// Sayac dolmus gorunse bile motor bazen warmup'tan cikmiyor.
    ///
    /// Motorun kendi bitis kosuluna guvenmek yerine bitis anini kendimiz
    /// okuyup gectiyse komutu yaziyoruz.
    ///
    /// Komut aralikli yaziliyor: bitis bir sonraki dunya guncellemesinde
    /// isleniyor ve o ana kadar nabiz birkac kez daha donebilir. Her donuste
    /// yeniden yazmak, motorun bitis islemini bastan baslatmasina yol acar.
    /// </summary>
    private void ForceEndIfOverdue(CCSGameRules gameRules)
    {
        float now = Server.CurrentTime;
        float end = gameRules.WarmupPeriodEnd;

        if (end <= 0 || end > now)
            return;

        if (now - _lastForcedEnd < 5f)
            return;

        _lastForcedEnd = now;

        Server.ExecuteCommand("mp_warmup_end");
        logger.LogInformation("Warmup suresi doldu ({0:F0}s gecti); zorla bitiriliyor.", now - end);
    }

    /// <summary>
    /// Istenen durumun yeterince uzun suredir istendigini dogrular.
    /// </summary>
    private bool Settled(WarmupMode wanted)
    {
        float now = Server.CurrentTime;

        if (_wanted != wanted)
        {
            _wanted = wanted;
            _wantedSince = now;
        }

        return now - _wantedSince >= Math.Max(0, options.SwitchDelaySeconds);
    }

    private void ClearSettle()
    {
        _wanted = _mode;
        _wantedSince = Server.CurrentTime;
    }

    /// <summary>
    /// Sonsuz warmup komutlarini yeniden yazar -- en fazla yarim dakikada bir.
    ///
    /// Aralik sart: mp_warmup_start round'u yeniden baslatiyor. Motorun komutu
    /// islemesi birkac kare surebiliyor ve bu sirada tekrar yazmak round'u
    /// tekrar tekrar bastan baslatmak demek. Motor gercekten kabul etmiyorsa
    /// da iki saniyede bir denemenin faydasi yok, zarari cok.
    /// </summary>
    private void ReapplyEndless()
    {
        float now = Server.CurrentTime;
        if (now - _lastWarmupStart < 30f)
            return;

        ApplyEndless();
        logger.LogWarning(
            "Sonsuz warmup isteniyor ama motor warmup'ta degil; komutlar yeniden yazildi.");
    }

    /// <summary>
    /// Warmup'i yeniden baslatir -- yarim dakikada birden sik olmamak uzere.
    ///
    /// mp_warmup_start SAYACIN BITIS ANINI SIFIRLAMANIN TEK YOLU, ama ayni
    /// zamanda round'u yeniden baslatiyor: herkes dogus noktasina cekiliyor.
    /// Oyuncu sayisi esigin etrafinda gidip geldiginde bu gecis tekrar tekrar
    /// yasaniyor ve sunucu oynanamaz hale geliyor. Araligi zorunlu kilmak,
    /// bes dakikanin bir kismini kaybetmek pahasina bunu onluyor.
    /// </summary>
    private void StartWarmup()
    {
        float now = Server.CurrentTime;

        if (_lastWarmupStart > 0 && now - _lastWarmupStart < 30f)
            return;

        _lastWarmupStart = now;
        Server.ExecuteCommand("mp_warmup_start");
    }

    private void ApplyEndless()
    {
        // Bir saat. Sayac isliyor -- dondurulmus degil -- ama bu surenin
        // dolmasi beklenmiyor: ikinci oyuncu geldigi anda yeniden kuruluyor.
        // Dolarsa da zarari yok, mac baslar ve tek oyuncu kalmissa bir
        // sonraki degerlendirmede yeniden sonsuz warmup'a donulur.
        Server.ExecuteCommand($"mp_warmuptime {EndlessSeconds}");
        StartWarmup();
    }

    private void EnterCountdown()
    {
        _mode = WarmupMode.Countdown;
        ClearSettle();

        int seconds = Math.Max(10, options.CountdownSeconds);

        Server.ExecuteCommand($"mp_warmuptime {seconds}");
        StartWarmup();

        chat.Broadcast("warmup.countdown", seconds / 60);
        logger.LogInformation("{0} saniyelik warmup basladi.", seconds);
    }
}
