using Arcanum.Simulation;
using Arcanum.Simulation.Animation;
using Arcanum.Simulation.Goals;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// The skill animation of the hero's body. In the original the hero plays it in one case: a pick pocket whose check did not succeed (goal 86, ledger R5753-2). The attempt, its action points and the victim's
/// reaction come first; the clip shows nothing more than the failure, so a body without the ART, or a run cut short, loses only the picture. The clip belongs to its goal run: whatever ends the run
/// (a new order, a stun, a round's start, another map, a loaded game) ends it.
/// </summary>
public sealed class HeroSkillClip
{
    private (ObjectMark Game, GoalHandle Run)? _failed;
    private (ObjectMark Game, GoalHandle Run, ActionClip Clip, int Octant, long StartMs)? _playing;

    /// <summary>A clip is on the body.</summary>
    public bool Playing => _playing is not null;

    /// <summary>The attempt that <paramref name="run"/> asked for was made. <paramref name="success"/> is the attempt's (<see cref="Arcanum.Session.SessionPickPocketResult.Succeeded"/>); null when there was no check, which plays nothing.
    /// A run that is gone by now (a round the caught thief started ended it) plays nothing either.</summary>
    public void AttemptMade(object game, GoalRun? run, bool? success) => _failed = success == false && run is not null ? (ObjectMark.Of(game), run.Handle) : null;

    /// <summary>The attempt node's question after the attempt (0x42A430): starts the clip of a failed one in the facing the hero stands in and answers its whole length in milliseconds; 0 when nothing plays.</summary>
    [OriginalFunction(0x42A430, OriginalFunctionScope.Partial)]
    public int Begin(object? game, GoalRun? run, DiagnosticGridActor actor, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var due = game is not null && run is not null && _failed == (ObjectMark.Of(game), run.Handle);
        _failed = null; _playing = null;
        if (!due || actor.Profile.Skill is not { } art) return 0;
        var clip = ActionClip.Of(art.FramesPerGroup, art.ActionFrame, art.RawFramesPerSecond);
        _playing = (ObjectMark.Of(game!), run!.Handle, clip, actor.StandingFacing, nowMs);
        return clip.WholeMs;
    }

    /// <summary>Per frame: puts the clip's frame on the body, or takes it off when its run is no longer <paramref name="run"/> or the hero cannot act. True when the drawn body changed.</summary>
    public bool Follow(DiagnosticGridActor actor, object? game, GoalRun? run, bool canAct, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_playing is not { } playing) return false;
        var before = actor.AttackPose;
        if (canAct && run?.Handle == playing.Run && ReferenceEquals(ObjectMark.Of(game), playing.Game))
            actor.AttackPose = (ActorDiagnosticAction.Skill, playing.Octant, playing.Clip.FrameAt(nowMs - playing.StartMs));
        else Stop(actor);
        return actor.AttackPose != before;
    }

    /// <summary>The clip ends now (its run is gone, or the scene is: the next one chooses the hero's body before the first frame follows).</summary>
    public void Stop(DiagnosticGridActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_playing is null) return;
        _playing = null;
        // An attack or a throw that replaced the run may have its own pose on the body already.
        if (actor.AttackPose is { Action: ActorDiagnosticAction.Skill }) actor.AttackPose = null;
    }
}
