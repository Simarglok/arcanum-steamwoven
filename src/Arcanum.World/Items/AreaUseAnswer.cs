using Arcanum.Session;

namespace Arcanum.World;

/// <summary>How the use of a thing of the hero ended, as far as a player can tell the ends apart.</summary>
public enum AreaUseEnd
{
    /// <summary>The use did not run: something it needs is missing here, or the session refused it.</summary>
    NotUsed,
    NotYourTurn,
    /// <summary>The hero is dead or unconscious.</summary>
    HeroDown,
    NoActionPoints,
    /// <summary>A scroll above the hero's intelligence.</summary>
    TooHard,
    /// <summary>The use ran and did nothing: its script stopped it, its magic did not start, or the thing has no use.</summary>
    Nothing,
    Used,
    /// <summary>The use script ran and nothing else did: what it did only its own lines tell.</summary>
    Scripted,
    /// <summary>The use goes on with a choice of its target.</summary>
    Choosing,
    /// <summary>The use goes on with the reading: that opens a window, or the thing stays unread.</summary>
    Reading,
    SchematicLearned,
    SchematicKnown,
    /// <summary>A trap was set.</summary>
    TrapSet,
    /// <summary>The target takes no trap.</summary>
    TrapUnfit,
    /// <summary>A trap is on the tile already.</summary>
    TrapThere,
    /// <summary>A healing item was used; <see cref="AreaUseAnswer.Heal"/> holds what came of it.</summary>
    Healing,
}

/// <summary>What became of a thing given to the spell or the item that waits for one.</summary>
public enum AreaChoiceEnd
{
    /// <summary>It does not take such a thing.</summary>
    Unfit,
    /// <summary>The hero cannot act now, or the cast did not start.</summary>
    NotNow,
    /// <summary>The cast at the thing started; the choice may stay open for the next one.</summary>
    Cast,
}

/// <summary>What came of the use of a thing of the hero.</summary>
/// <param name="Name">The name it had before the use, which may have destroyed it.</param>
public sealed record AreaUseAnswer(string Name, AreaUseEnd End)
{
    /// <summary>The use took the thing.</summary>
    public bool Spent { get; init; }
    public SessionHealResult? Heal { get; init; }
    /// <summary>The healed one is another than the hero.</summary>
    public bool HealsAnother { get; init; }
    /// <summary>What the game says of a schematic, in the words of its own files; null when they are not read.</summary>
    public string? Said { get; init; }
}
