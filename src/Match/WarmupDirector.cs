using CounterStrikeSharp.API;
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
/// SONSUZLUK "cok uzun sure" DEGIL, DURDURULMUS SAYAC ile saglaniyor:
/// mp_warmuptime'a devasa bir deger yazmak calismiyor, cunku ikinci oyuncu
/// geldiginde sayaci kisaltmak icin warmup'i yeniden baslatmak gerekiyor ve
/// motor o noktada gecmis sureyi koruyor. mp_warmup_pausetimer ise sayaci
/// oldugu yerde donduruyor.
///
/// Convar'lar YALNIZCA DURUM DEGISTIGINDE yaziliyor. Bu bir uslup tercihi
/// degil: onceki kurulumda warmup mantigi her oyuncu dogusunda calisiyordu ve
/// warmup sirasinda oyuncular surekli yeniden dogdugu icin sunucu yarim
/// saniyelik donmalarla kitleniyordu.
/// </summary>
public sealed class WarmupDirector(WarmupOptions options, Chat chat, ILogger logger)
{
    private WarmupMode _mode = WarmupMode.Unknown;

    public WarmupMode Mode => _mode;

    /// <summary>Mac gercekten oynaniyor mu (warmup degil).</summary>
    public bool IsLive => _mode == WarmupMode.Live;

    public void OnMapStart() => _mode = WarmupMode.Unknown;

    /// <summary>
    /// Durumu gozden gecirir.
    /// </summary>
    /// <param name="activePlayers">AFK olmayan, gecerli gercek oyuncu sayisi.</param>
    /// <param name="inWarmup">Motorun su anki warmup durumu.</param>
    public void Evaluate(int activePlayers, bool inWarmup)
    {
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
                }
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

    private void ApplyEndless()
    {
        // Sirasi onemli: once warmup'i baslat, sonra sayaci durdur. Ters
        // sirada mp_warmup_start durdurma bayragini sifirliyor.
        Server.ExecuteCommand($"mp_warmuptime {Math.Max(10, options.CountdownSeconds)}");
        Server.ExecuteCommand("mp_warmup_start");
        Server.ExecuteCommand("mp_warmup_pausetimer 1");
    }

    private void EnterCountdown()
    {
        _mode = WarmupMode.Countdown;

        int seconds = Math.Max(10, options.CountdownSeconds);

        Server.ExecuteCommand($"mp_warmuptime {seconds}");
        Server.ExecuteCommand("mp_warmup_start");
        Server.ExecuteCommand("mp_warmup_pausetimer 0");

        chat.Broadcast("warmup.countdown", seconds / 60);
        logger.LogInformation("{0} saniyelik warmup basladi.", seconds);
    }
}
