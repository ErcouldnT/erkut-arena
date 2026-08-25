using System.Net;
using MaxMind.GeoIP2;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Localization;

/// <summary>Bir IP'nin cozumlenmis ulkesi.</summary>
public sealed record GeoResult(string IsoCode, string CountryName);

/// <summary>
/// IP adresinden ulke ve dil cikarir.
///
/// NEDEN GEREKLI: CounterStrikeSharp oyuncunun dilini kendiliginden tespit
/// etmiyor -- cerceve icinde cl_language'i okuyan hicbir kod yok ve o convar
/// sunucuya bos donuyor. Cerceveni resmi yolu oyuncunun !lang yazmasi, ama
/// halka acik bir sunucuda kimse bunu bilmiyor. IP'den ulke cikarmak, oyuncuya
/// hicbir sey yaptirmadan dogru dili vermenin tek pratik yolu.
///
/// SORGU YERELDE KALIYOR. Ucretsiz IP servislerine HTTP atmak daha kolay
/// olurdu ama her oyuncunun IP'sini ucuncu tarafa gondermek demek -- oyuncu
/// bilmeden. Yerel MaxMind veritabani ayni sonucu veriyor ve sunucudan hicbir
/// veri cikmiyor.
///
/// Veritabani yoksa sinif sessizce devre disi kaliyor: dil tespiti calismaz,
/// herkes sunucu dilini gorur, oyun etkilenmez.
/// </summary>
public sealed class GeoLocator : IDisposable
{
    private readonly DatabaseReader? _reader;
    private readonly ILogger _logger;

    public bool IsReady => _reader is not null;

    public GeoLocator(string databasePath, ILogger logger)
    {
        _logger = logger;

        if (!File.Exists(databasePath))
        {
            logger.LogInformation(
                "GeoLite2 veritabani bulunamadi ({0}); ulke ve dil tespiti kapali.",
                databasePath);
            return;
        }

        try
        {
            _reader = new DatabaseReader(databasePath);
            logger.LogInformation("GeoLite2 veritabani yuklendi.");
        }
        catch (Exception ex)
        {
            logger.LogWarning("GeoLite2 veritabani acilamadi: {0}", ex.Message);
        }
    }

    /// <summary>
    /// IP'yi ulkeye cevirir. Cozulemezse null.
    /// </summary>
    public GeoResult? Locate(string? address)
    {
        if (_reader is null || string.IsNullOrWhiteSpace(address))
            return null;

        // Gelen adres "1.2.3.4:27005" bicimindeyse portu at.
        string host = address.Split(':')[0].Trim();

        if (!IPAddress.TryParse(host, out var ip))
            return null;

        // Yerel aglardan gelen baglantilarin ulkesi yok; LAN testlerinde ve
        // ayni makineden baglanan istemcilerde bu normal.
        if (IsPrivate(ip))
            return null;

        try
        {
            var response = _reader.Country(ip);
            string? iso = response.Country.IsoCode;

            return string.IsNullOrEmpty(iso)
                ? null
                : new GeoResult(iso, response.Country.Name ?? iso);
        }
        catch (Exception)
        {
            // Adres veritabaninda yoksa kutuphane istisna atiyor; bu bir hata
            // degil, sadece "bilinmiyor". Loglamak gurultu olurdu.
            return null;
        }
    }

    private static bool IsPrivate(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();

        if (b.Length != 4)
            return IPAddress.IsLoopback(ip);

        return b[0] switch
        {
            10 => true,
            127 => true,
            172 => b[1] >= 16 && b[1] <= 31,
            192 => b[1] == 168,
            // 100.64.0.0/10 -- operator NAT ve Tailscale gibi ag katmanlari.
            100 => b[1] >= 64 && b[1] <= 127,
            _ => false,
        };
    }

    public void Dispose() => _reader?.Dispose();
}

/// <summary>
/// Ulke kodundan dil kodu cikarir.
///
/// Eksiksiz olmasi gerekmiyor: listede olmayan ulke sunucu diline dusuyor.
/// Yalnizca cevirisi BULUNAN diller listeleniyor -- olmayan bir dile
/// yonlendirmek oyuncuyu Ingilizce'ye dusurmekten farksiz, sadece daha
/// dolambacli.
/// </summary>
public static class CountryLanguages
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TR"] = "tr",
        ["AZ"] = "tr",   // Azerice konusanlar Turkce metni buyuk olcude anliyor.

        // Rusca. Sovyet sonrasi ulkelerin cogunda ortak dil olarak isliyor;
        // yerel dilin cevirisi olmadigi surece Ingilizce'den iyi bir tahmin.
        ["RU"] = "ru",
        ["BY"] = "ru",
        ["KZ"] = "ru",
        ["KG"] = "ru",
        ["UA"] = "ru",
        ["MD"] = "ru",
        ["UZ"] = "ru",
        ["TJ"] = "ru",
        ["AM"] = "ru",
        ["GE"] = "ru",

        ["DE"] = "de",
        ["AT"] = "de",
        ["CH"] = "de",   // Almanca en buyuk grup; Fransizca ve Italyanca da var.
        ["LI"] = "de",

        ["FR"] = "fr",
        ["BE"] = "fr",   // Flamanca cevirisi yok; Fransizca daha iyi tahmin.
        ["LU"] = "fr",
        ["MC"] = "fr",
    };

    /// <summary>Ulke kodunun dili. Bilinmiyorsa null.</summary>
    public static string? For(string isoCode) => Map.GetValueOrDefault(isoCode);
}
