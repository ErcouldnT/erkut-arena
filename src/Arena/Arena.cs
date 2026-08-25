using ErkutArena.Players;
using ErkutArena.Rounds;

namespace ErkutArena.Arena;

/// <summary>Bir roundun nasil bittigi.</summary>
public enum ArenaOutcome
{
    /// <summary>Arena bostu.</summary>
    Empty,

    /// <summary>Tek oyuncu vardi, rakip yoktu.</summary>
    Walkover,

    /// <summary>Iki oyuncu da hayatta kaldi ya da ikisi de oldu.</summary>
    Tie,

    /// <summary>Bir taraf kazandi.</summary>
    Decided,
}

public sealed record ArenaResult(ArenaOutcome Outcome, ArenaPlayer? Winner, ArenaPlayer? Loser);

/// <summary>
/// Tek bir arena: iki dogus noktasi, iki oyuncu, bir round turu.
///
/// Arena'nin kendi hafizasi yok -- her round <see cref="Assign"/> ile yeniden
/// dolduruluyor. Siralamayi <see cref="ArenaLadder"/> yonetiyor; buradaki
/// <see cref="Index"/> sadece "kacinci arena" bilgisi.
/// </summary>
public sealed class Arena(int index, SpawnPair spawns)
{
    public int Index { get; } = index;

    /// <summary>Oyuncuya gosterilen numara (1'den baslar).</summary>
    public int DisplayNumber => Index + 1;

    public SpawnPair Spawns { get; } = spawns;

    public ArenaPlayer? SideA { get; private set; }
    public ArenaPlayer? SideB { get; private set; }

    public RoundType? RoundType { get; private set; }

    /// <summary>
    /// Bu arenanin son round sonucu.
    ///
    /// Sonuc round BITERKEN yakalanip burada saklaniyor, siralama kurulurken
    /// okunuyor. Ikisini ayirmak sart: siralama round basinda kuruluyor ve o
    /// anda motor pawn'lari coktan sifirlamis oluyor, yani "kim hayatta kaldi"
    /// sorusunun cevabi artik yok. Ilk surumde sonuc round basinda
    /// hesaplaniyordu ve neredeyse her round berabere cikiyordu.
    /// </summary>
    public ArenaResult LastResult { get; private set; } = new(ArenaOutcome.Empty, null, null);

    public bool IsEmpty => SideA is null && SideB is null;

    /// <summary>Bu arenada hala sonucu bekleyen bir kavga var mi.</summary>
    ///
    /// Round'u ne zaman bitirecegimizi bu belirliyor. Tek oyuncusu olan arena
    /// KAVGA SAYILMIYOR: rakipsiz oyuncu hicbir zaman olmuyor, dolayisiyla
    /// sonuc uretmiyor, ve onu beklemek round'u round suresinin sonuna kadar
    /// uzatiyor -- herkes bitmis kavgalarin ardindan bos bekliyor.
    public bool IsFighting =>
        SideA is { IsValid: true } && SideB is { IsValid: true }
        && LastResult.Outcome == ArenaOutcome.Empty;

    /// <summary>Bu arenada gecerli en az bir oyuncu var mi.</summary>
    public bool HasPlayers => SideA is { IsValid: true } || SideB is { IsValid: true };

    public IEnumerable<ArenaPlayer> Players
    {
        get
        {
            if (SideA is not null) yield return SideA;
            if (SideB is not null) yield return SideB;
        }
    }

    public void Clear()
    {
        SideA = null;
        SideB = null;
        RoundType = null;
        LastResult = new ArenaResult(ArenaOutcome.Empty, null, null);
    }

    /// <summary>
    /// Bu arenada bir olum oldugunu bildirir ve sonucu belirler.
    ///
    /// Sonuc round sonu olayindan DEGIL, olum olayindan turetiliyor.
    /// EventRoundEnd bu kurulumda hic tetiklenmedi -- coklu arenada round tek
    /// bir olumle bitmiyor ve motorun round sonu kavrami arenalarla
    /// ortusmuyor. Olum olayi ise her zaman geliyor.
    ///
    /// Bu ayni zamanda daha dogru: her arena kendi kavgasi bitince kendi
    /// sonucunu aliyor, komsu arenalarin ne yaptigindan bagimsiz.
    /// </summary>
    public void MarkDeath(ArenaPlayer victim)
    {
        // Ilk olum belirleyici. Sonrakiler (round icinde yeniden dogup tekrar
        // olme) sonucu degistirmemeli, yoksa son olen kaybeden sayilir.
        if (LastResult.Outcome != ArenaOutcome.Empty)
            return;

        ArenaPlayer? winner =
            ReferenceEquals(victim, SideA) ? SideB :
            ReferenceEquals(victim, SideB) ? SideA : null;

        LastResult = winner is null
            ? new ArenaResult(ArenaOutcome.Tie, SideA, SideB)
            : new ArenaResult(ArenaOutcome.Decided, winner, victim);
    }

    /// <summary>
    /// Round basinda, hic olum kaydedilmemis arenalar icin sonucu tamamlar.
    /// Kimse olmediyse berabere ya da rakipsiz demektir.
    /// </summary>
    public ArenaResult FinaliseResult()
    {
        if (LastResult.Outcome == ArenaOutcome.Empty)
            LastResult = Resolve();

        return LastResult;
    }

    public void Assign(ArenaPlayer? a, ArenaPlayer? b, RoundType roundType)
    {
        SideA = a;
        SideB = b;
        RoundType = roundType;

        // Gecmis basamak, yenisi yazilmadan once saklaniyor: puanlama "kimden
        // geldigine" bakiyor ve iki oyuncu atandiktan sonra ayni basamakta
        // oluyor.
        if (a is not null) { a.PreviousPlacement = a.Placement; a.Placement = Index; }
        if (b is not null) { b.PreviousPlacement = b.Placement; b.Placement = Index; }
    }

    /// <summary>
    /// Anlik durumdan sonucu hesaplar.
    ///
    /// Olcut hayatta kalmak, kill sayisi degil: 1v1'de ayakta kalan kazanir.
    /// Ikisi de ayakta ya da ikisi de olu ise berabere.
    /// </summary>
    public ArenaResult Resolve()
    {
        var a = SideA is { IsValid: true } ? SideA : null;
        var b = SideB is { IsValid: true } ? SideB : null;

        if (a is null && b is null)
            return new ArenaResult(ArenaOutcome.Empty, null, null);

        if (a is null || b is null)
            return new ArenaResult(ArenaOutcome.Walkover, a ?? b, null);

        bool aAlive = a.Controller.PawnIsAlive;
        bool bAlive = b.Controller.PawnIsAlive;

        // Berabere sonucunda Winner/Loser alanlari "iki katilimci" anlamina
        // geliyor. Bos birakmak, siralama kurulurken bu oyuncularin izini
        // kaybettiriyordu: berabere biten arenadaki herkes kuyruktan dusuyor
        // ve hicbir arenaya atanmiyordu.
        if (aAlive == bAlive)
            return new ArenaResult(ArenaOutcome.Tie, a, b);

        return aAlive
            ? new ArenaResult(ArenaOutcome.Decided, a, b)
            : new ArenaResult(ArenaOutcome.Decided, b, a);
    }
}
