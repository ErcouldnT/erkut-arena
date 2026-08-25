using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace ErkutArena.Players;

/// <summary>
/// Takim degisikliklerini yonetir.
///
/// Iki isi var ve ikisi de coklu arenaya ozgu.
///
/// SPAM BASTIRMA. Ladder her round oyunculari yeniden atiyor ve bu her seferinde
/// bir takim degisimi demek. Motor her biri icin "X Terorist takimina katildi"
/// mesaji yayinliyor; 16 arenada bu, sohbeti tamamen bogan bir akis. Mesajlar
/// bastiriliyor -- oyuncunun hangi arenada oldugunu zaten round basi duyurusu
/// ve rutbe etiketi soyluyor.
///
/// IZLEYICI = AFK. Oyuncu takim menusunden izleyiciye gecerse arena yerini
/// birakmis demektir. Bunu AFK olarak isaretlemezsek ladder onu hala oynuyor
/// sanip arena ayirmaya devam eder ve rakibi her round rakipsiz kalir.
/// Tersi de gecerli: izleyiciden oyuna donen oyuncu kuyruga geri aliniyor.
///
/// EKLENTININ KENDI TAKIM DEGISIMLERI SAYILMAZ. Ayni olay hem oyuncunun
/// takim menusunden hem de bizim ChangeTeam cagrimizdan geliyor; ikisini
/// ayirmadan once kuyruga dusen her oyuncu AFK isaretleniyor ve bir daha
/// arenaya atanmiyordu.
/// </summary>
public sealed class TeamChanges(PlayerRegistry players, AfkService afk)
{
    /// <summary>
    /// Takim degisikligi olayini isler.
    /// </summary>
    /// <returns>Olayin yayinlanip yayinlanmayacagi.</returns>
    public HookResult Handle(CCSPlayerController? controller, CsTeam oldTeam, CsTeam newTeam)
    {
        if (controller is null || !controller.IsValid)
            return HookResult.Continue;

        var player = players.Find(controller);
        if (player is null)
            return HookResult.Changed;

        // Eklentinin kendi tasimasi: arenaya oturtma, kuyruga dusurme, !afk.
        // Bunlari oyuncunun kendi karari gibi okumak yanlis sonuc uretir.
        if (player.TeamChangeByPlugin)
            return HookResult.Changed;

        // Oyun ici takimlar arasi gecis (T <-> CT) bizim atamamiz; dokunmuyoruz.
        if (oldTeam > CsTeam.Spectator && newTeam > CsTeam.Spectator)
            return HookResult.Changed;

        // Oyundan izleyiciye: oyuncu masadan kalkti -- AFK.
        if (oldTeam > CsTeam.Spectator && newTeam == CsTeam.Spectator)
            afk.Set(player, true, alreadyMoved: true);

        // Izleyiciden oyuna: geri dondu, kuyruga alinir.
        else if (oldTeam == CsTeam.Spectator && newTeam > CsTeam.Spectator)
            afk.Set(player, false, alreadyMoved: true);

        return HookResult.Changed;
    }
}
