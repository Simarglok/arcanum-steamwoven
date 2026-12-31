using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// The creatures of the shown window's own rows whose saved lights are out because the creature is not here (<see cref="AreaObjectTargets.CreatureLightOut"/>, ledger R6816-1 and R6816-2). Only the creatures that have a light are asked,
/// and only when what decides who stands was written (<see cref="GameSessionOwner.ObjectStandingStamp"/>). The same set is returned while its content is unchanged, so a holder of it can compare the reference.
/// </summary>
public sealed class AreaDarkCreatures
{
    private static readonly IReadOnlySet<AreaObjectKey> None = System.Collections.Frozen.FrozenSet<AreaObjectKey>.Empty;
    private (WeakReference<AreaObjectTargets> Targets, WeakReference<GameSessionOwner> Session, SessionObjectStandingStamp Stamp, bool SavedOffShines)? _read;
    private IReadOnlySet<AreaObjectKey> _keys = None;

    /// <summary>The owners of <paramref name="lights"/> (<see cref="AreaLocalLighting.CritterLights"/> of the map <paramref name="targets"/> is of) that give no light now.</summary>
    public IReadOnlySet<AreaObjectKey> Of(GameSessionOwner? session, AreaObjectTargets? targets, IReadOnlyList<ObjectLight> lights, bool savedOffShines)
    {
        ArgumentNullException.ThrowIfNull(lights);
        if (session is null || targets is null || lights.Count == 0) { _read = null; return _keys = None; }
        var stamp = session.ObjectStandingStamp;
        if (_read is { } read && read.Stamp == stamp && read.SavedOffShines == savedOffShines && read.Targets.TryGetTarget(out var known) && ReferenceEquals(known, targets)
            && read.Session.TryGetTarget(out var of) && ReferenceEquals(of, session)) return _keys;
        _read = (new(targets), new(session), stamp, savedOffShines);
        HashSet<AreaObjectKey>? dark = null;
        foreach (var light in lights)
            if (targets.CreatureLightOut(session, light.Object, savedOffShines) == true) (dark ??= []).Add(light.Object);
        if (dark is null ? _keys.Count != 0 : !dark.SetEquals(_keys)) _keys = dark ?? None;
        return _keys;
    }
}
