using Arcanum.Data.Area;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-145 (MIG13 S10a, GQ5 A, TM11): one typed request per player action on the hero, applied at once in single player with no
/// queue, returning a <see cref="HeroRequestResult"/>. The viewer turns clicks and buttons into requests and draws; the rules inside change
/// state directly, as the original's single-player branch does (SA34). The set grows with the slices: S10a has the tile click, the right
/// button's release and the turn.
/// </summary>
public abstract record HeroRequest;

/// <summary>
/// A left click on a tile: the hero walks, or runs by the always-run rule (0x4304C0). <paramref name="Ctrl"/> is the Ctrl key at the press. <paramref name="Held"/> marks a repeat of an input that is held down (the held button of
/// the original, the stick of the gamepad: ARC-DEV-147, Q7): the walk is the same starter, and the run it asks for is marked as a held walk. <paramref name="Shift"/> is either Shift key at the press: the original's
/// tile press does nothing then (0x54DE50, mode 0 and 3, GT107, SA47; ARC-INPUT-1936), so the request is <see cref="HeroRequestOutcome.Ignored"/> and sets no walk and no held flag.
/// <paramref name="Runs"/> is the gait a gamepad's stick chose: it stands in place of the always-run rule, and unlike a walk click it also slows a run under way. Null for every other input.
/// <paramref name="Repeat"/>: a repeat of the held mouse button asks, the first one on the ground too, which <paramref name="Held"/> does not mark (the hold began on a thing).
/// </summary>
public sealed record WalkRequest(CellCoord Tile, bool Ctrl, bool Held = false, bool Shift = false, bool? Runs = null, bool Repeat = false) : HeroRequest;

/// <summary>The right button's release (0x54DE50, subtype 3), after its combat-mode or concealment part: interrupts the hero at level 3, restarts its idle fidget (ARC-COMBAT-4100) and turns it toward <paramref name="Pointer"/>, the tile under the pointer (null when the pointer is off the game view or off the map).</summary>
public sealed record StopRequest(CellCoord? Pointer) : HeroRequest;

/// <summary>
/// ARC-DEV-147: a held input that asked for walks (the stick) is released: the hero's held walk ends where the hero is. The original's button release changes nothing and the hero walks on to its last tile (GT112);
/// a stick cannot ask that, so the release is Steamwoven's decision (the level-3 interrupt of the hero's walk, no turn).
/// </summary>
public sealed record ReleaseWalkRequest : HeroRequest;

/// <summary>
/// ARC-DEV-169 (MIG13 S11a, GS26 and GS27): a left click on an object. The host decides the goal the click builds (<see cref="HeroClickRules.Decide"/>) and starts it. S11a starts the talk (goal 21), S11b the use (goals 38 and 81); the other goals the decision names are
/// answered as <see cref="HeroRequestOutcome.Ignored"/> with the goal in <see cref="HeroRequestResult.Click"/> until their slices land. <paramref name="Target"/> is the target's session entity string; <paramref name="Ctrl"/> and
/// the object click always runs (GS27), whatever the Ctrl key says.
/// </summary>
public sealed record ObjectClickRequest(string Target, bool Alt = false, bool Shift = false) : HeroRequest;

/// <summary>The hero opens the shut door before him (its session entity): the goal 11 that the original's walk pushes at a closed door on its next step (0x4284F0), started on its own, with no approach. An open door stays open.</summary>
public sealed record OpenDoorRequest(string Door) : HeroRequest;

/// <summary>The hero turns toward a tile through the rotate starter 0x433440 (goal 53). <paramref name="Toward"/> is a cell of the shown map's chart, as the hero's own cell in
/// <see cref="HeroFacts"/>; a caller that holds a world cell (a speaker, a float line's listener) builds the request with <see cref="TowardWorld"/> (ARC-UI-4173).</summary>
public sealed record FaceRequest(CellCoord Toward) : HeroRequest
{
    public static FaceRequest TowardWorld(AreaChart chart, long x, long y)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return new(chart.ToChart(new(x, y)));
    }
}

/// <summary>ARC-DEV-182: the press in the game view with an item on the cursor (TT2, TT6): the hero throws <paramref name="Item"/> at <paramref name="Tile"/> (goal 37, no approach).</summary>
/// <param name="Pressed">The object the press was on, which takes the click's start branch (0x54ED30); null for a press on a tile or a wall and for a weapon that is thrown by default, which take the throw starter (0x434F80).</param>
public sealed record ThrowRequest(string Item, CellCoord Tile, AreaObjectKey? Pressed) : HeroRequest;

