using Arcanum.Simulation.Movement;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// What a turn of a fight shows, as the marks of the fight are drawn from it: in the running game and in a scene made by hand. Cells are those of the chart the ground is drawn by. It knows no game, no style and no place on the screen.
/// What is null or empty is not shown.
/// </summary>
public sealed record PadFightPicture
{
    public PadFightReach? Reach { get; init; }
    public PadFightWay? Way { get; init; }
    public PadFightTarget? Target { get; init; }
    /// <summary>The one receiver of a spell.</summary>
    public PadFightSpell? Spell { get; init; }
    public PadFightArea? Area { get; init; }
    public PadFightLine? Line { get; init; }
    /// <summary>Who acts, and behind him who follows, as far as the hero sees them.</summary>
    public IReadOnlyList<PadFightTurn> Order { get; init; } = [];
    public PadFightPoints? Points { get; init; }
}

/// <summary>A cell the points reach.</summary>
/// <param name="Cost">The points the way there takes.</param>
/// <param name="BlowLeft">After it the points still pay for a blow.</param>
public readonly record struct PadFightCell(int Cost, bool BlowLeft);

/// <summary>The cells in reach, the hero's own among them.</summary>
public sealed record PadFightReach(CellCoord Hero, IReadOnlyDictionary<CellCoord, PadFightCell> Cells)
{
    public bool Equals(PadFightReach? other) => other is not null && (ReferenceEquals(Cells, other.Cells) && Hero == other.Hero
        || Hero == other.Hero && Cells.Count == other.Cells.Count && Cells.All(cell => other.Cells.TryGetValue(cell.Key, out var there) && there == cell.Value));
    public override int GetHashCode() => HashCode.Combine(Hero, Cells.Count);
}

/// <summary>The way of a planned order.</summary>
/// <param name="Cells">The hero's own cell and every one he steps on; only his own when there is no way.</param>
/// <param name="Paid">The index of the last cell the points pay for.</param>
/// <param name="Asked">The cell that was asked for and that the way does not end on; null when it does, or when no cell was asked for.</param>
public sealed record PadFightWay(IReadOnlyList<CellCoord> Cells, int Paid, CellCoord? Asked = null)
{
    /// <summary>The points end before the way does.</summary>
    public bool Short => Paid < Cells.Count - 1;

    public bool Equals(PadFightWay? other) => other is not null && Paid == other.Paid && Asked == other.Asked && Cells.SequenceEqual(other.Cells);
    public override int GetHashCode() => HashCode.Combine(Paid, Asked, Cells.Count);
}

/// <summary>What else is aimed at the target, so that its own style steps back.</summary>
public enum PadFightAside { None, Action, Area }

/// <summary>The creature or thing that is meant.</summary>
/// <param name="Name">What the scene knows it by.</param>
/// <param name="Foe">It is struck; else it is helped or used.</param>
/// <param name="Chance">The chance of the blow as it is told; empty where none is.</param>
public sealed record PadFightTarget(string Name, CellCoord Cell, bool Foe, string Chance = "")
{
    /// <summary>The part of the body the blow is aimed at; the plate tells it, the marks only show that it changed.</summary>
    public string Part { get; init; } = string.Empty;
    public PadFightAside Aside { get; init; }
}

/// <summary>A spell on one creature.</summary>
/// <param name="Name">What the scene knows the receiver by.</param>
/// <param name="From">The cell of the one who casts; the receiver's own when he means himself.</param>
/// <param name="Friend">It helps; else it harms.</param>
public sealed record PadFightSpell(string Name, CellCoord Cell, CellCoord From, bool Friend);

/// <summary>The area of a throw or a spell.</summary>
/// <param name="Cells">The cells the rule takes.</param>
/// <param name="Friends">The cells in it on which the hero's own people stand, himself included.</param>
public sealed record PadFightArea(CellCoord Middle, IReadOnlyList<CellCoord> Cells, IReadOnlyList<CellCoord> Friends)
{
    public bool Equals(PadFightArea? other) => other is not null && Middle == other.Middle && Cells.SequenceEqual(other.Cells) && Friends.SequenceEqual(other.Friends);
    public override int GetHashCode() => HashCode.Combine(Middle, Cells.Count, Friends.Count);
}

/// <summary>The line of a shot.</summary>
/// <param name="Obstacle">The first thing in its way with the cell it stands on; null when the line is free.</param>
public sealed record PadFightLine(CellCoord From, CellCoord To, (CellCoord Cell, string Name)? Obstacle = null);

/// <summary>One who has a turn.</summary>
/// <param name="Picture">The name of his picture (<see cref="PadFaces"/>); null: he has none.</param>
public sealed record PadFightTurn(string Name, bool Hero = false, bool Friend = false, string? Picture = null);

/// <summary>The hero's points.</summary>
/// <param name="Takes">What the planned order takes of them.</param>
public sealed record PadFightPoints(int Left, int Takes);
