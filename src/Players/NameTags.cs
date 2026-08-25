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
/// RUTBE OYUNCUNUN KENDI DILINDE uretiliyor. Ad tek bir ag degiskeni, yani
/// okuyana gore degistirilemiyor -- bir dil secmek zorundayiz. Secim,
/// oyuncunun kendi dili: Turk oyuncu "Onbasi", Rus oyuncu "Ефрейтор" tasiyor.
/// Herkesi sunucu diline sabitlemek, oyuncunun kendi rutbesini kendi
/// ekraninda yabanci bir dilde gormesi demekti.
/// </summary>
public sealed class NameTags(Chat chat)
{
    private const string AfkTag = "[AFK]";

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
        // Oyuncunun kendi dilinde: adin tasidigi rutbe onun rutbesi.
        string rank = chat.Text(player.Controller, RankLadder.KeyForPoints(player.Points));

        string badge = player.RankPosition is { } position
            ? $"[{rank} #{position}]"
            : $"[{rank}]";

        // Rutbe ADIN ONUNDE. Kill feed adi soldan kirpiyor; sonda duran bir
        // rutbe uzun adlarda hic gorunmuyordu.
        return player.IsAfk
            ? $"{AfkTag}{badge} {player.BaseName}"
            : $"{badge} {player.BaseName}";
    }

    /// <summary>
    /// Susleri butun oyunculardan kaldirir.
    ///
    /// Eklenti bosaltilirken cagriliyor. ASIL KORUMA BU: susleme adin icinde
    /// durdugu icin, eklenti suslenmis adlarin uzerine yeniden yuklenirse ham
    /// ad artik hicbir yerde yazili degil ve metinden geri cikarmak tahmine
    /// dayaniyor. Cikarken temizlemek, o tahmini hic gerekmez kiliyor.
    /// </summary>
    public void RestoreAll(IEnumerable<ArenaPlayer> players)
    {
        foreach (var player in players)
        {
            if (!player.IsValid || player.BaseName.Length == 0)
                continue;

            player.Controller.PlayerName = player.BaseName;
            player.AppliedName = "";
            Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_iszPlayerName");
        }
    }

    /// <summary>
    /// Suslenmis bir addan ham adi cikarir.
    ///
    /// YEDEK YOL. Normalde <see cref="RestoreAll"/> cikista temizliyor ve bu
    /// hic gerekmiyor; burasi eklentinin duzgun bosaltilmadigi durumlar icin.
    ///
    /// Idempotent olmasi sart: suslenmis, suslenmemis ve iki kez suslenmis
    /// adlarla cagrilabiliyor, hepsinde ayni sonucu vermeli. Aksi halde her
    /// yuklemede ad bir kat daha uzardi.
    ///
    /// BASTAKI KOSELI PARANTEZLERI ATIYOR. Adi "[EU] Nick" olan bir oyuncu bu
    /// yedek yola duserse etiketini kaybeder -- kabul edilen risk, cunku
    /// alternatif rutbenin ust uste birikmesi ve adin buyumesi.
    /// </summary>
    public static string Strip(string name)
    {
        string result = name.Trim();

        while (result.StartsWith('[') && result.IndexOf(']') > 0)
            result = result[(result.IndexOf(']') + 1)..].TrimStart();

        return result.Trim();
    }
}
