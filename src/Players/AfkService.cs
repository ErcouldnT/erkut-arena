using ErkutArena.Localization;

namespace ErkutArena.Players;

/// <summary>
/// AFK durumunun tek sahibi.
///
/// AFK'ya iki yoldan giriliyor -- !afk komutu ve takim menusunden izleyiciye
/// gecmek -- ve ikisi de AYNI seyi yapmali. Ilk surumde bunlar iki ayri yerde,
/// iki farkli sekilde ele aliniyordu: komut yalnizca bayragi ceviriyor ama
/// oyuncuyu arenada birakiyordu (rakibi karsisinda hareketsiz bir hedef
/// buluyor), izleyiciye gecis ise bayragi ceviriyor ama oyuncuyu kuyruga geri
/// koymuyordu (geri dondugunde bir daha hic arena alamiyordu).
///
/// Burada tek bir gecis var ve her iki yol da ondan geciyor:
///
///   AFK acilir  -> oyuncu izleyiciye alinir, arena yerini birakir.
///   AFK kapanir -> oyuncu bekleme kuyruguna eklenir, sirasi geldiginde oynar.
///
/// Oyuncuyu izleyiciye almak sadece duzen meselesi degil: arenada duran ama
/// oynamayan oyuncu, rakibinin roundunu bedava kazanmasina ve ladder'in
/// bozulmasina yol aciyor.
/// </summary>
public sealed class AfkService(Chat chat, string afkCommand)
{
    /// <summary>
    /// Oyuncuyu masadan kaldirir: izleyiciye alir ve arenadaysa o kavgayi
    /// kaybetmis sayar.
    ///
    /// Oyuncu KENDI izleyiciye gectiginde de cagriliyor, zaten orada olmasina
    /// ragmen. Sebebi tasima degil, devir teslim: round'un ortasinda AFK'ya
    /// gecen oyuncu arenasinda gecerli bir oyuncu olarak durmaya devam ediyor
    /// ve izleyici olarak olemedigi icin o arena hicbir zaman sonuc uretmiyor.
    /// Round, kavga bitmis olmasina ragmen suresi dolana kadar surunuyor.
    /// </summary>
    public Action<ArenaPlayer>? Bench { get; set; }

    /// <summary>Oyuncuyu bekleme kuyruguna ekler (zaten varsa tekrar eklemez).</summary>
    public Action<ArenaPlayer>? Enqueue { get; set; }

    /// <summary>
    /// AFK durumu her degistiginde cagriliyor. AFK isareti oyuncunun adinin
    /// basinda duruyor ve iki yonde de yeniden yazilmasi gerekiyor.
    /// </summary>
    public Action<ArenaPlayer>? Changed { get; set; }

    public void Toggle(ArenaPlayer player) => Set(player, !player.IsAfk, alreadyMoved: false);

    /// <summary>
    /// AFK durumunu ayarlar.
    /// </summary>
    /// <param name="alreadyMoved">
    /// Oyuncu takimini kendisi degistirdiyse true. Suan yalnizca belgeleme
    /// degeri var: masadan kaldirma her iki yolda da calisiyor, cunku isin
    /// asil kismi tasima degil arenadaki yerin birakilmasi. Izleyiciye tasima
    /// zaten oradaysa kendiliginden atlaniyor.
    /// </param>
    public void Set(ArenaPlayer player, bool afk, bool alreadyMoved)
    {
        if (!player.IsValid || player.IsAfk == afk)
            return;

        player.IsAfk = afk;
        Changed?.Invoke(player);

        if (afk)
        {
            Bench?.Invoke(player);
            chat.Send(player, "afk.enabled", afkCommand);
            return;
        }

        // Kuyruga geri: bu satir olmadan AFK'dan donen oyuncu ne arenada ne
        // kuyrukta oluyor ve yeniden baglanana kadar oynayamiyordu.
        Enqueue?.Invoke(player);

        // Oyuncu izleyicide birakiliyor, takimina zorla dondurulmuyor.
        //
        // Round'un ortasinda bir takima sokmak, oyuncuyu arenasi olmadan
        // haritada dogurmak demek: motorun sectigi rastgele bir noktada
        // beliriyor, cogu zaman baskalarinin arenasinin icinde, ve devam eden
        // bir 1v1'e karisiyor. Sirasi geldiginde arena atamasi onu zaten
        // izleyiciden alip dogru takima koyuyor -- kuyrukta beklemek tam
        // olarak bu demek.
        chat.Send(player, "afk.disabled");
    }
}
