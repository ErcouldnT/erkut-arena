using ErkutArena.Config;
using ErkutArena.Players;

namespace ErkutArena.Arena;

/// <summary>
/// Merdiven mantigi: round sonuclarindan yeni siralamayi uretir.
///
/// Siralama bir puan tablosu degil, bir KUYRUK. Oyuncunun arenasi, kuyruktaki
/// indeksinden ibaret: kuyrugun basi 1. arena. Kazanan one dogru, kaybeden
/// arkaya dogru kayiyor.
///
/// Bu sinif bilerek saf tutuldu -- motor cagrisi yok, sadece liste islemi.
/// Boylece davranisi tek basina okunabiliyor ve test edilebiliyor.
/// </summary>
public sealed class ArenaLadder(LadderOptions options)
{
    /// <summary>
    /// Round sonuclarindan yeni siralamayi kurar.
    /// </summary>
    /// <param name="results">
    /// Arenalarin sonuclari, ARENA SIRASIYLA (1. arena once). Sira onemli:
    /// ust arenalarin kazananlari kuyrugun basina daha yakin duruyor.
    /// </param>
    /// <param name="waiting">
    /// Bekleyenler -- yeni baglananlar, AFK'dan donenler. Kuyrugun sonuna
    /// eklenirler.
    /// </param>
    public List<ArenaPlayer> BuildRanking(
        IEnumerable<ArenaResult> results,
        IEnumerable<ArenaPlayer> waiting)
    {
        var winners = new List<ArenaPlayer>();
        var losers = new List<ArenaPlayer>();

        foreach (var result in results)
        {
            switch (result.Outcome)
            {
                case ArenaOutcome.Decided:
                    if (result.Winner is not null) winners.Add(result.Winner);
                    if (result.Loser is not null) losers.Add(result.Loser);
                    break;

                case ArenaOutcome.Walkover:
                    // Rakipsiz galibiyet: acikken bos sunucudaki tek oyuncu her
                    // round bedava yukselir. Kapaliyken oyuncu yerini korur --
                    // ne odul ne ceza.
                    if (result.Winner is null)
                        break;

                    if (options.CountWalkoverAsWin)
                        winners.Add(result.Winner);
                    else
                        losers.Add(result.Winner);
                    break;

                case ArenaOutcome.Tie:
                    // Berabere biten oyuncular MUTLAKA siralamada kalmali.
                    // Ilk surumde demote-both-on-tie kapaliyken hicbir yere
                    // eklenmiyorlardi: "yerinde kalsin" yerine "kuyruktan
                    // dussun" oluyordu ve arenaya atanmiyorlardi.
                    //
                    // Kazananlar listesine eklemek yerlerini yaklasik olarak
                    // koruyor; kaybedenlere eklemek bir basamak dusuruyor.
                    var side = options.DemoteBothOnTie ? losers : winners;

                    if (result.Winner is not null) side.Add(result.Winner);
                    if (result.Loser is not null) side.Add(result.Loser);
                    break;
            }
        }

        // Kazananlarla kaybedenleri ic ice gecirmek merdiveni olusturuyor:
        // N. arenanin kazanani, N-1. arenanin kaybedeniyle esleserek bir
        // basamak yukari cikiyor.
        var ranking = new List<ArenaPlayer>(winners.Count + losers.Count);

        int w = 0, l = 0;
        while (w < winners.Count || l < losers.Count)
        {
            if (w < winners.Count) ranking.Add(winners[w++]);
            if (l < losers.Count) ranking.Add(losers[l++]);
        }

        foreach (var p in waiting)
        {
            if (p.IsValid && !ranking.Contains(p))
                ranking.Add(p);
        }

        // Botlar gercek oyunculardan sonra: ust arenalar insanlarin olmali.
        return [.. ranking.Where(p => p.IsValid).OrderBy(p => p.IsBot)];
    }


    /// <summary>
    /// Geri donen oyuncuyu kaydedilmis sirasina yerlestirir.
    ///
    /// Kuyrugun ortasina birini sokmak aradaki herkesi bir basamak asagi iter.
    /// Bu kabul edilebilir: alternatif, dusuk pingli birinin baglantisi koptugu
    /// icin en dibe dusmesi -- daha adaletsiz.
    /// </summary>
    public static void Reinsert(List<ArenaPlayer> ranking, ArenaPlayer player, int savedPlacement)
    {
        ranking.Remove(player);

        int index = Math.Clamp(savedPlacement, 0, ranking.Count);
        ranking.Insert(index, player);
    }
}
