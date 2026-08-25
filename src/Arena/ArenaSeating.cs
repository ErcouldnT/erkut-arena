using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Utils;
using ErkutArena.Players;
using ErkutArena.Rounds;

namespace ErkutArena.Arena;

/// <summary>
/// Oyuncuyu arenasina oturtur: takim, konum, teçhizat, skor tablosu.
///
/// Ayri bir bilesen olmasinin sebebi, bu islerin HEPSININ birlikte yapilmasi
/// gerekmesi. Ilk surumde yalnizca isinlama vardi ve mod hic calismadi: iki
/// oyuncu ayni arenada karsi karsiya geliyor, ates ediyor, hicbir sey olmuyordu.
/// Sebep takim atamasinin eksikligiydi -- CS2'de ayni takimdaki oyuncular
/// birbirine hasar veremez. Isinlama tek basina yeterli gorunuyor ama degil.
/// </summary>
public sealed class ArenaSeating(BasePlugin plugin, Localization.Chat chat)
{
    /// <summary>
    /// Bir arenanin iki tarafini yerine oturtur.
    /// A tarafi terorist, B tarafi karsi-terorist olur.
    /// </summary>
    public void Seat(Arena arena)
    {
        ChooseWeapons(arena);

        Seat(arena, arena.SideA, CsTeam.Terrorist, isSideA: true);
        Seat(arena, arena.SideB, CsTeam.CounterTerrorist, isSideA: false);
    }

    /// <summary>
    /// Oturtmayi tekrarlar: takim, skor tablosu ve gerekiyorsa dogus.
    ///
    /// WARMUP ICIN VAR ve orada oturtmanin bir kez yapilmasi yetmiyor. Atama
    /// aninda daha yukleme ekraninda olan bir oyuncuya takim vermek sessizce
    /// etkisiz kaliyor: oyuncu yuklemeyi bitirdiginde takim secme ekraninda
    /// kaliyor, hicbir zaman dogmuyor ve hicbir zaman dovusmuyor. Gercek
    /// roundlarda bu kendiliginden duzeliyor -- bir sonraki round basi herkesi
    /// yeniden oturtuyor. Warmup'ta ise round basi diye bir an yok ve yeni tur
    /// ancak biri oldugunde kuruluyor, yani kimse dovusmezse hicbir sey
    /// degismiyor. Iki oyuncu bes dakika boyunca oylece bekliyordu.
    ///
    /// SILAH SECIMI TEKRARLANMIYOR. Bu metot nabizda calisiyor; secimi burada
    /// yapmak, iki saniyede bir yeni zar atmak demek olurdu -- tam olarak
    /// duzeltilen hatanin geri gelmesi.
    /// </summary>
    public void Refresh(Arena arena)
    {
        Refresh(arena, arena.SideA, CsTeam.Terrorist);
        Refresh(arena, arena.SideB, CsTeam.CounterTerrorist);
    }

    private void Refresh(Arena arena, ArenaPlayer? player, CsTeam team)
    {
        if (player is null || !player.IsValid || player.IsAfk)
            return;

        AssignTeam(player, team);
        UpdateScoreboard(player, arena);

        // Takim atamasi henuz tutmadiysa dogurmaya calismanin anlami yok;
        // bir sonraki nabizda tekrar denenecek.
        if (player.Controller.Team <= CsTeam.Spectator)
            return;

        // Pawn yoksa oyuncu daha hic dogmamis demektir ve Respawn'in
        // tutunacagi bir sey yok. Yine bir sonraki nabiz.
        if (player.Controller.PlayerPawn.Value is null)
            return;

        // CANLI OYUNCUYA DOKUNULMUYOR.
        //
        // Burada isinlamak, warmup'ta kavganin ortasindaki oyuncuyu iki
        // saniyede bir dogus noktasina geri cekerdi. Canli oyuncunun yerine
        // oturtulmasi zaten dogus olayinda yapiliyor; bu metodun kapatmasi
        // gereken bosluk, oyuncunun hic dogmamis olmasi.
        if (!player.Controller.PawnIsAlive)
            player.Controller.Respawn();
    }

