using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-COMBAT-020: the turn-based round in the AREA view, over the session's round domain (ARC-COMBAT-003). Space toggles the
// turn-based setting (on only for an active hero, ledger RT4; off by default, as the original's setting); with the hero in combat
// mode the toggle starts or ends a round, and R entering combat mode with the setting on starts one. In a round each step the hero
// starts, its attack, a pickup, a loot, a door's use, a cast, a heal and a lock pick charge its action points; a refused charge stops
// the action and passes the turn on (ledger TB9, CT1–CT3). E on the hero's own subturn, with the hero idle, ends it (CT5). With the
// map's AI host (ARC-WORLD-095) an NPC acts in its own subturn: its subturn hook asks its AI, its goal run walks and attacks while
// paying action points, and the subturn passes on when it starts nothing more; without one (automated runs keep the AI off) an
// NPC's subturn ends at once (the original's no-animation path, TB5). Each round end moves the clock one game second; the event pump
// fires the recovery timers then. The hero's other commands wait for its own subturn; companions stand while a round runs.
public partial class TerrainViewerApp
{
    // The original's turn-based setting (default off); a user preference since ARC-UI-013, set on when a quick load brings a round.
    private protected bool _turnBasedSetting;
    private protected string _turnBasedNotice = "Space toggles turn-based";
    // Round events the host has seen (the smoke reads them).
    private protected readonly List<SessionCombatEvent> _roundLog = [];
    private AreaHeroCombatHost? _heroCombatHost;

    /// <summary>ARC-DEV-4726: the hero's combat mode and turn-based round (<see cref="AreaHeroCombatHost"/>).</summary>
    private protected AreaHeroCombatHost HeroCombat => _heroCombatHost ??= new(new ViewerCombatLive(this));

    private bool InTurnBasedRound => HeroCombat.InRound;

    private protected SessionCombatModeContext CombatModeContext() => HeroCombat.Context();