/// <summary>ARC-DEV-183: a cast of the hero's spell whose magic run <paramref name="Run"/> the cast host built (0x57C110): the casting goal 26 starts with it.</summary>
public sealed record CastRequest(int Run, string? Target) : HeroRequest;

/// <summary>ARC-DEV-184: a Steal or Plant of <paramref name="Item"/> in the steal window of the victim named <paramref name="Victim"/>: the skill goal 33 starts with skill 5 (the plant flag ORed in).
/// <paramref name="Ctrl"/> is the Ctrl key at the press (the always-run rule).</summary>
public sealed record PickPocketRequest(string Victim, string Item, bool Plant, bool Ctrl = false) : HeroRequest;

/// <summary>ARC-DEV-185: a press on a door or window with armed lockpicks: the skill goal 33 starts with skill 14 and the lockpicks (the target is the portal's session entity).
/// <paramref name="Ctrl"/> is the Ctrl key at the press (the always-run rule).</summary>
public sealed record LockpickRequest(string Portal, string Item, bool Ctrl = false) : HeroRequest;

/// <summary>
/// ARC-DEV-365 (T-g, ledger IA8): the item cursor's apply on an object that needs a walk first (out of the spell's range, or an item with <c>OIF_NO_RANGED_USE</c>): the item use goal 39 starts with the item and the target.
/// It runs like the click on an object, whatever Ctrl says. <paramref name="Skill"/>: the use is a skill of the original (a healing kit on somebody else), whose walk goes by the always-run rule and <paramref name="Ctrl"/>, the
/// Ctrl key at the press, and Shift changes nothing. <paramref name="Shift"/> sets the no-walk flag otherwise (out of reach the hero neither walks nor uses the item).
/// </summary>
public sealed record UseItemRequest(string Item, string Target, bool Ctrl, bool Shift, bool Skill = false) : HeroRequest;

/// <summary>ARC-DEV-365 (T-g, ledger IA9, IA11): the item cursor's apply of a trap device on a tile: the goal 41 starts with the item and the tile (walks next to the tile, then uses the device).
/// <paramref name="Ctrl"/> is the Ctrl key at the press (the always-run rule, which the original does not ask here: <c>NavigationRuleProfile.TileUseWalks</c>).</summary>
public sealed record UseItemOnTileRequest(string Item, CellCoord Tile, bool Ctrl = false) : HeroRequest;

/// <summary>ARC-INPUT-1946: what the Alt action 0x4445A0 did to its target.</summary>
public enum HeroImmediateResult
{
    /// <summary>The target is no item or body the action takes (an item in an inventory, nothing the viewer holds): nothing happened.</summary>
    None,
    /// <summary>The target was within one tile of the hero and was moved onto the hero's tile.</summary>
    Moved,
    /// <summary>The target lies farther than one tile away: the original tells its UI hook (0x4606C0, not modelled) and moves nothing.</summary>
    TooFar,
}

/// <summary>What a request did.</summary>
public enum HeroRequestOutcome
{
    /// <summary>The request changed the hero's action.</summary>
    Done,
    /// <summary>The request asked for what already holds (the same goal tile, the same facing).</summary>
    Unchanged,
    /// <summary>A run of the hero refused (a spell attempt at priority 4 or 5), so nothing below the refusal happened.</summary>
    Refused,
    /// <summary>A gate stopped the request (the hero cannot act, another participant has the turn, a main run goes on, no tile).</summary>
    Ignored,
}

/// <summary>The result of a request: its outcome and, where it chose them, the gait of a walk and the rotation of a turn.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Run">The walk is a run (always-run rule); false for the other requests.</param>
/// <param name="Rotation">The rotation 0..7 of a turn the request started; null without one.</param>
/// <param name="Verdict">The rotate starter's verdict where one was asked (a stop or a face), else <see cref="RotateStartVerdict.NoObject"/>.</param>
/// <param name="Click">The goal an <see cref="ObjectClickRequest"/> decided on (<see cref="HeroClickGoal.None"/> for the other requests, and for a click the rules refuse).</param>
/// <param name="Start">ARC-COMBAT-1949: how an object click's goal started (the start branch of 0x54ED30); null for the other requests and for a click the rules refused first.</param>
/// <param name="BodyOfAirMessage">ARC-COMBAT-1943: the click's attack was refused by the hero's Body of Air spell flag, whose line 25 of the interface message file the caller shows.</param>
/// <param name="FacingWritten">ARC-COMBAT-4100: a stop wrote <paramref name="Rotation"/> to the hero's art directly, over its fidget run (no goal 53).</param>
public sealed record HeroRequestResult(HeroRequestOutcome Outcome, bool Run = false, int? Rotation = null, RotateStartVerdict Verdict = RotateStartVerdict.NoObject, HeroClickGoal Click = HeroClickGoal.None, HeroClickStart? Start = null, bool BodyOfAirMessage = false, bool FacingWritten = false);

