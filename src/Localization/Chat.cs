using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Translations;
using ErkutArena.Players;
using Microsoft.Extensions.Localization;

namespace ErkutArena.Localization;

/// <summary>
/// Oyuncuya metin gonderir.
///
/// Her cagri <see cref="LocalizerExtensions.ForPlayer"/> uzerinden gecer, yani
/// metin OYUNCUNUN dilinde uretilir, sunucununkinde degil. Bunun calismasi
/// icin CounterStrikeSharp'in oyuncu dili kaydinin dolu olmasi gerekiyor;
/// CSSharp bunu kendiliginden yapmiyor, istemcinin cl_language degerini okuyup
/// kaydeden ayri bir eklenti gerekiyor. O eklenti yoksa herkes sunucu dilini
/// gorur -- islev kaybi degil, sadece tek dil.
///
/// Prefix her mesaja burada ekleniyor; cagiran taraflarin bunu hatirlamasi
/// gerekmiyor ve marka tek bir yerden degistirilebiliyor.
/// </summary>
public sealed class Chat(IStringLocalizer localizer)
{
    /// <summary>
    /// Metni oyuncunun dilinde uretir.
    ///
    /// BOTLAR ICIN ForPlayer CAGIRILAMAZ: dil cozumu oyuncunun SteamID'sine
    /// bakiyor ve botlarin SteamID'si yok, cagri "Parameter 'id'" istisnasi
    /// atiyor. Istisna bir oyun olayi isleyicisinin ortasinda atildiginda
    /// CounterStrikeSharp onu yutuyor -- round atamasi yarida kaliyor, duyuru
    /// cikmiyor, oyuncular oldugu yerde kaliyor ve logda hicbir sey gorunmuyor.
    /// Bu tam olarak yasandi: rutbeler eklenince bot etiketi de ForPlayer'dan
    /// gecmeye basladi ve mod ikinci roundda durdu.
    ///
    /// Botlar icin sunucu dili kullaniliyor; zaten kimse onlarin diliyle
    /// ilgilenmiyor, etiketleri baskalarinin skor tablosunda gorunuyor.
    /// </summary>
    public string Text(CCSPlayerController player, string key, params object[] args) =>
        player.IsBot || player.AuthorizedSteamID is null
            ? localizer[key, args]
            : localizer.ForPlayer(player, key, args);

    /// <summary>
    /// Metni SUNUCU dilinde uretir, okuyanin dilinde degil.
    ///
    /// Herkesin ayni degeri gordugu yerler icin: oyuncu adi tek bir deger ve
    /// butun istemcilere ayni sekilde gidiyor. Oyuncunun kendi dilinde
    /// uretmek, onun rutbesini baskalarina anlamadiklari bir dilde
    /// gosterirdi.
    /// </summary>
    public string ServerText(string key, params object[] args) => localizer[key, args];

    /// <summary>Prefix'li sohbet mesaji.</summary>
    public void Send(CCSPlayerController? player, string key, params object[] args)
    {
        if (player is null || !player.IsValid || player.IsBot)
            return;

        string prefix = Text(player, "prefix");
        string body = Text(player, key, args);

        player.PrintToChat($" {prefix} {body}");
    }

    public void Send(ArenaPlayer? player, string key, params object[] args) =>
        Send(player?.Controller, key, args);

    /// <summary>Ekranin ortasindaki HTML paneli.</summary>
    public void SendHud(CCSPlayerController? player, string key, params object[] args)
    {
        if (player is null || !player.IsValid || player.IsBot)
            return;

        player.PrintToCenterHtml(Text(player, key, args));
    }

    /// <summary>
    /// Herkese gonderir, ama metni oyuncu basina uretir -- yani Turk oyuncu
    /// Turkce, digeri kendi dilinde gorur. Tek bir metin uretip herkese
    /// yollamak bu ozelligi bosa cikarirdi.
    /// </summary>
    public void Broadcast(string key, params object[] args)
    {
        foreach (var player in Utilities.GetPlayers())
        {
            if (player is { IsValid: true, IsBot: false })
                Send(player, key, args);
        }
    }
}
