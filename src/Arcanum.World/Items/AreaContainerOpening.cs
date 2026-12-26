using Arcanum.Data.Area;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4417 (viewer rules S1): what a container open needs from a live side (the Godot viewer, the headless quest kit): the use-script host of the shown map, what a run's side effects
/// become (awards, floats, creations: the viewer's), the open art's frame count and the event world of a restock. The open itself is <see cref="AreaContainerOpening"/>, the same code on both sides.
/// </summary>
public interface IContainerOpeningLive
{
    /// <summary>The session of the moment, null while none is running.</summary>
    GameSessionOwner? Session { get; }

    /// <summary>The use-script host of the shown map, null while none is shown.</summary>
    AreaUseScriptHost? Use { get; }

    /// <summary>What a live side takes of a script run that prints nothing of its own.</summary>
    AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran);

    /// <summary>The frame count of the art a container of the shown map has now (what the open step reads).</summary>
    int ContainerFrameCount(AreaObjectRecord row);

    /// <summary>The event world a container's restock runs in.</summary>
    ISessionRestockWorld Events { get; }
}

/// <summary>
/// ARC-DEV-4417: the container's loot open as a click gives it (the viewer's <c>OpenContainer</c> and the quest kit's <c>OpenContainer</c> call this): the open attempt, the unlock script (SAP 3) and the use script
/// (SAP 1) through the shown map's use-script host with the PC as the triggerer, the frame count of the container's art. The rules are <see cref="AreaContainerLoot.Open"/> (original function 0x4AED80); this
/// only wires its two script callbacks to the host.
/// </summary>
public static class AreaContainerOpening
{
    /// <summary>The loot open of <paramref name="entity"/> (a standing container of <paramref name="map"/>'s seed) with the loot window's script callbacks.</summary>
    public static AreaContainerOpen Open(IContainerOpeningLive live, AreaInventoryMap map, AreaInventoryTarget target)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(target);
        if (live.Session is not { } session) return new(AreaContainerOpenOutcome.Unavailable, null, false, "no session");
        return AreaContainerLoot.Open(session, map, target.Entity, live.ContainerFrameCount(target.Row), live.Events, row => LootUseScript(live, row), row => UnlockScript(live, row));
    }

    /// <summary>The use script (point 1) of a loot open, a container's or a body's: the PC the triggerer; a teleport it asks for is refused (the run is then not applied).</summary>
    public static AreaScriptedUse LootUseScript(IContainerOpeningLive live, AreaObjectRecord row) =>
        live.Use is { } host && live.Session is { } session
            ? live.Awarded(host, host.Run(row, session.Rules.Scripts, _ => "a loot window's use script does not teleport here"))
            : new(AreaScriptedUseOutcome.ContentUnavailable, null, [], null, "no use-script host");

    /// <summary>The container's unlock script (SAP 3) the open attempt runs before its lock test (0x4AED80 → 0x441980 point 3), the PC the opener.</summary>
    public static AreaScriptedUse UnlockScript(IContainerOpeningLive live, AreaObjectRecord row) =>
        live.Use is { } host && live.Session is { } session
            ? live.Awarded(host, host.RunUnlock(AreaUseScriptHost.EntityId(row), host.Pc, session.Rules.Scripts))
            : new(AreaScriptedUseOutcome.ContentUnavailable, null, [], null, "no use-script host");
}
