using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using ErkutArena.Players;

namespace ErkutArena.Rounds;

/// <summary>
/// Durbunsuz roundlarda yakinlastirmayi engeller.
///
/// CS2'de durbunu kapatan bir ayar yok: silah ya durbunlu ya degil. Tek yol,
/// yakinlastirma seviyesini sifirda tutmak. Bu her tikte yapiliyor -- daha
/// seyrek bir zamanlayici, oyuncunun ekraninin gozle gorulur sekilde
/// titremesi demek: durbun aciliyor, bir sonraki kontrolde kapaniyor.
///
/// IZLENEN LISTE TUR BASINA KURULUYOR, her tikte aranmiyor. Onaltı arenanin
/// hepsini her tikte taramak saniyede binlerce gereksiz karsilastirma demek;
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

            var gun = new CCSWeaponBaseGun(weapon.Handle);
            if (gun.ZoomLevel == 0)
                continue;

            gun.ZoomLevel = 0;

            // Degisikligi istemciye bildirmek sart: istemci yakinlastirmayi
            // kendi tahmin ediyor ve sunucu tarafinda sessizce degistirilen
            // deger ona ulasmiyor -- durbun kapanmiyor, yalnizca sunucu
            // kapandigini saniyor.
            Utilities.SetStateChanged(gun, "CCSWeaponBaseGun", "m_zoomLevel");
        }
    }
}
