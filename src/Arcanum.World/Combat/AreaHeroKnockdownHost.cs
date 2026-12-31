using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>What the drawn hero looks like this frame, as far as the knockdown needs it: the shown map, the hero's body and whether it stands on its cell.</summary>
/// <param name="Generation">The loaded map window's generation: another one rebases the knockdown.</param>
/// <param name="Profile">The hero body's ARTs.</param>
/// <param name="Settled">No step is under way.</param>
/// <param name="Facing">The movement's facing.</param>
/// <param name="StandingFacing">The facing a standing hero shows (a turn in place counts).</param>
public readonly record struct AreaKnockdownBody(long Generation, ActorDiagnosticProfile Profile, bool Settled, int Facing, int StandingFacing);

/// <summary>ARC-DEV-4516: what the hero's knockdown asks of its host (the viewer and the quest kit).</summary>
public interface IHeroKnockdownLive
{
    /// <summary>The session, or null without one.</summary>
    GameSessionOwner? Session { get; }
    /// <summary>The hero drawn on an AREA map, or null when none is.</summary>
    AreaKnockdownBody? Body { get; }
    /// <summary>The world clock in milliseconds.</summary>
    long Milliseconds { get; }
    /// <summary>The "violence filter" setting (the dying animation's choice).</summary>
    bool ViolenceFilter { get; }
    /// <summary>The hero's knock-down, get-up or dying run on the goal table, or null.</summary>
    GoalRun? DownRun { get; }
    /// <summary>The art the AI host's nodes wrote for the hero (its stun or fidget frames), or null.</summary>
    (int Animation, int Frame)? HeroArt { get; }
    /// <summary>A turn-based round runs with the hero in combat mode.</summary>
    bool InTurnBasedRound { get; }
    /// <summary>Pays the get-up's action points in a round; false refuses (the subturn passes).</summary>
    bool ChargeGetUp(int actionPoints);
    /// <summary>The hero went down: what it was doing ends.</summary>
    void StopHeroForKnockdown();
    /// <summary>The hero shows its standing art again (the stun nodes wrote the stunned art).</summary>
    void ClearHeroArt();
    /// <summary>ARC-RENDER-5593 (WO7): the hero stands on its feet again: the get-up's end node writes the hero's pixel offset 0, 0.</summary>
    void GotUp() { }
    /// <summary>The hero's dying animation starts (ledger DA3): its dying sound plays, of the kind the animation names. A hero that dies lying in its fall plays none.</summary>
    void DyingStarts(int animation) { }
    /// <summary>One diagnostic line.</summary>
    void Log(string line);
}

/// <summary>
/// ARC-COMBAT-021: the AREA hero (exterior, cave and map mode; real time and turn-based) falls when the session makes it unconscious
/// (fatigue at or below 0, 0x45D800) and gets up when the recovery brings it round, as the original (ledger UC1–UC4; <see cref="AreaHeroKnockdown"/>).
/// Going down stops what the hero was doing; while it lies (falling, down, getting up) it takes no world command (the original's world press handler
/// 0x54ED30 returns at once for a PC that is not active, 0x45D790). In a turn-based round the hero gets up only on its own subturn, paying the
/// get-up's 5 action points (A3, CT3); in Original a conscious hero is asked once, 200 ms after the fall, in real time too, and stands at once when the get-up is refused (<see cref="FirstGetUp"/>). ARC-DEV-4516: the drive of the fall over the session, moved out of the viewer; Godot-free.
/// </summary>
public sealed class AreaHeroKnockdownHost
{
    private readonly IHeroKnockdownLive _live;
    private readonly AreaHeroKnockdown _knockdown = new();
    // The session's identity and the map generation the knockdown follows (no reference to the result, which a reload must free).
    private (GameSessionOwnerIdentity? Session, long? Generation, ActorDiagnosticProfile? Profile) _for;
    private long? _ms;
    // The death whose dying animation has started (its sound played) or was found under way (a load).
    private bool _dyingStarted;
    private int _octant;
    // ARC-DEV-189 (MIG13 S13c): the hero's knock-down goal (62) forces the fall while it runs: a knock-down result leaves the hero conscious, so its life state alone does not show it.
    private bool _forcedDown;
    // ARC-COMBAT-1793: the dying animation (7, 17, 18 or 19) the hero's dying goal (31) named at its death, read from the goal's frame before the fall starts; 0 when none was seen (a hero that was already
    // down when killed, a death found at a rebase after a load or a map change, a goal the host did not run): the hero then falls plain, as before.
    private int _dyingAnimation;
    // The stage the hero was in when its death was first seen (null while alive): a hero that already lay or fell keeps the fall whatever its goal's frame says (a conscious hero lying in its fall has no goal 62 left to mark it).
    private AreaKnockdownStage? _deathFrom;

