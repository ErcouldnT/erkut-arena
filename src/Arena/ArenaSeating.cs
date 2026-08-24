using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Utils;
using ErkutArena.Players;
using ErkutArena.Rounds;

namespace ErkutArena.Arena;

/// <summary>
/// Oyuncuyu arenasina oturtur: takim, konum, teçhizat, skor tablosu.
///
/// Ayri bir bilesen olmasinin sebebi, bu islerin HEPSININ birlikte yapilmasi
/// gerekmesi. Ilk surumde yalnizca isinlama vardi ve mod hic calismadi: iki
/// oyuncu ayni arenada karsi karsiya geliyor, ates ediyor, hicbir sey olmuyordu.
/// Sebep takim atamasinin eksikligiydi -- CS2'de ayni takimdaki oyuncular
/// birbirine hasar veremez. Isinlama tek basina yeterli gorunuyor ama degil.
/// </summary>
public sealed class ArenaSeating(BasePlugin plugin)
{
    /// <summary>
    /// Bir arenanin iki tarafini yerine oturtur.
    /// A tarafi terorist, B tarafi karsi-terorist olur.
    /// </summary>
    public void Seat(Arena arena)
    {
        Seat(arena, arena.SideA, CsTeam.Terrorist, isSideA: true);
        Seat(arena, arena.SideB, CsTeam.CounterTerrorist, isSideA: false);
    }

    private void Seat(Arena arena, ArenaPlayer? player, CsTeam team, bool isSideA)
    {
        if (player is null || !player.IsValid)
            return;

        AssignTeam(player, team);
        UpdateScoreboard(player, arena);

        // Olu oyuncuyu yeniden dogur. Coklu arenada round tek bir olumle
        // bitmiyor -- 16 arena ayni anda oynuyor -- yani erken olen oyuncu
        // butun arenalar bitene kadar olu bekler. Bir saniyelik gecikme,
        // motorun takim degisimini islemesine zaman taniyor; hemen cagirmak
        // sessizce basarisiz oluyor.
        plugin.AddTimer(1.0f, () =>
        {
            if (player.IsValid
                && !player.Controller.PawnIsAlive
                && player.Controller.Team > CsTeam.Spectator
                && !player.IsAfk)
            {
                player.Controller.Respawn();
            }
        });
    }

    /// <summary>
    /// Takimi atar.
    ///
    /// SwitchTeam ve ChangeTeam farkli isler yapiyor: SwitchTeam oyunun
    /// icindeki bir oyuncuyu karsi tarafa gecirir, ChangeTeam ise izleyiciden
    /// oyuna sokar. Yanlisini kullanmak sessizce etkisiz kaliyor.
    /// </summary>
    private static void AssignTeam(ArenaPlayer player, CsTeam team)
    {
        if (player.Controller.Team == team)
            return;

        if (player.Controller.Team > CsTeam.Spectator)
            player.Controller.SwitchTeam(team);
        else
            player.Controller.ChangeTeam(team);
    }

    /// <summary>
    /// Skor tablosunu ve klan etiketini gunceller.
    ///
    /// Klan etiketi arena numarasini tasiyor: skor tablosunda kimin hangi
    /// arenada oldugu boylece gorunuyor. Coklu arenada bu tek ipucu -- aksi
    /// halde 32 kisilik listede kimin nerede oldugu anlasilmaz.
    /// </summary>
    private static void UpdateScoreboard(ArenaPlayer player, Arena arena)
    {
        player.Controller.Score = player.Score;
        Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_iScore");

        string tag = $"A{arena.DisplayNumber}";
        if (player.Controller.Clan != tag)
        {
            player.Controller.Clan = tag;
            Utilities.SetStateChanged(player.Controller, "CCSPlayerController", "m_szClan");
        }
    }

    /// <summary>
    /// Dogan oyuncuyu arenasina isinlar ve silahlarini verir.
    ///
    /// Dogus olayindan bir kare sonra cagrilmali: motor dogus islemini
    /// bitirmeden isinlamak ve silah vermek gorunurde basarili olup etkisiz
    /// kaliyor.
    /// </summary>
    public static void PlaceAndEquip(ArenaPlayer player, Arena arena)
    {
        if (!player.IsValid || !player.Controller.PawnIsAlive)
            return;

        bool isSideA = ReferenceEquals(arena.SideA, player);

        var pos = isSideA ? arena.Spawns.SideA : arena.Spawns.SideB;
        var ang = isSideA ? arena.Spawns.AngleA : arena.Spawns.AngleB;

        player.Controller.PlayerPawn.Value?.Teleport(pos, ang, new Vector(0, 0, 0));

        if (!player.IsBot)
            Console.WriteLine($"[ErkutArena] TECHIZAT {player.Name}: arena {arena.DisplayNumber}, tur {arena.RoundType?.TranslationKey ?? "yok"}");

        GiveLoadout(player, arena.RoundType);
    }

    /// <summary>
    /// Round turunun silahlarini verir.
    ///
    /// Oyuncunun !guns tercihi varsayilanin yerine gecer. Tercih dogrulaniyor:
    /// katalog degisip bir silah listeden cikarsa eski kayit hala veritabaninda
    /// duruyor olabilir ve gecersiz bir silah vermeye calismak sessiz bir
    /// bosluga yol acar -- oyuncu silahsiz doguyor ve sebebini bilmiyor.
    ///
    /// Secimin hangi yuvaya gittigi round turune bagli: tufek roundunda ana
    /// silahi, tabanca roundunda yan silahi degistirir. Ayrimi "bu roundun
    /// varsayilan ana silahi var mi" sorusu belirliyor.
    /// </summary>
    private static void GiveLoadout(ArenaPlayer player, RoundType? roundType)
    {
        if (roundType is null)
            return;

        var pawn = player.Controller.PlayerPawn.Value;
        if (pawn is null)
            return;

        player.Controller.RemoveWeapons();
        player.Controller.GiveNamedItem(CsItem.Knife);

        CsItem? chosen = ResolveChoice(player, roundType);

        CsItem? primary = roundType.Primary is null ? null : chosen ?? roundType.Primary;
        CsItem? secondary = roundType.Primary is null ? chosen ?? roundType.Secondary : roundType.Secondary;

        if (primary is { } p)
            player.Controller.GiveNamedItem(p);

        if (secondary is { } s)
            player.Controller.GiveNamedItem(s);

        pawn.ArmorValue = roundType.Armor ? 100 : 0;

        // Kask ayri bir alan: zirhli ama kasksiz roundlar kafadan tek vurusla
        // biter, bu bazi round turleri icin istenen bir sey.
        if (pawn.ItemServices is not null)
            new CCSPlayer_ItemServices(pawn.ItemServices.Handle).HasHelmet = roundType.Helmet;
    }

    private static CsItem? ResolveChoice(ArenaPlayer player, RoundType roundType)
    {
        if (!player.WeaponPreferences.TryGetValue(roundType.Id, out string? preferred))
            return null;

        if (!Enum.TryParse(preferred, ignoreCase: true, out CsItem item))
            return null;

        return roundType.Choices.Contains(item) ? item : null;
    }
}
