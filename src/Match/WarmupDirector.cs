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

    /// <summary>Warmup'i zorla bitirme komutunun en son yazildigi an.</summary>
    private float _lastForcedEnd;

    public WarmupMode Mode => _mode;

    /// <summary>Mac gercekten oynaniyor mu (warmup degil).</summary>
    public bool IsLive => _mode == WarmupMode.Live;

    public void OnMapStart()
    {
        _mode = WarmupMode.Unknown;
        _lastForcedEnd = 0;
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
            bool changed = _mode != WarmupMode.Endless;
            _mode = WarmupMode.Endless;

            // Convar'lar durum degistiginde yaziliyor, AMA motor gercekten
            // warmup'ta degilse tekrar deneniyor.
            //
            // Ikinci sart hibernasyon icin var: son oyuncu ciktiginda sunucu
            // uykuya geciyor ve o anda kuyruga verilen komutlarin islenecegi
            // garanti degil. Yalnizca duruma bakan bir kontrol, kendini
            // "sonsuz warmup'tayim" saydigi halde aslinda mac icinde uyumus
            // bir sunucuyu hicbir zaman duzeltemezdi -- ve uyanan sunucuya
            // giren ilk oyuncu yarim kalmis bir macin ortasina duserdi.
            //
            // Tekrar yazmak zararsiz: sayac zaten dondurulmus durumda.
            if (changed || !inWarmup)
                ApplyEndless();

            // Duyuru yalnizca gercek gecislerde. Yukaridaki tekrar denemeye
            // bagli olsaydi, motor bir sebeple warmup'a girmedigi surece
            // sohbete iki saniyede bir ayni satir duserdi.
            if (changed)
            {
                chat.Broadcast("warmup.endless", needed);
                logger.LogInformation(
                    "Sonsuz warmup: {0} aktif oyuncu var, {1} gerekiyor.", activePlayers, needed);
            }

            return;
        }

        switch (_mode)
        {
            case WarmupMode.Unknown:
            case WarmupMode.Endless:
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

    private void ApplyEndless()
    {
        // Bir saat. Sayac isliyor -- dondurulmus degil -- ama bu surenin
        // dolmasi beklenmiyor: ikinci oyuncu geldigi anda yeniden kuruluyor.
        // Dolarsa da zarari yok, mac baslar ve tek oyuncu kalmissa bir
        // sonraki degerlendirmede yeniden sonsuz warmup'a donulur.
        Server.ExecuteCommand($"mp_warmuptime {EndlessSeconds}");
        Server.ExecuteCommand("mp_warmup_start");
    }

    private void EnterCountdown()
    {
        _mode = WarmupMode.Countdown;

        int seconds = Math.Max(10, options.CountdownSeconds);

        // Sayacin durdurulmus olma ihtimaline karsi ONCE serbest birakiliyor:
        // mp_warmup_start durdurulmus bir sayacin uzerine calisirsa bitis ani
        // yine dondurulmus kaliyor ve warmup hicbir zaman bitmiyor.
        Server.ExecuteCommand($"mp_warmuptime {seconds}");
        Server.ExecuteCommand("mp_warmup_start");

        chat.Broadcast("warmup.countdown", seconds / 60);
        logger.LogInformation("{0} saniyelik warmup basladi.", seconds);
    }
}
