using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>One scenery's loop state (<see cref="SceneryLoop"/>) with its object and frames (in frame order). <see cref="Burning"/> is scenery flag 0x10: the loop is goal 77, not goal 1 (GT77).</summary>
public sealed class AreaSceneryLoop(AreaObjectRecord row, IReadOnlyList<AreaVisualRecord> frames, SceneryLoop loop, bool burning)
{
    public AreaObjectRecord Row { get; } = row;
    public bool Burning { get; } = burning;
    /// <summary>What the loop's sound needs of the object (ledger R5771-1).</summary>
    public AreaScenerySound Sound { get; } = new(AreaUseScriptHost.EntityId(row), loop.X, loop.Y, AreaSceneryAnimation.SoundEffect(row), AreaSceneryAnimation.SceneryFlags(row), row.Key);
    /// <summary>The session entity that owns the loop's run.</summary>
    public string Entity { get; } = AreaUseScriptHost.EntityId(row);
    public AreaObjectKey Key => Row.Key;
    public IReadOnlyList<AreaVisualRecord> Frames { get; } = frames;
    public SceneryLoop Loop { get; } = loop;
    public AreaVisualRecord Visual => Frames[Loop.Frame];
}

/// <summary>A looping scenery as its sound sees it: its tile, its sound base (0: it has no sound) and its scenery flags (the size class). <see cref="Key"/> is the map row's, null for a scenery made in play.</summary>
public sealed record AreaScenerySound(string Entity, long X, long Y, int SoundEffect, uint SceneryFlags, AreaObjectKey? Key);

/// <summary>
/// ARC-RENDER-035: the animated scenery of the shown map. The start rule (<see cref="SceneryAnimationRules.Starts"/>) runs
/// when an object enters the object list, i.e. at load. ARC-DEV-142 (MIG13 S9a): the loops' timing is the scenery's goal run (<see cref="AreaSceneryHost"/>), which steps a loop's frame on the animation clock.
/// Frames come from the plan (<see cref="AreaScenePlan.SceneryFrames"/>).
/// </summary>
public sealed class AreaSceneryAnimation
{
    private const int ObjectFlagsSlot = 18, SpellFlagsSlot = 19, SoundSlot = 32, SceneryFlagsSlot = 36;
    /// <summary>Scenery flag 0x10: the scenery burns (the starter 0x433580 picks goal 77 for it, GT77).</summary>
    public const uint BurningFlag = 0x10;
    private readonly List<AreaSceneryLoop> _loops;

    private AreaSceneryAnimation(List<AreaSceneryLoop> loops) => _loops = loops;

    public IReadOnlyList<AreaSceneryLoop> Loops => _loops;

    /// <summary>
    /// ARC-RENDER-1781 (AN6, AS5): a loop whose frames changed (the object's art id was changed, <see cref="AreaSceneryHost.Reframe"/>) takes the place of the object's loop (in its list position), or joins the list when the object had none.
    /// </summary>
    internal void Replace(AreaSceneryLoop loop)
    {
        var at = _loops.FindIndex(l => l.Entity == loop.Entity);
        if (at >= 0) _loops[at] = loop; else _loops.Add(loop);
    }

    /// <summary>ARC-RENDER-1781: the object's loop is gone (its run was killed, the art has one frame); false when it had none.</summary>
    internal bool Remove(string entity) => _loops.RemoveAll(l => l.Entity == entity) > 0;

    /// <param name="visuals">The map's visuals, where a scenery of one frame with a sound base finds its body's frame rate (the plan lists the frames of the others only); without them such a scenery has no loop.</param>
    public static AreaSceneryAnimation Create(AreaScenePlan plan, IEnumerable<AreaObjectRecord> objects, IReadOnlyList<AreaVisualRecord>? visuals = null)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(objects);
        var loops = new List<AreaSceneryLoop>();
        Dictionary<AreaObjectKey, AreaVisualRecord>? still = null;
        foreach (var row in objects)
        {
            if ((BaseFrames(plan, row) ?? OneFrame(row)) is not { } own || row.WorldX is not { } x || row.WorldY is not { } y) continue;
            var (frames, body) = own;
            if (!SceneryAnimationRules.Starts(row.Type, ObjectFlags(row), Flags(row, SceneryFlagsSlot), Flags(row, SpellFlagsSlot), body.FrameCount, SoundEffect(row) != 0)) continue;
            var loop = new SceneryLoop(x, y, frames.Select(f => (f.ArtOffsetX, f.ArtOffsetY)).ToArray(), body.Frame,
                SceneryAnimationRules.PauseMs(body.FramesPerSecond));
            loops.Add(new(row, frames, loop, (Flags(row, SceneryFlagsSlot) & BurningFlag) != 0));
        }
        return new(loops);

        (IReadOnlyList<AreaVisualRecord> Frames, AreaVisualRecord Body)? OneFrame(AreaObjectRecord row)
        {
            if (row.Type != SceneryAnimationRules.SceneryType || visuals is null || SoundEffect(row) == 0) return null;
            if (still is null)
            {
                still = [];
                foreach (var visual in visuals)
                    if (visual.FrameCount == 1 && visual.Key is { Layer: AreaLayerKind.Body, Object: { } key }) still.TryAdd(key, visual);
            }
            return still.TryGetValue(row.Key, out var body) ? ([body], body) : null;
        }
    }

    /// <summary>
    /// The frames the plan holds of the scenery's own art (the map data's art id), in frame order, with the T0 body's visual (the frame count and rate are its), or null when the plan holds none of it: the loop needs every frame of the group, in order
    /// (the area owner decodes all of them or none).
    /// </summary>
    public static (IReadOnlyList<AreaVisualRecord> Frames, AreaVisualRecord Body)? BaseFrames(AreaScenePlan plan, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(row);
        if (!plan.SceneryFrames.TryGetValue(row.Key, out var frames)) return null;
        var body = frames.FirstOrDefault(f => f.Key.Layer == AreaLayerKind.Body);
        if (body is null || frames.Count != body.FrameCount || frames.Select((f, i) => (int)((f.RawArt >> 14) & 31) == i).Any(ok => !ok)) return null;
        return (frames, body);
    }

    /// <summary>The object flags (field 18), the scenery flags (36) and the spell flags (19) of the row, as the start rule reads them (0 when absent). The stored off flag of night scenery does not count: the hour
    /// writes it, and the switch-on in the evening starts the loop (ledger R5759-5); the loop runs on unseen by day.</summary>
    public static uint ObjectFlags(AreaObjectRecord row) => Flags(row, ObjectFlagsSlot) & (NightScenery.Is(row) ? ~0x2u : uint.MaxValue);
    public static uint SceneryFlags(AreaObjectRecord row) => Flags(row, SceneryFlagsSlot);
    /// <summary>The object's sound base (field 32, 0 when it has none): its loop sound is the base + 2.</summary>
    public static int SoundEffect(AreaObjectRecord row) => unchecked((int)Flags(row, SoundSlot));
    public static uint SpellFlags(AreaObjectRecord row) => Flags(row, SpellFlagsSlot);

    private static uint Flags(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number is { } value ? unchecked((uint)value) : 0;
}
