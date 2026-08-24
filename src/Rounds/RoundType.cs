using CounterStrikeSharp.API.Modules.Entities.Constants;

namespace ErkutArena.Rounds;

/// <summary>
/// Bir round turu: oyunculara hangi silahlarin verilecegi.
///
/// Round turleri veri, kod degil -- yenisini eklemek icin asagidaki listeye bir
/// satir eklemek yetiyor.
/// </summary>
/// <param name="Id">
/// Kalici kimlik. Oyuncu tercihleri veritabaninda bu id ile saklandigi icin
/// bir kez verildikten sonra DEGISTIRILMEMELI; sirasi degisirse herkesin
/// tercihleri kayar.
/// </param>
/// <param name="TranslationKey">Dil dosyasindaki anahtar.</param>
/// <param name="Primary">Varsayilan ana silah. null ise verilmez.</param>
/// <param name="Secondary">Varsayilan yan silah. null ise verilmez.</param>
/// <param name="Alternatives">
/// Oyuncunun !guns ile secebilecegi ana silahlar. Bos ise bu roundda secim yok
/// (AWP roundu AWP'dir, secenegi olmasi anlamsiz).
/// </param>
public sealed record RoundType(
    int Id,
    string TranslationKey,
    CsItem? Primary,
    CsItem? Secondary,
    IReadOnlyList<CsItem>? Alternatives = null,
    bool Armor = true,
    bool Helmet = true,
    bool EnabledByDefault = true)
{
    /// <summary>Bu roundda oyuncunun secim yapabilecegi silahlar.</summary>
    public IReadOnlyList<CsItem> Choices => Alternatives ?? [];

    public bool HasChoices => Choices.Count > 0;
}

/// <summary>
/// Sunucudaki tum round turleri.
/// </summary>
public static class RoundCatalog
{
    public static readonly IReadOnlyList<RoundType> All =
    [
        new(0, "round.rifle", CsItem.AK47, CsItem.Deagle,
            Alternatives: [CsItem.AK47, CsItem.M4A1S, CsItem.M4A4, CsItem.Galil, CsItem.Famas, CsItem.AUG, CsItem.SG553]),

        new(1, "round.pistol", null, CsItem.USPS,
            Alternatives: [CsItem.USPS, CsItem.Glock, CsItem.P250, CsItem.FiveSeven, CsItem.Tec9, CsItem.CZ75]),

        new(2, "round.deagle", null, CsItem.Deagle),

        new(3, "round.awp", CsItem.AWP, CsItem.Deagle),

        new(4, "round.scout", CsItem.SSG08, CsItem.Deagle),

        new(5, "round.smg", CsItem.MP9, CsItem.Glock,
            Alternatives: [CsItem.MP9, CsItem.MP7, CsItem.MP5SD, CsItem.UMP45, CsItem.P90, CsItem.Mac10]),

        new(6, "round.shotgun", CsItem.Nova, CsItem.Glock,
            Alternatives: [CsItem.Nova, CsItem.XM1014, CsItem.MAG7]),

        new(7, "round.lmg", CsItem.M249, CsItem.Glock,
            Alternatives: [CsItem.M249, CsItem.Negev]),

        // Bicak roundunda zirh yok: tek vurusla bitmesi gereken bir round,
        // zirh verirsek karsilikli birkac vurus gerekiyor ve tempo bozuluyor.
        new(8, "round.knife", null, null, Armor: false, Helmet: false),
    ];

    private static readonly Dictionary<int, RoundType> ById = All.ToDictionary(r => r.Id);

    public static RoundType? Find(int id) => ById.GetValueOrDefault(id);

    /// <summary>Yeni oyuncunun baslangic tercihleri.</summary>
    public static IEnumerable<int> DefaultEnabledIds =>
        All.Where(r => r.EnabledByDefault).Select(r => r.Id);

    /// <summary>
    /// Iki oyuncunun tercihlerinin kesisiminden rastgele bir tur secer.
    ///
    /// Kesisim bos kalabilir (herkes farkli seyler kapatmissa) -- o durumda tum
    /// turlerden secmek, roundu hic baslatmamaktan iyi.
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
        else
        {
            // Tek oyuncu varsa onun tercihi gecerli -- hangisi oldugu fark
            // etmez. Ilk surumde yalnizca a kontrol ediliyordu, yani rakipsiz
            // kalan oyuncu B tarafindaysa tercihleri yok sayiliyordu.
            var only = a is { Count: > 0 } ? a : b;

            if (only is { Count: > 0 })
            {
                var own = All.Where(r => only.Contains(r.Id)).ToList();
                if (own.Count > 0)
                    pool = own;
            }
        }

        var list = pool as IList<RoundType> ?? pool.ToList();
        return list[random.Next(list.Count)];
    }
}