/// <summary>What the hero is, and does, now (the facts the request rules read).</summary>
/// <param name="Cell">The hero's cell on the map; null when it has none.</param>
/// <param name="Facing">The rotation 0..7 the hero's art shows.</param>
/// <param name="Active">0x45D790: the hero can act (not dead, unconscious, stunned, paralysed, stoned or lying down).</param>
/// <param name="HighestRunPriority">The highest priority an interrupt below level 6 meets among what the hero does (0x424070): 0 nothing, 2 walking, 3 an ordinary action (an attack, an approach to talk, use, loot or pick up), 4 casting. A run whose current goal is a no-interrupt one (an effect playing on the hero) is passed over and counts for nothing.</param>
/// <param name="HasMainRun">The hero does something of its own (0x423300): a run whose bottom goal is no overlay, or a route or turn the viewer holds. An effect playing on the hero is none.</param>
/// <param name="InRound">A turn-based round runs.</param>
/// <param name="IsCurrentParticipant">The hero is the round's current participant.</param>
/// <param name="HoldsFidget">ARC-COMBAT-4100: the hero's main run is the fidget (goal 2).</param>
public readonly record struct HeroFacts(CellCoord? Cell, int Facing, bool Active, int HighestRunPriority, bool HasMainRun, bool InRound, bool IsCurrentParticipant, bool HoldsFidget = false);

/// <summary>The hero's input settings the always-run rule reads.</summary>
/// <param name="AutoAttack">ARC-COMBAT-1949: the "auto attack" option (0x4B8230), which the click's start branch reads outside a round.</param>
public readonly record struct HeroInputOptions(bool AlwaysRunOption, bool NumLockRun, bool AutoAttack = false)
{
    /// <summary><see cref="HeroInputRules.AlwaysRun"/> at a press, as the original's starters of a skill and of an item use ask it for a player character (ledger R6718-1, R6718-2).</summary>
    public bool Runs(bool ctrl) => HeroInputRules.AlwaysRun(AlwaysRunOption, ctrl, NumLockRun);
}

/// <summary>
/// ARC-COMBAT-1949 (VC62): what the click's start branch reads of the hero's runs for the goal it is about to start.
/// </summary>
/// <param name="EqualGoalQueued">An equal goal is queued (0x44E6F0): the bottom goal of a run of the hero is the goal or its alias, with the same objects.</param>
/// <param name="MainDepth">The main run's current-goal index (its goal count minus one); 0 with no main run in the table.</param>
/// <param name="MainTopIdle">The main run's top goal is 1 or 2 (0x4373F0).</param>
/// <param name="FidgetMain">The hero's first run is its main run and its bottom goal is the fidget 2 (0x44E830).</param>
public readonly record struct HeroStartContext(bool EqualGoalQueued, int MainDepth, bool MainTopIdle, bool FidgetMain);

