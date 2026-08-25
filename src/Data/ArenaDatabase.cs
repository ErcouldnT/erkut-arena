using Dapper;
using ErkutArena.Config;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace ErkutArena.Data;

/// <summary>Leaderboard satiri.</summary>
public sealed record LeaderboardEntry(string Name, int Kills, int Deaths, int RoundsWon, int BestPlacement, int Points);

/// <summary>Bir oyuncunun istatistikleri.</summary>
public sealed record PlayerStats(int Kills, int Deaths, int RoundsWon, int RoundsLost, int BestPlacement, int Points);

/// <summary>Bir oyuncunun kalici kaydi.</summary>
public sealed record PlayerProfile(
    string? EnabledRounds,
    string? Weapons,
    int? SavedPlacement,
    string? SavedMap,
    DateTime? SavedAt,
    int? Points,
    string? Name);

/// <summary>
/// MariaDB erisimi.
///
/// Tasarim kurali: VERITABANI OYUNU DUSURMEZ. Her cagri kendi hatasini
/// yutuyor ve logluyor; baglanti kopsa bile arena calismaya devam eder,
/// sadece kalicilik ve leaderboard kaybolur. Oyun dongusunun ortasinda
/// atilan bir SQL istisnasi round'u yarida birakir -- bu takas kabul
/// edilemez.
///
/// Tum cagrilar asenkron ve oyun thread'inin disinda calisir.
/// </summary>
public sealed class ArenaDatabase(DatabaseOptions options, ILogger logger)
{
    private readonly string _prefix = options.TablePrefix;
    private bool _ready;

    public bool IsReady => _ready;

    private string ConnectionString => new MySqlConnectionStringBuilder
    {
        Server = options.Host,
        Port = options.Port,
        Database = options.Name,
        UserID = options.User,
        Password = options.Password,
        // Yerel loopback baglantisi; TLS el sikismasi gereksiz gecikme.
        SslMode = MySqlSslMode.None,
        ConnectionTimeout = 5,
    }.ConnectionString;

    private string T(string name) => $"`{_prefix}{name}`";

    /// <summary>
    /// Tablolari olusturur. Basarisiz olursa eklenti veritabanisiz devam eder.
    /// </summary>
    public async Task<bool> InitialiseAsync()
    {
        try
        {
            await using var db = new MySqlConnection(ConnectionString);
            await db.OpenAsync();

            await db.ExecuteAsync($"""
                CREATE TABLE IF NOT EXISTS {T("players")} (
                    steamid64   BIGINT UNSIGNED NOT NULL PRIMARY KEY,
                    name        VARCHAR(64)     NOT NULL DEFAULT '',
                    first_seen  TIMESTAMP       NOT NULL DEFAULT CURRENT_TIMESTAMP,
                    last_seen   TIMESTAMP       NOT NULL DEFAULT CURRENT_TIMESTAMP
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """);

            // Istatistikler yalnizca gercek oyunculara karsi olan maclardan
            // birikiyor; bot maclari hic yazilmiyor (bkz. StatsOptions).
            await db.ExecuteAsync($"""
                CREATE TABLE IF NOT EXISTS {T("stats")} (
                    steamid64       BIGINT UNSIGNED NOT NULL PRIMARY KEY,
                    kills           INT NOT NULL DEFAULT 0,
                    deaths          INT NOT NULL DEFAULT 0,
                    rounds_won      INT NOT NULL DEFAULT 0,
                    rounds_lost     INT NOT NULL DEFAULT 0,
                    best_placement  INT NOT NULL DEFAULT 999,
                    points          INT NOT NULL DEFAULT 0,
                    updated_at      TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP
                                    ON UPDATE CURRENT_TIMESTAMP
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """);

            // Tablo daha once olusturulmus kurulumlar icin. IF NOT EXISTS,
            // MariaDB 10.0'dan beri destekleniyor ve sutun zaten varsa
            // sessizce geciyor -- yani her acilista guvenle calisiyor.
            await db.ExecuteAsync($"""
                ALTER TABLE {T("stats")}
                ADD COLUMN IF NOT EXISTS points INT NOT NULL DEFAULT 0;
                """);

            await db.ExecuteAsync($"""
                CREATE TABLE IF NOT EXISTS {T("preferences")} (
                    steamid64       BIGINT UNSIGNED NOT NULL PRIMARY KEY,
                    enabled_rounds  VARCHAR(255) NOT NULL DEFAULT '',
                    weapons         TEXT NULL
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """);

            // Ladder kaydi harita adiyla birlikte tutuluyor: baska bir haritada
            // kazanilan sira bu haritada anlamsiz, arena sayisi bile farkli.
            await db.ExecuteAsync($"""
                CREATE TABLE IF NOT EXISTS {T("ladder")} (
                    steamid64   BIGINT UNSIGNED NOT NULL PRIMARY KEY,
                    map         VARCHAR(64) NOT NULL,
                    placement   INT NOT NULL,
                    saved_at    TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """);

            _ready = true;
            logger.LogInformation("Veritabani hazir ({0}@{1}:{2}).", options.Name, options.Host, options.Port);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(
                "Veritabanina baglanilamadi: {0}. Arena calismaya devam edecek, " +
                "ancak istatistik, tercih ve ladder kaydi tutulmayacak.", ex.Message);
            return false;
        }
    }

