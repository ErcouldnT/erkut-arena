using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using ErkutArena.Players;

namespace ErkutArena.Rounds;

/// <summary>
/// Durbunsuz roundlarda yakinlastirmayi engeller.
///
/// CS2'de durbunu kapatan bir ayar yok. Iki yol var ve ikisi de kullaniliyor:
///
///   1. SILAHIN IKINCIL ATESI KILITLENIYOR. Durbun ikincil atesle aciliyor,
///      dolayisiyla asil engel bu. Motor bu alani her atesten sonra yeniden
///      hesapladigi icin her tikte yeniden yazilmasi gerekiyor.
///
///   2. Yakinlastirma seviyesi sifirlaniyor. Ilk basina yedek: istemci
///      durbunu kendi tahmin ettigi icin kilit devreye girmeden once ekran
///      yakinlasmis olabiliyor.
///
/// Yalnizca ikincisini kullanan ilk surum yeterli olmadi -- durbun aciliyor,
/// sonra kapaniyordu. Kaynagi kesmek, sonucu geri almaktan iyi.
///
/// IZLENEN LISTE TUR BASINA KURULUYOR, her tikte aranmiyor. Onalti arenayi
/// her tikte taramak saniyede binlerce gereksiz karsilastirma demek;
/// durbunsuz round nadir oldugu icin liste cogu zaman bos ve tik bedava
/// donuyor.
/// </summary>
public sealed class NoScopeGuard
{
    private readonly List<ArenaPlayer> _watched = [];

    /// <summary>Bu turda durbunu kapali tutulacak oyuncular.</summary>
    public void Watch(IEnumerable<ArenaPlayer> players)
    {
        _watched.Clear();
        _watched.AddRange(players);
    }

    public void Clear() => _watched.Clear();

    public void Tick()
    {
        if (_watched.Count == 0)
            return;

        foreach (var player in _watched)
        {
            if (!player.IsValid)
                continue;

            var weapon = player.Controller.PlayerPawn.Value?.WeaponServices?.ActiveWeapon.Value;
            if (weapon is null || !weapon.IsValid)
                continue;

            Lock(weapon);
        }
    }

    private static void Lock(CBasePlayerWeapon weapon)
    {
        // Ikincil ates erisilemeyecek kadar ileri bir tike itiliyor.
        if (weapon.NextSecondaryAttackTick != int.MaxValue)
        {
            weapon.NextSecondaryAttackTick = int.MaxValue;
            Utilities.SetStateChanged(weapon, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
        }

        var gun = new CCSWeaponBaseGun(weapon.Handle);
        if (gun.ZoomLevel == 0)
            return;

        // Kilit devreye girmeden once acilmis bir durbun kaliyorsa kapat.
        // Degisikligi istemciye bildirmek sart: istemci yakinlastirmayi kendi
        // tahmin ediyor ve sunucuda sessizce degistirilen deger ona ulasmiyor.
        gun.ZoomLevel = 0;
        Utilities.SetStateChanged(gun, "CCSWeaponBaseGun", "m_zoomLevel");
    }
}