    // An order found the hero in a cut fall and waits until it stands.
    private bool _risesForOrder;
    // How long a hero whose fall ended conscious has lain, until his one get-up is asked for; null: none waits.
    private long? _lainMs;
    // The facing of the last step in a cut fall.
    private int? _cutFacing;

    public AreaHeroKnockdownHost(IHeroKnockdownLive live) => _live = live ?? throw new ArgumentNullException(nameof(live));

    /// <summary>Where the hero is in its knockdown.</summary>
    public AreaKnockdownStage Stage => _knockdown.Stage;

    /// <summary>Whether the machine has the hero off its feet (falling, down or getting up).</summary>
    public bool Lying => _knockdown.Lying;

    /// <summary>The pose the hero is drawn in, or null when the movement draws it (the last <see cref="Tick"/>'s).</summary>
    public (ActorDiagnosticAction Action, int Octant, int Frame)? Pose { get; private set; }

    /// <summary>The knock-down goal forces the fall.</summary>
    public bool ForcedDown => _forcedDown;

    /// <summary>The knock-down goal's step forces the fall (true) or releases it (false).</summary>
    public void ForceDown(bool on) => _forcedDown = on;

    /// <summary>The fall has played to its last frame and the hero lies.</summary>
    public bool FellDown => _knockdown.Stage == AreaKnockdownStage.Down || FallCut;

    /// <summary>The hero's own sheet cut its fall (<see cref="InterruptForSheet"/>): it stays on the frame of that moment.</summary>
    public bool FallCut => _knockdown.Held;

    /// <summary>The hero lies dead: the last step of its dying goal (0x42FF40) gave its body the flat flag (0x4), which being brought back takes away at once (0x4B58C0). A knocked-out hero lies upright.</summary>
    public bool LiesFlat => FellDown && Died;

    // Dead by damage: a hero the place alone reads as dead stands where it is (LifeStatus.DeadOnlyHere).
    private bool Died => _live.Session?.QueryHeroLife()?.Status is { IsDead: true, DeadOnlyHere: false };

    /// <summary>The hero stands on its feet: nothing falls, lies or gets up.</summary>
    public bool StandsUp => !_knockdown.Lying;

    /// <summary>
    /// The dead hero's fall has not ended yet, so its pool of blood waits for it. A hero raised under its fall waits no more: the original's dying goal goes on over the raise and leaves the pool (ledger BP11); it ends early here.
    /// </summary>
    public bool DyingPending => Died && _knockdown.Stage is AreaKnockdownStage.Standing or AreaKnockdownStage.Falling;

    /// <summary>The hero lies or is down in the session: it takes no world command.</summary>
    // ARC-DEV-189: a knock-down result on a conscious hero lies from the start of its goal 62 (the forced fall), before the drawn fall plays; the get-up stage is the machine's Lying.
    // A conscious hero whose fall was cut takes orders (the original's press asks only for an active PC): the order gets it up first (RisesForOrder).
    public bool LyingDown => _knockdown.Lying && (!FallCut || _risesForOrder) || _forcedDown || _live.Session?.QueryHeroLife()?.Status is { IsDead: true } or { IsUnconscious: true }
        || _live.DownRun is { Bottom.Goal: GoalType.KnockDown };