/// <summary>
/// The hero's side of the request boundary: what a request needs from the world it is applied to. The viewer implements it over its
/// route, approach, attack and body hosts; S10b puts the walk, the interrupt and the turn on the goal table behind the same port.
/// </summary>
public interface IHeroActions
{
    HeroFacts Facts();
    HeroInputOptions Options();
    /// <summary>Sets the hero's walk goal to <paramref name="tile"/>, running when <paramref name="run"/>, replacing a walk already under way (retarget in place); false when the same goal was kept. <paramref name="held"/>: a repeat of a held input (see <see cref="WalkRequest.Held"/>). <paramref name="slows"/>: a run under way becomes a walk (<see cref="WalkRequest.Runs"/>).</summary>
    bool SetWalkTarget(CellCoord tile, bool run, bool held, bool slows);
    /// <summary>The stick chose the gait of the walk: the step under way takes it too.</summary>
    void PaceStep() { }
    /// <summary>An order is about to be given: by a repeat of the held mouse button (<paramref name="repeat"/>), or by a new decision of the player.</summary>
    void Ordered(bool repeat) { }
    /// <summary>An order of the player that sends the hero, or stops him, is about to be given: a stick that steers him ends its walk and is silent (<see cref="StickSilence"/>).</summary>
    void EndSteering() { }
    /// <summary>Interrupts the hero's runs at level 3 (its walk, its approach intents, its attack); the caller has checked that none refuses.</summary>
    void InterruptOrdinary(string why);
    /// <summary>Starts goal 53, turning the hero to <paramref name="rotation"/> 45 degrees at a time.</summary>
    void StartTurn(int rotation);
    /// <summary>ARC-COMBAT-4100: the idle restart (0x4B4320) after the right release's interrupt: a hero in combat mode outside a round, or auto-animating, starts its fidget; true when it started one.</summary>
    bool IdleRestart() => false;
    /// <summary>ARC-COMBAT-4100: writes <paramref name="rotation"/> to the art of a hero that holds a fidget run (0x43EB30): in one step, with no goal and no action points; the run, its animation and its frame stay.</summary>
    void WriteFacing(int rotation) { }
    /// <summary>Ends the hero's held walk (the stick was released): its walk run is interrupted at level 3 and the step under way finishes; false when there was no walk to end or a run refused the interrupt.</summary>
    bool EndHeldWalk();
    /// <summary>ARC-DEV-169: the facts of an object click on <paramref name="target"/> (the class of the object, the hero's and the target's state) for the click decision.</summary>
    HeroClickFacts ClickFacts(string target, bool alt, bool shift) => new(false, false, false, false, false, HeroClickTarget.Other);
    /// <summary>ARC-INPUT-1946 (0x4445A0): the Alt click's immediate action on <paramref name="target"/>, a loose item or a body: within one tile of the hero (Chebyshev) it is moved onto the hero's tile with no offset, farther nothing moves; builds no goal and costs no action points.</summary>
    HeroImmediateResult ImmediateAction(string target) => HeroImmediateResult.None;
    /// <summary>ARC-DEV-169: starts the hero's talk goal 21 at <paramref name="target"/>, running when <paramref name="run"/> (ARC-AI-1137: with <paramref name="noWalk"/>, the click had Shift, the run flag 0x100 is set and no approach steps: GT122); false when the movement gate or a run's refusal stopped it.</summary>
    bool StartTalk(string target, bool run, bool noWalk) => false;
    /// <summary>ARC-DEV-174: starts the hero's use goal 38 (<paramref name="container"/>: 81) at <paramref name="target"/>, running when <paramref name="run"/>, with the no-walk flag 0x100 when <paramref name="noWalk"/> (the click had Shift, ARC-COMBAT-1948) and always with run flag 0x4000; false when the movement gate or a run's refusal stopped it.</summary>
    bool StartUse(string target, bool container, bool run, bool noWalk) => false;
    /// <summary>Starts the hero's door goal 11 at <paramref name="door"/>; false when the movement gate or a run's refusal stopped it.</summary>
    bool StartOpenDoor(string door) => false;
    /// <summary>ARC-DEV-175: starts the hero's pickup goal 15 at <paramref name="target"/> (an item on the ground), running when <paramref name="run"/>, with the no-walk flag 0x100 when <paramref name="noWalk"/> (the click had Shift, ARC-COMBAT-1948); false when the movement gate or a run's refusal stopped it.</summary>
    bool StartPickup(string target, bool run, bool noWalk) => false;
    /// <summary>ARC-DEV-181: starts the hero's attack goal 18 at <paramref name="target"/> (a creature, or with Alt a door, container or scenery object), running when <paramref name="run"/>; false when the movement gate or a run's refusal stopped it.</summary>
    bool StartAttack(string target, bool run) => false;
    /// <summary>ARC-DEV-270: starts the hero's attempt attack goal 19 at <paramref name="target"/> with the run flag 0x100 (the click had Shift, GS27): the hero swings from where it stands and walks no approach; false when the movement gate or a run's refusal stopped it.</summary>
    bool StartAttemptAttack(string target) => false;
    /// <summary>ARC-DEV-182: starts the hero's throw goal 37 of <paramref name="item"/> at <paramref name="tile"/>, pressed on the object <paramref name="pressed"/> or on none; false when the movement gate or a run's refusal stopped it.</summary>
    bool StartThrow(string item, CellCoord tile, AreaObjectKey? pressed) => false;
    /// <summary>ARC-COMBAT-1949: what the start branch reads of the hero's runs for <paramref name="goal"/> at <paramref name="target"/> (for a throw the item <paramref name="item"/> and the object it is pressed on, <paramref name="pressed"/>).</summary>
    HeroStartContext StartContext(HeroClickGoal goal, string? target, string? item = null, AreaObjectKey? pressed = null) => default;
    /// <summary>ARC-COMBAT-1949: queues the click's goal <paramref name="goal"/> at <paramref name="target"/> beneath the hero's main run (0x44DBE0 -> 0x44D9B0); false when there is no such run or the table refused (nothing changed).</summary>
    bool QueueGoal(HeroClickGoal goal, string target) => false;
    /// <summary>ARC-COMBAT-1949: applies the click's run flags to the hero's existing main run (label 0x54FB19): Shift sets the no-walk flag 0x100, otherwise running 0x40 (refused at encumbrance 4); <paramref name="nearOccupied"/> (use 38 and 81) adds 0x4000. No-op with no main run in the table.</summary>
    void ApplyClickFlags(bool shift, bool nearOccupied) { }
    /// <summary>ARC-COMBAT-2560: whether the last start was refused by the level-3 interrupt of the hero's runs (a run on a priority 4 or 5 goal), not by the gate.</summary>
    bool StartInterruptRefused => false;
    /// <summary>ARC-DEV-183: starts the hero's casting goal 26 for the magic run <paramref name="run"/>; false when a run's refusal stopped it.</summary>
    bool StartCast(int run, string? target) => false;
    /// <summary>ARC-DEV-184: starts the hero's skill goal 33 for a pick pocket (0x4350F0, skill 5), running when <paramref name="run"/>; false when the gate or a run's refusal stopped it.</summary>
    bool StartPickPocket(string victim, string item, bool plant, bool run) => false;
    /// <summary>ARC-DEV-185: starts the hero's skill goal 33 for a lock pick (skill 14), running when <paramref name="run"/>; false when the gate or a run's refusal stopped it.</summary>
    bool StartLockpick(string portal, string item, bool run) => false;
    /// <summary>ARC-DEV-365: starts the hero's item use goal 39 on <paramref name="target"/>, running when <paramref name="run"/>, with the no-walk flag when <paramref name="noWalk"/>, as the healing skill when <paramref name="skill"/>; false when the gate or a run's refusal stopped it.</summary>
    bool StartUseItem(string item, string target, bool run, bool noWalk, bool skill) => false;
    /// <summary>ARC-DEV-365: starts the hero's item use goal 41 of <paramref name="item"/> on <paramref name="tile"/>, running when <paramref name="run"/> and the rules let it; false when the gate or a run's refusal stopped it.</summary>
    bool StartUseItemOnTile(string item, CellCoord tile, bool run) => false;
}

