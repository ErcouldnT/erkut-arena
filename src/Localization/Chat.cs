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
    public string Text(CCSPlayerController player, string key, params object[] args) =>
        localizer.ForPlayer(player, key, args);

    /// <summary>Prefix'li sohbet mesaji.</summary>
    public void Send(CCSPlayerController? player, string key, params object[] args)
    {
        if (player is null || !player.IsValid || player.IsBot)
            return;

        string prefix = localizer.ForPlayer(player, "prefix");
        string body = localizer.ForPlayer(player, key, args);

        player.PrintToChat($" {prefix} {body}");
    }

    public void Send(ArenaPlayer? player, string key, params object[] args) =>
        Send(player?.Controller, key, args);

    /// <summary>Ekranin ortasindaki HTML paneli.</summary>
    public void SendHud(CCSPlayerController? player, string key, params object[] args)
    {
        if (player is null || !player.IsValid || player.IsBot)
            return;

        player.PrintToCenterHtml(localizer.ForPlayer(player, key, args));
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
