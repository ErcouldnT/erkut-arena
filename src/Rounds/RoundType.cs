using CounterStrikeSharp.API.Modules.Entities.Constants;

namespace ErkutArena.Rounds;

/// <summary>
/// Bir round turu: oyunculara hangi silahlarin verilecegi.
///
/// Round turleri veri, kod degil -- yenisini eklemek icin
/// <see cref="RoundCatalog"/> icindeki listeye bir satir eklemek yetiyor.
/// </summary>
/// <param name="Id">
/// Kalici kimlik. Oyuncu tercihleri veritabaninda bu id ile saklandigi icin
/// bir kez verildikten sonra DEGISTIRILMEMELI; sirasi degisirse herkesin
/// tercihleri kayar.
/// </param>
/// <param name="TranslationKey">Dil dosyasindaki anahtar.</param>
/// <param name="Primary">Ana silah. null ise verilmez.</param>
/// <param name="Secondary">Yan silah. null ise verilmez.</param>
/// <param name="Armor">Zirh verilsin mi.</param>
/// <param name="Helmet">Kask verilsin mi.</param>
/// <param name="EnabledByDefault">
/// Yeni oyuncunun tercihlerinde bu tur bastan acik mi gelsin.
/// </param>
public sealed record RoundType(
    int Id,
    string TranslationKey,
    CsItem? Primary,
    CsItem? Secondary,
    bool Armor = true,
    bool Helmet = true,
    bool EnabledByDefault = true);

/// <summary>
/// Sunucudaki tum round turleri.
/// </summary>
public static class RoundCatalog
{
    public static readonly IReadOnlyList<RoundType> All =
    [
        new(0,  "round.rifle",   CsItem.AK47,     CsItem.Deagle),
        new(1,  "round.pistol",  null,            CsItem.USPS),
        new(2,  "round.deagle",  null,            CsItem.Deagle),
        new(3,  "round.awp",     CsItem.AWP,      CsItem.Deagle),
        new(4,  "round.scout",   CsItem.SSG08,    CsItem.Deagle),
        new(5,  "round.smg",     CsItem.MP9,      CsItem.Glock),
        new(6,  "round.shotgun", CsItem.Nova,     CsItem.Glock),
        new(7,  "round.lmg",     CsItem.M249,     CsItem.Glock),

        // Bicak roundunda zirh yok: tek vurusla bitmesi gereken bir round,
        // zirh verirsek karsilikli birkac vurus gerekiyor ve tempo bozuluyor.
        new(8,  "round.knife",   null,            null, Armor: false, Helmet: false),
    ];

    private static readonly Dictionary<int, RoundType> ById =
        All.ToDictionary(r => r.Id);

    public static RoundType? Find(int id) => ById.GetValueOrDefault(id);

    /// <summary>Yeni oyuncunun baslangic tercihleri.</summary>
    public static IEnumerable<int> DefaultEnabledIds =>
        All.Where(r => r.EnabledByDefault).Select(r => r.Id);

    /// <summary>
    /// Iki oyuncunun tercihlerinin kesisiminden rastgele bir tur secer.
    ///
    /// Kesisim bos kalabilir (herkes farkli seyler kapatmissa) -- o durumda
    /// tum turlerden secmek, oyuncuyu tercihsiz birakmaktan iyi. Round'un hic
    /// baslamamasi en kotu sonuc.
    /// </summary>
    public static RoundType Pick(IReadOnlySet<int>? a, IReadOnlySet<int>? b, Random random)
    {
        IEnumerable<RoundType> pool = All;

        if (a is { Count: > 0 } && b is { Count: > 0 })
        {
            var shared = All.Where(r => a.Contains(r.Id) && b.Contains(r.Id)).ToList();
            if (shared.Count > 0)
                pool = shared;
        }
        else if (a is { Count: > 0 })
        {
            pool = All.Where(r => a.Contains(r.Id)).DefaultIfEmpty(All[0]);
        }

        var list = pool as IList<RoundType> ?? pool.ToList();
        return list[random.Next(list.Count)];
    }
}
