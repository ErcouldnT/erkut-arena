using ErkutArena.Config;
using ErkutArena.Data;
using ErkutArena.Players;

namespace ErkutArena.Stats;

/// <summary>Bir oyuncunun henuz yazilmamis istatistikleri.</summary>
internal sealed class PendingStats
{
    public int Kills;
    public int Deaths;
    public int RoundsWon;
    public int RoundsLost;
    public int BestPlacement = int.MaxValue;
    public int Points;

    public bool IsEmpty =>
        Kills == 0 && Deaths == 0 && RoundsWon == 0 && RoundsLost == 0
        && Points == 0 && BestPlacement == int.MaxValue;
}

/// <summary>
/// Kill, olum ve round sonuclarini toplar.
///
/// Iki tasarim karari var.
///
/// BOT MACLARI SAYILMAZ (varsayilan). Botlara karsi biriken skor leaderboard'u
/// olcusuz sisirir ve siralamayi "kim daha cok bot vurdu" tablosuna cevirir.
/// Filtre kill icin cift tarafli: hem vuranin hem vurulanin gercek oyuncu
/// olmasi gerekiyor. Bot tarafindan oldurulmek de olum sayilmiyor -- aksi
/// halde bota karsi oynamak istatistigi bozardi.
///
/// YAZMA TAMPONLANIR. Her kill'de veritabanina gitmek, yogun bir sunucuda
/// saniyede onlarca yazma demek. Degisiklikler bellekte birikiyor ve round
/// sonunda tek seferde yaziliyor. Sunucu cokerse son roundun verisi kaybolur;
/// bu, oyun dongusunun icine senkron I/O koymaktan iyi bir takas.
/// </summary>
public sealed class StatsTracker(StatsOptions options, ArenaDatabase? database)
{
    private readonly Dictionary<ulong, PendingStats> _pending = [];

    public bool Enabled => options.Enabled && database is { IsReady: true };

    /// <summary>
    /// Bir olumu kaydeder.
    /// </summary>
    /// <param name="attacker">Olduren. Intihar/dusme icin null olabilir.</param>
    /// <param name="victim">Olen.</param>
    public void RecordDeath(ArenaPlayer? attacker, ArenaPlayer victim)
    {
        if (!Enabled)
            return;

        // Saldiran YOKSA bu bir bot maci degil, dunya olumudur: dusme,
        // bogulma, harita hasari. Onceki surum null saldirani bot sayip
        // olumu hic kaydetmiyordu, yani kendini oldurmenin sicilde hicbir
        // izi kalmiyordu -- ve "kendini oldurme kill sayilmaz ama olum
        // sayilir" diyen alttaki kod hicbir zaman calismiyordu.
        bool involvesBot = victim.IsBot || (attacker is not null && attacker.IsBot);
        if (involvesBot && !options.CountBotFights)
            return;

        // Kendini oldurme kill sayilmaz ama olum sayilir.
        if (attacker is not null
            && !ReferenceEquals(attacker, victim)
            && attacker.SteamId is { } killerId)
        {
            Get(killerId.SteamId64).Kills++;
        }

        if (victim.SteamId is { } victimId)
            Get(victimId.SteamId64).Deaths++;
    }

    /// <summary>
    /// Round sonucunu kaydeder.
    /// </summary>
    /// <param name="winner">Kazanan. Berabere/rakipsiz durumda null.</param>
    /// <param name="loser">Kaybeden. Berabere/rakipsiz durumda null.</param>
    public void RecordRound(ArenaPlayer? winner, ArenaPlayer? loser)
    {
        if (!Enabled)
            return;

        // Bota karsi kazanilan round da sayilmaz: ladder'da yukselmeye devam
        // eder ama kalici istatistige girmez.
        bool involvesBot = winner is null || loser is null || winner.IsBot || loser.IsBot;
        if (involvesBot && !options.CountBotFights)
            return;

        if (winner?.SteamId is { } winnerId)
        {
            var s = Get(winnerId.SteamId64);
            s.RoundsWon++;
            if (winner.Placement is { } p)
                s.BestPlacement = Math.Min(s.BestPlacement, p);
        }

        if (loser?.SteamId is { } loserId)
            Get(loserId.SteamId64).RoundsLost++;
    }

    /// <summary>
    /// Kalici puan ekler.
    ///
    /// Ayri bir metot: puan round sonucundan degil, sonucun BAGLAMINDAN
    /// hesaplaniyor (kimi yendigi, serisi). Hesabi burada tekrarlamak yerine
    /// cagiran taraftan hazir aliyoruz -- kural tek yerde, <see cref="Arena.Scoring"/>.
    /// </summary>
    public void RecordPoints(ArenaPlayer player, int points)
    {
        if (!Enabled || points == 0 || player.SteamId is not { } id)
            return;

        Get(id.SteamId64).Points += points;
    }

    /// <summary>
    /// Birikenleri veritabanina yazar ve tamponu bosaltir.
    /// Oyun thread'ini bloke etmemek icin cagrisi beklenmiyor.
    /// </summary>
    public void Flush()
    {
        if (!Enabled || _pending.Count == 0)
            return;

        var snapshot = _pending
            .Where(kv => !kv.Value.IsEmpty)
            .ToArray();

        _pending.Clear();

        if (snapshot.Length == 0)
            return;

        _ = Task.Run(async () =>
        {
            foreach (var (steamId, stats) in snapshot)
            {
                await database!.AddStatsAsync(
                    steamId,
                    stats.Kills,
                    stats.Deaths,
                    stats.RoundsWon,
                    stats.RoundsLost,
                    stats.BestPlacement == int.MaxValue ? null : stats.BestPlacement,
                    stats.Points);
            }
        });
    }

    private PendingStats Get(ulong steamId)
    {
        if (!_pending.TryGetValue(steamId, out var stats))
        {
            stats = new PendingStats();
            _pending[steamId] = stats;
        }

        return stats;
    }
}
