using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-COMBAT-021: the AREA hero (exterior, cave and map mode; real time and turn-based) falls when the session makes it unconscious
// (fatigue at or below 0, 0x45D800) and gets up when the recovery brings it round, as the original (ledger UC1–UC4; AreaHeroKnockdown).
// Going down stops the walk, the attack, the approaches and the spell's target cursor; while the hero lies (falling, down, getting up)
// world presses and the walk keys and stick do nothing (the original's world press handler 0x54ED30 returns at once for a PC that is
// not active, 0x45D790). In a turn-based round the hero gets up only on its own subturn, paying the get-up's 5 action points (A3, CT3); in Original a refused get-up stands him up at once (R6878-3).
// ARC-DEV-4516: the drive is AreaHeroKnockdownHost (Arcanum.World), shared with the quest kit; this file is the viewer's side of it.
public partial class TerrainViewerApp
{
    private protected AreaHeroKnockdownHost _heroKnockdown => _heroKnockdownHost ??= new(new ViewerKnockdownLive(this));
    private AreaHeroKnockdownHost? _heroKnockdownHost;

    /// <summary>The knock-down goal's step forces the fall (true) or releases it (false).</summary>
    internal void HeroForcedDown(bool on) => _heroKnockdown.ForceDown(on);

    /// <summary>The fall has played to its last frame and the hero lies.</summary>
    internal bool HeroFellDownNow => _heroKnockdown.FellDown;

    /// <summary>The hero stands on its feet: nothing falls, lies or gets up.</summary>
    internal bool HeroStandsUpNow => _heroKnockdown.StandsUp;

    /// <summary>Whether the viewer can go on playing the hero's fall or get-up (<see cref="AreaHeroKnockdownHost.MayWait"/>).</summary>
    internal bool HeroStateMayWait(bool getUp) => _heroKnockdown.MayWait(getUp);

    /// <summary>The hero lies or is down in the session: it takes no world command.</summary>
    private protected bool HeroLyingDown => _heroKnockdown.LyingDown;

    /// <summary>Per world frame, before the hero's input: follows the session hero's consciousness and draws its fall or get-up.</summary>
    private protected void ProcessHeroKnockdown()
    {
        _heroKnockdown.Tick();
        if (_worldActor.ObserveCrouch(_areaSession?.Version.Owner, HeroConcealed)) PublishWorldSelection();
        if (_worldActor.DownPose == _heroKnockdown.Pose && (_canvas?.HeroLiesFlat ?? false) == _heroKnockdown.LiesFlat) return;
        _worldActor.DownPose = _heroKnockdown.Pose;
        _canvas?.HeroLiesFlat = _heroKnockdown.LiesFlat;
        PublishWorldSelection();
    }

    /// <summary>The hero went down: what it was doing ends (the original's going unconscious ends its goals with the knockdown).</summary>
    private void StopHeroForKnockdown()
    {
        // ARC-DEV-189: the table's runs were ended by the knock-down goal's own start (its interrupts); the raw stop leaves the knock-down run itself alone (a level-3 interrupt would end it).
        StopWorldRouteOnly("HERO_DOWN");
        CancelAreaAttack("the hero is down");
        CancelTalkApproach("the hero is down"); CancelAreaUseApproach("the hero is down"); CancelInventoryApproach("the hero is down");
        CancelPortalApproach("the hero is down");
        CancelSpellTargeting("the hero is down");
        _stickHeld = false;
    }

    /// <summary>Whether the ground at a world cell of the shown map is ice.</summary>
    private bool IcyGround(CellCoord cell) => _readyArea is { } area && CueContent().Tiles is { } tiles && AreaHeroGround.Icy(area.Snapshot, cell, tiles);

    // The hero's step has reached the centre of a chart cell.
    private bool HeroSlipsOn(CellCoord cell) =>
        _areaSession is { } session && _worldActor.Session is AreaGridSession grid && IcyGround(WorldCellOf(grid, cell)) && AreaIceSlips.Hero(session);

    /// <summary>A hero who slipped in this advance stands on the icy tile: his way and his runs end and he falls. The fall itself clears what he was about to do (<see cref="StopHeroForKnockdown"/>).</summary>
    private void NoteHeroSlip(GridAdvance advance)
    {
        if (advance.SlippedOn is not { } cell) return;
        StopWorldRouteOnly(AreaGridSession.SlippedReason);
        GD.Print($"hero slipped on the ice of {cell.X},{cell.Y}: fall={HeroRunsHost()?.FallFromSlip()}");
    }

    /// <summary>The end of the original's open of the hero's own sheet (0x5597C0): his knock-down and get-up end too, which every other stop leaves alone (<see cref="StopWorldRoute"/>); Steamwoven lets them play on.</summary>
    private void EndHeroFallForSheet()
    {
        if (_heroKnockdown.InterruptForSheet() && ShownHeroRunsHost?.DownRun is not null) HeroRunsHost()?.Interrupt(AreaAiHost.SheetInterruptLevel, "SHEET_OPEN");
    }

    private string HeroKnockdownStatus() => _heroKnockdown.Status();

    private sealed class ViewerKnockdownLive(TerrainViewerApp app) : IHeroKnockdownLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public AreaKnockdownBody? Body => app._readyArea is { } area && app._readyMode == TerrainViewerMode.Area && app._worldActor.Session is AreaGridSession grid
            ? new(area.Generation, app._worldActor.Profile, grid.State.Phase == MovementPhase.Settled, app._worldActor.State.Facing, app._worldActor.StandingFacing) : null;
        public long Milliseconds => app.WorldMilliseconds();
        public bool ViolenceFilter => app._gameSettings.ViolenceFilter;
        public GoalRun? DownRun => app.ShownHeroRunsHost?.DownRun;
        public (int Animation, int Frame)? HeroArt => app._aiHost?.ArtOf(AiSchedulerRules.Pc) is { } art ? (art.Animation, art.Frame) : null;
        public bool InTurnBasedRound => app.InTurnBasedRound;
        public bool ChargeGetUp(int actionPoints) => app.ChargeHeroAction(actionPoints, "get up");
        public void StopHeroForKnockdown() => app.StopHeroForKnockdown();
        public void ClearHeroArt() => app._aiHost?.ClearHeroArt();
        public void GotUp() => app._worldActor.Centre();
        public void DyingStarts(int animation) => app._sound.PlayHeroDyingSound(animation);
        public void Log(string line) => GD.Print(line);
    }
}
