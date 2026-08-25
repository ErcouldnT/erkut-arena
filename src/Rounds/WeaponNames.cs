using CounterStrikeSharp.API.Modules.Entities.Constants;

namespace ErkutArena.Rounds;

/// <summary>
/// Silahlarin oyuncuya gosterilen adlari.
///
/// CsItem.ToString() DOGRUDAN KULLANILAMIYOR. CounterStrikeSharp'in enum'unda
/// bazi silahlarin birden fazla adi ayni degere bagli ve ToString() bunlardan
/// hangisinin donecegini bize birakmiyor -- pratikte silahin bilinen adini
/// degil, varlik adindan turemis olani donduruyor:
///
///   CsItem.M4A4  (402) -> "M4A1"      (CS2'de M4A4'un varlik adi weapon_m4a1)
///   CsItem.CZ75  (207) -> "CZ"
///   CsItem.P2000 (203) -> "HKP2000"
///   CsItem.Glock (201) -> "Glock18"
///   CsItem.Bizon (305) -> "PPBizon"
///
/// Bunun iki gorunur sonucu vardi. Menude tufek roundu yan yana "M4A1S" ve
/// "M4A1" gosteriyordu -- ikisi de gercek, ama hangisinin susturuculu oldugu
/// okunamiyor. Daha kotusu, hizli komutta "m4a4" yazan oyuncu hicbir sey
/// bulamiyordu: aradigi ad hicbir silahin adinda gecmiyor.
///
/// KAYIT ADI AYRI. Veritabanina yazilan ve geri okunan deger enum'un kendi
/// adi olmaya devam ediyor (Enum.TryParse onu bekliyor); buradaki adlar
/// yalnizca ekranda ve komut eslestirmesinde kullaniliyor.
/// </summary>
public static class WeaponNames
{
    private static readonly Dictionary<CsItem, string> Display = new()
    {
        [CsItem.M4A1S] = "M4A1-S",
        [CsItem.M4A4] = "M4A4",
        [CsItem.CZ75] = "CZ75",
        [CsItem.P2000] = "P2000",
        [CsItem.Glock] = "Glock",
        [CsItem.Bizon] = "Bizon",
        [CsItem.USPS] = "USP-S",
    };

    /// <summary>Oyuncuya gosterilecek ad.</summary>
    public static string Of(CsItem item) => Display.GetValueOrDefault(item, item.ToString());

    /// <summary>
    /// Kaydedilmis bir tercihin gosterilecek adi.
    /// Cozulemeyen kayit oldugu gibi gosteriliyor -- eski bir surumden kalma
    /// bir deger olabilir ve oyuncuya bos bir satir gostermektense ham degeri
    /// gostermek daha bilgilendirici.
    /// </summary>
    public static string OfStored(string stored) =>
        Enum.TryParse(stored, ignoreCase: true, out CsItem item) ? Of(item) : stored;

    /// <summary>Kalici kayitta kullanilan ad; Enum.TryParse ile geri okunuyor.</summary>
    public static string ToStored(CsItem item) => item.ToString();
}