    /// <summary>
    /// The original's open of the hero's own sheet (0x5597C0) ends its knock-down and get-up (ledger R6875-1 to R6875-3; the Original setting, <c>InterfaceRuleProfile.SheetEndsHeroFall</c>). The knock-down goal has no end node, so a fall under way
    /// stays on its frame; the get-up's end node, which the wait after the fall has too, shows the standing art at once. No action points are paid or given back. A fainted hero that lies has no run left, and on another's subturn no sheet opens there. False when the fall plays on (Steamwoven, or nothing to end); after true the caller ends the runs.
    /// </summary>
    public bool InterruptForSheet()
    {
        if (_live.Session?.QueryHeroLife()?.Status is not { IsDead: false } status || !_live.Session.Rules.Interface.SheetEndsHeroFall
            || _live.InTurnBasedRound && _live.Session.QueryCombatRound() is not { Actor.IsHero: true }) return false;
        _forcedDown = false;
        if (_knockdown.Stage == AreaKnockdownStage.Falling)
        {
            // A new fall: the order that got the hero up from the last one is over.
            if (!FallCut) _risesForOrder = false;
            _knockdown.Hold();
        }
        else if (_knockdown.Stage == AreaKnockdownStage.GettingUp || FellDown && !status.IsUnconscious) StandAtOnce();
        else return true;
        LogStage(status, _live.Body?.Profile, FallCut ? "cut by the sheet" : "stood up by the sheet");
        return true;
    }

    /// <summary>
    /// What an order's run finds: the original's order nodes push the get-up when the fall's art shows (0x426F10), and the order goes on after it. A get-up that may not begin (0x42E590: not the hero's subturn, not active, or its action
    /// points unpaid) ends the whole run, and its end node writes the standing art (ledger R6875-3).
    /// </summary>
    public HeroOrderRise RisesForOrder()
    {
        if (FallCut && !_risesForOrder)
        {
            if (!MayGetUp()) { StandAtOnce(); return HeroOrderRise.Refused; }
            _risesForOrder = true;
            _knockdown.LetRise();
        }
        return _risesForOrder ? HeroOrderRise.Rising : HeroOrderRise.Stands;
    }

    /// <summary>
    /// What a stun's step finds in Original (ledger R6881-1, R6881-2; <c>CombatAnomalyProfile.RefusedGetUpStands</c>). With the fall's art on a conscious hero the stun asks for the get-up first (0x426F10), whose begin refuses a stunned critter (0x42E590): the
    /// run ends there, so the stun is lost and he stands. In the wait after the fall the stun has interrupted the get-up's own goal, whose end node (0x42B090) stood him up: the stun plays. In Steamwoven the stun lasts and he lies until it ends.
    /// True when the stun is lost: the caller ends it.
    /// </summary>
    public bool LosesStun()
    {
        if (_live.Session is not { } session || !session.Rules.Combat.RefusedGetUpStands
            // A goal's step can come before the first Tick after a load or on a new map: the fall is the old hero's until that Tick rebases it.
            || _for.Session != session.Version.Owner || _for.Generation != _live.Body?.Generation
            // As in Tick, a hero the place alone reads as dead counts as alive.
            || session.QueryHeroLife()?.Status is not { IsUnconscious: false } status || status is { IsDead: true, DeadOnlyHere: false }
            || _knockdown.Stage is not (AreaKnockdownStage.Falling or AreaKnockdownStage.Down)) return false;
        var lost = _lainMs is null;
        _lainMs = null;
        StandAtOnce();
        LogStage(status, _live.Body?.Profile, lost ? "stun lost" : "stunned in the wait");
        return lost;
    }

    private bool StunRuns => _live.Session?.QueryGoals().RunsOf(AiSchedulerRules.Pc).Any(AreaHeroRunsHost.IsHeroStun) == true;

    private void StandAtOnce() { _knockdown.Rebase(false, null); _risesForOrder = false; _live.GotUp(); }

    /// <summary>
    /// Whether the hero's fall or get-up can go on playing, so a knock-down or get-up run may keep waiting for it: an AREA map with a hero drawn, and for the get-up a hero that is active and, in a turn-based round,
    /// on its own subturn (a refused charge passes the turn: the run ends, the host's own rule tries again on a later subturn).
    /// </summary>
    public bool MayWait(bool getUp)
    {
        if (_live.Body is null || _live.Session?.QueryHeroLife()?.Status is not { } status) return false;
        // The dying goal of a hero raised under it has no fall left to wait for (ledger R6321-1).
        if (!getUp) return status.IsDead || _live.DownRun is not { Bottom.Goal: GoalType.Dying };
        return status.IsActive && (!_live.InTurnBasedRound || _live.Session.QueryCombatRound() is { Actor.IsHero: true });
    }

