using ErkutArena.Config;
using ErkutArena.Players;

namespace ErkutArena.Arena;

/// <summary>
/// Bir round galibiyetinin kac puan ettigini hesaplar.
///
/// Olcut KIMI YENDIGIN. Iki oyuncu ayni arenada dovusuyor ama oraya farkli
/// yerlerden geliyorlar: biri yukaridan dusmus, digeri asagidan cikmis.
/// Ustunden gelen birini yenmek daha zor bir istir ve daha cok puan eder.
///
/// Bunun icin ayri bir "domination" takibi tutmaya gerek yok -- kimin daha
/// guclu oldugu bilgisi zaten arena sirasinda duruyor ve bedava. Ust uste kac
/// kez oldurduugunu saymak ayni seyi daha karmasik anlatirdi.
///
/// KAYIP PUAN GOTURMUYOR. Arena roundu bes on saniye suruyor, yani bir
/// oturumda yuzlerce round oynaniyor; ceza puani bu tempoda kaybedeni bir
/// saatte dibe gomer ve geri donusu imkansiz kilardi. Kazanc yok saymak ayni
/// caydiriciligi tasiyor.
/// </summary>
public static class Scoring
{
    /// <summary>
    /// Galibin bu rounddan kazandigi puan.
    /// </summary>
    /// <param name="winner">Kazanan.</param>
    /// <param name="loser">Kaybeden. Rakipsiz galibiyette null.</param>
    public static int ForWin(ArenaPlayer winner, ArenaPlayer? loser, ScoringOptions options)
    {
        // Rakipsiz round bedava puan vermiyor: kimseyi yenmedi.
        if (loser is null)
            return 0;

        int points = Compare(winner, loser) switch
        {
            // Kaybeden daha UST arenadan geliyordu (kucuk indeks = yukarisi).
            < 0 => options.WinAgainstHigher,

            // Kaybeden daha alt arenadan geliyordu: beklenen sonuc.
            > 0 => options.WinAgainstLower,

            // Ayni basamaktan ya da gecmis bilinmiyor (ilk round).
            _ => options.Win,
        };

        // Seri odulu: her N galibiyette bir. Serinin kendisi arttirilmis
        // olarak geliyor, burada yalnizca okunuyor.
        if (options.StreakLength > 0
            && winner.WinStreak > 0
            && winner.WinStreak % options.StreakLength == 0)
        {
            points += options.StreakBonus;
        }

        return points;
    }

    /// <summary>
    /// Kaybedenin gecmis basamagini kazananinkiyle karsilastirir.
    /// Negatif = kaybeden yukaridan geliyordu.
    /// </summary>
    private static int Compare(ArenaPlayer winner, ArenaPlayer loser)
    {
        if (loser.PreviousPlacement is not { } theirs || winner.PreviousPlacement is not { } mine)
            return 0;

        return theirs.CompareTo(mine);
    }
}
