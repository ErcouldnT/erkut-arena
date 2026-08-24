using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities;
using ErkutArena.Rounds;

namespace ErkutArena.Players;

/// <summary>
/// Bir oyuncunun arena moduna ait durumu.
///
/// Motorun <see cref="CCSPlayerController"/> nesnesi kisa omurlu ve
/// gecersizlesebiliyor; kalici olan her sey (tercihler, istatistik, sira)
/// burada tutuluyor.
/// </summary>
public sealed class ArenaPlayer(CCSPlayerController controller)
{
    public CCSPlayerController Controller { get; } = controller;

    /// <summary>Botlarin SteamID'si yok; kalici hicbir sey yazilmaz.</summary>
    public SteamID? SteamId => Controller.AuthorizedSteamID;

    public bool IsBot => Controller.IsBot;

    public bool IsValid =>
        Controller is { IsValid: true, IsHLTV: false }
        && Controller.Connected == PlayerConnectedState.Connected;

    public string Name => Controller.IsValid ? Controller.PlayerName : "?";

    /// <summary>AFK oyuncu ladder'dan cikarilip bekleme sirasina alinir.</summary>
    public bool IsAfk { get; set; }

    /// <summary>
    /// Bu haritadaki arena sirasi. 0 = en ust arena. Bekleme sirasindakiler
    /// icin null.
    /// </summary>
    public int? Placement { get; set; }

    /// <summary>
    /// Veritabanindan gelen, henuz uygulanmamis arena sirasi.
    ///
    /// Placement'tan ayri tutuluyor cunku Placement her round yeniden
    /// yaziliyor; bu alan ise bir kez tuketilip temizleniyor. Ayni degeri
    /// tekrar tekrar uygulamak, oyuncuyu her round eski sirasina geri
    /// zorlardi ve ladder'i dondururdu.
    /// </summary>
    public int? PendingPlacement { get; set; }

    /// <summary>
    /// Kazanilan arena roundu sayisi -- skor tablosundaki yildiz.
    ///
    /// Motorun kendi MVP secimi coklu arenada anlamsiz: tum round'a bakip tek
    /// bir MVP seciyor, oysa her arenanin kendi kazanani var. Bu yuzden motorun
    /// secimi engellenip yildizlar burada sayiliyor.
    /// </summary>
    public int Mvps { get; set; }

    /// <summary>Bu oturumdaki skor -- mac bitis esigi bununla karsilastirilir.</summary>
    public int Score { get; set; }

    /// <summary>Acik round turlerinin id'leri.</summary>
    public HashSet<int> EnabledRounds { get; } = [.. RoundCatalog.DefaultEnabledIds];

    /// <summary>
    /// Silah tercihleri: round turu id'si -> tercih edilen silah.
    /// Bos birakilan tur icin katalogtaki varsayilan kullanilir.
    /// </summary>
    public Dictionary<int, string> WeaponPreferences { get; } = [];

    /// <summary>
    /// Veritabanindan yuklenen kayit uygulandi mi. Yukleme asenkron oldugu
    /// icin oyuncu bu tamamlanmadan bir round oynayabilir; bayrak, geç gelen
    /// yuklemenin o sirada yapilmis degisiklikleri ezmesini engelliyor.
    /// </summary>
    public bool ProfileLoaded { get; set; }

    public void ResetForNewMap()
    {
        Placement = null;
        Score = 0;
        Mvps = 0;
    }
}
