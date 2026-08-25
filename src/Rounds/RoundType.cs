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
/// <param name="Extras">
/// Ana ve yan silahin yaninda verilen esyalar -- el bombalari, Zeus. Ayni
/// esyayi birden fazla kez yazmak o kadar adet veriyor; motorun tasima
/// siniri (ammo_grenade_limit_*) buna izin verecek sekilde ayarlanmis olmali.
/// </param>
/// <param name="NoScope">
/// Durbun kullanimi engellensin mi. Motorun bunu kapatan bir ayari yok;
/// engelleme <see cref="NoScopeGuard"/> tarafindan silahin ikincil atesi
/// kilitlenerek yapiliyor.
/// </param>
/// <param name="Infinite">
/// Ek esyalar tukendikce yenilensin mi. Atilan her el bombasinin yerine
/// yenisi konuyor, yani pratikte sinirsiz.
/// </param>
/// <param name="BlindSeconds">
/// Round basinda iki tarafi da kac saniye kor birak. Sifir ise kimse
/// korlestirilmez.
/// </param>
/// <param name="Convars">
/// Bu tur sunucu geneli secildiginde uygulanacak ayarlar. Tur degisince
/// <see cref="RoundConvars"/> onlari varsayilanina geri cekiyor.
/// </param>
/// <param name="Weight">
/// Bu turun secilme agirligi. Buyuk deger daha sik demek. Esit agirlik
/// vermek her turu ayni sikilikta getiriyor ve bicak roundu tufek roundu
/// kadar cikiyor -- oyuncularin cogu tufek oynamak istiyor.
/// </param>
public sealed record RoundType(
    int Id,
    string TranslationKey,
    CsItem? Primary,
    CsItem? Secondary,
    IReadOnlyList<CsItem>? Alternatives = null,
    IReadOnlyList<CsItem>? Extras = null,
    bool NoScope = false,
    bool Infinite = false,
    float BlindSeconds = 0f,
    IReadOnlyList<string>? Convars = null,
    bool Armor = true,
    bool Helmet = true,
    bool EnabledByDefault = true,
    int Weight = 10)
{
    /// <summary>Bu roundda oyuncunun secim yapabilecegi silahlar.</summary>
    public IReadOnlyList<CsItem> Choices => Alternatives ?? [];

    /// <summary>Silahlarin yaninda verilen esyalar.</summary>
    public IReadOnlyList<CsItem> Items => Extras ?? [];

    /// <summary>Bu tur secildiginde uygulanacak sunucu ayarlari.</summary>
    public IReadOnlyList<string> ServerConvars => Convars ?? [];

    public bool HasChoices => Choices.Count > 0;

    /// <summary>
    /// Yapilandirmada kullanilan kisa ad -- "round.rifle" icin "rifle".
    /// Agirliklar bu adla yaziliyor; sayisal id'ler yapilandirma dosyasinda
    /// okunmaz oluyor.
    /// </summary>
    public string Name => TranslationKey[(TranslationKey.IndexOf('.') + 1)..];
}