    /// <summary>
    /// Bu roundun silahlarini secer -- round basina BIR KEZ.
    ///
    /// Secim techizat verilirken degil burada yapiliyor. Techizat bir round
    /// icinde birden fazla kez veriliyor (round basi, dogus olayi ve dogus
    /// olayindan sonraki emniyet gecisi) ve secim orada yapildiginda her
    /// gecisde yeni bir zar atiliyordu: oyuncu AK ile doguyor, bir kare sonra
    /// elinde Famas buluyordu. Disaridan bakildiginda bunun adi "agirliklar
    /// calismiyor, silah hep rastgele geliyor".
    /// </summary>
    private static void ChooseWeapons(Arena arena)
    {
        if (arena.RoundType is not { } roundType)
            return;

        if (arena.SideA is not null)
        {
            arena.SideA.RoundWeapon = ResolveChoice(arena.SideA, roundType);
            arena.SideA.Blinded = false;
        }

        if (arena.SideB is not null)
        {
            arena.SideB.RoundWeapon = ResolveChoice(arena.SideB, roundType);
            arena.SideB.Blinded = false;
        }
    }

    private void Seat(Arena arena, ArenaPlayer? player, CsTeam team, bool isSideA)
    {
        if (player is null || !player.IsValid)
            return;

        AssignTeam(player, team);
        UpdateScoreboard(player, arena);

        // Zaten canli olan oyuncuyu hemen yerine koy.
        //
        // Canli oyuncularin yerlestirilmesi normalde round basi olayindan
        // geliyor, ama WARMUP'TA ROUND BASI DIYE BIR AN YOK: motor warmup'i
        // tek bir uzun round olarak isletiyor. Bu satir olmadan warmup'ta
        // atanan oyuncu bir sonraki olumune kadar eski yerinde duruyor --
        // cogu zaman baskasinin arenasinin icinde.
        //
        // Bir kare bekleniyor: takim atamasi motor tarafindan islenmeden
        // isinlamak sessizce etkisiz kaliyor.
        if (player.Controller.PawnIsAlive)
            Server.NextFrame(() => PlaceAndEquip(player, arena));

        // RAKIPSIZ OYUNCU DOGURULMUYOR.
        //
        // Tek sayida oyuncu varsa biri arenada yalniz kalir. Onu dogurmak
        // haritada tek basina kosan, kimseyle karsilasmayan bir oyuncu
        // uretiyor; izleyici kalmasi hem daha anlamli hem de sirasinin
        // geldigini gormesini sagliyor. Rakibi olustugu anda zaten
        // dogurulacak.
        bool hasOpponent =
            arena.SideA is { IsValid: true } && arena.SideB is { IsValid: true };

        if (!hasOpponent)
            return;

        // Olu oyuncuyu yeniden dogur. Coklu arenada round tek bir olumle
        // bitmiyor -- 16 arena ayni anda oynuyor -- yani erken olen oyuncu
        // butun arenalar bitene kadar olu bekler. Bir saniyelik gecikme,
        // motorun takim degisimini islemesine zaman taniyor; hemen cagirmak
        // sessizce basarisiz oluyor.
        plugin.AddTimer(1.0f, () =>
        {
            if (player.IsValid
                && !player.Controller.PawnIsAlive
                && player.Controller.Team > CsTeam.Spectator
                && !player.IsAfk)
            {
                player.Controller.Respawn();
            }
        });
    }

    /// <summary>
    /// Takimi atar.
    ///
    /// SwitchTeam ve ChangeTeam farkli isler yapiyor: SwitchTeam oyunun
    /// icindeki bir oyuncuyu karsi tarafa gecirir, ChangeTeam ise izleyiciden
    /// oyuna sokar. Yanlisini kullanmak sessizce etkisiz kaliyor.
    /// </summary>
    private static void AssignTeam(ArenaPlayer player, CsTeam team)
    {
        if (player.Controller.Team == team)
            return;

        // Bayrak, olay isleyicisine bu degisimin bizden geldigini soyluyor.
        // Onsuz izleyiciden oyuna aldigimiz her oyuncu "geri dondu" diye
        // islenip AFK durumu bozuluyor.
        player.TeamChangeByPlugin = true;

        if (player.Controller.Team > CsTeam.Spectator)
            player.Controller.SwitchTeam(team);
        else
            player.Controller.ChangeTeam(team);

        Server.NextFrame(() => player.TeamChangeByPlugin = false);
    }

