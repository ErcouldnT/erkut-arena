using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using ErkutArena.Arena;
using ErkutArena.Localization;

namespace ErkutArena.Players;

/// <summary>
/// Rutbeyi, siralamayi ve AFK isaretini oyuncunun ADINA yazar.
///
/// KLAN ETIKETI YETMIYOR: skor tablosunda gorunuyor ama KILL FEED'DE
/// GORUNMUYOR. Oyunun akisi sirasinda kimin kimi oldurdugu oradan okunuyor ve
/// rutbe orada gorunmezse pratikte hic gorunmuyor. Adi degistirmek tek yol.
///
/// SUSLEME SERVER DILINDE uretiliyor, oyuncunun kendi dilinde degil. Klan
/// etiketi ve sohbet metni okuyanin dilinde uretilebiliyor cunku her istemci
/// kendi kopyasini goruyor; ad ise tek bir deger ve HERKES ayni seyi goruyor.
/// Oyuncunun dilinde uretmek, rutbeyi baskalarina o oyuncunun dilinde
/// gosterirdi.
/// </summary>
public sealed class NameTags(Chat chat)
{
    private const string Separator = " | ";
    private const string AfkPrefix = "[AFK] ";

    /// <summary>
    /// Oyuncunun adini gereken susle yeniden yazar.
    /// Deger degismediyse hicbir sey yapmiyor.
    /// </summary>
    public void Apply(ArenaPlayer player)
    {
        if (!player.IsValid || player.Controller.IsBot)
            return;

        // Ham adi ilk gecişte yakala. Suslenmis bir addan yakalamamak icin
        // once temizleniyor -- eklenti suslenmis adlarin uzerine yeniden
        // yuklenmis olabilir.
        if (player.BaseName.Length == 0)
            player.BaseName = Strip(player.Controller.PlayerName);

        string decorated = Compose(player);

        if (decorated == player.AppliedName)
            return;

        player.AppliedName = decorated;
        player.Controller.PlayerName = decorated;

        // Ad bir ag degiskeni: bildirilmezse istemciler eski adi gostermeye
        // devam eder ve degisiklik yalnizca sunucuda olur.
        Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_iszPlayerName");
    }

    private string Compose(ArenaPlayer player)
    {
        string rank = chat.ServerText(RankLadder.KeyForPoints(player.Points));

        string suffix = player.RankPosition is { } position
            ? $"{Separator}{rank} #{position}"
            : $"{Separator}{rank}";

        return player.IsAfk
            ? AfkPrefix + player.BaseName + suffix
            : player.BaseName + suffix;
    }

    /// <summary>
    /// Suslenmis bir addan ham adi cikarir.
    ///
    /// Idempotent olmasi sart: bu metot suslenmis, suslenmemis ve iki kez
    /// suslenmis adlarla cagrilabiliyor ve hepsinde ayni sonucu vermeli.
    /// Aksi halde her eklenti yuklemesinde ad bir kat daha uzardi.
    /// </summary>
    public static string Strip(string name)
    {
        string result = name;

        while (result.StartsWith(AfkPrefix, StringComparison.Ordinal))
            result = result[AfkPrefix.Length..];

        int cut = result.IndexOf(Separator, StringComparison.Ordinal);
        if (cut >= 0)
            result = result[..cut];

        return result.Trim();
    }
}
