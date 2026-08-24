using CounterStrikeSharp.API;
using ErkutArena.Config;
using ErkutArena.Players;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Bots;

/// <summary>
/// Arenalarin dolu kalmasi icin bot sayisini ayarlar.
///
/// Kural tek cumle: GERCEK OYUNCU SAYISI TEKSE BIR BOT, CIFTSE HIC BOT.
/// Bos sunucuya ilk giren kisi de "tek" sayildigi icin karsisinda bot bulur;
/// ikinci gercek oyuncu gelince bot cekilir.
///
/// Bu sinifin varligi bir hata hikayesinden geliyor. Onceki kurulumda bot
/// mantigi her oyuncu dogusunda calisiyordu ve sonunda round'u sonlandiran bir
/// cagri vardi. Warmup sirasinda oyuncular surekli yeniden dogdugu icin sonuc
/// bir dongu oluyordu: dog -> round'u bitir -> dog. Kisa warmup'ta goze
/// carpmiyor, uzun warmup'ta sunucu yarim saniyelik donmalarla kilitleniyordu.
///
/// Buradaki tasarim o yuzden uc kurala dayaniyor:
///   1. Warmup sirasinda hicbir sey yapma (yapilandirilabilir).
///   2. bot_quota'yi yalnizca ISTENEN DEGER DEGISTIGINDE yaz -- her yazma
///      motorun bot ekleyip cikarmasina yol aciyor.
///   3. Round'u sonlandirma. Bot eksikligi bir sonraki round basinda kendi
///      kendine duzelir; roundu yarida kesmek tedaviden kotu.
/// </summary>
public sealed class BotManager(BotOptions options, ILogger logger)
{
    /// <summary>
    /// Son yazilan bot_quota. -1 = henuz yazilmadi.
    /// Ayni degeri tekrar yazmamak icin tutuluyor.
    /// </summary>
    private int _lastQuota = -1;

    /// <summary>Zorluk seviyesinin bu harita icin uygulanip uygulanmadigi.</summary>
    private bool _difficultyApplied;

    public void OnMapStart()
    {
        _lastQuota = -1;
        _difficultyApplied = false;
    }

    /// <summary>
    /// Bot sayisini gozden gecirir.
    /// </summary>
    /// <param name="players">Kayitli tum oyuncular (bot dahil).</param>
    /// <param name="inWarmup">Sunucu warmup'ta mi.</param>
    public void Reconcile(IReadOnlyCollection<ArenaPlayer> players, bool inWarmup)
    {
        if (!options.Enabled)
        {
            SetQuota(0);
            return;
        }

        if (inWarmup && !options.ManageDuringWarmup)
            return;

        EnsureDifficulty();

        // AFK oyuncu arenada yer tutmuyor, dolayisiyla esitlik hesabina da
        // girmemeli: AFK biri yuzunden bot cekmek karsisindakini rakipsiz
        // birakir.
        int active = players.Count(p => p.IsValid && !p.IsBot && !p.IsAfk);

        // Tek sayida oyuncu -> bir bot esitler. Bos sunucudaki ilk oyuncu da
        // bu kurala giriyor (1 tek sayidir), yani karsisinda rakip buluyor.
        int wanted = active % 2 == 1 ? 1 : 0;

        SetQuota(wanted);
    }

    private void SetQuota(int wanted)
    {
        if (wanted == _lastQuota)
            return;

        Server.ExecuteCommand($"bot_quota {wanted}");
        _lastQuota = wanted;

        logger.LogInformation("Bot kotasi: {0}", wanted);
    }

    /// <summary>
    /// Zorluk seviyesini uygular.
    ///
    /// CS2'de bot zorlugu botun DOGDUGU ANDA sabitleniyor; sonradan
    /// bot_difficulty degistirmek mevcut botu etkilemiyor. Bu yuzden deger,
    /// bot dogmadan once yazilmis olmali.
    ///
    /// Ayrica gamemode_casual.cfg gibi oyun modu configleri bu degeri
    /// sifirliyor, o yuzden harita basina bir kez yeniden yaziyoruz.
    /// </summary>
    private void EnsureDifficulty()
    {
        if (_difficultyApplied)
            return;

        int level = Math.Clamp(options.Difficulty, 0, 3);
        Server.ExecuteCommand($"bot_difficulty {level}");

        // bot_quota'nin ne anlama geldigini bu belirliyor:
        //   normal -> kota BOT sayisidir
        //   fill   -> kota TOPLAM oyuncu sayisidir (insan + bot)
        // Ayarlamayi atlamak sessiz bir hataya yol aciyor: fill modunda 1
        // insan varken "bot_quota 1" yazmak sifir bot demek, cunku kota zaten
        // dolu. Kota dogru yazilir, log dogru gorunur, bot gelmez.
        Server.ExecuteCommand("bot_quota_mode normal");

        // Bot isimlerinin onunde "BOT" etiketi disinda bir sey olmasin.
        Server.ExecuteCommand("bot_prefix \"\"");

        _difficultyApplied = true;
        logger.LogInformation("Bot zorlugu: {0}", level);
    }

    /// <summary>
    /// Mevcut botlari atar. Zorluk seviyesi degistiginde gerekiyor: eski
    /// botlar eski seviyeyle dogmus durumda ve guncellenmiyorlar.
    /// </summary>
    public void KickAll()
    {
        Server.ExecuteCommand("bot_kick");
        _lastQuota = -1;
    }
}