    /// <summary>
    /// Skor tablosunu ve klan etiketini gunceller.
    ///
    /// Klan etiketi oyuncunun KALICI RUTBESINI tasiyor -- puandan hesaplanan,
    /// oturumlar arasi kalan rutbe. Numara yerine rutbe kullanmak siralamayi
    /// aciklama gerektirmeden okunur kiliyor: "Orgeneral" ile "Er" arasindaki
    /// fark bellidir, "A1" ile "A7" arasindaki degildir.
    /// </summary>
    private void UpdateScoreboard(ArenaPlayer player, Arena arena)
    {
        player.Controller.Score = player.Score;
        Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_iScore");

        player.Controller.MVPs = player.Mvps;
        Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_iMVPs");

        // Rutbe oyuncunun kendi dilinde: klan etiketi herkesin skor tablosunda
        // gorunuyor ama her oyuncu kendi istemcisinde okuyor, dolayisiyla
        // okuyanin diline gore uretmek dogru olan.
        // Rutbe ARENA SIRASINDAN DEGIL KALICI PUANDAN geliyor. Arena sirasi
        // anlik formu gosteriyor ve her round zipliyor; rutbenin bir sey ifade
        // etmesi icin oturumlar arasi kalmasi gerekiyor.
        string tag = chat.Text(player.Controller, RankLadder.KeyForPoints(player.Points));
        if (player.Controller.Clan != tag)
        {
            player.Controller.Clan = tag;
            Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_szClan");
        }
    }

    /// <summary>
    /// Dogan oyuncuyu arenasina isinlar ve silahlarini verir.
    ///
    /// Dogus olayindan bir kare sonra cagrilmali: motor dogus islemini
    /// bitirmeden isinlamak ve silah vermek gorunurde basarili olup etkisiz
    /// kaliyor.
    /// </summary>
    public static void PlaceAndEquip(ArenaPlayer player, Arena arena)
    {
        if (!player.IsValid)
            return;

        // PAWN'IN VAR OLMASI YETERLI, canli olmasi degil.
        //
        // Onceki surum PawnIsAlive istiyordu ve dogus olayi aninda bu bayrak
        // henuz set edilmemis oluyordu: fonksiyon sessizce cikiyor, oyuncu
        // isinlanmiyor ve motorun sectigi rastgele dogus noktasinda kaliyordu.
        // Belirtisi tam olarak "ayni arenaya atandik ama farkli yerlerdeyiz"
        // oluyor -- atama dogru, isinlama hic yapilmamis.
        var pawn = player.Controller.PlayerPawn.Value;
        if (pawn is null)
            return;

        // Oyuncunun hangi tarafta oldugu KESIN olarak bilinmeli.
        //
        // Yalnizca "A tarafi mi" diye sormak, arenada hic olmayan bir oyuncuyu
        // da B tarafina gonderiyor. Bu cagrilarin cogu bir kare erteleniyor ve
        // arada arena.Clear() calisirsa iki taraf da null oluyor: iki oyuncu
        // birden "A degil" sayilip AYNI NOKTAYA isinlaniyor, birbirlerinin
        // icinde sikisiyorlar.
        bool isSideA = ReferenceEquals(arena.SideA, player);
        bool isSideB = ReferenceEquals(arena.SideB, player);

        if (!isSideA && !isSideB)
            return;

        var pos = isSideA ? arena.Spawns.SideA : arena.Spawns.SideB;
        var ang = isSideA ? arena.Spawns.AngleA : arena.Spawns.AngleB;


        pawn.Teleport(pos, ang, new Vector(0, 0, 0));

        // Sagligi geri ver: onceki roundda hasar almis oyuncu yeni round'a
        // eksik canla basliyordu.
        pawn.Health = 100;

        // Dokunulmazligi ELLE de temizle.
        //
        // mp_respawn_immunitytime 0 yeni doguslarda korumayi vermiyor, ama
        // bayrak zaten set edilmis bir pawn uzerinde duruyor olabilir --
        // oyuncuyu biz doguruyoruz ve isinliyoruz, yani motorun kendi
        // temizleme anini kaciriyoruz. Convar'a guvenip birakmak, kavganin
        // ilk saniyelerinde vuruslarin islememesi demek.
        pawn.GunGameImmunity = false;

        GiveLoadout(player, arena.RoundType);
        Blind(player, arena.RoundType);
    }

    /// <summary>
    /// Kor dovus turunde oyuncuyu round basinda korlestirir.
    ///
    /// Bir kez uygulaniyor: techizat round basina birden fazla kez veriliyor
    /// ve korlugu her seferinde yenilemek, oyuncuyu round boyunca kor
    /// birakirdi -- kavga degil, ceza olurdu.
    /// </summary>
    private static void Blind(ArenaPlayer player, RoundType? roundType)
    {
        if (roundType is not { BlindSeconds: > 0f } || player.Blinded)
            return;

        var pawn = player.Controller.PlayerPawn.Value;
        if (pawn is null)
            return;

        player.Blinded = true;

        pawn.FlashDuration = roundType.BlindSeconds;
        pawn.FlashMaxAlpha = 255f;
        Utilities.SetStateChanged(pawn, "CCSPlayerPawnBase", "m_flFlashDuration");
    }