/// <summary>
/// Sunucudaki tum round turleri.
/// </summary>
public static class RoundCatalog
{
    public static readonly IReadOnlyList<RoundType> All =
    [
        // Agirliklar oyunun temposunu belirliyor: tufek roundu en sik, egzotik
        // turler nadir. Toplam 100 olacak sekilde secildi, boylece degerler
        // dogrudan yuzde olarak okunuyor.
        new(0, "round.rifle", CsItem.AK47, CsItem.Deagle, Weight: 25,
            Alternatives: [CsItem.AK47, CsItem.M4A1S, CsItem.M4A4, CsItem.Galil, CsItem.Famas, CsItem.AUG, CsItem.SG553]),

        new(1, "round.pistol", null, CsItem.USPS, Weight: 10,
            Alternatives: [CsItem.USPS, CsItem.Glock, CsItem.P250, CsItem.FiveSeven, CsItem.Tec9, CsItem.CZ75, CsItem.P2000, CsItem.Elite, CsItem.Deagle, CsItem.Revolver]),

        new(2, "round.deagle", null, CsItem.Deagle, Weight: 6),

        new(3, "round.awp", CsItem.AWP, CsItem.Deagle, Weight: 6),

        new(4, "round.scout", CsItem.SSG08, CsItem.Deagle, Weight: 5),

        new(5, "round.smg", CsItem.MP9, CsItem.Glock, Weight: 6,
            Alternatives: [CsItem.MP9, CsItem.MP7, CsItem.MP5SD, CsItem.UMP45, CsItem.P90, CsItem.Mac10, CsItem.Bizon]),

        new(6, "round.shotgun", CsItem.Nova, CsItem.Glock, Weight: 4,
            Alternatives: [CsItem.Nova, CsItem.XM1014, CsItem.MAG7, CsItem.SawedOff]),

        new(7, "round.lmg", CsItem.M249, CsItem.Glock, Weight: 2,
            Alternatives: [CsItem.M249, CsItem.Negev]),

        // Bicak roundunda zirh yok: tek vurusla bitmesi gereken bir round,
        // zirh verirsek karsilikli birkac vurus gerekiyor ve tempo bozuluyor.
        new(8, "round.knife", null, null, Armor: false, Helmet: false, Weight: 4),

        // --- eglence turleri ------------------------------------------------
        //
        // Id'ler 9'dan devam ediyor ve bir daha degistirilemez: oyuncu
        // tercihleri veritabaninda bu sayilarla duruyor.

        // Sadece el bombasi. Zirh yok: zirhli bir oyuncuyu el bombasiyla
        // oldurmek uc isabet istiyor ve round suruncemede kaliyor.
        new(9, "round.grenade", null, null,
            Extras: [CsItem.HighExplosiveGrenade, CsItem.HighExplosiveGrenade, CsItem.HighExplosiveGrenade],
            Infinite: true, Armor: false, Helmet: false, Weight: 5),

        // Sis + patlayici: once korlestir, sonra at.
        new(10, "round.flashnade", null, null,
            Extras: [CsItem.FlashbangGrenade, CsItem.FlashbangGrenade, CsItem.HighExplosiveGrenade],
            Armor: false, Helmet: false, Weight: 4),

        // Durbunsuz AWP: govdeye tek isabet yine oldurur, ama nisan almak
        // tamamen refleks meselesi olur.
        new(11, "round.awp_noscope", CsItem.AWP, null, NoScope: true, Weight: 4),

        new(12, "round.scout_noscope", CsItem.SSG08, null, NoScope: true, Weight: 3),

        // Zeus: tek sarj, isabet ederse kesin olum. Iskalarsan bicak kaldi.
        new(13, "round.zeus", null, null,
            Extras: [CsItem.Zeus], Armor: false, Helmet: false, Weight: 1),

        // Sinirsiz molotof. Terorist tarafi Molotov, karsi taraf Incendiary
        // aliyor -- motorda iki ayri esya ve yanlisini vermek sessizce
        // basarisiz oluyor; donusum techizat verilirken yapiliyor.
        new(14, "round.molotov", null, null,
            Extras: [CsItem.Molotov], Infinite: true,
            Armor: false, Helmet: false, Weight: 4),

        // Kor dovus: iki taraf da round basinda korlestiriliyor.
        new(15, "round.blind", CsItem.AK47, null,
            BlindSeconds: 3.5f, Weight: 4),

        // Sessiz: yalnizca susturuculu silahlar ve ayak sesi yok. Duyma
        // ustunlugu ortadan kalkinca kavga tamamen goze kaliyor.
        new(16, "round.silent", CsItem.M4A1S, CsItem.USPS,
            Alternatives: [CsItem.M4A1S, CsItem.USPS],
            Convars: ["sv_footsteps 0"], Weight: 4),

        // Zeus + sinirsiz sis: gorusu kendin kapatiyorsun, sonra sisin
        // icinde avlaniyorsun. Tek isabet yeter.
        new(17, "round.zeus_smoke", null, null,
            Extras: [CsItem.Zeus, CsItem.Smoke], Infinite: true,
            Armor: false, Helmet: false, Weight: 3),
    ];

