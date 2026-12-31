using System.Reflection;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The leak guards of the smoke stages and the self-test. They look through every object the viewer owns (OwnedObjectWalk, which lists
// what it does not look into), so a map, AI scene or session held by a class the viewer's state has moved to is seen as well as one in a field of the viewer.
public partial class ViewerToolsApp
{
    // The types whose object keeps a whole map alive, and the one that keeps a game.
    private static readonly Type[] s_mapTypes = [typeof(AreaLoadResult), typeof(AreaScenePlan), typeof(AreaAiScene)];
    private static readonly Type[] s_sessionTypes = [typeof(GameSessionOwner)];

    // Two objects deep, as a field moved into a new class would be: the guards prove on it that they see one.
    private sealed class PlantedOwner { public PlantedPart Part = new(); }
    private sealed class PlantedPart { public object? Held; }
    private PlantedOwner? _plantedForGuard;

    private static bool IsProjectAssembly(Assembly assembly) =>
        assembly.GetName().Name is { } name && (name.StartsWith("Arcanum.", StringComparison.Ordinal) || name.StartsWith("GamepadLab", StringComparison.Ordinal));

    // The pixels the HD switch asks for the actor's and the statics' frames with again (ARC-RENDER-014): kept by the texture cache on purpose, until its clear.
    private static readonly HashSet<(Type, string)> s_allowed = [(typeof(TerrainTextureCache), "_actorHd"), (typeof(TerrainTextureCache), "_staticHd"),
        // The load whose end runs the smoke: its unfinished task holds the running stage's own locals. A finished load's task holds nothing.
        (typeof(TerrainViewerApp), "_lastLoad")];

    private static OwnedObjectWalk ProjectWalk(params Type[] wanted) => new(IsProjectAssembly, wanted) { Allowed = s_allowed };

    /// <summary>What the viewer owns that names a map or a session (<paramref name="counts"/>; any when null). Two walks, as a session leads to maps.</summary>
    private OwnedObjectReport Holders(Func<object, bool>? counts = null)
    {
        var maps = ProjectWalk(s_mapTypes).Find(this, counts); var sessions = ProjectWalk(s_sessionTypes).Find(this, counts);
        return new([.. maps.Held, .. sessions.Held], maps.Objects + sessions.Objects, maps.Milliseconds + sessions.Milliseconds);
    }

    /// <summary>Who in the viewer still holds one of <paramref name="gone"/>.</summary>
    internal OwnedObjectReport HoldersOf(IReadOnlyCollection<object> gone)
    {
        var wanted = new HashSet<object>(gone, ReferenceEqualityComparer.Instance);
        return ProjectWalk([.. wanted.Select(value => value.GetType()).Distinct()]).Find(this, wanted.Contains);
    }

    /// <summary>Fails when <paramref name="guard"/> misses <paramref name="value"/> held two objects below the viewer.</summary>
    internal void RequirePlantedSeen(object value, Func<OwnedObjectReport> guard)
    {
        _plantedForGuard = new() { Part = { Held = value } };
        try
        {
            var planted = guard();
            if (!planted.Held.Any(held => held.Path == $"{nameof(_plantedForGuard)}.Part.Held"))
                throw new InvalidOperationException("LEAK_GUARD_MISSED_THE_PLANTED_HOLDER " + planted.Paths);
        }
        finally { _plantedForGuard = null; }
    }

    /// <summary>Fails when the guard misses an old map left in the running scene, from which every part of the client reads (<see cref="ViewerScene"/>). An empty one stands
    /// in the scene for the length of the look; no frame passes.</summary>
    internal void RequireOldMapInSceneSeen()
    {
        var (shown, old) = (_scene.Area, (AreaLoadResult)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(AreaLoadResult)));
        _scene.Area = old;
        try
        {
            var seen = HoldersOf([old]);
            if (!seen.Held.Any(held => held.Path == $"{nameof(_scene)}.{nameof(ViewerScene.Area)}")) throw new InvalidOperationException("LEAK_GUARD_MISSED_THE_OLD_MAP_IN_THE_SCENE " + seen.Paths);
        }
        finally { _scene.Area = shown; }
    }

    // The shown scene before a stage replaces it. Weak references only: the stage's own locals must not keep it.
    private sealed record SceneToRetire(string Change, WeakReference[] Objects);

    /// <summary>Remembers what the change retires: the AI scene, the shown map with its plan (<paramref name="map"/>) and the session (<paramref name="session"/>).</summary>
    private SceneToRetire SceneBefore(string change, bool map = true, bool session = false)
    {
        var objects = new List<object?> { map ? _readyArea : null, map ? _readyArea?.Plan : null, session ? _areaSession : null };
        if (_aiHost is { } host) objects.AddRange(ProjectWalk(typeof(AreaAiScene)).Find(host).Held.Select(held => held.Value));
        return new(change, [.. objects.OfType<object>().Distinct(ReferenceEqualityComparer.Instance).Select(value => new WeakReference(value))]);
    }

    /// <summary>Fails when the viewer still holds something of a scene it has replaced, and names the holders. A few frames pass first: what
    /// is read once a frame lets go of the old map at its next look.</summary>
    private async Task RequireRetiredAsync(SceneToRetire before)
    {
        for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        RequireRetired(before);
    }

    /// <summary>Fails unless the lookup by object id answers right after a load, before the first world frame has built the session's cast host, from the very map that host is then built with.</summary>
    private void RequireShownCastRows(string load)
    {
        if (_spellCaster is not null) throw new InvalidOperationException("SHOWN_CAST_ROWS_ASKED_TOO_LATE_AFTER_" + load);
        var first = _spellCastMap;
        var rows = _readyArea!.Snapshot.Objects.Where(row => row.WorldX is not null && row.WorldY is not null).ToArray();
        var ids = rows.Select(row => first?.IdOf(row.Key)).ToArray();
        var (named, wrong) = (ids.Count(id => id is not null), rows.Where((row, i) => ids[i] is { } id && !ReferenceEquals(first!.Row(id), row)).Count());
        var same = SpellCasterNow() is not null && ReferenceEquals(first, _spellCastMap);
        GD.Print($"ARC-DEV-6027 first-frame-rows load={load} rows={rows.Length} named={named} wrong={wrong} same-map-as-the-cast-host={same}");
        if (named == 0 || wrong != 0 || !same) throw new InvalidOperationException($"SHOWN_CAST_ROWS_WRONG_AFTER_{load} named={named} wrong={wrong} same={same}");
    }

    private void RequireRetired(SceneToRetire before)
    {
        RequireOldMapInSceneSeen();
        var alive = new HashSet<object>(before.Objects.Select(weak => weak.Target).OfType<object>(), ReferenceEqualityComparer.Instance);
        if (AnyHolder($"ARC-DEV-5897 retired-scene change={before.Change} alive={alive.Count}/{before.Objects.Length}", alive.Contains))
            throw new InvalidOperationException("RETIRED_SCENE_HELD_AFTER_" + before.Change.ToUpperInvariant().Replace('-', '_'));
    }

    // One line for the log: the holders and the cost. Whether there are any.
    private bool AnyHolder(string what, Func<object, bool>? counts = null)
    {
        var unknown = Holders(counts);
        GD.Print($"{what} held={unknown.Paths} objects={unknown.Objects} ms={unknown.Milliseconds:F0}");
        return unknown.Held.Count != 0;
    }

    // A failed stage only (#5918): a retired map that no object of the viewer names is looked for behind the nodes of the scene
    // tree and the project's static fields too. Reading a static field may run its class's initializer, so no passing run does it.
    private void PrintHoldersOfRetired(params WeakReference[] retired)
    {
        var alive = retired.Select(weak => weak.Target).OfType<object>().ToArray();
        if (alive.Length == 0) return;
        var wanted = new HashSet<object>(alive, ReferenceEqualityComparer.Instance);
        var walk = ProjectWalk([.. alive.Select(value => value.GetType()).Distinct()]);
        void Print(string root, object value)
        {
            if (walk.Find(value, wanted.Contains) is { Held.Count: > 0 } found) GD.Print($"ARC-DEV-5897 retired map held by {root}: {found.Paths}");
        }
        Print("the viewer", this);
        if (HoldersOf(alive).Held.Count != 0) return; // the nodes lead back to the viewer
        var nodes = new Queue<Node>([GetTree().Root]);
        while (nodes.TryDequeue(out var node))
        {
            foreach (var child in node.ChildList(includeInternal: true)) nodes.Enqueue(child);
            if (!ReferenceEquals(node, this) && IsProjectAssembly(node.GetType().Assembly)) Print("node " + node.GetPath(), node);
        }
        foreach (var type in AppDomain.CurrentDomain.GetAssemblies().Where(IsProjectAssembly).SelectMany(assembly => assembly.GetTypes()).Where(type => !type.ContainsGenericParameters))
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsLiteral || field.FieldType.IsPrimitive || field.FieldType.IsByRefLike || field.FieldType.IsPointer) continue;
                object? value;
                try { value = field.GetValue(null); }
                catch (TargetInvocationException) { continue; }
                catch (TypeInitializationException) { continue; }
                if (value is not null) Print($"static {type.FullName}.{field.Name}", new object[] { value });
            }
        GD.Print("ARC-DEV-5897 the viewer holds no retired map; the nodes and static fields that do are named above");
    }
}
