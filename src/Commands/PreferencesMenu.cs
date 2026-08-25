using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using ErkutArena.Localization;
using ErkutArena.Players;
using ErkutArena.Rounds;

namespace ErkutArena.Commands;

/// <summary>
/// !rounds ve !guns menuleri.
///
/// CounterStrikeSharp'in kendi ChatMenu'sunu kullaniyor -- dis bir menu
/// kutuphanesine bagimlilik eklemeye deger bir kazanc yok ve her bagimlilik
/// CSSharp guncellemelerinde kirilma ihtimali demek.
///
/// Menu her acilista sifirdan kuruluyor. Secenek metinleri oyuncunun diline ve
/// o anki tercihlerine bagli oldugu icin onbelleklemek yanlis metin gostermeye
/// yol acardi.
/// </summary>
public sealed class PreferencesMenu(Chat chat, Action<ArenaPlayer> onChanged)
{
    /// <summary>Round turlerini acip kapatma menusu.</summary>
    public void ShowRounds(ArenaPlayer player)
    {
        var controller = player.Controller;
        var menu = new ChatMenu(chat.Text(controller, "menu.rounds.title"));

        foreach (var round in RoundCatalog.All)
        {
            bool enabled = player.EnabledRounds.Contains(round.Id);
            string name = chat.Text(controller, round.TranslationKey);
            string label = chat.Text(controller, enabled ? "menu.rounds.on" : "menu.rounds.off", name);

            menu.AddMenuOption(label, (_, _) => ToggleRound(player, round));
        }

        MenuManager.OpenChatMenu(controller, menu);
    }

    private void ToggleRound(ArenaPlayer player, RoundType round)
    {
        bool enabled = player.EnabledRounds.Contains(round.Id);

        // Tum turleri kapatmaya izin verilmiyor: kesisim bos kalinca eslesme
        // rastgele bir tur seciyor ve oyuncu "tercihlerim calismiyor" diyor.
        // Sebebini burada soylemek, sessizce yok saymaktan iyi.
        if (enabled && player.EnabledRounds.Count == 1)
        {
            chat.Send(player, "menu.rounds.keep_one");
            return;
        }

        if (enabled)
            player.EnabledRounds.Remove(round.Id);
        else
            player.EnabledRounds.Add(round.Id);

        onChanged(player);

        // Menuyu yeniden ac ki degisiklik aninda gorunsun; oyuncu birden fazla
        // turu ust uste degistirmek istiyor olabilir.
        ShowRounds(player);
    }

    /// <summary>
    /// Silah tercihi menusu: once round turu, sonra o turdeki silah.
    ///
    /// Iki asamali olmasinin sebebi, secimin round turune bagli olmasi --
    /// "tufek roundunda AK, SMG roundunda MP9" gibi. Tek duz liste bunu
    /// ifade edemezdi.
    /// </summary>
    public void ShowGuns(ArenaPlayer player)
    {
        var controller = player.Controller;
        var menu = new ChatMenu(chat.Text(controller, "menu.guns.title"));

        // Yalnizca secim sunan turler listeleniyor. AWP roundunda secenek
        // gostermek yanlis bir vaat olurdu.
        foreach (var round in RoundCatalog.All.Where(r => r.HasChoices))
        {
            string name = chat.Text(controller, round.TranslationKey);
            menu.AddMenuOption(name, (_, _) => ShowGunsFor(player, round));
        }

        MenuManager.OpenChatMenu(controller, menu);
    }

    private void ShowGunsFor(ArenaPlayer player, RoundType round)
    {
        var controller = player.Controller;
        string title = chat.Text(controller, round.TranslationKey);
        var menu = new ChatMenu(title);

        string? current = player.WeaponPreferences.GetValueOrDefault(round.Id);

        foreach (var weapon in round.Choices)
        {
            // Gosterilen ad ile kaydedilen ad ayri: kayit Enum.TryParse ile
            // geri okundugu icin enum adi olmak zorunda, ekranda ise silahin
            // bilinen adi olmali. Ikisini ayni saymak menude "M4A1S" ve
            // "M4A1" gibi ayirt edilemeyen iki satir uretiyordu.
            string stored = WeaponNames.ToStored(weapon);
            string shown = WeaponNames.Of(weapon);

            bool selected = string.Equals(current, stored, StringComparison.OrdinalIgnoreCase);

            string label = chat.Text(
                controller,
                selected ? "menu.guns.selected" : "menu.guns.available",
                shown);

            menu.AddMenuOption(label, (_, _) =>
            {
                player.WeaponPreferences[round.Id] = stored;
                onChanged(player);
                ShowGunsFor(player, round);
            });
        }

        MenuManager.OpenChatMenu(controller, menu);
    }
}