    private static readonly Dictionary<int, RoundType> ById = All.ToDictionary(r => r.Id);

    /// <summary>
    /// Yapilandirmadan gelen agirlik degisiklikleri.
    ///
    /// Kataloktaki degerlerin uzerine yazmak yerine ayri tutuluyor: RoundType
    /// bir record ve <see cref="All"/> statik: sunucu yoneticisi agirlik
    /// degistirdiginde katalogun kendisini yeniden kurmak yerine yalnizca
    /// arama tablosunu degistirmek yeterli.
    /// </summary>
    private static Dictionary<int, int> _weightOverrides = [];

    public static RoundType? Find(int id) => ById.GetValueOrDefault(id);

    /// <summary>Bu turun gecerli agirligi -- yapilandirma varsa o, yoksa katalok degeri.</summary>
    public static int WeightOf(RoundType round) =>
        Math.Max(1, _weightOverrides.GetValueOrDefault(round.Id, round.Weight));

    /// <summary>Butun turlerin agirlik toplami; log'da yuzdeyi okunur kiliyor.</summary>
    public static int TotalWeight => All.Sum(WeightOf);

    /// <summary>
    /// Yapilandirmadaki agirliklari uygular ve taninmayan adlari dondurur.
    ///
    /// Taninmayan adi sessizce yutmak, yazim hatasi yapan yoneticiye
    /// agirliklarin uygulandigini dusundururdu -- tam olarak "agirlik kodu
    /// calismiyor" sikayetine yol acan sessizlik. Cagiran taraf listeyi
    /// log'a basiyor.
    /// </summary>
    public static IReadOnlyList<string> ApplyWeights(IDictionary<string, int>? weights)
    {
        _weightOverrides = [];

        if (weights is null)
            return [];

        var byName = All.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();

        foreach (var (name, weight) in weights)
        {
            if (byName.TryGetValue(name, out var round))
                _weightOverrides[round.Id] = Math.Max(1, weight);
            else
                unknown.Add(name);
        }

        return unknown;
    }

    /// <summary>
    /// Sunucu genelinde gecerli olacak turu secer -- oyuncu tercihine bakmadan.
    /// Arenalar bunu varsayilan olarak alip yalnizca tercihler engelliyorsa
    /// kendi secimlerini yapiyor.
    /// </summary>
    public static RoundType PickForServer(Random random) => PickWeighted(All, random);

    /// <summary>
    /// Bir arena icin turu secer.
    ///
    /// Sunucu geneli tur, iki oyuncunun da acik tuttugu bir turse aynen
    /// kullaniliyor. Degilse arena kendi kesisiminden seciyor: sunucu geneli
    /// bir varsayilan, tercihleri ezen bir kural degil.
    /// </summary>
    public static RoundType PickWithDefault(
        IReadOnlySet<int>? a, IReadOnlySet<int>? b, RoundType serverRound, Random random)
    {
        bool allowedByA = a is not { Count: > 0 } || a.Contains(serverRound.Id);
        bool allowedByB = b is not { Count: > 0 } || b.Contains(serverRound.Id);

        return allowedByA && allowedByB ? serverRound : Pick(a, b, random);
    }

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

        return PickWeighted(pool as IReadOnlyList<RoundType> ?? pool.ToList(), random);
    }

    /// <summary>
    /// Agirliklara gore rastgele bir tur secer.
    ///
    /// Duz rastgele secim her turu esit sikilikta getiriyordu; bicak roundu
    /// tufek roundu kadar cikiyor ve sunucunun temposu dagiliyordu.
    /// </summary>
    private static RoundType PickWeighted(IReadOnlyList<RoundType> pool, Random random)
    {
        if (pool.Count == 0)
            return All[0];

        int total = pool.Sum(WeightOf);
        int roll = random.Next(total);

        foreach (var round in pool)
        {
            roll -= WeightOf(round);
            if (roll < 0)
                return round;
        }

        return pool[^1];
    }
}
