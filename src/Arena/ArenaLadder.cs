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

        var ranking = Interleave(winners, losers);

        foreach (var p in waiting)
        {
            if (p.IsValid && !ranking.Contains(p))
                ranking.Add(p);
        }

        return [.. ranking.Where(p => p.IsValid)];
    }


    /// <summary>
    /// Kazananlarla kaybedenleri merdiven duzenine gore dizer.
    ///
    /// Siralama ikiser ikiser arenalara dagitiliyor: 0-1 ilk arena, 2-3 ikinci
    /// arena... Yani diziliş dogrudan "kim kiminle oynayacak" demek ve
    /// merdivenin tamami bu tek fonksiyonda.
    ///
    /// KURAL: N. arenanin kazanani bir ust arenaya cikar, kaybedeni bir alt
    /// arenaya iner. Dolayisiyla bir sonraki roundda
    ///
    ///   1. arena = 1.'nin kazanani  +  2.'nin kazanani
    ///   2. arena = 1.'nin kaybedeni +  3.'nun kazanani
    ///   3. arena = 2.'nin kaybedeni +  4.'un kazanani
    ///   N. arena = (N-1).'in kaybedeni + (N+1).'in kazanani
    ///
    /// Bunun dizilis karsiligi K1, K2, Y1, K3, Y2, K4, Y3... -- ilk kazanan
    /// yerinde kalir (daha yukarisi yok), sonrasi kazanan/kaybeden diye
    /// kayarak gider.
    ///
    /// ONCEKI SURUM K1, Y1, K2, Y2 diziyordu ve bu merdiven degil, yerinde
    /// sayma uretiyordu: ikiser ikiser dagitildiginda 1. arena yine
    /// "1.'nin kazanani + 1.'nin kaybedeni" oluyordu. Yani ayni iki oyuncu her
    /// round yeniden eslesiyor, kimse arena degistirmiyor ve kazanmak hicbir
    /// sey degistirmiyordu. Tek satirlik bir kaydirma farki, modun tamamini
    /// sabit eslesmelere ceviriyor.
    ///
    /// Genel (generic) olmasinin sebebi test edilebilirlik: ArenaPlayer canli
    /// bir oyun varligina bagli ve oyun disinda uretilemiyor, dolayisiyla
    /// merdiven duzeni ancak saf bir liste islemi olarak dogrulanabiliyor.
    /// </summary>
    internal static List<T> Interleave<T>(IReadOnlyList<T> winners, IReadOnlyList<T> losers)
    {
        var ranking = new List<T>(winners.Count + losers.Count);

        if (winners.Count == 0)
            return [.. losers];

        // En ustteki kazanan yerinde kalir: cikacagi bir ust arena yok.
        ranking.Add(winners[0]);

        int w = 1, l = 0;
        while (w < winners.Count || l < losers.Count)
        {
            if (w < winners.Count) ranking.Add(winners[w++]);
            if (l < losers.Count) ranking.Add(losers[l++]);
        }

        return ranking;
    }

    /// <summary>
    /// Tek kalan oyuncunun ust uste rakipsiz kalmasini onler.
    ///
    /// Oyuncu sayisi tekse biri mutlaka rakipsiz kalir -- ve o kisi daima
    /// siralamanin sonundaki oyuncudur. Rakipsiz kalmak galibiyet sayilmadigi
    /// icin (bkz. count-walkover-as-win) o oyuncu kaybedenlere yazilir, yani
    /// bir sonraki roundda yine en sonda olur, yine rakipsiz kalir. Kendini
    /// besleyen bir dongu: dokuz kisilik bir sunucuda ayni oyuncu hicbir zaman
    /// oynayamaz.
    ///
    /// Cozum, o oyuncuyu bir basamak yukari alip yerini ustundekiyle
    /// degistirmek: rakipsiz koltugu her round el degistiriyor ve kimse iki
    /// round ust uste bos oturmuyor. Bir basamak, cunku bu bir odul degil --
    /// sadece siranin donmesi.
    /// </summary>
    internal static void RotateLoneSlot<T>(List<T> ranking, Func<T, bool> wasLoneLastRound)
    {
        // Cift sayida oyuncu varsa rakipsiz kalan yok.
        if (ranking.Count < 2 || ranking.Count % 2 == 0)
            return;

        if (!wasLoneLastRound(ranking[^1]))
            return;

        (ranking[^1], ranking[^2]) = (ranking[^2], ranking[^1]);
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
