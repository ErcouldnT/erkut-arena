using CounterStrikeSharp.API.Core;

namespace ErkutArena.Players;

/// <summary>
/// Bagli oyuncularin kaydi.
///
/// Anahtar olarak slot kullaniliyor, SteamID degil: botlarin SteamID'si yok ve
/// slot, motorun oyuncuyu tanimlarken kullandigi degerin ta kendisi. Slotlar
/// yeniden kullanildigi icin cikan oyuncunun kaydinin silinmesi sart, yoksa
/// yeni gelen oncekinin durumunu devralir.
/// </summary>
public sealed class PlayerRegistry
{
    private readonly Dictionary<int, ArenaPlayer> _bySlot = [];

    public IReadOnlyCollection<ArenaPlayer> All => _bySlot.Values;

    public IEnumerable<ArenaPlayer> Humans => _bySlot.Values.Where(p => !p.IsBot && p.IsValid);

    public ArenaPlayer Add(CCSPlayerController controller)
    {
        int slot = controller.Slot;

        // Ayni slotta eski bir kayit varsa uzerine yaz: slot geri donusumlu.
        var player = new ArenaPlayer(controller);
        _bySlot[slot] = player;
        return player;
    }

    public ArenaPlayer? Find(CCSPlayerController? controller)
    {
        if (controller is null || !controller.IsValid)
            return null;

        return _bySlot.GetValueOrDefault(controller.Slot);
    }

    public void Remove(CCSPlayerController controller) => _bySlot.Remove(controller.Slot);

    /// <summary>
    /// Artik sunucuda olmayan kayitlari atar ve kac tane atildigini dondurur.
    ///
    /// Ayrilma olayina guvenmek yetmiyor: baglanma olayi botlar icin hic
    /// tetiklenmiyor ve ayrilma olayi da ayni sekilde kacirilabiliyor. Temizlik
    /// yapilmazsa kayit sisiyor, olu referanslar siralamaya giriyor ve arenalar
    /// var olmayan oyunculara ayriliyor.
    /// </summary>
    public int RemoveStale()
    {
        var dead = _bySlot
            .Where(kv => !kv.Value.IsValid)
            .Select(kv => kv.Key)
            .ToList();

        foreach (int slot in dead)
            _bySlot.Remove(slot);

        return dead.Count;
    }

    public void Clear() => _bySlot.Clear();
}