    /// <summary>
    /// Round turunun silahlarini verir.
    ///
    /// Oyuncunun !guns tercihi varsayilanin yerine gecer. Tercih dogrulaniyor:
    /// katalog degisip bir silah listeden cikarsa eski kayit hala veritabaninda
    /// duruyor olabilir ve gecersiz bir silah vermeye calismak sessiz bir
    /// bosluga yol acar -- oyuncu silahsiz doguyor ve sebebini bilmiyor.
    ///
    /// Secimin hangi yuvaya gittigi round turune bagli: tufek roundunda ana
    /// silahi, tabanca roundunda yan silahi degistirir. Ayrimi "bu roundun
    /// varsayilan ana silahi var mi" sorusu belirliyor.
    /// </summary>
    private static void GiveLoadout(ArenaPlayer player, RoundType? roundType)
    {
        if (roundType is null)
            return;

        var pawn = player.Controller.PlayerPawn.Value;
        if (pawn is null)
            return;

        player.Controller.RemoveWeapons();
        player.Controller.GiveNamedItem(CsItem.Knife);

        // Zar round basinda atildi; burada yalnizca sonucu okuyoruz.
        CsItem? chosen = player.RoundWeapon;

        CsItem? primary = roundType.Primary is null ? null : chosen ?? roundType.Primary;
        CsItem? secondary = roundType.Primary is null ? chosen ?? roundType.Secondary : roundType.Secondary;

        if (primary is { } p)
            player.Controller.GiveNamedItem(p);

        if (secondary is { } s)
            player.Controller.GiveNamedItem(s);

        // Ek esyalar: el bombalari, Zeus. Ayni esya birden fazla kez yazildiysa
        // o kadar adet veriliyor -- motorun tasima siniri izin verdigi surece
        // (bkz. ammo_grenade_limit_* ayarlari).
        foreach (var extra in roundType.Items)
            player.Controller.GiveNamedItem(ForTeam(extra, player.Controller.Team));

        pawn.ArmorValue = roundType.Armor ? 100 : 0;

        // Kask ayri bir alan: zirhli ama kasksiz roundlar kafadan tek vurusla
        // biter, bu bazi round turleri icin istenen bir sey.
        if (pawn.ItemServices is not null)
            new CCSPlayer_ItemServices(pawn.ItemServices.Handle).HasHelmet = roundType.Helmet;
    }

    /// <summary>Esya bir el bombasi mi.</summary>
    public static bool IsGrenade(CsItem item) => item
        is CsItem.HighExplosiveGrenade or CsItem.FlashbangGrenade or CsItem.Smoke
        or CsItem.Molotov or CsItem.Incendiary or CsItem.Decoy;

    /// <summary>
    /// Esyanin oyuncunun takimindaki karsiligi.
    ///
    /// Yangin bombasi motorda iki ayri esya: teroristte Molotov, karsi tarafta
    /// Incendiary. Yanlisini vermek SESSIZCE basarisiz oluyor -- oyuncu
    /// molotof roundunda elinde hicbir sey olmadan doguyor ve sebebi
    /// gorunmuyor. Katalog tek bir esya yazip donusumu buraya birakiyor.
    /// </summary>
    public static CsItem ForTeam(CsItem item, CsTeam team) =>
        item == CsItem.Molotov && team == CsTeam.CounterTerrorist
            ? CsItem.Incendiary
            : item;

    private static readonly Random Random = new();

    /// <summary>
    /// Oyuncunun bu round icin kullanacagi silahi secer.
    ///
    /// Tercih varsa o, YOKSA turun secenekleri arasindan RASTGELE biri.
    /// Ilk surumde tercih yoksa hep varsayilan veriliyordu ve tabanca
    /// roundunda herkes surekli USP aliyordu -- oysa tercih belirtmemek
    /// "farketmez" demek, "hep ayni olsun" degil.
    /// </summary>
    private static CsItem? ResolveChoice(ArenaPlayer player, RoundType roundType)
    {
        if (player.WeaponPreferences.TryGetValue(roundType.Id, out string? preferred)
            && Enum.TryParse(preferred, ignoreCase: true, out CsItem item)
            && roundType.Choices.Contains(item))
        {
            return item;
        }

        return roundType.Choices.Count > 0
            ? roundType.Choices[Random.Next(roundType.Choices.Count)]
            : null;
    }
}
