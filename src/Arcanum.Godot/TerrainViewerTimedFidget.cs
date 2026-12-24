using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Simulation.Ai;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-COMBAT-3979: the timed random fidget (0x4300D0). The chain is one for the program run (AreaTimedFidget): armed in every frame a game is played (not behind the start-up menu), its event
// falls due on the session's real list and lists the critters of the constant 800 x 400 screen rectangle (SZ8) around the view's middle; the shown map's AI host picks and starts goal 2, whose
// frames are the AI host's art writes, drawn here with the critter's stand ART (a Wine drinker's stunned ART is drawn with the fallen poses and, for the hero, the stun pose).
public partial class TerrainViewerApp
{
    private protected readonly AreaTimedFidget _timedFidget = new();
    /// <summary>Smoke observation: the distinct stand frames drawn.</summary>
    private protected readonly HashSet<AreaFrameKey> _timedFidgetFrames = [];

    /// <summary>Arms the chain in the game being played, or leaves it dead (the Original setting's rules).</summary>
    private void SyncTimedFidget()
    {
        if (_areaSession is { } session && !MainMenuOpen) _timedFidget.Sync(session);
    }

    /// <summary>The chain's event, as the frame step hands it out: the milliseconds to the next one, or null when the chain ends.</summary>
    private long? RunTimedFidgetStep() => _areaSession is { } session
        ? _timedFidget.Run(session, MainMenuOpen || session.QueryClockSnapshot().PauseDisposition.Paused, FireTimedFidget)
        : null;

    private void FireTimedFidget()
    {
        if (AiFrameHost() is not { } host || TimedFidgetCells() is not { } cells) return;
        var result = host.TimedFidget(cells, _timedFidget);
        GD.Print($"ARC-COMBAT-3979 timed-fidget candidates={result.Candidates.Count} picked={result.Picked ?? "none"} wine={result.UnderWine} started={result.Started}");
    }

    /// <summary>SZ8: the cells of the 800 x 400 rectangle at the original screen's top left, whose play view's middle is the view's middle (the constant size in both settings, decision 2026-11-07).</summary>
    private protected AreaFidgetCells? TimedFidgetCells()
    {
        if (_readyArea is null || _canvas is null) return null;
        var view = GetViewport().GetVisibleRect();
        var down = OriginalCompositionFactor > 0 ? (float)(OriginalComposition.PlayViewCentreY / OriginalComposition.ScreenHeight) : .5f;
        var middle = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * new Vector2(view.Position.X + view.Size.X / 2, view.Position.Y + view.Size.Y * down);
        var chart = _readyArea.Plan.Chart;
        return AreaFidgetCells.AroundViewMiddle(new Vec2(middle.X, middle.Y), OriginalComposition.PlayViewCentreY, chart.OriginX, chart.OriginY);
    }

    /// <summary>The stand ART an NPC's or companion's fidget plays: the weapon it shows where its stand is drawn with that, else the stand of its body's own ART.</summary>
    private AreaBodyArt? FidgetStandArt(AreaAiHost host, string entity, AreaVisualRecord visual)
    {
        if (_readyArea is not { } area) return null;
        var shown = host.ShownWeapon(entity);
        return AreaBodyMoveArt.FidgetStand(host.Movers.Of(entity) is not null || RewieldedNpcs(host).Contains(entity) || host.InCombatMode(entity), shown.Weapon,
            () => ArmedArt(area, visual, entity, AreaBodyMoveArt.Stand, shown.Weapon, shown.Shield), () => BodyMovesOf(area, visual).Stand);
    }

    /// <summary>Whether the art the AI host shows for the critter is its stand played frame by frame: a fidget, or (ARC-COMBAT-5605) the stun of a body with no stunned ART.</summary>
    private bool PlaysStand(AreaAiHost host, string entity) => host.ArtOf(entity) is { } art && (art.Animation == TimedFidgetRules.StandAnimation
        || art.Animation == AreaFallenPoses.Stunned && _readyArea is { } area && NpcRowOf(area, entity) is { } found
            && _fallenPoses.TryGetValue((found.Map.RuntimeMap, entity, art.Animation), out var load) && AreaFallenPoses.StandsIn(art.Animation, load));

    /// <summary>The body of a critter whose fidget or stun (<see cref="PlaysStand"/>) shows a later stand frame, drawn with that frame; null when it shows none or its ART does not read.</summary>
    private AreaDrawCommand? FidgetBody(AreaAiHost host, string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord visual, int octant)
    {
        if (!PlaysStand(host, entity) || host.ArtOf(entity) is not { } art || FidgetStandArt(host, entity, visual) is not { } stand) return null;
        try
        {
            if (AreaBodyMoveArt.Pose(command, row, visual, stand, octant, Math.Clamp(art.Frame, 0, Math.Max(stand.FramesPerGroup - 1, 0))) is not { } posed) return null;
            ((AreaFrameOverlay)AreaFrames()).Add(posed.Pose.Key, posed.Pose.Frame);
            _timedFidgetFrames.Add(posed.Pose.Key);
            return posed.Command;
        }
        catch (Exception error) when (error is Arcanum.Data.ArtException or ArgumentException or InvalidOperationException)
        {
            GD.Print($"ARC-COMBAT-3979 fidget-art npc={entity} unreadable {error.GetType().Name} {error.Message}");
            return null;
        }
    }

    /// <summary>The stand clip the fidget nodes time an NPC's or a follower's play with: the frames and rate of the ART it is drawn with.</summary>
    private protected AiAnimationClip? FidgetStandClip(string entity)
    {
        if (entity == AiSchedulerRules.Pc) return new(_worldActor.Profile.Idle.FramesPerGroup, _worldActor.Profile.Idle.RawFramesPerSecond);
        if (_aiHost is not { } host || _readyArea is not { } area || FidgetVisual(area, entity) is not { } visual || FidgetStandArt(host, entity, visual) is not { } stand) return null;
        return new(stand.FramesPerGroup, stand.FramesPerSecond);
    }

    private AreaVisualRecord? FidgetVisual(AreaLoadResult area, string entity)
    {
        if (NpcRowOf(area, entity) is { } found && NpcT0Body(found.Row.Key) is { } command && TryBodyVisual(command.Visual, out var own)) return own;
        return _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion
            && companion.Template.Commands.FirstOrDefault(c => c.Identity == companion.Key) is { } body && companion.Template.Visuals.TryGetValue(body.Visual, out var templated) ? CompanionBodyVisual(companion, templated) : null;
    }
}
