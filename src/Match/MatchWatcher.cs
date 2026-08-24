using CounterStrikeSharp.API;
using ErkutArena.Config;
using ErkutArena.Localization;
using ErkutArena.Players;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Match;

/// <summary>
/// Maci skor esigine gore bitirir.
///
/// CS2'de "biri N puana ulasinca bitir" diye hazir bir convar yok. mp_maxrounds
/// round SAYISINI sinirliyor, oyuncu skorunu degil; arena modunda herkes ayni
/// anda oynadigi icin ikisi ayni sey degil. Bu yuzden esigi eklenti izliyor.
///
/// Maci bitirmenin yolu da dikkat istiyor. mp_match_end_restart ve
/// mp_match_end_changelevel'in ikisi birden 0 iken mac bitirilirse sunucu
/// kalici "game over" durumunda kaliyor: bot eklenemiyor, warmup bitmiyor,
/// oyuncular donuyor ve tam sunucu yeniden baslatmasindan baska cikis yok.
/// Bu yuzden bitis her zaman bir yeniden baslatmayla eslesiyor.
/// </summary>
public sealed class MatchWatcher(MatchOptions options, Chat chat, ILogger logger)
{
    private bool _ended;

    public void OnMapStart() => _ended = false;

    /// <summary>
    /// Yeni mac basladiginda esik kontrolunu tekrar acar.
    ///
    /// Bayragi yalnizca harita basinda sifirlamak yetmiyordu: skor limitine
    /// ulasinca harita degismiyor, mac yeniden basliyor -- yani bayrak acik
    /// kaliyor ve IKINCI mac hicbir zaman bitmiyordu.
    /// </summary>
    public void OnMatchRestart() => _ended = false;

    /// <summary>
    /// Round sonrasi skorlari kontrol eder. Esige ulasan varsa maci bitirir.
    /// </summary>
    public void CheckScores(IEnumerable<ArenaPlayer> players)
    {
        if (_ended || options.ScoreLimit <= 0)
            return;

        var leader = players
            .Where(p => p.IsValid && !p.IsBot)
            .OrderByDescending(p => p.Score)
            .FirstOrDefault();

        if (leader is null || leader.Score < options.ScoreLimit)
            return;

        _ended = true;

        chat.Broadcast("match.score_limit", leader.Name, options.ScoreLimit);
        logger.LogInformation("{0} {1} puana ulasti; mac bitiriliyor.", leader.Name, leader.Score);

        EndMatch();
    }

    private void EndMatch()
    {
        // Sirasi onemli: once bitis davranisini garanti altina al, sonra
        // maci bitir. Ters sirada, bitis anindaki convar degerleri gecerli
        // olur ve yukarida anlatilan game over tuzagi acilir.
        Server.ExecuteCommand("mp_match_end_changelevel 0");
        Server.ExecuteCommand("mp_match_end_restart 1");

        // Su an tek bir bitis bicimi var: ayni haritayi yeniden baslat. Harita
        // rotasyonu eklendiginde "changelevel" dali buraya gelecek; o gune
        // kadar yapilandirmada baska bir deger yazmak sessizce yok sayilir
        // yerine loglanip yeniden baslatmaya dusuyor.
        if (!options.OnScoreLimit.Equals("restart", StringComparison.OrdinalIgnoreCase))
            logger.LogWarning(
                "match.on-score-limit '{0}' henuz desteklenmiyor; yeniden baslatiliyor.",
                options.OnScoreLimit);

        Server.ExecuteCommand("mp_restartgame 3");
    }
}
