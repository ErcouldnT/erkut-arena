using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Bots;

/// <summary>
/// Sunucuyu botsuz tutar.
///
/// Bu sunucuda bot ISTENMIYOR: arena modu insanlarin birbiriyle dovusmesi
/// icin var ve rakipsiz kalan oyuncunun karsisina bot koymak, ladder'i
/// yapay sonuclarla dolduruyor. Tek oyuncu kaldiginda cozum bot degil,
/// sonsuz warmup (bkz. <see cref="Match.WarmupDirector"/>).
///
/// Kotayi bir kez sifirlamak yetmiyor ve sinifin varlik sebebi bu:
/// gamemode_casual.cfg / gamemode_competitive.cfg gibi oyun modu configleri
/// harita basinda ve her mac yeniden baslatildiginda calisip bot_quota'yi
/// kendi degerine geri cekiyor. Sonuc, "bot_quota 0 yazdik" denmesine ragmen
/// birkac round sonra sunucuda bot belirmesi -- ve degeri bir daha
/// yazmadigimiz icin oradan hic gitmemesi.
///
/// Bu yuzden kota duzenli araliklarla yeniden yaziliyor ve sunucuda gercekten
/// bot varsa atiliyor.
/// </summary>
public sealed class BotGuard(ILogger logger)
{
    private bool _convarsApplied;

    public void OnMapStart() => _convarsApplied = false;

    /// <summary>
    /// Bot uretimini kapatan convar'lari yazar ve sunucuda kalan botlari atar.
    /// Ucuz bir islem; nabiz zamanlayicisindan ve round basindan cagriliyor.
    /// </summary>
    public void Enforce()
    {
        if (!_convarsApplied)
        {
            // bot_quota'nin ne anlama geldigini bu belirliyor: "fill" modunda
            // kota TOPLAM oyuncu sayisidir, "normal" modunda BOT sayisi.
            // Modu sabitlemeden kotayi sifirlamak, fill modunda beklenmedik
            // sonuclar veriyor.
            Server.ExecuteCommand("bot_quota_mode normal");
            Server.ExecuteCommand("bot_quota 0");
            Server.ExecuteCommand("bot_join_after_player 0");
            _convarsApplied = true;
        }

        // Nabiz basina yapilan is bundan ibaret: oyuncu listesini saymak.
        // Convar yazmak ucuz gorunuyor ama saniyede bir konsol komutu
        // calistirmak logu doldurup gercek hatalari goze carpmaz kiliyor.
        int bots = Utilities.GetPlayers().Count(IsBot);
        if (bots == 0)
            return;

        // Bot varsa oyun modu configi kotayi geri cekmis demektir: hem degeri
        // yeniden yaz hem de halihazirda sunucuda olanlari at. Kota sifir olsa
        // bile mevcut botlar kendiliginden gitmiyor.
        Server.ExecuteCommand("bot_quota 0");
        Server.ExecuteCommand("bot_kick");

        logger.LogInformation("{0} bot atildi.", bots);
    }

    /// <summary>
    /// Convar'larin yeniden yazilmasi gerektigini isaretler.
    /// Mac yeniden basladiginda oyun modu configi tekrar calisiyor.
    /// </summary>
    public void Rearm() => _convarsApplied = false;

    private static bool IsBot(CCSPlayerController? p) =>
        p is { IsValid: true, IsBot: true, IsHLTV: false };
}