/// <summary>Applies <see cref="HeroRequest"/>s to the hero through <see cref="IHeroActions"/>.</summary>
public sealed class HeroRequestHost
{
    private readonly IHeroActions _hero;

    public HeroRequestHost(IHeroActions hero) => _hero = hero ?? throw new ArgumentNullException(nameof(hero));

    public HeroRequestResult Apply(HeroRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        // An armed cursor takes one press and none of its repeats, and the gamepad's orders have none.
        if (request is UseItemRequest or UseItemOnTileRequest or LockpickRequest or PickPocketRequest) _hero.Ordered(repeat: false);
        return request switch
        {
            WalkRequest walk => Walk(walk),
            StopRequest stop => Stop(stop),
            FaceRequest face => Face(face),
            ReleaseWalkRequest => Release(),
            OpenDoorRequest open => new(_hero.StartOpenDoor(open.Door) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused),
            ObjectClickRequest click => ObjectClick(click),
            ThrowRequest throwAt => Throw(throwAt),
            CastRequest cast => Cast(cast),
            PickPocketRequest steal => PickPocket(steal),
            LockpickRequest pick => Lockpick(pick),
            UseItemRequest use => UseItem(use),
            UseItemOnTileRequest onTile => UseItemOnTile(onTile),
            _ => throw new ArgumentException("Unknown hero request.", nameof(request)),
        };
    }

