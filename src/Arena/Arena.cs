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

    public bool IsEmpty => SideA is null && SideB is null;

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
    }

    public void Assign(ArenaPlayer? a, ArenaPlayer? b, RoundType roundType)
    {
        SideA = a;
        SideB = b;
        RoundType = roundType;

        if (a is not null) a.Placement = Index;
        if (b is not null) b.Placement = Index;
    }

    /// <summary>
    /// Round bittiginde sonucu belirler.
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

        if (aAlive == bAlive)
            return new ArenaResult(ArenaOutcome.Tie, null, null);

        return aAlive
            ? new ArenaResult(ArenaOutcome.Decided, a, b)
            : new ArenaResult(ArenaOutcome.Decided, b, a);
    }
}