    public async Task<PlayerProfile?> LoadProfileAsync(ulong steamId, string map)
    {
        if (!_ready) return null;

        try
        {
            await using var db = new MySqlConnection(ConnectionString);
            return await db.QuerySingleOrDefaultAsync<PlayerProfile>($"""
                SELECT  p.enabled_rounds AS EnabledRounds,
                        p.weapons        AS Weapons,
                        l.placement      AS SavedPlacement,
                        l.map            AS SavedMap,
                        l.saved_at       AS SavedAt,
                        s.points         AS Points,
                        pl.name          AS Name
                FROM    (SELECT @sid AS steamid64) base
                LEFT JOIN {T("preferences")} p ON p.steamid64 = base.steamid64
                LEFT JOIN {T("ladder")}      l ON l.steamid64 = base.steamid64 AND l.map = @map
                LEFT JOIN {T("stats")}       s ON s.steamid64 = base.steamid64
                LEFT JOIN {T("players")}    pl ON pl.steamid64 = base.steamid64
                """, new { sid = steamId, map });
        }
        catch (Exception ex)
        {
            logger.LogWarning("Profil okunamadi ({0}): {1}", steamId, ex.Message);
            return null;
        }
    }

    public Task TouchPlayerAsync(ulong steamId, string name) => SafeExecute($"""
        INSERT INTO {T("players")} (steamid64, name)
        VALUES (@sid, @name)
        ON DUPLICATE KEY UPDATE name = @name, last_seen = CURRENT_TIMESTAMP
        """, new { sid = steamId, name });

    public Task SavePreferencesAsync(ulong steamId, string enabledRounds, string weapons) => SafeExecute($"""
        INSERT INTO {T("preferences")} (steamid64, enabled_rounds, weapons)
        VALUES (@sid, @rounds, @weapons)
        ON DUPLICATE KEY UPDATE enabled_rounds = @rounds, weapons = @weapons
        """, new { sid = steamId, rounds = enabledRounds, weapons });

    public Task SavePlacementAsync(ulong steamId, string map, int placement) => SafeExecute($"""
        INSERT INTO {T("ladder")} (steamid64, map, placement, saved_at)
        VALUES (@sid, @map, @placement, CURRENT_TIMESTAMP)
        ON DUPLICATE KEY UPDATE map = @map, placement = @placement, saved_at = CURRENT_TIMESTAMP
        """, new { sid = steamId, map, placement });

