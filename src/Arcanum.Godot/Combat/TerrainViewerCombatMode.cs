using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-COMBAT-004: the hero's combat mode in the AREA view, in real time (the viewer has no turn-based setting yet). The
// original Ready/Unready key R toggles it through the session (refused while the hero cannot: unconscious, stunned, dead);
// leaving goes through the exit gate, which the attack playing and an active NPC near the hero that fights it or its followers
// close (ARC-COMBAT-1935: the R key, the right release and the dialog start pass the AI host's threat scan, as the rest window does).
// A dialog start, the world map's opener (ARC-UI-1940, WM3: message 600 and no map when the gate refuses) and a map change leave combat mode first, as the source's dialog, world map and teleport do. Running in combat mode charges one fatigue
// every fifth run step of a move (fatigue-limiting and -draining heroes do not exist yet); a hero out of fatigue walks.
// The status line shows the mode and the hero's fatigue. In combat mode the original's left click attacks a living NPC;
// that click is ARC-COMBAT-005's, so a click still talks here, and the dialog leaves combat mode first. ARC-COMBAT-022: a right
// release in the world leaves combat mode too (WorldRightRelease).
public partial class TerrainViewerApp
{
    private protected string _combatModeNotice = "R toggles combat mode, a right click leaves it";
    // A macOS Ctrl+click, or a right release something else took: the release does nothing more.
    private bool _rightPressTaken;
    private (ObjectMark Session, long Revision, string Text)? _combatModeStatus;

    private protected bool CombatModeActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    private protected bool HeroInCombatMode => _areaSession is { } session && session.QueryHero() is not null && session.QueryCombatMode(SessionCombatant.Hero);