    private HeroRequestResult Walk(WalkRequest request)
    {
        // GT107: after the can-act test a Shift key (scan codes 0x2A, 0x36) returns at once: no walk, no run choice, no held flag.
        if (request.Shift) return new(HeroRequestOutcome.Ignored);
        var run = request.Runs ?? _hero.Options().Runs(request.Ctrl);
        _hero.Ordered(request.Repeat);
        // The stick's own walk is Held, a repeat of the mouse button Held or Repeat.
        if (request is { Held: false, Repeat: false }) _hero.EndSteering();
        var outcome = _hero.SetWalkTarget(request.Tile, run, request.Held, slows: request.Runs == false) ? HeroRequestOutcome.Done : HeroRequestOutcome.Unchanged;
        if (request.Runs is not null) _hero.PaceStep();
        return new(outcome, run);
    }

    private HeroRequestResult Stop(StopRequest request)
    {
        var facts = _hero.Facts();
        // RR2: a hero that is not active (or lies down) skips every action of the release, the tail included.
        if (!facts.Active) return new(HeroRequestOutcome.Ignored);
        // The interrupt first: a run of priority 4 or 5 refuses it and ends the tail (RR5).
        if (!HeroInputRules.RightReleaseTailOf(facts.HighestRunPriority, facts.Cell, request.Pointer, facts.Facing, facts.Active, facts.InRound, facts.IsCurrentParticipant).Interrupted)
            return new(HeroRequestOutcome.Refused);
        var interrupted = facts.HighestRunPriority > 0;
        _hero.EndSteering();
        if (interrupted) _hero.InterruptOrdinary("right release");
        // ARC-COMBAT-4100 (ATB32, ATB35): the idle restart follows every interrupt that was not refused, one with nothing to end included, before the pointer is read.
        var restarted = _hero.IdleRestart();
        // The end of an interrupted turn snaps the facing (GT102), and the restart may hold a fidget now: the tail reads the hero as it stands.
        if (interrupted || restarted) facts = _hero.Facts();
        var tail = HeroInputRules.RightReleaseTailOf(0, facts.Cell, request.Pointer, facts.Facing, facts.Active, facts.InRound, facts.IsCurrentParticipant, facts.HoldsFidget, facts.HasMainRun);
        if (tail.WritesFacing) _hero.WriteFacing(tail.Rotation!.Value);
        if (tail.StartsTurn) _hero.StartTurn(tail.Rotation!.Value);
        var turned = tail.StartsTurn || tail.WritesFacing;
        var outcome = interrupted || restarted || turned ? HeroRequestOutcome.Done : tail.Turn == RotateStartVerdict.AlreadyFacing ? HeroRequestOutcome.Unchanged : HeroRequestOutcome.Ignored;
        return new(outcome, Rotation: turned ? tail.Rotation : null, Verdict: tail.Turn, FacingWritten: tail.WritesFacing);
    }

    private HeroRequestResult UseItem(UseItemRequest request)
    {
        // The starter 0x435450 asks the start gate (its cost holds no player character back) and for no main run: the hero's own action, a walk of the round too, gives way to the level-3 interrupt.
        if (!_hero.Facts().Active) return new(HeroRequestOutcome.Ignored);
        _hero.EndSteering();
        // The starter takes the always-run rule, and without Shift the item cursor (0x571CB0) turns running on after it. The original misses the right Ctrl there, with Always Run and Num Lock both on: ledger R6718-1.
        var run = !request.Skill && !request.Shift || _hero.Options().Runs(request.Ctrl);
        return new(_hero.StartUseItem(request.Item, request.Target, run, request.Shift && !request.Skill, request.Skill) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused, run);
    }

    private HeroRequestResult UseItemOnTile(UseItemOnTileRequest request)
    {
        // The starter 0x4355F0: as the use on a target.
        if (!_hero.Facts().Active) return new(HeroRequestOutcome.Ignored);
        _hero.EndSteering();
        return new(_hero.StartUseItemOnTile(request.Item, request.Tile, _hero.Options().Runs(request.Ctrl)) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused);
    }

    private HeroRequestResult Lockpick(LockpickRequest request)
    {
        if (!_hero.Facts().Active) return new(HeroRequestOutcome.Ignored);
        _hero.EndSteering();
        var run = _hero.Options().Runs(request.Ctrl);
        return new(_hero.StartLockpick(request.Portal, request.Item, run) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused, run);
    }

