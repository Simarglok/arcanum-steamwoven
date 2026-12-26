using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>
/// What runs now: the game, the map on screen, the way it is shown, the hero's walker and the rules. A part of the client reads it here and keeps none of
/// it: a load puts another game and another map into the same scene. Only <see cref="TerrainViewerApp"/> sets it (the rule <c>scene-write</c> of
/// docs/architecture/code-structure.md), each member at the place of the load or the reset where it has to change.
/// </summary>
internal sealed class ViewerScene
{
    /// <summary>The running game; null while no map with a game is shown.</summary>
    public GameSessionOwner? Session { get; internal set; }

    /// <summary>The map on screen; null between two maps and in the diagnostic modes.</summary>
    public AreaLoadResult? Area { get; internal set; }

    /// <summary>The name of the map on screen; null for the Crash Site and its cave.</summary>
    public string? MapName { get; internal set; }

    /// <summary>What the viewer shows; null while nothing is published.</summary>
    public TerrainViewerMode? Mode { get; internal set; }

    /// <summary>The hero's walker, with the walk session of the map on screen.</summary>
    public required DiagnosticGridActor Actor { get; set; }

    /// <summary>What the items of the hero's starting kit are.</summary>
    public HeroKitTables Kit { get; } = new();

    /// <summary>The way between the Crash Site and its cave, which knows on which of the two the hero is; null on every other map.</summary>
    internal AreaTransitionCoordinator? CavePair { get; set; }

    /// <summary>The number of the map the hero is on. Throws while no map is shown.</summary>
    public int CurrentMap => CavePair?.CurrentMap ?? Area!.Snapshot.RuntimeMap;

    /// <summary>The rules the player chose, with the options, for the running game and the next one.</summary>
    public required GameRules ChosenRules { get; set; }

    /// <summary>The mode of the rules the player chose.</summary>
    public RuleMode RuleMode => ChosenRules.Mode;

    /// <summary>The rules in force: those of the running game, else those the player chose.</summary>
    public GameRules ActiveRules => Session?.Rules ?? ChosenRules;
}