    /// <summary>The original Ready/Unready key (R) toggles the hero's combat mode on a fresh press. True when the key
    /// belongs to it, so it is not reported as a reserved, unimplemented original key.</summary>
    private bool RouteCombatModeKey(WorldKeyDecision decision)
    {
        if (!CombatModeActive || decision.Key != WorldKey.R) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _combatModeNotice = "R ignored: palette, dialog or UI focus owns input"; RefreshAreaStatus(); return true; }
        ToggleCombatMode();
        return true;
    }

    /// <summary>The toggle of the key R, the bar's Combat button and the right release: refused under attack it says so in the message window (0x54EBF0, ledger VC59); any other refusal is silent.</summary>
    private protected void ToggleCombatMode()
    {
        if (HeroCombat.ToggleCombatMode() == SessionCombatModeRefusal.UnderAttack) PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, UnderAttackLine()), "under attack");
    }

    private protected string UnderAttackLine() => (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).Text(AreaGameBarTexts.UnderAttackMessage);

    /// <summary>The game view's right release (0x54DE50) over the world, the bar and the portraits, whose windows do not consume it: a follower's open menu takes it and closes (ARC-DEV-280, 0x56AC47), else it acts (<see cref="WorldRightRelease"/>); one that closed no cursor puts a held item back.</summary>
    private void GameViewRightRelease(Vector2 screen)
    {
        if (_followerPortraits is { MenuShown: true } menu) menu.CloseMenu();
        else WorldObservation(() => { if (!WorldRightRelease(screen)) GameCursorRightRelease(); });
        _rightPressClosedWindow = false;
    }

    // The portraits' strip keeps the release of its own press; one of a Ctrl+click (macOS' left click) or one a hotkey slot took is none here.
    private void PortraitRightRelease(Vector2 screen) { if (!_rightPressTaken) GameViewRightRelease(screen); }

    /// <summary>
    /// The game view's mouse right release under the world press's guards: it closes an open target cursor and does nothing else (<see cref="RightReleaseClosesTarget"/>, then true); a follower's open menu takes no release.
    /// A cursor over the inventory window keeps the world's gate closed; the release beside the window closes it all the same.
    /// The rest is <see cref="AreaHeroCombatHost.RightRelease"/>. The hero turns only toward a point of the view itself: under the bar, a portrait or another window there is no tile to turn to (0x5517A0, R6917-2).
    /// </summary>
    private protected bool WorldRightRelease(Vector2 screen)
    {
        if (!CombatModeActive || _areaSession is null) return false;
        if (GameViewReleaseClosesTarget()) return true;
        // The gate opens two frames after a window closed; a quick click whose own press closed it does not wait for that.
        if (!(_rightPressClosedWindow ? WorldOwnsClick : WorldClickInputOpen) || AreaTransferPending || TargetCursorOpen || _followerPortraits is { MenuShown: true }) return false;
        var chart = _canvas is null || WindowAboveCovers(this, int.MinValue, screen) ? (Vector2?)null : _canvas.GetGlobalTransformWithCanvas().AffineInverse() * screen;
        HeroCombat.RightRelease(chart is { } at ? AreaCellPicking.Pick(new(at.X, at.Y)) : null, ToggleCombatMode);
        return false;
    }

    // The gate of the world's presses, which a cursor over the inventory window keeps closed though the release beside the window counts.
    private bool GameViewReleaseClosesTarget() => (TargetOverInventory ? _worldFocused && !PanelOutsideStackOpen : WorldClickInputOpen && !AreaTransferPending) && RightReleaseClosesTarget();

    // The right button went down over the bar, whose controls take the press and with it the release (Godot sends both to one control). A press that reaches the world or the black clears it.
    private bool _rightPressOnBar, _rightPressClosedWindow;

    private void ForgetBarRightPress() => _rightPressOnBar = false;

    // The right release under way is no game view's, wherever its press was: a hotkey slot took the held item with it, or its drag ended before it in a throw (R6526-2).
    private void TakeRightRelease() => (_rightPressOnBar, _rightPressTaken) = (false, true);

    /// <summary>
    /// R6913-1, R6917-1: the bar, its buttons and the windows of the hidden bar do not consume a right release, so the game view acts on it as on one over the world. The bar's controls stop the mouse, so the release is passed on here.
    /// The press may first close a window (<see cref="HandleRightPressOverWindow"/>); the release after it finds the game view's own mode and acts (R6917-3).
    /// A release that ends a hotkey drag never comes here (<see cref="AreaHotkeyBarView"/> takes it, 0x57E8D0), nor does a Ctrl+click of macOS, a left click.
    /// </summary>
    private void PassBarRightButton(InputEventMouseButton right)
    {
        var passes = !right.Pressed && _rightPressOnBar;
        if (right.Pressed) (_rightPressTaken, _rightPressClosedWindow) = (right.CtrlPressed, HandleRightPressOverWindow(right.Position, right.CtrlPressed));
        _rightPressOnBar = right.Pressed && (_rightPressClosedWindow || !right.CtrlPressed && BarTakesPointer(right.Position));
        if (passes) GameViewRightRelease(right.Position);
    }

    // The shown bar's strips with their parts, and what stands over them or in their place: the combat panel, the hidden bar's hotkey window, message popup and compact gauges.
    private protected bool BarTakesPointer(Vector2 at) => _gameBarPanel?.StripTakesPointer(at) == true
        || new CanvasLayer?[] { _combatHud, _hiddenHotkeys, _messagePopupView, _heroGauges }.Any(window => window is not null && WindowAboveCovers(window, int.MinValue, at));

    private protected bool LeaveCombatModeForDialog() => HeroCombat.LeaveForDialog();

    private void LeaveCombatModeForWorldMap() => HeroCombat.LeaveForWorldMap();

    /// <summary>The gait a step starts with: a hero out of fatigue walks (the source's step cost), and a concealed hero runs only
    /// as a master of prowling (ARC-SKILLS-008).</summary>
    // ARC-WORLD-087: from encumbrance level 4 the hero walks too (ledger WE9); under the Original rules a run that has begun runs on (ARC-WORLD-5393, VG6).
    // ARC-RENDER-2539 (0x42EDC0): a concealed hero below prowling expert steps the stealth walk (animation 3), a run wanted ignored.
    private protected MovementGait StepGait() => HeroSneaks() ? MovementGait.Sneak
        : _worldGait == MovementGait.Run && (HeroFatigue() is <= 0 || !StealthAllowsRun() || _areaSession?.QueryHeroCarry() is { CanRun: false } && HeroRunsHost()?.OverloadedRunRunsOn != true)
        ? MovementGait.Walk : _worldGait;

    private int? HeroFatigue() => _areaSession?.QueryHeroLife()?.Status.Fatigue;

    private void ObserveCombatRunSteps(GridAdvance advance) => HeroCombat.ObserveRunSteps(advance);

    /// <summary>The hero leaves combat mode with a map change (the source's teleport).</summary>
    private protected void LeaveCombatModeForMapChange() => HeroCombat.LeaveForMapChange();

    private string CombatModeStatus()
    {
        if (!CombatModeActive) return string.Empty;
        var session = _areaSession!;
        if (_combatModeStatus is not { } cached || !ReferenceEquals(cached.Session, ObjectMark.Of(session)) || cached.Revision != session.Version.Revision)
        {
            var text = session.QueryHero() is null ? "combat mode: needs a hero"
                : $"combat mode: {(session.QueryCombatMode(SessionCombatant.Hero) ? session.QueryCombatRound() is null ? "ON (real time)" : "ON (turn-based)" : "off")}, fatigue {HeroFatigue()}/{session.QueryHeroLife()?.Status.MaxFatigue}";
            _combatModeStatus = cached = (ObjectMark.Of(session), session.Version.Revision, text);
        }
        return $" | {cached.Text} ({_combatModeNotice})";
    }
}