    private HeroRequestResult PickPocket(PickPocketRequest request)
    {
        // The skill starter's gate 0x4348E0 (GT141): a thief that can act; in a round only the critter whose turn it is.
        var facts = _hero.Facts();
        if (!facts.Active) return new(HeroRequestOutcome.Ignored);
        _hero.EndSteering();
        var run = _hero.Options().Runs(request.Ctrl);
        return new(_hero.StartPickPocket(request.Victim, request.Item, request.Plant, run) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused, run);
    }

    private HeroRequestResult Cast(CastRequest request)
    {
        // The cast starter (0x455C30) calls no start gate and replaces the hero's run (the generic starter's interrupt at the goal's own priority); a hero that cannot act has no cast.
        if (!_hero.Facts().Active) return new(HeroRequestOutcome.Ignored);
        return new(_hero.StartCast(request.Run, request.Target) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused);
    }

    private HeroRequestResult Throw(ThrowRequest request)
    {
        var facts = _hero.Facts();
        // TT2: a hero that cannot act puts the item back (the viewer does that).
        if (!facts.Active) return new(HeroRequestOutcome.Ignored);
        _hero.EndSteering();
        facts = _hero.Facts();
        var context = _hero.StartContext(HeroClickGoal.None, null, request.Item, request.Pressed);
        if (request.Pressed is null)
        {
            // The starter 0x434F80 asks for no main run, but refuses an equal throw that is queued: one of the same item at a tile, whichever tile.
            if (context.EqualGoalQueued) return new(HeroRequestOutcome.Ignored);
            return new(_hero.StartThrow(request.Item, request.Tile, request.Pressed) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused);
        }
        // ARC-COMBAT-1949: the press on an object takes the click's start branch (an equal throw already queued is ignored with the option on; its flags are the keyboard's at the press, which the request does not carry).
        var start = HeroClickRules.ClickStartOf(_hero.Options().AutoAttack, facts.InRound, facts.HasMainRun, context.EqualGoalQueued, false, context.MainDepth, context.MainTopIdle, context.FidgetMain);
        if (start is HeroClickStart.Ignored or HeroClickStart.FlagsOnly or HeroClickStart.QueueBeneath) return new(HeroRequestOutcome.Ignored, Start: start);
        return new(_hero.StartThrow(request.Item, request.Tile, request.Pressed) ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused, Start: start);
    }

    /// <summary>ARC-COMBAT-1943: the click facts the rules would read for a press on <paramref name="target"/> now (the smoke reads the hero's spell flags through them).</summary>
    public HeroClickFacts ClickFactsOf(string target, bool alt, bool shift) => _hero.ClickFacts(target, alt, shift);

    /// <summary>ARC-INPUT-1946: the goal the click rules would decide for a press on <paramref name="target"/> now, so a caller can tell the Alt action (<see cref="HeroClickGoal.Immediate"/>, which replaces nothing the hero does) before it clears what a goal would replace.</summary>
    public HeroClickGoal ClickGoalOf(string target, bool alt, bool shift) => HeroClickRules.Decide(_hero.ClickFacts(target, alt, shift)).Goal;

