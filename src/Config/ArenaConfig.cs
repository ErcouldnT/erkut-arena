using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;

namespace ErkutArena.Config;

/// <summary>
/// Eklentinin tum ayarlari. CounterStrikeSharp bu sinifi
/// configs/plugins/ErkutArena/ErkutArena.json olarak yazip okuyor.
/// </summary>
public sealed class ArenaConfig : BasePluginConfig
{
    [JsonPropertyName("database")]
    public DatabaseOptions Database { get; set; } = new();

    [JsonPropertyName("ladder")]
    public LadderOptions Ladder { get; set; } = new();

    [JsonPropertyName("stats")]
    public StatsOptions Stats { get; set; } = new();

    [JsonPropertyName("bots")]
    public BotOptions Bots { get; set; } = new();

    [JsonPropertyName("match")]
    public MatchOptions Match { get; set; } = new();

    [JsonPropertyName("commands")]
    public CommandOptions Commands { get; set; } = new();
}

public sealed class DatabaseOptions
{
    /// <summary>
    /// Veritabani opsiyonel. Kapaliyken arena ve ladder bellekte calismaya
    /// devam eder; sadece kalicilik ve leaderboard devre disi kalir.
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Oyun sunucusu network_mode:host uzerinde kostugu icin veritabani
    /// konteynerinin compose servis adini cozemez; MariaDB portu host'un
    /// loopback'ine baglanmis durumda ve buradan oraya baglaniyoruz.
    /// </summary>
    [JsonPropertyName("host")]
    public string Host { get; set; } = "127.0.0.1";

    [JsonPropertyName("port")]
    public uint Port { get; set; } = 3306;

    [JsonPropertyName("name")]
    public string Name { get; set; } = "erkutarena";

    [JsonPropertyName("user")]
    public string User { get; set; } = "erkutarena";

    [JsonPropertyName("password")]
    public string Password { get; set; } = "";

    /// <summary>Tablo adlarinin onune eklenir; ayni veritabanini paylasmak icin.</summary>
    [JsonPropertyName("table-prefix")]
    public string TablePrefix { get; set; } = "ea_";
}

public sealed class LadderOptions
{
    /// <summary>
    /// Oyuncu ayrildiginda arena sirasi kaydedilsin ve donunce geri verilsin mi.
    /// </summary>
    [JsonPropertyName("persist-placement")]
    public bool PersistPlacement { get; set; } = true;

    /// <summary>
    /// Kaydedilen sira bu kadar dakika sonra gecersiz sayilir. Bir hafta once
    /// 1. arenada olan birinin bugun dogrudan tepeye donmesi, aradaki herkesi
    /// haksiz yere asagi iter -- sira taze oldugu surece anlamli.
    /// </summary>
    [JsonPropertyName("placement-ttl-minutes")]
    public int PlacementTtlMinutes { get; set; } = 120;

    /// <summary>
    /// Rakipsiz kalan oyuncu (arenada tek basina) galip sayilsin mi.
    /// Varsayilan kapali: acikken bos sunucudaki tek oyuncu her round bedava
    /// yukseliyor ve ladder anlamini yitiriyor.
    /// </summary>
    [JsonPropertyName("count-walkover-as-win")]
    public bool CountWalkoverAsWin { get; set; } = false;

    /// <summary>
    /// Berabere biten roundda iki oyuncu da dususe gecsin mi. Kapaliyken
    /// ikisi de yerinde kalir.
    /// </summary>
    [JsonPropertyName("demote-both-on-tie")]
    public bool DemoteBothOnTie { get; set; } = false;
}

public sealed class StatsOptions
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Botlara karsi alinan kill/death ve galibiyetler istatistige yazilsin mi.
    /// Varsayilan kapali: bot maclari leaderboard'u sisiriyor.
    /// </summary>
    [JsonPropertyName("count-bot-fights")]
    public bool CountBotFights { get; set; } = false;

    /// <summary>Leaderboard'da gosterilecek oyuncu sayisi.</summary>
    [JsonPropertyName("leaderboard-size")]
    public int LeaderboardSize { get; set; } = 10;
}

public sealed class BotOptions
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>0=kolay 1=normal 2=zor 3=uzman.</summary>
    [JsonPropertyName("difficulty")]
    public int Difficulty { get; set; } = 3;

    /// <summary>
    /// Warmup sirasinda bot yerlestirme mantigi calissin mi. Varsayilan kapali:
    /// warmup'ta oyuncular surekli yeniden doguyor ve her dogusta bot kotasini
    /// yeniden hesaplamak sunucuyu kilitliyor.
    /// </summary>
    [JsonPropertyName("manage-during-warmup")]
    public bool ManageDuringWarmup { get; set; } = false;
}

public sealed class MatchOptions
{
    /// <summary>
    /// Bir oyuncu bu skora ulasinca mac biter. 0 = kapali.
    /// CS2'de bunu yapan hazir bir convar yok, eklenti kontrol ediyor.
    /// </summary>
    [JsonPropertyName("score-limit")]
    public int ScoreLimit { get; set; } = 100;

    /// <summary>
    /// Mac bitince ne olacagi. "restart" ayni haritayi yeniden baslatir.
    /// DIKKAT: mp_match_end_restart ve mp_match_end_changelevel'in ikisi birden
    /// 0 olursa CS2 kalici "game over" durumunda takiliyor.
    /// </summary>
    [JsonPropertyName("on-score-limit")]
    public string OnScoreLimit { get; set; } = "restart";
}

public sealed class CommandOptions
{
    [JsonPropertyName("guns")]
    public string[] Guns { get; set; } = ["guns", "gunpref", "silah"];

    [JsonPropertyName("rounds")]
    public string[] Rounds { get; set; } = ["rounds", "roundpref", "round"];

    [JsonPropertyName("queue")]
    public string[] Queue { get; set; } = ["queue", "sira"];

    [JsonPropertyName("afk")]
    public string[] Afk { get; set; } = ["afk"];

    [JsonPropertyName("top")]
    public string[] Top { get; set; } = ["top", "leaderboard", "siralama"];

    [JsonPropertyName("stats")]
    public string[] Stats { get; set; } = ["stats", "rank", "istatistik"];
}
