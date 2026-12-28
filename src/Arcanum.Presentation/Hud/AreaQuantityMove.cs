using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Hud;

/// <summary>The move the quantity window asks about, or a stack's move that needs no question: a take from a looted holder (<see cref="Holder"/>, never asked), a give to it (<see cref="GiveTo"/>) or a drop on the hero's tile.</summary>
public sealed record AreaQuantityMove(string Item, string Name, string? Holder, SessionItemKind Kind, int Units)
{
    /// <summary>The question is the lift of an ammunition stack onto the game cursor (the map drop, QW1): the count accepted is the units to throw.</summary>
    public bool ToCursor { get; init; }

    /// <summary>The holder of the loot window the hero gives the stack to; null for every other question.</summary>
    public string? GiveTo { get; init; }

    /// <summary>The question is a barter's (QW1: both directions ask): true the hero sells the stack to the merchant, false it buys it; null for every other question.</summary>
    public bool? BarterSell { get; init; }

    /// <summary>The ammunition type of a barter's stack (the pane's icon), null for the other questions.</summary>
    public int? AmmoType { get; init; }

    /// <summary>The question is a bet's: the stack on the bet box, with <see cref="BarterSell"/> false; null for every other question.</summary>
    public AreaBarterStake? Bet { get; init; }
}
