using Arcanum.Data.Area;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The thing the player means in the turn, with what a press on it would do.</summary>
/// <param name="Key">The thing itself; for an attack the creature the blow is for, which is not the bed it sleeps in.</param>
/// <param name="Name">The name the hero's goal knows it by; null for an attack.</param>
/// <param name="Word">What the press is called, by its own answer.</param>
public readonly record struct PadTurnMeant(AreaObjectKey Key, (long X, long Y) Cell, ObjectPressAnswer Answer, string? Name, PadTargetWord Word);

/// <summary>What <see cref="PadTurnChoice"/> asks of the running game and orders there.</summary>
public interface IPadTurnWorld
{
    PadTurnMeant? Meant { get; }
    CellCoord Chart((long X, long Y) cell);
    void WalkTo(CellCoord cell, bool run);
    /// <summary>The press on the meant thing.</summary>
    void PressMeant();
}

/// <summary>
/// What the player chose for the hero's turn, the marker, the aimed part and the gait, and what A does by it. What is too far is ordered as an ordinary walk to the last cell the points pay for, so a wide aim costs no fatigue and no turn.
/// </summary>
public sealed class PadTurnChoice(IPadTurnWorld world)
{
    private const int Whole = 2;
    private int _part = Whole;

    /// <summary>The cell of the marker; null while it is with the hero or on a thing.</summary>
    public (long X, long Y)? Marker { get; set; }

    /// <summary>He walks to the marker; else he runs, as he always does up to a foe or a thing.</summary>
    public bool Walks { get; private set; }

    public HitLocation Part => PadTurnWords.Parts[_part];

    /// <summary>The part as the press on a foe takes it; null for the body as a whole.</summary>
    public HitLocation? Aimed => _part == Whole ? null : Part;

    /// <summary>The hero's own plan; null when nothing is meant or no plan can be made for it.</summary>
    public PadTurnPlan? True { get; private set; }

    /// <summary>What the player may see of it (<see cref="PadTurn.AsSeen"/>).</summary>
    public PadTurnPlan? Drawn { get; private set; }

    /// <summary>The cell A is told to go to when the whole way is too long; null when there is none. The hero gets as near to it as he can (<see cref="GoNearer"/>).</summary>
    public CellCoord? Nearer { get; private set; }

    /// <summary>The points the walk to <see cref="Nearer"/> takes.</summary>
    public int NearerTakes { get; private set; }

    public PadTargetWord Word { get; private set; }

    /// <summary>The press on the target loses no turn, and no fatigue on the way. What has no plan is not ordered: its way might be too long.</summary>
    public bool MayAct => True is { Order: PadTurnOrder.Act };

    public void Aim(int by) => _part = Math.Clamp(_part + by, 0, PadTurnWords.Parts.Count - 1);
    public void SwitchGait() => Walks = !Walks;

    /// <summary>Another map or game.</summary>
    public void Clear() => (Marker, _part, Walks, True, Drawn, Nearer, NearerTakes, Word) = (null, Whole, false, null, null, null, 0, default);

    /// <summary>Asks the plan anew. Nothing is done.</summary>
    public void Plan(PadTurn turn)
    {
        ArgumentNullException.ThrowIfNull(turn);
        (True, Drawn, Nearer, NearerTakes, Word) = (null, null, null, 0, default);
        var run = true;
        Func<PadTurn, PadTurnPlan?> ask;
        if (world.Meant is { } meant)
        {
            Word = meant.Word;
            ask = plans => !Word.Acts ? null : meant.Answer.Branch == ObjectPressBranch.Attack ? plans.Strike(meant.Key, Aimed, meant.Answer.Throws) : meant.Name is { } name ? plans.Use(name, meant.Answer.Goal) : null;
        }
        else if (Marker is { } marker)
        {
            run = !Walks;
            ask = plans => plans.Walk(world.Chart(marker), run);
        }
        else return;
        True = ask(turn);
        if (True is not { } plan) { if (Word.Acts) Word = new(PadTurnWords.NotNow, false); return; }
        Drawn = turn.AsSeen(plan, ask);
        if (Drawn.Order is not (PadTurnOrder.Act or PadTurnOrder.Walk) && turn.NearerAsSeen(Drawn.Way, run) is { } nearer) (Nearer, NearerTakes) = nearer;
        Word = PadTurnWords.Word(Drawn, Word, Nearer is not null, run);
    }

    /// <summary>A. When the world has changed since the player read the word, nothing is done and the new word shows. True when an order was given.</summary>
    public bool Press(PadTurn turn)
    {
        var read = Word;
        Plan(turn);
        if (!read.Acts || Word != read) return false;
        if (MayAct) { world.PressMeant(); return true; }
        var run = world.Meant is not null || !Walks;
        if (True!.Order != PadTurnOrder.Walk || Marker is not { } marker) return GoNearer(turn, Drawn!, run);
        world.WalkTo(world.Chart(marker), run);
        return true;
    }

    /// <summary>He walks along the way that was told, as near to its end as the points pay for: it is too long, or somebody unseen stands in it. False when he takes no step.</summary>
    public bool GoNearer(PadTurn turn, PadTurnPlan told, bool run = true)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(told);
        if (turn.Nearer(told.Way, run) is not { } cell) return false;
        world.WalkTo(cell, run);
        return true;
    }
}
