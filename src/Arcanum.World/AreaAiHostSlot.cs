using Arcanum.Session;

namespace Arcanum.World;

/// <summary>What a shown map's standing AI host needs now (<see cref="AreaAiHostSlot.Decide"/>).</summary>
public enum AreaAiHostStep
{
    /// <summary>No host serves this session, map and party: retire the standing one and build.</summary>
    Build,
    /// <summary>The host stands but the shown window is another area: give it the new window's scene (<see cref="AreaAiHost.Rebind"/>).</summary>
    Rebind,
    /// <summary>The host stands over the shown area.</summary>
    Keep
}

/// <summary>What a host is built for (ARC-COMBAT-4135: not the companion group's list; a join or a leave there is <see cref="AreaAiHost.Regroup"/>). A map shown as windows carries no area (a window move keeps the host, ARC-DEV-119); a whole map is built again when its area is.</summary>
public readonly record struct AreaAiHostStamp(GameSessionOwner Session, int Map, AreaLoadResult? Area)
{
    public static AreaAiHostStamp Of(GameSessionOwner session, int map, AreaLoadResult area) =>
        new(session, map, area.Snapshot.Window is not null ? null : area);
}

/// <summary>
/// ARC-DEV-4446 (viewer rules S2c): the standing AI host of a shown map and the rule of its life across window moves (ARC-DEV-119, MIG9 S5c), kept out of the viewer so the viewer and the headless quest kit
/// decide alike: built once per session, map and party, rebound once per window move, kept through the unbinding a window move's publication runs when the session is the host's. It only holds the host and the
/// counts; retiring a host (and what goes with it) stays the caller's.
/// </summary>
public sealed class AreaAiHostSlot
{
    public AreaAiHost? Host { get; private set; }

    /// <summary>The stamp the standing host was built for; null asks for a new build.</summary>
    public AreaAiHostStamp? Stamp { get; set; }

    /// <summary>The area the host's scene was built over.</summary>
    public AreaLoadResult? Area { get; private set; }

    /// <summary>How many hosts were built and how often a window move rebound the standing one (observations; a caller may reset them).</summary>
    public int Builds { get; set; }

    public int Rebinds { get; set; }

    public AreaAiHostStep Decide(AreaAiHostStamp now, AreaLoadResult area) =>
        Host is null || !Equals(Stamp, now) ? AreaAiHostStep.Build : ReferenceEquals(Area, area) ? AreaAiHostStep.Keep : AreaAiHostStep.Rebind;

    public void Built(AreaAiHost host, AreaAiHostStamp stamp, AreaLoadResult area)
    {
        Host = host; Stamp = stamp; Area = area; Builds++;
    }

    public void Rebound(AreaAiScene scene, AreaLoadResult area)
    {
        using (PerfProbe.Span("ai.rebind")) (Host ?? throw new InvalidOperationException("AREA_AI_HOST_NOT_BUILT")).Rebind(scene);
        Area = area; Rebinds++;
    }

    /// <summary>Forgets the host, the area and the stamp: the stamp holds its session (and a whole map its area), so a stamp left over a replaced session keeps that generation alive (ARC-DEV-4729).</summary>
    public void Drop()
    {
        Host = null; Area = null; Stamp = null;
    }

    /// <summary>Whether the unbinding of the shown scene keeps the host: only a window move's publication, and only for the session the host runs over (the publish
    /// unbinds twice, the second time after the teardown cleared the shown session, so no shown session keeps it too).</summary>
    public bool SurvivesUnbind(bool windowMove, GameSessionOwner? shown) => windowMove && Host is { } host && (shown is null || ReferenceEquals(host.Session, shown));
}
