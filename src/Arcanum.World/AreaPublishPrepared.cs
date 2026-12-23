using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;

namespace Arcanum.World;

/// <summary>ARC-RENDER-3458: a plan's body commands by the object they draw, and the snapshot's visuals by key.</summary>
public sealed class AreaBodyLookups
{
    private AreaBodyLookups(ILookup<AreaObjectKey, AreaDrawCommand> commands, Dictionary<AreaObjectKey, AreaDrawCommand> bodies, Dictionary<AreaVisualKey, AreaVisualRecord> visuals)
        => (Commands, Bodies, Visuals) = (commands, bodies, visuals);

    /// <summary>Every command that draws an object, in plan order.</summary>
    public ILookup<AreaObjectKey, AreaDrawCommand> Commands { get; }

    /// <summary>The first command of each drawn object.</summary>
    public Dictionary<AreaObjectKey, AreaDrawCommand> Bodies { get; }

    public Dictionary<AreaVisualKey, AreaVisualRecord> Visuals { get; }

    public static AreaBodyLookups Build(AreaScenePlan plan, IEnumerable<AreaVisualRecord> visuals)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(visuals);
        var commands = plan.Commands.Where(command => command.Identity is not null).ToLookup(command => command.Identity!.Value);
        return new(commands, commands.ToDictionary(group => group.Key, group => group.First()), visuals.ToDictionary(visual => visual.Key));
    }
}

/// <summary>
/// ARC-RENDER-3458: what the publication of a loaded map derives from the load alone (no session, no Godot), made on the load worker so the main thread's frame of a window swap only
/// takes it over: the body lookups of the frame overlay, the dialog speakers, the inventory seed, the doors and windows, and the transfers' tables. It travels with the load result
/// (<see cref="TerrainLoadResult.Prepared"/>) and is held by nothing else after the publication, so it cannot keep a retired generation alive. The inventory map and the portals become
/// the published scene's own mutable state, so each is handed out once; a second publication of the same load reads its own.
/// </summary>
public sealed class AreaPublishPrepared
{
    private readonly AreaSnapshot _snapshot;
    private AreaInventoryMapBuild? _inventory;
    private AreaPortals? _portals;

    private AreaPublishPrepared(AreaSnapshot snapshot, AreaBodyLookups bodies, IReadOnlyList<AreaSpeaker> speakers, AreaInventoryMapBuild? inventory, AreaPortals portals, AreaMapTransferTables? transfers)
        => (_snapshot, Bodies, Speakers, _inventory, _portals, Transfers) = (snapshot, bodies, speakers, inventory, portals, transfers);

    public AreaBodyLookups Bodies { get; }

    /// <summary>The map's dialog NPCs (<see cref="AreaConversationHost.FindSpeakers"/>).</summary>
    public IReadOnlyList<AreaSpeaker> Speakers { get; }

    /// <summary>The transfers' tables, or null when the load has no transitions.</summary>
    public AreaMapTransferTables? Transfers { get; }

    /// <summary>Whether this was made from the load of <paramref name="snapshot"/> (a window move re-spawns the plan and keeps the snapshot).</summary>
    public bool Of(AreaSnapshot snapshot) => ReferenceEquals(_snapshot, snapshot);

    /// <summary>The inventory seed, once; null when it was taken or the load has no step evidence.</summary>
    public AreaInventoryMapBuild? TakeInventory() { var taken = _inventory; _inventory = null; return taken; }

    /// <summary>The doors and windows, once; null when they were taken.</summary>
    public AreaPortals? TakePortals() { var taken = _portals; _portals = null; return taken; }

    /// <summary>Makes the parts of <paramref name="result"/> on the calling thread, or null for a load without an area.</summary>
    public static AreaPublishPrepared? Build(TerrainLoadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Area is { } area ? Build(area.Snapshot, area.Plan, result.AreaStepSnapshot, result.MapTransitions, result.MapTemplateScripts) : null;
    }

    /// <summary>The parts from the load's pieces.</summary>
    public static AreaPublishPrepared Build(AreaSnapshot snapshot, AreaScenePlan plan, AreaStepSnapshot? steps, MapTransitionSet? transitions, IEnumerable<MapPlacedScript>? templateScripts)
    {
        ArgumentNullException.ThrowIfNull(snapshot); ArgumentNullException.ThrowIfNull(plan);
        return new(snapshot, AreaBodyLookups.Build(plan, snapshot.Visuals), AreaConversationHost.FindSpeakers(snapshot),
            steps is null ? null : AreaInventoryMap.Build(snapshot, steps), AreaPortals.From(snapshot, plan),
            transitions is null ? null : AreaMapTransferTables.Build(snapshot, transitions, templateScripts));
    }

    /// <summary><see cref="Build"/>, or null when the load's data refuses it: the publication then makes each part itself and fails where, and as, it did before.</summary>
    public static AreaPublishPrepared? TryBuild(TerrainLoadResult result)
    {
        try { return Build(result); }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or KeyNotFoundException or OverflowException) { return null; }
    }
}
