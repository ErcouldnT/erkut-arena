using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using ErkutArena.Arena;
using ErkutArena.Config;
using ErkutArena.Data;
using ErkutArena.Localization;
using ErkutArena.Players;

namespace ErkutArena.Commands;

/// <summary>
/// Sohbet komutlari.
///
/// Komut adlari yapilandirmadan geliyor ve her komutun birden fazla adi
/// olabiliyor (Ingilizce + Turkce). CounterStrikeSharp "css_top" seklinde
/// kaydedilen komutlari sohbetteki "!top" ile eslestiriyor.
///
/// Bu sinif eklentinin kendisini degil, ihtiyac duydugu birkac parcayi
/// aliyor -- boylece komutlarin ne kadar erisimi oldugu imzadan okunabiliyor.
/// </summary>
public sealed class ArenaCommands(
    BasePlugin plugin,
    CommandOptions options,
    Chat chat,
    PlayerRegistry players,
    ArenaDatabase? database,
    StatsOptions statsOptions,
    Func<ArenaPlayer, int?> queuePositionOf,
    Func<ArenaPlayer, int?> arenaNumberOf,
    PreferencesMenu menus,
    AfkService afk)
{
    public void Register()
    {
        Add(options.Queue, OnQueue);
        Add(options.Afk, OnAfk);
        Add(options.Top, OnTop);
        Add(options.Stats, OnStats);
        Add(options.Rounds, OnRounds);
        Add(options.Guns, OnGuns);
    }

    private void OnRounds(CCSPlayerController? controller, CommandInfo info)
    {
        var player = Require(controller);
        if (player is not null)
            menus.ShowRounds(player);
    }

    private void OnGuns(CCSPlayerController? controller, CommandInfo info)
    {
        var player = Require(controller);
        if (player is not null)
            menus.ShowGuns(player);
    }

    private void Add(IEnumerable<string> names, CommandInfo.CommandCallback handler)
    {
        foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            plugin.AddCommand($"css_{name}", "Erkut's Arena", handler);
    }

    // ---- komutlar --------------------------------------------------------

    private void OnQueue(CCSPlayerController? controller, CommandInfo info)
    {
        var player = Require(controller);
        if (player is null) return;

        // Once arena, sonra kuyruk. Ters sirada bakmak oynayan oyuncuya
        // "sirada degilsin" diyip susuyordu: teknik olarak dogru ama soruyu
        // soran kisi nerede oldugunu ogrenmek istiyor.
        if (arenaNumberOf(player) is { } arena)
        {
            chat.Send(controller, "queue.playing", arena);
            return;
        }

        if (queuePositionOf(player) is { } pos)
        {
            chat.Send(controller, "queue.position", pos + 1);
            return;
        }

        chat.Send(controller, player.IsAfk ? "queue.afk" : "queue.not_queued");
    }

    private void OnAfk(CCSPlayerController? controller, CommandInfo info)
    {
        var player = Require(controller);
        if (player is null) return;

        // Bayragi cevirmek yetmiyor; oyuncunun izleyiciye alinmasi ve geri
        // donerken kuyruga eklenmesi de bu gecisin parcasi. Ikisini burada
        // tekrarlamak yerine tek sahibine birakiyoruz.
        afk.Toggle(player);
    }

    private void OnTop(CCSPlayerController? controller, CommandInfo info)
    {
        var player = Require(controller);
        if (player is null) return;

        if (database is not { IsReady: true } || !statsOptions.Enabled)
        {
            chat.Send(controller, "common.no_database");
            return;
        }

        int limit = Math.Clamp(statsOptions.LeaderboardSize, 1, 25);

        // Veritabani cagrisi oyun thread'inde beklenmez; sonuc geldiginde
        // NextFrame ile geri donuluyor.
        _ = Task.Run(async () =>
        {
            var rows = await database.GetLeaderboardAsync(limit);

            CounterStrikeSharp.API.Server.NextFrame(() =>
            {
                if (controller is null || !controller.IsValid)
                    return;

                if (rows.Count == 0)
                {
                    chat.Send(controller, "top.empty");
                    return;
                }

                chat.Send(controller, "top.header", rows.Count);

                for (int i = 0; i < rows.Count; i++)
                {
                    string rank = chat.Text(controller, RankLadder.KeyForPoints(rows[i].Points));
                    chat.Send(controller, "top.line",
                        i + 1, rows[i].Name, rows[i].Points, rank, rows[i].RoundsWon);
                }
            });
        });
    }

    private void OnStats(CCSPlayerController? controller, CommandInfo info)
    {
        var player = Require(controller);
        if (player is null) return;

        if (!statsOptions.Enabled)
        {
            chat.Send(controller, "stats.disabled");
            return;
        }

        if (database is not { IsReady: true } || player.SteamId is not { } steamId)
        {
            chat.Send(controller, "common.no_database");
            return;
        }

        ulong id = steamId.SteamId64;

        _ = Task.Run(async () =>
        {
            var row = await database.GetPlayerStatsAsync(id);

            CounterStrikeSharp.API.Server.NextFrame(() =>
            {
                if (controller is null || !controller.IsValid)
                    return;

                if (row is null)
                {
                    chat.Send(controller, "stats.none");
                    return;
                }

                // best_placement 0 tabanli saklaniyor (0 = 1. arena), gosterirken
                // 1 ekliyoruz. Hic oynamamis oyuncuda 999 duruyor.
                string best = row.BestPlacement >= 999 ? "-" : (row.BestPlacement + 1).ToString();
                string rank = chat.Text(controller, RankLadder.KeyForPoints(row.Points));

                chat.Send(controller, "stats.rank", rank, row.Points);

                // Bir sonraki rutbeye kalan: rutbe sistemi ancak hedef
                // gorunurse motive ediyor.
                if (RankLadder.NextThreshold(row.Points) is { } next)
                    chat.Send(controller, "stats.next", next - row.Points, next);

                chat.Send(controller, "stats.line", row.Kills, row.Deaths, row.RoundsWon, best);
            });
        });
    }

    /// <summary>
    /// Komutu calistiranin gercek bir oyuncu oldugunu dogrular.
    /// Konsoldan calistirilan komutlarda controller null geliyor.
    /// </summary>
    private ArenaPlayer? Require(CCSPlayerController? controller)
    {
        if (controller is null || !controller.IsValid || controller.IsBot)
        {
            chat.Send(controller, "common.player_only");
            return null;
        }

        return players.Find(controller);
    }
}