    /// <summary>
    /// Istatistikleri artirir. best_placement kucuk oldukca iyi (0 = 1. arena),
    /// bu yuzden LEAST ile guncelleniyor.
    /// </summary>
    public Task AddStatsAsync(ulong steamId, int kills, int deaths, int won, int lost, int? placement, int points) => SafeExecute($"""
        INSERT INTO {T("stats")} (steamid64, kills, deaths, rounds_won, rounds_lost, best_placement, points)
        VALUES (@sid, @kills, @deaths, @won, @lost, @placement, @points)
        ON DUPLICATE KEY UPDATE
            kills          = kills       + @kills,
            deaths         = deaths      + @deaths,
            rounds_won     = rounds_won  + @won,
            rounds_lost    = rounds_lost + @lost,
            best_placement = LEAST(best_placement, @placement),
            points         = points      + @points
        """, new { sid = steamId, kills, deaths, won, lost, placement = placement ?? 999, points });

    /// <summary>Tek bir oyuncunun istatistikleri. Hic kaydi yoksa null.</summary>
    public async Task<PlayerStats?> GetPlayerStatsAsync(ulong steamId)
    {
        if (!_ready) return null;

        try
        {
            await using var db = new MySqlConnection(ConnectionString);
            return await db.QuerySingleOrDefaultAsync<PlayerStats>($"""
                SELECT kills AS Kills, deaths AS Deaths,
                       rounds_won AS RoundsWon, rounds_lost AS RoundsLost,
                       best_placement AS BestPlacement, points AS Points
                FROM {T("stats")} WHERE steamid64 = @sid
                """, new { sid = steamId });
        }
        catch (Exception ex)
        {
            logger.LogWarning("Istatistik okunamadi ({0}): {1}", steamId, ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Verilen oyuncularin kalici siralamadaki yerleri (1 = birinci).
    ///
    /// TEK SORGU. Oyuncu basina sormak, dolu bir sunucuda her tazelemede
    /// onlarca gidis donus demek; hepsini tek seferde almak ayni bilgiyi bir
    /// sorguda veriyor.
    /// </summary>
    public async Task<Dictionary<ulong, int>> GetRankPositionsAsync(IReadOnlyCollection<ulong> steamIds)
    {
        if (!_ready || steamIds.Count == 0) return [];

        try
        {
            await using var db = new MySqlConnection(ConnectionString);
            var rows = await db.QueryAsync<(ulong SteamId, int Position)>($"""
                SELECT  s1.steamid64 AS SteamId,
                        1 + (SELECT COUNT(*) FROM {T("stats")} s2 WHERE s2.points > s1.points) AS Position
                FROM    {T("stats")} s1
                WHERE   s1.steamid64 IN @ids
                """, new { ids = steamIds });

            return rows.ToDictionary(r => r.SteamId, r => r.Position);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Siralama pozisyonlari okunamadi: {0}", ex.Message);
            return [];
        }
    }

    public async Task<List<LeaderboardEntry>> GetLeaderboardAsync(int limit)
    {
        if (!_ready) return [];

        try
        {
            await using var db = new MySqlConnection(ConnectionString);
            var rows = await db.QueryAsync<LeaderboardEntry>($"""
                SELECT  p.name           AS Name,
                        s.kills          AS Kills,
                        s.deaths         AS Deaths,
                        s.rounds_won     AS RoundsWon,
                        s.best_placement AS BestPlacement,
                        s.points         AS Points
                FROM    {T("stats")} s
                JOIN    {T("players")} p ON p.steamid64 = s.steamid64
                ORDER BY s.points DESC, s.rounds_won DESC, s.kills DESC
                LIMIT @limit
                """, new { limit });

            return [.. rows];
        }
        catch (Exception ex)
        {
            logger.LogWarning("Leaderboard okunamadi: {0}", ex.Message);
            return [];
        }
    }

    private async Task SafeExecute(string sql, object parameters)
    {
        if (!_ready) return;

        try
        {
            await using var db = new MySqlConnection(ConnectionString);
            await db.ExecuteAsync(sql, parameters);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Veritabani yazma hatasi: {0}", ex.Message);
        }
    }
}
