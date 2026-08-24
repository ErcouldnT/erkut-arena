namespace ErkutArena.Arena;

/// <summary>
/// Arena sirasini askeri rutbeye cevirir.
///
/// Klan etiketinde "A1", "A7" gibi numaralar yerine rutbe gostermek, siralamayi
/// bir anda okunur kiliyor: "Orgeneral" ile "Er" arasindaki fark aciklama
/// gerektirmiyor, "A1" ile "A7" gerektiriyor.
///
/// Rutbe sayisi arena sayisindan bagimsiz. Haritalar 8, 16, 25 arena
/// sunabiliyor; sabit bir liste tutup arena indeksini bu listeye ORANTILI
/// esliyoruz. Boylece en ust arena her zaman en yuksek rutbe, en alt arena her
/// zaman en dusuk rutbe oluyor -- arada kac basamak olursa olsun.
/// </summary>
public static class RankLadder
{
    /// <summary>
    /// Rutbeler, YUKSEKTEN DUSUGE. Dil dosyasindaki anahtarlar.
    /// Ilk eleman 1. arenanin (en tepe) rutbesi.
    /// </summary>
    private static readonly string[] Keys =
    [
        "rank.marshal",
        "rank.general",
        "rank.lieutenant_general",
        "rank.major_general",
        "rank.brigadier",
        "rank.colonel",
        "rank.lieutenant_colonel",
        "rank.major",
        "rank.captain",
        "rank.first_lieutenant",
        "rank.lieutenant",
        "rank.sergeant_major",
        "rank.sergeant",
        "rank.corporal",
        "rank.private",
    ];

    public static int Count => Keys.Length;

    /// <summary>
    /// Bir arena indeksinin rutbe anahtarini verir.
    /// </summary>
    /// <param name="arenaIndex">0 = en ust arena.</param>
    /// <param name="arenaCount">Haritadaki toplam arena sayisi.</param>
    public static string KeyFor(int arenaIndex, int arenaCount)
    {
        if (arenaCount <= 1)
            return Keys[0];

        int clamped = Math.Clamp(arenaIndex, 0, arenaCount - 1);

        // Orantili esleme. Arena sayisi rutbe sayisindan azsa aradaki rutbeler
        // atlanir (8 arena -> en tepe Mareşal, en alt Er, arasi seyrek);
        // fazlaysa ayni rutbe birden fazla arenaya duser. Ikisi de dogru
        // davranis: uclar her zaman sabit kaliyor.
        int index = (int)Math.Round(
            (double)clamped * (Keys.Length - 1) / (arenaCount - 1));

        return Keys[Math.Clamp(index, 0, Keys.Length - 1)];
    }
}