    /// <summary>A conscious hero lying down gets up when it is active (UC3: not stunned, paralysed or stoned either): in real
    /// time; in a turn-based round only on its own subturn and when the get-up's action points are paid (A3; a refusal passes the
    /// subturn as any refused charge).</summary>
    private bool MayGetUp()
    {
        if (_live.Session?.QueryHeroLife()?.Status is not { IsActive: true }) return false;
        if (!_live.InTurnBasedRound) return true;
        return _live.Session.QueryCombatRound() is { Actor.IsHero: true } && _live.ChargeGetUp(TurnBasedRules.GetUpCost);
    }

    // The wait for the one get-up begins when the fall ends with the hero conscious; a stun in the fall has ended the goal that would wait.
    private void FallEnded(LifeStatus status) { if (_knockdown.Stage == AreaKnockdownStage.Down && status is { IsDead: false, IsUnconscious: false } && !StunRuns) _lainMs = 0; }

    /// <summary>
    /// The one get-up of a conscious hero after his fall, in Original, in a round and in real time (ledger R6878-1 to R6878-3): 200 ms after the fall its goal takes the place of the knock-down's (0x42E460), and a begin that is refused (0x42E590) ends in the
    /// standing art (0x42B090). True when it may begin (in a round: paid), false while it waits or when it was refused (he stands then); null: the ordinary rule asks (<see cref="MayGetUp"/>).
    /// </summary>
    private bool? FirstGetUp(LifeStatus status, long elapsed, bool down)
    {
        if (status.IsDead || status.IsUnconscious || _knockdown.Stage != AreaKnockdownStage.Down || _live.Session?.Rules.Combat.RefusedGetUpStands != true) _lainMs = null;
        if (_lainMs is not { } lain) return null;
        // A stun has ended the goal that waits: its first step stands him up (LosesStun).
        if (StunRuns) return false;
        _lainMs = lain += elapsed;
        if (down || lain < AiExecutorRules.KnockDownGetUpWaitMs) return false;
        _lainMs = null;
        if (MayGetUp()) return true;
        _knockdown.Rebase(false, null);
        return false;
    }

