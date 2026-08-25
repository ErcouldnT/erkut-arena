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

    [JsonPropertyName("warmup")]
    public WarmupOptions Warmup { get; set; } = new();

    [JsonPropertyName("rounds")]
    public RoundOptions Rounds { get; set; } = new();

    [JsonPropertyName("scoring")]
    public ScoringOptions Scoring { get; set; } = new();

    [JsonPropertyName("names")]
    public NameOptions Names { get; set; } = new();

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

public sealed class WarmupOptions
{
    /// <summary>
    /// Warmup yonetimi acik mi.
    ///
    /// Kapaliyken eklenti warmup convar'larina (mp_warmup_start,
    /// mp_warmup_pausetimer, mp_warmuptime) hic dokunmaz; warmup tamamen
    /// sunucunun kendi ayarlarina kalir. Sonsuz warmup ve bes dakikalik
    /// geri sayim da devre disi kalir.
    ///
    /// Ayri bir anahtar olmasinin sebebi teshis: warmup yonetimi oyunun
    /// zamanlayicisini disaridan degistiren tek parca, dolayisiyla bir donma
    /// sikayetinde ilk elenmesi gereken supheli o. Tek satirlik bir ayarla
    /// kapatip olcebilmek, kodu her seferinde yeniden derlemekten hizli.
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Warmup'in bitip macin baslamasi icin gereken en az oyuncu sayisi.
    ///
    /// Altinda kalindiginda warmup SONSUZ olur: tek basina baglanan oyuncu
    /// kendi kendine round oynamak yerine arenada isinmaya devam eder ve
    /// ladder anlamsiz bir sekilde ilerlemez.
    /// </summary>
    [JsonPropertyName("minimum-players")]
    public int MinimumPlayers { get; set; } = 2;

    /// <summary>
    /// Yeterli oyuncu toplandiginda calisan geri sayimin uzunlugu (saniye).
    /// Sayac bitince mac basliyor.
    /// </summary>
    [JsonPropertyName("countdown-seconds")]
    public int CountdownSeconds { get; set; } = 300;

    /// <summary>
    /// Warmup durumu degismeden once oyuncu sayisinin kac saniye sabit
    /// kalmasi gerektigi.
    ///
    /// Sifir yapmak, sayimdaki anlik dalgalanmalarin warmup'i yeniden
    /// baslatmasina yol aciyor -- ve her yeniden baslatma butun oyunculari
    /// dogus noktasina cekiyor.
    /// </summary>
    [JsonPropertyName("switch-delay-seconds")]
    public int SwitchDelaySeconds { get; set; } = 10;
}

public sealed class RoundOptions
{
    /// <summary>
    /// Bir roundda tum arenalar AYNI turu mu oynasin.
    ///
    /// Acik olmasi agirliklarin gorunur olmasini sagliyor: kapaliyken her arena
    /// kendi zarini atiyor ve 16 arenanin her turlu round turunu ayni anda
    /// gostermesi, sunucu genelinde "hep rastgele" hissi veriyor -- agirliklar
    /// dogru calissa bile. Acikken tufek roundu tum sunucuda ayni anda geliyor
    /// ve ust uste tekrarlayabiliyor.
    ///
    /// Tercihi bu turu kapatmis oyuncularin oldugu arena kendi kesisiminden
    /// secmeye devam ediyor -- sunucu geneli bir varsayilan, zorlama degil.
    /// </summary>
    [JsonPropertyName("server-wide")]
    public bool ServerWide { get; set; } = true;

    /// <summary>
    /// Round turlerinin secilme agirliklari. Anahtar, dil dosyasindaki
    /// "round." onekinden sonraki ad ("rifle", "pistol", ...).
    ///
    /// Buyuk deger daha sik demek. Toplam 100 olacak sekilde secildi, boylece
    /// degerler dogrudan yuzde olarak okunuyor. Listede olmayan bir tur
    /// kataloktaki varsayilan agirligini kullanir.
    /// </summary>
    [JsonPropertyName("weights")]
    public Dictionary<string, int> Weights { get; set; } = new()
    {
        ["rifle"] = 25,
        ["pistol"] = 10,
        ["deagle"] = 6,
        ["awp"] = 6,
        ["scout"] = 5,
        ["smg"] = 6,
        ["shotgun"] = 4,
        ["lmg"] = 2,
        ["knife"] = 4,
        ["grenade"] = 5,
        ["flashnade"] = 4,
        ["molotov"] = 4,
        ["blind"] = 4,
        ["silent"] = 4,
        ["zeus_smoke"] = 3,
        ["awp_noscope"] = 4,
        ["scout_noscope"] = 3,
        ["zeus"] = 1,
    };
}

public sealed class NameOptions
{
    /// <summary>
    /// Steam Web API anahtari. Bos ise Steam sorgusu kapali.
    ///
    /// Yalnizca ham adin son care olarak sorulmasi icin kullaniliyor; eklenti
    /// anahtarsiz da calisiyor. Anahtar https://steamcommunity.com/dev/apikey
    /// adresinden alinabiliyor.
    /// </summary>
    [JsonPropertyName("steam-api-key")]
    public string SteamApiKey { get; set; } = "";
}

public sealed class ScoringOptions
{
    /// <summary>
    /// Ayni basamaktan gelen birini yenmek -- ya da gecmisin bilinmedigi ilk
    /// round.
    /// </summary>
    [JsonPropertyName("win")]
    public int Win { get; set; } = 3;

    /// <summary>
    /// Daha UST arenadan dusmus birini yenmek. Zor is, cok puan.
    /// </summary>
    [JsonPropertyName("win-against-higher")]
    public int WinAgainstHigher { get; set; } = 5;

    /// <summary>
    /// Daha alt arenadan cikmis birini yenmek: beklenen sonuc, az puan.
    /// </summary>
    [JsonPropertyName("win-against-lower")]
    public int WinAgainstLower { get; set; } = 2;

    /// <summary>Kac galibiyette bir seri odulu verilecegi. 0 = kapali.</summary>
    [JsonPropertyName("streak-length")]
    public int StreakLength { get; set; } = 3;

    [JsonPropertyName("streak-bonus")]
    public int StreakBonus { get; set; } = 2;
}

public sealed class MatchOptions
{
    /// <summary>
    /// Bir oyuncu bu skora ulasinca mac biter. 0 = kapali.
    /// CS2'de bunu yapan hazir bir convar yok, eklenti kontrol ediyor.
    /// </summary>
    [JsonPropertyName("score-limit")]
    public int ScoreLimit { get; set; } = 0;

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

    /// <summary>
    /// Hizli silah komutlarina eklenecek ek adlar: round adi -> takma adlar.
    ///
    /// Komutun kendi adi kataloktan geliyor (!rifle, !pistol); buradakiler
    /// onun yaninda calisan Turkce karsiliklari. Ayri tutulmalari, katalona
    /// yeni bir tur eklendiginde komudun ceviri beklemeden var olmasini
    /// sagliyor.
    /// </summary>
    [JsonPropertyName("gun-aliases")]
    public Dictionary<string, string[]> GunAliases { get; set; } = new()
    {
        ["rifle"] = ["tufek"],
        ["pistol"] = ["tabanca"],
        ["smg"] = ["hafif"],
        ["shotgun"] = ["pompali"],
        ["lmg"] = ["agir"],
    };
}
