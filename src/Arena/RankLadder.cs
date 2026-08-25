namespace ErkutArena.Arena;

/// <summary>
/// Kalici puani askeri rutbeye cevirir.
///
/// RUTBE ARENA SIRASINDAN DEGIL PUANDAN GELIYOR. Onceki surum arena indeksini
/// kullaniyordu ve bu, rutbeyi anlamsiz kiliyordu: sunucuda iki kisi varsa
/// ikisi de en ust iki rutbeyi aliyordu. Rutbe basariyi degil "kac kisi var"i
/// gosteriyordu, ve her round zipliyordu.
///
/// Puan veritabaninda birikiyor, yani rutbe oturumlar arasi kaliyor ve herkes
/// Er'den basliyor. Arena sirasi ayri bir sey olarak duruyor -- o anlik formu
/// gosteriyor, rutbe ise gecmisi.
///
/// Esikler dogrusal degil: ust rutbeler nadir kalsin diye aralar giderek
/// aciliyor. Er'den Onbasi'ya elli puan, Orgeneral'den Maresal'e uc bin bes yuz.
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

    /// <summary>
    /// Her rutbe icin gereken en az puan -- DUSUKTEN YUKSEGE, yani
    /// <see cref="Keys"/> dizisinin tersi sirada.
    /// </summary>
    private static readonly int[] Thresholds =
    [
        0,      // Er
        50,     // Onbasi
        125,    // Cavus
        250,    // Bascavus
        450,    // Tegmen
        750,    // Ustegmen
        1150,   // Yuzbasi
        1700,   // Binbasi
        2400,   // Yarbay
        3300,   // Albay
        4500,   // Tuggeneral
        6000,   // Tumgeneral
        8000,   // Korgeneral
        10500,  // Orgeneral
        14000,  // Maresal
    ];

    public static int Count => Keys.Length;

    /// <summary>
    /// Puanin karsiligi olan rutbe anahtari.
    /// </summary>
    public static string KeyForPoints(int points)
    {
        // Yukaridan asagi arayip esigi gecen ilk rutbeyi almak, esikleri
        // sirali tutmak disinda hicbir sey gerektirmiyor.
        for (int i = Thresholds.Length - 1; i > 0; i--)
        {
            if (points >= Thresholds[i])
                return Keys[Keys.Length - 1 - i];
        }

        return Keys[^1];
    }

    /// <summary>
    /// Bir sonraki rutbe icin gereken puan; en ust rutbedeyse null.
    /// Oyuncuya "ne kadar kaldi" diyebilmek icin.
    /// </summary>
    public static int? NextThreshold(int points)
    {
        foreach (int threshold in Thresholds)
        {
            if (points < threshold)
                return threshold;
        }

        return null;
    }
}