    /// <summary>Per world frame, before the hero's input: follows the session hero's consciousness and moves the fall or the get-up on
    /// by the world clock, and leaves what to draw in <see cref="Pose"/>.</summary>
    public void Tick()
    {
        if (_live.Body is not { } body || _live.Session is not { } session || session.QueryHeroLife()?.Status is not { } status)
        {
            // No hero drawn on an AREA map: nothing lies, and the next one is rebased.
            if (_knockdown.Lying) _knockdown.Rebase(false, null);
            _forcedDown = false;
            _for = default;
            Pose = null;
            return;
        }
        if (status.DeadOnlyHere) status = status with { IsDead = false };
        var profile = body.Profile;
        static AreaKnockdownClip? Clip(ActorDiagnosticResource? art) => art is null ? null : new(art.FramesPerGroup, art.RawFramesPerSecond);
        var (fall, getUp) = (Clip(profile.FallDown), Clip(profile.GetUp));
        var down = status.IsDead || status.IsUnconscious || _forcedDown;
        var rebased = false;
        var now = _live.Milliseconds;
        if (_for.Session != session.Version.Owner || _for.Generation != body.Generation)
        {
            // A new session or map (a load, a transfer, a window move): a hero down already lies, none falls. A forced fall belongs to a run of the old session.
            _forcedDown = false;
            // A new session drops the dying animation; a window move or transfer of the same session keeps it (the dead hero's corpse keeps its bloody pose).
            if (_for.Session != session.Version.Owner) { _dyingAnimation = 0; _deathFrom = null; _dyingStarted = false; }
            rebased = true;
            down = status.IsDead || status.IsUnconscious;
            _knockdown.Rebase(down, fall);
            _octant = body.Facing;
            _ms = now;
            if (down) LogStage(status, profile, "rebase");
        }
        else if (!ReferenceEquals(_for.Profile, profile) && _knockdown.Lying && !FallCut)
        {
            // Another body (its ARTs read, armour changed): the lying hero keeps its stage on the new body's last fall frame.
            var fell = _knockdown.Stage != AreaKnockdownStage.Down;
            _knockdown.Rebase(down || _knockdown.Stage != AreaKnockdownStage.GettingUp, fall);
            if (fell) FallEnded(status);
        }
        _for = (session.Version.Owner, body.Generation, profile);
        // ARC-COMBAT-1793: a hero killed standing (or getting up) plays the dying animation its dying goal names (the goal's frame, the starter 0x435080); a hero that already lies or falls keeps its fall, as an NPC does (0x45D730; DiedInFall):
        // the goal's count says so for an unconscious or knocked-down one, and the stage the death was first seen in for a conscious one lying in the fall (its goal 62 is gone). The goal may start a frame late (a kill inside a spell run
        // waits for the spell system's end), so the frame is read whenever it shows, until the plain fall has reached its end. A death found at a rebase (a load kept the goal) reads it in the rebase's own frame.
        var raised = _deathFrom is not null && !status.IsDead;
        if (!status.IsDead) { _dyingAnimation = 0; _deathFrom = null; _dyingStarted = false; }
        else
        {
            _deathFrom ??= rebased ? AreaKnockdownStage.Standing : _knockdown.Stage;
            if (_dyingAnimation == 0 && _deathFrom is AreaKnockdownStage.Standing or AreaKnockdownStage.GettingUp && (rebased || _knockdown.Stage != AreaKnockdownStage.Down)
                && _live.DownRun is { Bottom: { Goal: GoalType.Dying, Count: 0 } dying })
                _dyingAnimation = DyingAnimationRules.Chosen(dying.Animation, _live.ViolenceFilter);
        }
        var dyingArt = status.IsDead ? profile.DyingArt(_dyingAnimation) : null;
        if (dyingArt is { Resource: var dyingResource } && Clip(dyingResource) is { } dyingClip && dyingClip != fall)
        {
            fall = dyingClip;
            // A dead hero lying already (a goal a load kept) lies on the last frame of the bloody ART.
            if (_knockdown.Stage == AreaKnockdownStage.Down && _knockdown.Frame != dyingClip.Frames - 1) _knockdown.Rebase(true, fall);
        }
        var elapsed = Math.Max(0, now - (_ms ?? now));
        _ms = now;
        var settled = body.Settled;
        if (!_knockdown.Lying && down && settled) _octant = body.Facing;
        // A turn of the hero in a cut fall (goal 53, 0x42C440) turns the art it shows.
        if (FallCut && _cutFacing is { } facing && facing != body.StandingFacing) _octant = body.StandingFacing;
        _cutFacing = FallCut ? body.StandingFacing : null;
        var wasLying = _knockdown.Lying;
        var stage = _knockdown.Stage;
        // Ledger R6321-1 (0x4B58C0): the raise writes the standing art first: no get-up plays and no action points are paid.
        if (raised) { _forcedDown = false; down = status.IsUnconscious; _knockdown.Rebase(false, null); }
        if (DiedInFall(status) && (wasLying || settled)) _knockdown.Rebase(true, fall);
        // A faint gets up by its recovery (UC2), whatever cut its fall.
        // The payment of an order's get-up that knocked the hero out is spent.
        if (status.IsUnconscious) { _risesForOrder = false; _knockdown.LetRise(); }
        // The order that gets a cut fall up has paid for it already.
        var first = FirstGetUp(status, elapsed, down);
        _knockdown.Tick(elapsed, down, settled, first is { } may ? () => may : _risesForOrder && FallCut ? () => true : MayGetUp, fall, getUp);
        if (stage != AreaKnockdownStage.Down) FallEnded(status);
        if (!wasLying && down) _live.StopHeroForKnockdown();
        if (_knockdown.Stage is AreaKnockdownStage.Standing or AreaKnockdownStage.Down) _risesForOrder = false;
        if (_knockdown.Stage != stage) LogStage(status, profile, "tick");
        if (_dyingAnimation != 0 && !_dyingStarted && (rebased || _knockdown.Lying))
        {
            _dyingStarted = true;
            if (!rebased) _live.DyingStarts(_dyingAnimation);
        }
        // A conscious hero gets up by this machine with no goal 63 on the table, so the get-up's end is told here (a body without a get-up ART stands up at once).
        if (wasLying && !_knockdown.Lying) _live.GotUp();
        (ActorDiagnosticAction, int, int)? pose = _knockdown.Stage switch
        {
            // ARC-COMBAT-1793: a dead hero shows the bloody dying ART its goal named when this body has it, else the plain fall.
            AreaKnockdownStage.Falling or AreaKnockdownStage.Down when fall is { } clip => (dyingArt?.Action ?? ActorDiagnosticAction.FallDown, _octant, Math.Min(_knockdown.Frame, clip.Frames - 1)),
            AreaKnockdownStage.GettingUp when getUp is not null => (ActorDiagnosticAction.GetUp, _octant, _knockdown.Frame),
            _ => null,
        };
        // ARC-COMBAT-1741: the hero's stun run writes the stunned art (animation 23) frame by frame; a hero standing in it is drawn in that pose, facing where it stood.
        if (pose is null && _live.HeroArt is { Animation: AreaFallenPoses.Stunned } stunnedArt && settled)
            pose = (profile.StunArt.Action, body.StandingFacing, Math.Clamp(stunnedArt.Frame, 0, profile.StunArt.Resource.FramesPerGroup - 1));
        // ARC-COMBAT-3979: the hero's timed random fidget plays its stand ART frame by frame.
        if (pose is null && settled && _live.HeroArt is { Animation: TimedFidgetRules.StandAnimation } fidgetArt)
            pose = (ActorDiagnosticAction.Idle, body.StandingFacing, Math.Clamp(fidgetArt.Frame, 0, profile.Idle.FramesPerGroup - 1));
        Pose = pose;
    }