    private HeroRequestResult ObjectClick(ObjectClickRequest request)
    {
        var decision = HeroClickRules.Decide(_hero.ClickFacts(request.Target, request.Alt, request.Shift));
        if (decision.BodyOfAirMessage) return new(HeroRequestOutcome.Ignored, Click: HeroClickGoal.None, BodyOfAirMessage: true);
        // ARC-INPUT-1946 (0x4445A0): the Alt action builds no goal and runs no start branch; it moves the target at once.
        if (decision.Goal == HeroClickGoal.Immediate)
            return new(_hero.ImmediateAction(request.Target) == HeroImmediateResult.Moved ? HeroRequestOutcome.Done : HeroRequestOutcome.Ignored, Click: decision.Goal);
        if (decision.Goal is not (HeroClickGoal.Talk or HeroClickGoal.UseObject or HeroClickGoal.UseContainer or HeroClickGoal.Pickup or HeroClickGoal.Attack or HeroClickGoal.AttemptAttack)) return new(HeroRequestOutcome.Ignored, Click: decision.Goal);
        // Before the facts: in a round the walk of the stick, a main run, would turn the press away.
        _hero.EndSteering();
        var facts = _hero.Facts();
        // GS27: after the decision, running is turned on (refused at encumbrance 4 by the walk itself); Shift sets the no-walk flag 0x100 instead (the attempt attack 19, ARC-DEV-270), and no run.
        // ARC-AI-1137 (GT122): the talk goal follows the same rule (the Shift branch replaces the running call).
        // ARC-COMBAT-1948 (VC62, 0x54ED30 start tail): the use, loot and pickup goals follow it as well: Shift gives run flag 0x100 and no running; use and loot (38, 81) also carry 0x4000.
        var run = decision.Goal != HeroClickGoal.AttemptAttack && !(request.Shift && decision.Goal is HeroClickGoal.Talk or HeroClickGoal.UseObject or HeroClickGoal.UseContainer or HeroClickGoal.Pickup);
        // GS27 outside combat mode (a talk is never taken in a round: the click there is an attack): the goal starts at once without a main run, otherwise the hero's runs are interrupted at level 3 first, and the new goal starts.
        // ARC-COMBAT-1949 (VC62): the start branch reads the auto attack option, the equal goal queued and the main run's depth and top goal.
        var attack = decision.Goal is HeroClickGoal.Attack or HeroClickGoal.AttemptAttack;
        var context = _hero.StartContext(decision.Goal, request.Target);
        var start = HeroClickRules.ClickStartOf(_hero.Options().AutoAttack, facts.InRound, facts.HasMainRun, context.EqualGoalQueued, attack, context.MainDepth, context.MainTopIdle, context.FidgetMain);
        if (start == HeroClickStart.QueueBeneath)
        {
            if (_hero.QueueGoal(decision.Goal, request.Target)) return new(HeroRequestOutcome.Done, run, Click: decision.Goal, Start: start);
            // The table refused (a full stack, the run being stepped) or the hero has no main run in the table to queue under (a route the viewer follows): nothing new is added, as when the stack is deep.
            start = HeroClickStart.FlagsOnly;
        }
        if (start == HeroClickStart.FlagsOnly)
        {
            _hero.ApplyClickFlags(request.Shift, decision.Goal is HeroClickGoal.UseObject or HeroClickGoal.UseContainer);
            return new(HeroRequestOutcome.Ignored, Click: decision.Goal, Start: start);
        }
        if (start == HeroClickStart.Ignored) return new(HeroRequestOutcome.Ignored, Click: decision.Goal, Start: start);
        var started = decision.Goal switch
        {
            HeroClickGoal.Talk => _hero.StartTalk(request.Target, run, request.Shift),
            HeroClickGoal.Pickup => _hero.StartPickup(request.Target, run, request.Shift),
            HeroClickGoal.Attack => _hero.StartAttack(request.Target, run),
            HeroClickGoal.AttemptAttack => _hero.StartAttemptAttack(request.Target),
            _ => _hero.StartUse(request.Target, decision.Goal == HeroClickGoal.UseContainer, run, request.Shift),
        };
        // ARC-COMBAT-2560 (0x54F6B8/0x54F8FF/0x54F9EC/0x54FADF to 0x54FB19): with the auto attack option off, a refused level-3 interrupt adds nothing and the click's flags go to the existing main run; with it on (0x54F433) the refusal returns with none.
        if (!started && start == HeroClickStart.InterruptAndStart && !_hero.Options().AutoAttack && _hero.StartInterruptRefused)
            _hero.ApplyClickFlags(request.Shift, decision.Goal is HeroClickGoal.UseObject or HeroClickGoal.UseContainer);
        return new(started ? HeroRequestOutcome.Done : HeroRequestOutcome.Refused, run, Click: decision.Goal, Start: start);
    }

    private HeroRequestResult Release() =>
        new(_hero.EndHeldWalk() ? HeroRequestOutcome.Done : _hero.Facts().HighestRunPriority > 3 ? HeroRequestOutcome.Refused : HeroRequestOutcome.Unchanged);

    private HeroRequestResult Face(FaceRequest request)
    {
        var facts = _hero.Facts();
        if (facts.Cell is not { } from) return new(HeroRequestOutcome.Ignored);
        var rotation = Arcanum.Simulation.Combat.LineOfFireRules.Rotation(from, request.Toward);
        var verdict = HeroInputRules.RotateStart(new(true, facts.Facing, rotation, facts.Active, facts.InRound, facts.IsCurrentParticipant, HasMainRun: facts.HasMainRun));
        if (verdict != RotateStartVerdict.Start) return new(verdict == RotateStartVerdict.AlreadyFacing ? HeroRequestOutcome.Unchanged : HeroRequestOutcome.Ignored, Verdict: verdict);
        _hero.StartTurn(rotation);
        return new(HeroRequestOutcome.Done, Rotation: rotation, Verdict: verdict);
    }
}
