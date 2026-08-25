using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using ErkutArena.Config;
using ErkutArena.Localization;
using ErkutArena.Players;
using ErkutArena.Rounds;

namespace ErkutArena.Commands;

/// <summary>
/// Round basina hizli silah komutlari: <c>!rifle m4a1</c>, <c>!pistol usp</c>.
///
/// Menu (<see cref="PreferencesMenu"/>) duruyor ama tek basina yetmiyor.
/// Sohbet menusu her silah icin bir satir basiyor; tabanca roundunda on
/// secenek var, yani oyuncu sohbeti dolduran bir listeyi okuyup numara
/// tuslamak zorunda. Ne istedigini bilen biri icin bu, tek satir yazmaktan
/// cok daha yavas -- ve oyunun ortasinda yapiliyor.
///
/// Komut adlari kataloktan geliyor: secim sunulan her round turu icin
/// (<see cref="RoundType.HasChoices"/>) kendi adiyla bir komut aciliyor.
/// Elle yazilmis bir listeye gore avantaji, katalona yeni bir tur eklendiginde
/// komudun kendiliginden var olmasi -- ve hicbir zaman var olmayan bir round
/// icin komut acilmamasi.
///
/// ESLESTIRME BAGISLAYICI. Oyuncu "m4a1" yaziyor ama enum degeri "M4A1S";
/// "usp" yaziyor ama deger "USPS". Tam esitlik arayan bir eslestirme burada
/// surekli "silah bulunamadi" derdi ve komut menudan daha sinir bozucu olurdu.
/// Sirayla tam ad, on ek ve icerme deneniyor; birden fazla silah eslesirse
/// (m4 -> M4A1S, M4A4) secim oyuncuya birakiliyor.
/// </summary>
public sealed class QuickGunCommands(
    BasePlugin plugin,
    CommandOptions options,
    Chat chat,
    PlayerRegistry players,
    Action<ArenaPlayer> onChanged)
{
    public void Register()
    {
        foreach (var round in RoundCatalog.All.Where(r => r.HasChoices))
        {
            var names = new List<string> { round.Name };

            if (options.GunAliases.TryGetValue(round.Name, out var aliases))
                names.AddRange(aliases);

            foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
                plugin.AddCommand($"css_{name}", $"Erkut's Arena — {round.Name}",
                    (controller, info) => Handle(round, controller, info));
        }
    }

    private void Handle(RoundType round, CCSPlayerController? controller, CommandInfo info)
    {
        if (controller is null || !controller.IsValid || controller.IsBot)
        {
            chat.Send(controller, "common.player_only");
            return;
        }

        if (players.Find(controller) is not { } player)
            return;

        string roundName = chat.Text(controller, round.TranslationKey);
        string choices = string.Join(", ", round.Choices.Select(WeaponNames.Of));
        string query = info.ArgString.Trim();

        // Argumansiz cagri bir hata degil, bir soru: "bu roundda ne var ve
        // benim tercihim ne?" Komutun kendisi kesfedilebilir olmali, yoksa
        // oyuncu silah adlarini bilmek icin yine menuyu acmak zorunda kalir.
        if (query.Length == 0)
        {
            chat.Send(controller, "guns.quick.list", roundName, choices);
            chat.Send(controller, "guns.quick.current", CurrentChoice(controller, player, round));
            return;
        }

        if (IsRandomWord(query))
        {
            player.WeaponPreferences.Remove(round.Id);
            onChanged(player);
            chat.Send(controller, "guns.quick.cleared", roundName);
            return;
        }

        var matches = Match(round.Choices, query);

        if (matches.Count == 0)
        {
            chat.Send(controller, "guns.quick.unknown", query, choices);
            return;
        }

        if (matches.Count > 1)
        {
            chat.Send(controller, "guns.quick.ambiguous", query,
                string.Join(", ", matches.Select(WeaponNames.Of)));
            return;
        }

        player.WeaponPreferences[round.Id] = WeaponNames.ToStored(matches[0]);
        onChanged(player);

        // Tercih BIR SONRAKI rounddan itibaren gecerli: silah round basinda bir
        // kez seciliyor ve oyuncunun elindekini oyunun ortasinda degistirmek
        // devam eden kavgayi bozar. Mesaj bunu soyluyor ki oyuncu komudun
        // calismadigini dusunmesin.
        chat.Send(controller, "guns.quick.set", roundName, WeaponNames.Of(matches[0]));
    }

    private string CurrentChoice(CCSPlayerController controller, ArenaPlayer player, RoundType round) =>
        player.WeaponPreferences.TryGetValue(round.Id, out string? preferred)
            ? WeaponNames.OfStored(preferred)
            : chat.Text(controller, "guns.quick.random");

    /// <summary>Tercihi silip rastgeleye donmek icin kabul edilen kelimeler.</summary>
    private static bool IsRandomWord(string query) =>
        query.Equals("random", StringComparison.OrdinalIgnoreCase)
        || query.Equals("rastgele", StringComparison.OrdinalIgnoreCase)
        || query.Equals("sifirla", StringComparison.OrdinalIgnoreCase)
        || query.Equals("reset", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Yaziyi silah adlariyla eslestirir.
    ///
    /// Sira onemli: tam ad her zaman kazanir. Yalnizca on ek/icerme kullanmak
    /// gercek bir sorunu doguruyor -- "mp5" yazan biri MP5SD'yi kastediyor,
    /// ama "p2" yazan birinin P250 mi P2000 mi istedigi belli degil. Once tam
    /// eslesmeye bakmak, kisa adi baska bir silahin on eki olan silahlarin
    /// erisilmez kalmasini onluyor.
    /// </summary>
    private static List<CsItem> Match(IReadOnlyList<CsItem> choices, string query)
    {
        string wanted = Normalise(query);
        if (wanted.Length == 0)
            return [];

        // Eslestirme GOSTERILEN ada gore, enum adina gore degil. Enum adi
        // yaniltici: M4A4'un enum adi "M4A1", yani enum adina bakan bir
        // eslestirmede "m4a4" yazan oyuncu hicbir sey bulamiyor, "m4a1"
        // yazan ise susturuculuyu degil digerini aliyor.
        var exact = choices.Where(c => Normalise(WeaponNames.Of(c)) == wanted).ToList();
        if (exact.Count > 0)
            return exact;

        var prefixed = choices
            .Where(c => Normalise(WeaponNames.Of(c)).StartsWith(wanted, StringComparison.Ordinal))
            .ToList();

        if (prefixed.Count > 0)
            return prefixed;

        return choices
            .Where(c => Normalise(WeaponNames.Of(c)).Contains(wanted, StringComparison.Ordinal))
            .ToList();
    }

    /// <summary>
    /// Karsilastirma icin sadeleştirir: kucuk harf, yalnizca harf ve rakam.
    /// Oyuncular "m4a1-s", "sawed off", "cz-75" gibi yaziyor; noktalama ve
    /// bosluk elenmezse bunlarin hicbiri eslesmiyor.
    /// </summary>
    private static string Normalise(string value) =>
        new([.. value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}