    /// <summary>
    /// Whether the hero was killed in its fall and does not lie yet (ledger R5781-1): the fall was on the screen, or its goal had started it (the dying goal's count), when the death came. The end node of the original's dying
    /// goal (0x42FFE0) then leaves the fall's last frame at once, so the goal, the pool of blood and the death cover's 5 s do not wait for the rest of the fall.
    /// </summary>
    private bool DiedInFall(LifeStatus status) => status.IsDead && _knockdown.Stage != AreaKnockdownStage.Down
        && (_deathFrom == AreaKnockdownStage.Falling || _live.DownRun is { Bottom: { Goal: GoalType.Dying, Count: not 0 } });

    /// <summary>ARC-DEV-187: the stun goal's end node for the hero: the stunned bit is cleared (idempotent) and, since ARC-COMBAT-1741, the standing art is shown again.</summary>
    public void StunEnds()
    {
        if (_live.Session is not { } session) return;
        var cleared = session.ClearStun(session.Version, SessionLifeTarget.Hero);
        _live.ClearHeroArt();
        if (cleared.Disposition == GameSessionDisposition.Changed) _live.Log("ARC-DEV-187 hero stun ended by its goal");
    }

    private void LogStage(LifeStatus status, ActorDiagnosticProfile? profile, string why) =>
        _live.Log($"ARC-COMBAT-021 hero knockdown stage={_knockdown.Stage} frame={_knockdown.Frame} why={why} fatigue={status.Fatigue}/{status.MaxFatigue}"
            + $" dead={status.IsDead} unconscious={status.IsUnconscious} art={(profile?.FallDown is null ? "none" : "fall+getup")}");

    /// <summary>The status line's part for a lying hero.</summary>
    public string Status() => _knockdown.Lying && _live.Session is { } session
        ? $" | hero: {_knockdown.Stage switch { AreaKnockdownStage.Falling => "falling", AreaKnockdownStage.GettingUp => "getting up", _ => session.QueryHeroLife()?.Status.IsDead == true ? "dead" : "unconscious" }}"
        : string.Empty;
}
