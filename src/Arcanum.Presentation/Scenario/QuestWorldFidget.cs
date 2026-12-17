using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4743: the fidgets of a headless scenario: the timed random fidget's chain (<see cref="AreaTimedFidget"/>) on the session's real list, the stand ARTs that time the plays
/// (<see cref="AreaBodyMoveArt.FidgetStand"/>), the hero's fidget nodes and idle restarts, and the right release (<see cref="AreaRightRelease"/>). The decisions are the viewer's; drawing the
/// frames stays the viewer's.
/// </summary>
public sealed partial class QuestWorld
{
    private AreaTimedFidget? _fidgets;
    private readonly Dictionary<(AreaEntryIdentity Entry, int Palette), AreaBodyMoves> _fidgetStands = [];

    /// <summary>
    /// Arms the fidgets. Call before <see cref="StartAi"/>; a load keeps them (only the AI host is built again, by StartAi). The hero gets its knockdown's ARTs, whose stand and stunned
    /// poses time its plays.
    /// </summary>
    public AreaTimedFidget StartFidget()
    {
        _fidgets ??= new();
        StartKnockdown();
        WireFidgets();
        return _fidgets;
    }

    private void WireFidgets()
    {
        if (_fidgets is not null) Actions.Fidgets = () => _ai;
        WireRealSteps();
    }

    // The frame's real-time events, both owners at once: the turn-based event of the round host and the timed fidget's chain (ARC-DEV-4726).
    private void WireRealSteps()
    {
        if (_round is null && _fidgets is null) return;
        Driver.Frame.RealSteps = new AreaRealStepHost(() => null, () => _round?.StepEvent(),
            () => _fidgets is { } chain ? chain.Run(Session, Session.QueryClockSnapshot().PauseDisposition.Paused, FireTimedFidget) : null);
    }

    /// <summary>The results of the chain's events that listed critters.</summary>
    public List<AreaTimedFidgetResult> TimedFidgets { get; } = [];

    private void FireTimedFidget()
    {
        if (_ai is { } ai && TimedFidgetCells() is { } cells) TimedFidgets.Add(ai.TimedFidget(cells, _fidgets!));
    }

    /// <summary>The cells the chain lists in, around the hero, where the viewer's camera holds the view's middle.</summary>
    public AreaFidgetCells? TimedFidgetCells() => TimedFidgetCells(HeroCell);

    /// <summary>The same around the world cell <paramref name="middle"/>, as a view moved there.</summary>
    public AreaFidgetCells? TimedFidgetCells(CellCoord middle)
    {
        var at = Chart.ToChart(new(middle.X, middle.Y));
        var centre = AreaCellPicking.Center(at);
        return AreaFidgetCells.AroundViewMiddle(centre, OriginalComposition.PlayViewCentreY, Chart.OriginX, Chart.OriginY);
    }

    // The viewer's HeroIdleForRound: the grid settled, no route or walk run and no turn (the kit has no swing, spell goal or held stick here).
    private bool HeroIdle() => Hero.Session is AreaGridSession grid && grid.State.Phase == MovementPhase.Settled
        && !Actions.RouteFollowing && Actions.Runs.WalkRun is null && !Actions.Adapter.Turning;

    /// <summary>The stand clip a fidget of <paramref name="entity"/> plays; null when its ART does not read.</summary>
    public AiAnimationClip? FidgetStandClip(string entity)
    {
        if (entity == AiSchedulerRules.Pc) return HeroStandProfile() is { Idle: var idle } ? new(idle.FramesPerGroup, idle.RawFramesPerSecond) : null;
        if (_ai is not { } ai || !Map.TryGetRow(entity, out var row) || Area.Plan.Commands.FirstOrDefault(c => c.Identity == row.Key && c.Visual.Layer == AreaLayerKind.Body) is not { } command
            || Area.Snapshot.Visuals.FirstOrDefault(v => v.Key == command.Visual) is not { } visual) return null;
        var path = Area.ArtSources.GetValueOrDefault(visual.Entry.Source);
        var shown = ai.ShownWeapon(entity);
        var stand = AreaBodyMoveArt.FidgetStand(ai.Movers.Of(entity) is not null || ai.InCombatMode(entity), shown.Weapon,
            () => AreaBodyMoveArt.LoadArmed(visual, path, AreaBodyMoveArt.Stand, shown.Weapon, shown.Shield),
            () =>
            {
                if (!_fidgetStands.TryGetValue((visual.Entry, visual.RequestedPalette), out var moves)) _fidgetStands[(visual.Entry, visual.RequestedPalette)] = moves = AreaBodyMoveArt.Load(visual, path);
                return moves.Stand;
            });
        return stand is null ? null : new(stand.FramesPerGroup, stand.FramesPerSecond);
    }

    // The stand of the body the hero shows (ARC-RENDER-037): the knockdown's out of combat mode, in it the body showing its bare hands (the kit's hero wields nothing it draws).
    private ActorDiagnosticProfile? HeroStandProfile()
    {
        if (!Session.QueryCombatMode(SessionCombatant.Hero)) return HeroProfile;
        if (_fidgetCombatProfile is null && Session.QueryHero() is { } hero && HeroBody.For(hero.Race, hero.Gender)?.Armed(true, null, null) is { } armed)
            _fidgetCombatProfile = OwnArts(armed).Profile;
        return _fidgetCombatProfile;
    }

    private ActorDiagnosticProfile? _fidgetCombatProfile;

    /// <summary>The player's combat mode key: the session's toggle as the viewer's ToggleCombatMode asks it, in real time.</summary>
    public SessionCombatModeResult ToggleCombatMode() => Session.ToggleHeroCombatMode(Session.Version,
        SessionCombatModeContext.RealTime with { Entry = _ai }, new SessionCombatExit { Threats = ThreatsNow() });

    /// <summary>The right release of the game view with the pointer over the world cell <paramref name="pointer"/>.</summary>
    public AreaRightReleaseResult? RightRelease(CellCoord pointer)
    {
        var at = Chart.ToChart(new(pointer.X, pointer.Y));
        // ARC-DEV-4726: with the combat round host started the release is its own, the viewer's composition with the round's toggle.
        if (_round is { } round) return round.RightRelease(at);
        return AreaRightRelease.Apply(Session, Actions.Lying, HeroIdle(), Actions.Runs.FidgetRun is not null, _ => { },
            () => ToggleCombatMode(), () => Session.ToggleHeroConcealment(Session.Version), () => Actions.Requests.Apply(new StopRequest(at)));
    }
}
