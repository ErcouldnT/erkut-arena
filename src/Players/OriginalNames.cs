namespace ErkutArena.Players;

/// <summary>
/// Oyuncularin SUSLENMEMIS adlarini tutar.
///
/// Rutbe adin icine yaziliyor, yani motordaki ad artik ham ad degil. Ham adi
/// metinden geri cikarmaya calismak (bastaki koseli parantezleri atmak gibi)
/// TAHMINDIR ve kandirilabilir: adi "[EU] Nick" olan bir oyuncu etiketini
/// kaybeder, "[Er #3] Nick" yazan biri kendini rutbeli gosterebilir.
///
/// Bu yuzden ham ad TAHMIN EDILMIYOR, KAYDEDILIYOR. Kayit oyuncunun sunucuya
/// girdigi anda, eklenti adina hic dokunmadan once aliniyor ve oturum boyunca
/// burada duruyor -- oyuncunun kaydi yenilense bile (bkz. SyncPlayers) ad
/// kaybolmuyor. Kalici katman veritabani: orada da ham ad yaziyor ve eklenti
/// duzgun bosaltilmadan yeniden yuklendiginde oradan okunabiliyor.
///
/// Anahtar SLOT: oyuncu girdigi anda SteamID henuz dogrulanmamis olabiliyor,
/// slot ise o anda kesin. Slotlar geri donusumlu oldugu icin cikista
/// siliniyor.
/// </summary>
public sealed class OriginalNames
{
    private readonly Dictionary<int, string> _bySlot = [];

    /// <summary>
    /// Adi kaydeder. AYNI SLOT ICIN BIR KEZ: ikinci cagri o anki adi -- ki
    /// artik suslenmis olabilir -- kaydin uzerine yazardi.
    /// </summary>
    public void Capture(int slot, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        _bySlot.TryAdd(slot, name);
    }

    /// <summary>
    /// Kaydi uzerine yazar. Steam cevabi icin: baglanma aninda okunan addan
    /// daha guvenilir bir kaynak geldiginde eskisinin kalmasi anlamsiz.
    /// </summary>
    public void Set(int slot, string name)
    {
        if (!string.IsNullOrWhiteSpace(name))
            _bySlot[slot] = name;
    }

    public string? Get(int slot) => _bySlot.GetValueOrDefault(slot);

    public void Forget(int slot) => _bySlot.Remove(slot);

    public void Clear() => _bySlot.Clear();
}
