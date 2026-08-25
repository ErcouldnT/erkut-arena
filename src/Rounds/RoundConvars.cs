using CounterStrikeSharp.API;

namespace ErkutArena.Rounds;

/// <summary>
/// Tur basina sunucu ayarlarini uygular ve geri alir.
///
/// Bazi turlerin etkisi techizatla anlatilamiyor: "sessiz" round ayak
/// seslerini kapatmayi gerektiriyor ve bu sunucu geneli bir ayar. Tur
/// degistiginde geri alinmazsa ayak sesleri kalici olarak kapali kaliyor --
/// ve sebebini bulmak, birkac round sonra imkansiz hale geliyor.
///
/// VARSAYILANLAR ILK EZMEDE OKUNUYOR, listede tutulmuyor. Elle yazilmis bir
/// varsayilan listesi, sunucu yoneticisi o ayari kendi degistirdiginde
/// yanlis degeri geri yazar; motora sormak her zaman dogru olani veriyor.
/// </summary>
public sealed class RoundConvars
{
    private readonly Dictionary<string, string> _defaults = [];
    private readonly HashSet<string> _active = [];

    public void OnMapStart()
    {
        _defaults.Clear();
        _active.Clear();
    }

    /// <summary>
    /// Bu turun ayarlarini uygular; onceki turdan kalanlari geri ceker.
    /// </summary>
    public void Apply(RoundType? round)
    {
        var wanted = new Dictionary<string, string>();

        foreach (string entry in round?.ServerConvars ?? [])
        {
            string[] parts = entry.Split(' ', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
                wanted[parts[0]] = parts[1];
        }

        // Artik istenmeyenleri varsayilanina dondur.
        foreach (string name in _active.Except(wanted.Keys).ToList())
        {
            if (_defaults.TryGetValue(name, out string? original))
                Server.ExecuteCommand($"{name} {original}");

            _active.Remove(name);
        }

        foreach (var (name, value) in wanted)
        {
            if (!_active.Add(name))
                continue;

            // Ilk kez eziyoruz: once mevcut degeri sakla.
            _defaults.TryAdd(name, Read(name));
            Server.ExecuteCommand($"{name} {value}");
        }
    }

    private static string Read(string name) =>
        CounterStrikeSharp.API.Modules.Cvars.ConVar.Find(name)?.StringValue ?? "1";
}
