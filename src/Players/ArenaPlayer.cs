using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities;
using CounterStrikeSharp.API.Modules.Entities.Constants;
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

    /// <summary>
    /// Oyuncunun SteamID'si. Gecersiz kayit ve botlar icin null.
    ///
    /// GECERLILIK KONTROLU SART, sadece temizlik degil. Ayrilan oyuncunun
    /// varligi motor tarafindan yok ediliyor ama bu nesne bir round boyunca
    /// arena sonuclarinda yasamaya devam ediyor. Olu bir varliktan sema alani
    /// okumak "Schema target points to null" istisnasi atiyor -- ve bu istisna
    /// round basi isleyicisinin ortasinda patladigi icin ATAMA HIC
    /// YAPILMIYORDU: siralama kurulmuyor, kimse arenaya oturtulmuyor,
    /// oyuncular oldugu yerde kaliyor.
    ///
    /// Canli sunucu logunda bu her round tekrarliyordu:
    ///   Round basi hatasi: Schema target points to null. (Parameter 'pointer')
    ///     at StatsTracker.RecordRound -> RoundPreStartCore
    /// </summary>
    public SteamID? SteamId => Controller.IsValid ? Controller.AuthorizedSteamID : null;

    /// <summary>Bot mu. Gecersiz kayit icin false -- olu varliktan okumak atiyor.</summary>
    public bool IsBot => Controller.IsValid && Controller.IsBot;

    public bool IsValid =>
        Controller is { IsValid: true, IsHLTV: false }
        && Controller.Connected == PlayerConnectedState.Connected;

    /// <summary>
    /// Oyuncunun SUSLENMEMIS adi.
    ///
    /// Rutbe ve AFK isareti oyuncunun adinin ICINE yaziliyor (klan etiketi
    /// kill feed'de gorunmuyor), yani Controller.PlayerName artik ham ad
    /// degil. Duyurularda, veritabaninda ve log'da kullanilmasi gereken ad
    /// bu -- suslenmis adi kaydetmek, oyuncunun adini her rutbe atlayisinda
    /// degismis gostermek demek.
    ///
    /// Ilk susleme aninda yakalaniyor. Eklenti suslenmis adlarin uzerine
    /// yeniden yuklenirse yakalanan deger de suslenmis olurdu; bu yuzden
    /// yakalama <see cref="NameTags.Strip"/> uzerinden geciyor.
    /// </summary>
    public string BaseName { get; set; } = "";

    public string Name =>
        BaseName.Length > 0 ? BaseName
        : Controller.IsValid ? Controller.PlayerName
        : "?";

    /// <summary>
    /// Kalici siralamadaki yeri (1 = birinci). Bilinmiyorsa null.
    /// Veritabanindan periyodik olarak tazeleniyor.
    /// </summary>
    public int? RankPosition { get; set; }

    /// <summary>En son yazilan suslenmis ad; gereksiz yazmayi onluyor.</summary>
    public string AppliedName { get; set; } = "";

    /// <summary>
    /// Steam'e ham ad icin soruldu mu. Baglanma aninda SteamID hazir
    /// olmayabildigi icin deneme tekrarlaniyor; bu bayrak ayni oyuncu icin
    /// ikinci bir istek gonderilmesini onluyor.
    /// </summary>
    public bool SteamNameChecked { get; set; }

    /// <summary>AFK oyuncu ladder'dan cikarilip bekleme sirasina alinir.</summary>
    public bool IsAfk { get; set; }

    /// <summary>
    /// Su anki takim degisimini eklenti yapiyor.
    ///
    /// Bunu ayirt etmek sart: eklenti oyuncuyu izleyiciye aldiginda (kuyruga
    /// dusen, AFK'ya gecen) motor ayni takim degisim olayini yayinliyor ve
    /// olay isleyicisi bunu "oyuncu masadan kalkti" diye okuyup AFK
    /// isaretliyordu. Sonucu bir tuzakti: sirasi gelmedigi icin bir round
    /// bekleyen oyuncu AFK olarak isaretleniyor, AFK oldugu icin bir daha
    /// arenaya atanmiyor ve yeniden baglanana kadar oynayamiyordu.
    /// </summary>
    public bool TeamChangeByPlugin { get; set; }

    /// <summary>
    /// Bu roundda korlestirildi mi. Techizat round basina birden fazla kez
    /// veriliyor ve korlugu her seferinde yenilemek oyuncuyu round boyunca
    /// kor birakirdi.
    /// </summary>
    public bool Blinded { get; set; }

    /// <summary>
    /// En son duyurulan rakibin adi; rakipsizken null.
    ///
    /// Duyurunun tekrarini onlemek icin tutuluyor. Turler kavga temposuyla
    /// dondugu icin her turda sohbete yazmak, oyuncunun konusmasini imkansiz
    /// kilan bir akis uretiyor.
    /// </summary>
    public string? LastOpponent { get; set; }

    /// <summary>
    /// Oyuncuya daha once tur duyurusu yapildi mi.
    ///
    /// "Rakip yok" durumu ile "henuz hicbir sey duyurulmadi" durumunu ayirt
    /// etmek icin gerekli: ikisinde de LastOpponent null oluyor ve tek basina
    /// bakildiginda bos sunucuya ilk giren oyuncu hicbir mesaj almiyordu.
    /// </summary>
    public bool HasAnnounced { get; set; }

    /// <summary>
    /// Gecen roundda rakipsiz mi kaldi.
    ///
    /// Tek sayida oyuncu varsa biri mutlaka rakipsiz kalir ve o kisi daima
    /// siralamanin sonundaki oyuncudur -- rakipsizlik galibiyet sayilmadigi
    /// icin de bir sonraki roundda yine sonda olur. Bu bayrak, o koltugun her
    /// round el degistirmesini saglayan tek bilgi.
    /// </summary>
    public bool HadNoOpponent { get; set; }

    /// <summary>
    /// Bu round icin secilmis silah.
    ///
    /// Round basinda BIR KEZ secilip burada tutuluyor. Onceki surumde secim
    /// techizat verilirken yapiliyordu ve techizat round basina birden fazla
    /// kez veriliyor (round basi, dogus olayi, dogus olayindan sonraki kare) --
    /// yani her seferinde yeni bir zar atiliyordu. Oyuncu AK ile doguyor, bir
    /// kare sonra elinde Famas buluyordu. Disaridan bakildiginda bu "silah
    /// agirliklari calismiyor, hep rastgele geliyor" gibi gorunuyor.
    /// </summary>
    public CsItem? RoundWeapon { get; set; }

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

    /// <summary>
    /// Kalici puan. Rutbe bundan hesaplaniyor.
    ///
    /// Veritabanindan yuklenip bellekte guncelleniyor: rutbe etiketi her round
    /// yazildigi icin her seferinde veritabanina sormak, oyun dongusunun
    /// icine gereksiz I/O koymak olurdu. Yazma tamponlaniyor.
    /// </summary>
    public int Points { get; set; }

    /// <summary>Ust uste kazanilan round sayisi; seri odulu bunu okuyor.</summary>
    public int WinStreak { get; set; }

    /// <summary>
    /// Bir onceki roundda hangi arenadaydi.
    ///
    /// Puanlamanin dayanagi bu: iki oyuncu ayni arenada dovusuyor ama oraya
    /// farkli yerlerden geliyorlar. Ustunden dusmus birini yenmek, altindan
    /// cikmis birini yenmekten daha degerli.
    /// </summary>
    public int? PreviousPlacement { get; set; }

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