    /// <summary>Space (the original's turn-based toggle, on the press) and E (the end of the hero's subturn, on the release).</summary>
    private bool RouteTurnBasedKey(WorldKeyDecision decision)
    {
        if (!CombatModeActive || decision.Key is not (WorldKey.Space or WorldKey.E)) return false;
        if (decision.Echo || decision.Pressed != (decision.Key == WorldKey.Space)) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _turnBasedNotice = $"{decision.Key} ignored: palette, dialog or UI focus owns input"; RefreshAreaStatus(); return true; }
        if (decision.Key == WorldKey.Space) HeroCombat.ToggleTurnBased(); else EndHeroSubturn();
        return true;
    }

    /// <summary>A round that just began stops the hero's walk and approaches (the original interrupts animations at its start).</summary>
    private void InterruptForRound()
    {
        StopWorldRoute("ROUTE_STOPPED_BY_ROUND");
        CancelAreaUseApproach("a turn-based round began"); CancelTalkApproach("a turn-based round began"); CancelInventoryApproach("a turn-based round began");
        if (!AttackPlaying) CancelAreaAttack("a turn-based round began");
    }

    private void ResumeLoadedRound() => HeroCombat.ResumeLoadedRound();

    private void EndHeroSubturn() => HeroCombat.EndSubturn();

    private void ProcessTurnBasedRound() => HeroCombat.Frame();

    private long? RunTurnBasedStepEvent() => HeroCombat.StepEvent();

    /// <summary>The hero runs no action: settled, no walk, attack, cast, turn (goal 53) or held stick.</summary>
    private protected bool HeroIdleForRound() => HeroCombat.HeroIdle;

    /// <summary>A hero's action other than a step (attack, pickup, loot, use): true when it goes ahead; a refusal is shown.</summary>
    private protected bool ChargeHeroAction(int cost, string what) => HeroCombat.ChargeAction(cost, what);

    /// <summary>The round's world for a session call (null outside the AREA view with a combat host and a hero actor).</summary>
    private protected ISessionCombatWorld? CombatWorldOrNull() => InTurnBasedRound && _combatHost is not null && _worldActor.Session is AreaGridSession ? AreaCombatWorldNow() : null;

    private protected AreaCombatWorld AreaCombatWorldNow() => new(CurrentAreaMap, AreaScanCritters, AreaCombatantFacts);

    private AreaInventoryMap? ShownInventoryMap() => _inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap);

    private IReadOnlyList<AreaScanCritter> AreaScanCritters() =>
        AreaRoundScan.Critters((AreaGridSession)_worldActor.Session!, ShownInventoryMap(), AreaRemovedObjects(), _areaCompanions, _aiHost, HeroCombat.SectorEntries);

    private SessionCombatantFacts? AreaCombatantFacts(string entity) => AreaRoundScan.Facts(_areaSession!, _combatHost!, ShownInventoryMap(), AreaIsRemoved, entity);

    private void SyncTurnBasedSetting(GameSessionOwner session) => HeroCombat.SyncSetting(session);

    private void LogRound(IReadOnlyList<SessionCombatEvent> events)
    {
        foreach (var e in events)
        {
            _roundLog.Add(e);
            GD.Print($"ARC-COMBAT-020 round-event kind={e.Kind} who={e.Combatant?.ToString() ?? "-"} value={e.Value}");
        }
        if (_roundLog.Count > 4096) _roundLog.RemoveRange(0, _roundLog.Count - 4096);
    }

    private string TurnBasedStatus() => !CombatModeActive || _areaSession?.QueryHero() is null ? ""
        : " | " + AreaTurnBased.Status(_turnBasedSetting, _areaSession.QueryCombatRound(), c => c.Entity ?? "hero") + $" ({_turnBasedNotice})";

    // The viewer's side of the hero's combat mode and round.
    private sealed class ViewerCombatLive(TerrainViewerApp app) : IHeroCombatLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public bool Active => app.CombatModeActive;
        public AreaGridSession? Grid => app._worldActor.Session as AreaGridSession;
        public AreaRouteSource? HoverRouteSource(AreaGridSession grid) => app.RouteSourceFor(grid);
        public bool HasCombat => app._combatHost is not null;
        public int Map => app.CurrentAreaMap;
        public IEnumerable<(string Entity, CellCoord World)> Companions() => app._worldActor.Session is AreaGridSession grid
            ? AreaRoundScan.Companions(grid, app._areaCompanions).Select(c => (c.Entity, c.World)) : [];
        public AreaCompanionGroup? CompanionGroup => app._areaCompanions;
        public AreaAiHost? BuiltAi => app._aiHost;
        public bool TurnBasedSetting { get => app._turnBasedSetting; set => app._turnBasedSetting = value; }
        public void SaveTurnBasedSetting(bool value, bool chosen) => app.SaveGameSettings(app._gameSettings with { TurnBased = value, CombatModeChosen = chosen || app._gameSettings.CombatModeChosen });
        public ISessionCombatWorld World() => app.AreaCombatWorldNow();
        public AreaAiHost? Ai() => app.AreaAiHostNow();
        public SessionCombatExit CombatExit() => app.CombatExitFacts();
        public AreaHeroActionFacts Action() => new(app._worldActor.Session is AreaGridSession { State.Phase: MovementPhase.Settled },
            app._attack is not null, app._spellGoal is not null, app._stickHeld, app.HeroTurning, app.HeroWalking);
        public bool AttackPlaying => app.AttackPlaying;
        public bool Casting => app._spellGoal is not null;
        public bool Lying => app._heroKnockdown.Lying;
        public bool Fidgeting => app.HeroRunsHost()?.FidgetRun is not null;
        public bool HasFrameSource => app.HasFrameSource;
        public bool FramePending => app.AreaTransferPending || app._worldResetPending || app._worldReloadPending || app._worldLifecycleSession is not null;
        public void CancelAttack(string why) => app.CancelAreaAttack(why);
        public void InterruptForRound() => app.InterruptForRound();
        public void StopRoute(string reason) => app.StopWorldRoute(reason);
        public void WriteHeroLocation(CellCoord cell)
        {
            if (app._worldActor.Session is AreaGridSession grid) app.WriteHeroLocation(grid, cell);
        }
        public void Charged(string what, int cost, AreaHeroCharge charge) { } // the status line and the log say it
        public void TurnBasedNotice(string text) => app._turnBasedNotice = text;
        public void CombatModeNotice(string text) => app._combatModeNotice = text;
        public void OutOfFatigue() { app.SetWorldGait(MovementGait.Walk, "out of fatigue"); app._combatModeNotice = "out of fatigue: walking"; }
        public void ConcealmentLeft(GameSessionFailure? failure)
        {
            app._prowlNotice = failure is { } why ? $"prowl refused: {why}" : "prowling off (right click)";
            app.BindGaitPalette(); app.RefreshReadyStatus();
        }
        public HeroRequestResult StopHero(CellCoord? pointer) => app.HeroRequests.Apply(new StopRequest(pointer));
        public void Refresh() => app.RefreshAreaStatus();
        public void Log(string line) => GD.Print(line);
        public void LogRound(IReadOnlyList<SessionCombatEvent> events) => app.LogRound(events);
    }
}
