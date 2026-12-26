using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-RENDER-040: what each NPC lying on the shown map shows. Wanted, Dead and DeathMs are what the session's life state asks for
    // (the kill's dying animation or the fall, and the death they belong to); Load the pose drawn (the fall kept when the dying start refused to replay); StartMs the world time its
    // frames started (null: its last frame held, as for a body already lying when the map and session were first shown); EndsAtMs the
    // world time its dying goal ends and leaves its pool (null for a fall or a held body).
    private protected sealed record LyingShow(int Wanted, bool Dead, long? DeathMs, AreaFallenLoad Load, long? StartMs, int DelayMs, long? EndsAtMs, bool FallKept = false)
    {
        public int Frames => Load.Frames.Count;
        // A clock set back before the start (a self-test restoring its time) shows the last frame, not the animation again.
        public int FrameAt(long now) => StartMs is { } start && now >= start ? DyingAnimationRules.Frame(now - start, Frames, DelayMs) : Frames - 1;
        public bool Playing(long now) => FrameAt(now) < Frames - 1;
    }

    private protected readonly Dictionary<(int Map, string Entity), LyingShow> _lyingShows = [];
    private protected object? _lyingBaseline;
    private string? _lyingFramesDrawn;

    /// <summary>ARC-RENDER-040: what an NPC the session knocked out or killed shows now, as the original plays it (ledger DA1–DA6). A body lying when the map and session are first seen holds its last frame (the
    /// original's load sets the dead art's last frame). A new fall or death plays from now: frame 1 at once, one more per 1000 / rate ms, the last kept (<see cref="DyingAnimationRules.Frame"/>); a death's goal ends
    /// one delay after its last frame shows. A death of an NPC lying in its fall (knocked out) is not played (0x45D730): it keeps the fall (also after a map change or load: the kill's animation becomes the fall)
    /// and its goal ends at once. A new death or knockout (another death time, or dead again after standing) plays again. <paramref name="dyingStarts"/> runs where a death's animation starts (ARC-DEV-296: its bark,
    /// SN26).</summary>
    private LyingShow ObserveLying((int Map, string Entity) key, int wanted, bool dead, long? deathMs, AreaFallenLoad load, long now, bool firstSight,
        Action? dyingStarts = null)
    {
        if (_lyingShows.TryGetValue(key, out var shown) && shown.Wanted == wanted && shown.Dead == dead && shown.DeathMs == deathMs) return shown;
        LyingShow next;
        if (firstSight) next = new(wanted, dead, deathMs, load, null, 0, null);
        else if (dead && shown is { Dead: false } && DyingAnimationRules.LiesFallen(shown.Load.Pose!.Animation))
        {
            next = shown with { Wanted = wanted, Dead = true, DeathMs = deathMs, EndsAtMs = now, FallKept = true };
            _deathAnimations[key] = AreaFallenPoses.FallDown;
        }
        else
        {
            // 0x42BC10 has set frame 0 of the dying animation, so the start (0x42D570) plays it.
            if (dead) dyingStarts?.Invoke();
            var delay = dead ? DyingAnimationRules.Start(load.Pose!.Animation, 0, load.FramesPerSecond)!.Value : DyingAnimationRules.Delay(load.FramesPerSecond);
            next = new(wanted, dead, deathMs, load, now, delay, dead ? now + DyingAnimationRules.EndMs(load.Frames.Count, delay) : null);
        }
        _lyingShows[key] = next;
        GD.Print($"ARC-RENDER-040 lying entity={key.Entity} wanted={wanted} dead={dead} shows={next.Load.Pose!.Animation} frames={next.Frames}"
            + $" delay={next.DelayMs} {(next.StartMs is null ? "held" : ReferenceEquals(next.Load, shown?.Load) ? "kept" : "plays")}"
            + (next.EndsAtMs is { } end ? $" ends-in={end - now}" : ""));
        return next;
    }

    /// <summary>Whether the NPC lies alive in its fall (knocked out or down; by entity, as a created critter's show is keyed by its own one-row map) as the last body sync showed it: its death is then not played and keeps the fall
    /// (<see cref="ObserveLying"/>), so it has no dying bark.</summary>
    private bool LyingInFall(string entity) => _lyingShows.Any(p => p.Key.Entity == entity && p.Value is { Dead: false } shown
        && DyingAnimationRules.LiesFallen(shown.Load.Pose!.Animation));

    /// <summary>The frame of each lying body still playing its frames, for the fallen bodies' stamp (null when none plays).</summary>
    private string? LyingFramesStamp(long now)
    {
        string? stamp = null;
        foreach (var (key, show) in _lyingShows)
            if (show.Playing(now)) stamp += $"{key.Map}:{key.Entity}:{show.FrameAt(now)}|";
        // ARC-DEV-137: a frame the critter-state goals' steps show is a write of the host's art.
        return _aiHost is { } host ? stamp + $"art{host.ArtRevision}" : stamp;
    }

    /// <summary>Whether the critter's dying goal has not ended yet: its pool of blood waits (0x42FED0 runs when the frames have played). An NPC with no played dying (its pose does not read, or it is not drawn) ends
    /// at once; the hero's dying is its fall (ARC-COMBAT-021), so where the hero's knockdown runs its pool waits until the dead hero lies down (standing before the fall starts, or falling).</summary>
    private protected bool DyingPending(int map, string critter, long now)
    {
        if (critter == Arcanum.Session.SessionEventKinds.PlayerEntity)
            return _readyMode == TerrainViewerMode.Area && _worldActor.Session is AreaGridSession
                && _heroKnockdown.Stage is AreaKnockdownStage.Standing or AreaKnockdownStage.Falling;
        // ARC-DEV-137 (MIG13 S6): an NPC's dying goal is a run on the session's table (goal 31); its pool waits for the run to end, as the pool node (0x42FED0) follows the animation's last frame.
        return _aiHost is { } host && host.Scene.RuntimeMap == map ? host.DyingRunning(critter) : _lyingShows.TryGetValue((map, critter), out var show) && show.EndsAtMs is { } end && end > now;
    }

    /// <summary>The dying goals still to end, for the pools' stamp: a goal that ends changes it.</summary>
    private string? DyingPendingStamp(int map, long now)
    {
        string? stamp = null;
        foreach (var (key, show) in _lyingShows)
            if (key.Map == map && DyingPending(key.Map, key.Entity, now)) stamp += key.Entity + "|";
        if (_areaSession?.QueryHeroLife()?.Status.IsDead == true && DyingPending(map, Arcanum.Session.SessionEventKinds.PlayerEntity, now)) stamp += "pc|";
        return stamp;
    }

    /// <summary>Per world frame: while a lying body plays its frames, the fallen bodies are redrawn when a frame changes (the last one included).</summary>
    private void ProcessLyingAnimations()
    {
        if (_lyingShows.Count == 0 || LyingFramesStamp(WorldMilliseconds()) == _lyingFramesDrawn) return;
        var before = _fallenBodies;
        SyncAreaCombatBodies();
        if (!ReferenceEquals(before, _fallenBodies)) _canvas?.SetAreaMovingBodies(AreaMovingCommands());
    }

    // The fallen half of a body whose art changed (RedrawBody), also of a companion of another home map: its poses go for every map it was shown on (ARC-COMBAT-5673).
    private void RedrawFallen(AreaLoadResult area, int runtimeMap, string entity)
    {
        foreach (var stale in _fallenPoses.Keys.Where(k => k.Entity == entity).ToArray()) _fallenPoses.Remove(stale);
        if (!_lyingShows.TryGetValue((runtimeMap, entity), out var show) || BodyVisualOf(area, entity) is not { } visual) return;
        var load = ReadFallenPose(area, visual, show.Load.Pose!.Animation);
        if (load.Pose is null) { GD.Print($"ARC-RENDER-4167 worn-body entity={entity} fallen pose not read, kept: {load.Detail}"); return; }
        _lyingShows[(runtimeMap, entity)] = show with { Load = load };
    }

    /// <summary>The next sync draws the fallen bodies again: what one of them is drawn with changed.</summary>
    private void RecheckFallenBodies() => _fallenStamp = null;
}
