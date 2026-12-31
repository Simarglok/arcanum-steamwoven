using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Residency;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-117 (MIG9 S4b, RL17, ledger WS1–WS12): the fold's waypoint and standpoint steps of the AI host. The tick rules call them on the wake-up
/// marker of a leaderless NPC outside combat mode (<see cref="AiSchedulerRules.Tick"/>); the rules of the step are
/// <see cref="NpcRouteRules.ForcedWaypoints"/> and <see cref="NpcRouteRules.ForcedStandpoint"/>, over the facts of the NPC's own object row
/// (<see cref="AreaNpcRouteReader"/>), the session clock's hour and the open map. The host applies the outcome: a relocation interrupts the NPC's
/// run and stands it on the target cell as a restored place (the session's <c>npc.pos</c>, so a load or a rebuilt host keeps it).
/// ARC-DEV-116 (MIG11 S5, FM10, GR15, ledger WS3, WS6): the teleport map is the session's (<see cref="GameSessionOwner.QueryTeleportMap"/>, written by
/// every change of place and by the first step of a leaderless NPC); a companion of the shown map is a route NPC too (its row is its home map's), and a
/// former follower whose teleport map is another map than the shown one is sent home: the step's request goes through the session's change of place
/// (<see cref="SendHome"/>, caller <see cref="ChangeOfPlaceCaller.NpcWaypoint"/>, flags 0), which the viewer pings once per frame.
/// ARC-DEV-170 (B06, ledger WS14): the unforced pass is <see cref="RunRoutine"/>, the routine of a leaderless NPC: the same two steps, unforced, start the walk goal 7 to the waypoint or standpoint (<see cref="StartRouteWalk"/>).
/// ARC-WORLD-1162 (ledger SWB17–SWB21): the near branch's bed lookup and seat, the NPC flag 0x200 latch and a sleeper's re-seat are <see cref="AreaAiHostBeds"/>.
/// ARC-AI-1314 (ledger VA18, VA19, VAG3): the waypoint index (the original's field 0x120) and the standpoint latch (NPC flag 0x200) are the NPC's object state in the session
/// (<see cref="SessionNpcRouteState"/>), written with the step's teleport map in one revision, saved and loaded with the object; a rebuilt host and a loaded game go on from them.
/// ARC-AI-1313 (ledger WG1–WG5): the near branch's wander start is <see cref="StartWander"/> (the tile-sharer branch of the starters is issue #1315).
/// </summary>
public sealed partial class AreaAiHost
{
    // The route of each NPC row, read once (null: the row's route fields are not readable, so the NPC has no route step).
    private readonly Dictionary<string, AreaNpcRoute?> _routes = new(StringComparer.Ordinal);

    // How many route steps each outcome had, waypoint and standpoint together (the smoke prints them).
    private readonly Dictionary<NpcRouteOutcome, int> _routeOutcomes = [];

    /// <summary>How many fold steps (waypoint and standpoint) ended in each outcome since the host was built.</summary>
    public IReadOnlyDictionary<NpcRouteOutcome, int> RouteOutcomes => _routeOutcomes;

    /// <summary>The waypoint index the NPC's steps work from, or null when the NPC has no route: the one a step stored in the session (the original's field 0x120, saved with the object); else the row's own.</summary>
    public int? RouteIndexOf(string npc) => RouteOf(npc) is { } route ? RouteIndex(npc, route) : null;

    private int RouteIndex(string npc, AreaNpcRoute route) => _session.QueryRouteIndex(npc) ?? route.WaypointIndex;

    private bool RunRouteStep(string npc, Func<NpcRouteFacts, NpcRouteStep> rule, bool waypoints)
    {
        if (RouteFacts(npc) is not { } facts) return false;
        var step = rule(facts);
        _routeOutcomes[step.Outcome] = _routeOutcomes.GetValueOrDefault(step.Outcome) + 1;
        var what = waypoints ? "waypoint" : "standpoint";
        // ARC-AI-1314 (0x4ACBB0, 0x4ACDB0): the step's writes on the NPC are one revision: the waypoint index (field 0x120), the teleport map (0x45F6D0, WS3: the open map while it is 0, also when the step then ends)
        // and, from ARC-WORLD-1162 (SWB21), the far branch of the standpoint step's clear of NPC flag 0x200 before it relocates or walks the NPC.
        var clearsLatch = !waypoints && step.Outcome is NpcRouteOutcome.Relocate or NpcRouteOutcome.RequestTeleport or NpcRouteOutcome.StartWalk && LatchOf(npc);
        var refused = WriteRouteState(npc, step, clearsLatch);
        var written = refused is null ? step.TeleportMapSet?.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        var bed = BedStep(npc, step, route: RouteOf(npc));
        // ARC-AI-1313 (VAG2, 0x4ACDB0 near branch): after the bed look-up a wanderer starts its wander goal, even when a bed was just taken (VA19).
        // A wanderer the step has just put to bed starts it only under the Original setting (WG5, CombatAnomalyProfile.SeatedWandererWanders).
        var wander = step.WanderGoal is { } wanderGoal && step.Standpoint is { } tether
            ? !_session.Rules.Combat.SeatedWandererWanders && Sleeping(npc) ? "asleep in its bed" : StartWander(npc, wanderGoal, tether)
            : null;
        switch (step.Outcome)
        {
            case NpcRouteOutcome.Relocate:
                Trace(npc).Route = $"{what} {step.Outcome}: {(_followers.ContainsKey(npc) ? RelocateFollower(npc, step.Target!.Value, facts) : Relocate(npc, step.Target!.Value, facts))}";
                break;
            case NpcRouteOutcome.RequestTeleport:
                // WS6: a forced pass of a leaderless NPC whose teleport map is another map asks for the NPC's change of place to its target there.
                Trace(npc).Route = $"{what} {step.Outcome} to map {step.TeleportMap} ({step.Target!.Value.X},{step.Target.Value.Y}): {SendHome(npc, step.TeleportMap, step.Target.Value)}";
                break;
            case NpcRouteOutcome.StartWalk:
                // ARC-DEV-170 (B06, WS6): an unforced pass on the open map starts the walk goal (0x4AD1B0 → 0x4341C0, goal 7) to the target.
                Trace(npc).Route = $"{what} {step.Outcome} to {step.Target!.Value.X},{step.Target.Value.Y} mode {step.Mode}: {StartRouteWalk(npc, step.Target.Value, step.Mode)}";
                break;
            default:
                Trace(npc).Route = $"{what} {step.Outcome}";
                break;
        }
        if (written is not null) Trace(npc).Route += $" [teleport map {written}]";
        if (refused is not null) Trace(npc).Route += $" [route state not written: {refused}]";
        if (bed is not null) Trace(npc).Route += $" [bed: {bed}]";
        if (wander is not null) Trace(npc).Route += $" [wander: {wander}]";
        return step.Answer;
    }

    /// <summary>
    /// ARC-AI-1313 (VAG2, the wander starters 0x435E60 for goal 65 and 0x436040 for goal 66, F1): the standpoint step's wander start for an NPC within its radius of the standpoint. The starter takes the NPC only when it can act
    /// (0x45D790), when in a round it is the current participant (the table's start gate, TL41), when its tether is a location and the radius above 0 (the literal 4), and when it has **no main run** (0x423300; an auto-animating NPC's fidget is one, refused under the Original setting only, ARC-AI-3976, <see cref="Arcanum.Simulation.Combat.CombatAnomalyProfile.AutoAnimatorNeverWanders"/>); a critter that
    /// shares its tile with another living, not busy one is asked to move instead (the finder 0x436720, then the please-move starter 0x4363E0: <see cref="AiTileSharerRules.AskBlocker"/>, ARC-AI-1315) and starts no wander. Otherwise goal
    /// <paramref name="goal"/> starts through the generic starter (0x44D4E0: interrupts the NPC's runs at the goal's priority 3) with the standpoint as the tether tile and the radius in the range slot. The text says what happened;
    /// the step's own answer (1 for a wanderer) does not depend on it (0x4ACDB0 returns 1 after the call).
    /// </summary>
    [OriginalFunction(0x435E60, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x436040, OriginalFunctionScope.Partial)]
    private string StartWander(string npc, GoalType goal, RouteLocation tether)
    {
        if (MoveRefusal(npc) is { } refused) return refused;
        if (tether.X > int.MaxValue || tether.Y > int.MaxValue) return $"tether {tether.X},{tether.Y} outside the cell range";
        if (!Active(npc)) return "cannot act";
        var request = new GoalStartRequest(npc, GoalStarters.Generic, new GoalFrame(goal, tile: new CellCoord((int)tether.X, (int)tether.Y), range: NpcRouteRules.WanderRadius));
        if (!StartGatePasses(request)) return "refused by the round gate";
        // ARC-AI-3976 (ATB27): an auto-animating critter holds its looping fidget, a main run (CombatAnomalyProfile.AutoAnimatorNeverWanders: in Steamwoven it gives way to the wander).
        if (_session.QueryGoals().MainRunOf(npc) is { } held && !AutoFidgetGivesWay(npc, held))
            return held.Bottom.Goal == GoalType.Fidget && AutoAnimates(npc) ? "holds its auto-animation fidget" : "already runs a goal";
        if (AiTileSharerRules.AskBlocker(this, npc)) return "shares its tile: the other is asked to move";
        var started = _session.StartGoal(request, _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
        return started.Started ? $"started goal {(int)goal}" : $"not started: {started.Failure} {started.Outcome}";
    }

    // ARC-DEV-170 (B06, 0x4AD1B0 → 0x4341C0, GS30): the walk starter of the unforced steps. The movement gate first (the walk goal 7 has no other gate); an NPC that already has a walk run
    // (the finder asks for goal 4, whose aliases list the walks 3, 7 and 55) is retargeted in place (the same tile changes nothing, a different one is written over the run's destination
    // and the run plans again); otherwise goal 7 starts through the generic starter 0x44D4E0, which interrupts the NPC's runs at the goal's own priority (2). The mode (stored in the frame's range slot, never read by the goal) is not rewritten
    // by a retarget (the original writes only the destination).
    private string StartRouteWalk(string npc, RouteLocation target, int mode)
    {
        if (target.X > int.MaxValue || target.Y > int.MaxValue) return $"target {target.X},{target.Y} outside the cell range";
        var cell = new CellCoord((int)target.X, (int)target.Y);
        var request = new GoalStartRequest(npc, GoalStarters.Generic, new GoalFrame(GoalType.MoveNearTile, tile: cell, range: mode));
        if (!StartGatePasses(request)) return "refused by the movement gate";
        if (_session.QueryGoals().RunRunningGoal(npc, GoalType.RunToTile, _session.Rules.Combat.OverlayHidesRun) is { } running)
            return _session.RetargetGoal(running.Handle, cell).Outcome switch
            {
                GoalRetargetOutcome.Retargeted => "retargeted",
                GoalRetargetOutcome.Unchanged => "already walking there",
                var other => "not retargeted: " + other,
            };
        var started = _session.StartGoal(request, _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
        return started.Started ? "started" : $"not started: {started.Failure} {started.Outcome}";
    }

    /// <summary>
    /// ARC-AI-1313 (the smoke's order): the standpoint step's wander start (<see cref="StartWander"/>) for <paramref name="npc"/> tethered to <paramref name="tether"/>, as the step does for a wanderer at its standpoint; the dark wander
    /// (goal 66) when <paramref name="dark"/>. The text says what happened ("started goal 65", or why not). A follower the hero leads is the party's and is refused.
    /// </summary>
    public string OrderWander(string npc, CellCoord tether, bool dark = false)
    {
        if (MoveRefusal(npc) is { } refused) return refused;
        if (tether.X < 0 || tether.Y < 0) return "outside the cell range";
        return StartWander(npc, dark ? GoalType.WanderSeekDarkness : GoalType.Wander, new RouteLocation((uint)tether.X, (uint)tether.Y));
    }

    /// <summary>
    /// ARC-DEV-206 (the smoke's order): the routine's own walk starter (<see cref="StartRouteWalk"/>, goal 7 through the generic starter, an existing walk retargeted) from where the NPC stands to
    /// <paramref name="cell"/>; the text says what happened ("started", "retargeted", or why not). A follower the hero leads is the party's to order and is refused.
    /// </summary>
    public string OrderWalk(string npc, CellCoord cell)
    {
        if (MoveRefusal(npc) is { } refused) return refused;
        if (cell.X < 0 || cell.Y < 0) return "outside the cell range";
        return StartRouteWalk(npc, new RouteLocation((uint)cell.X, (uint)cell.Y), 0);
    }

    /// <summary>
    /// ARC-DEV-231 (MIG13 S14a, GT158–GT161): a script's walk to (69) or run to (74) of <paramref name="npc"/> to <paramref name="cell"/>, from where the NPC stands: the route walk's starter (movement gate, an existing walk
    /// retargeted in place, else goal 7, or goal 55 for the run, through the generic starter at its own level 2, the 3 in the range slot the nodes never read). The run to turns the run flag on (0x40) on the run it found or
    /// started when the NPC's encumbrance is below 4, even for the same tile (GT161). The answer of the starter is never seen by the script; the text says what happened. A follower the hero leads is the party's to order and is refused; a companion no longer led walks as any NPC (ARC-SCRIPT-4165).
    /// </summary>
    [OriginalFunction(0x434400, OriginalFunctionScope.Partial)]
    public string ScriptWalk(string npc, CellCoord cell, bool run)
    {
        // ARC-SCRIPT-4165: a companion the host runs is the party's only while the hero leads it; one a script has just disbanded takes the walk (ledger DOC3).
        if (MoveRefusal(npc) is { } refused) return refused;
        if (cell.X < 0 || cell.Y < 0) return "outside the cell range";
        var request = new GoalStartRequest(npc, GoalStarters.Generic, new GoalFrame(run ? GoalType.RunNearTile : GoalType.MoveNearTile, tile: cell, range: ScriptWalkRange) { Flags = GoalFrameFlags.ScriptWalk });
        if (!StartGatePasses(request)) return "refused by the movement gate";
        var turnsRun = run && AiExecutorRules.RunPermitted(Mover(npc));
        if (_session.QueryGoals().RunRunningGoal(npc, GoalType.RunToTile, _session.Rules.Combat.OverlayHidesRun) is { } running)
        {
            if (turnsRun && (running.Flags & GoalRunFlags.Running) == 0) _session.TurnOnRunFlags(running.Handle, GoalRunFlags.Running);
            return _session.RetargetGoal(running.Handle, cell, script: true).Outcome switch
            {
                GoalRetargetOutcome.Retargeted => "retargeted",
                GoalRetargetOutcome.Unchanged => "already walking there",
                var other => "not retargeted: " + other,
            };
        }
        var started = _session.StartGoal(request, _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
        if (!started.Started) return $"not started: {started.Failure} {started.Outcome}";
        if (turnsRun && started.Handle is { } now) _session.TurnOnRunFlags(now, GoalRunFlags.Running); // goal 55's own first node does it in the original (SW3), whatever run stands before it
        return "started";
    }

    /// <summary>
    /// ARC-DEV-233 (MIG13 S14b, GT155–GT157): a script's perform animation (62) of <paramref name="npc"/>: goal 60 (kneel, magic hands, kneel back) for animation 10, else goal 0 playing the animation once from frame
    /// 0, through the generic starter at the goals' priority 3 (the NPC's runs of priority 1–3 end; a priority 4/5 run refuses). No gate: any NPC may animate, in a round too. An animation outside 0..25 starts
    /// nothing. The text says what happened.
    /// </summary>
    public string ScriptAnimate(string npc, int animation)
    {
        // ARC-SCRIPT-4225 (GT155: no gate): a companion body, led or not, animates as any NPC.
        if (!Runs(npc)) return "not an NPC of this host";
        if (AiExecutorRules.PerformAnimationFrame(animation, critter: true) is not { } frame) return $"animation {animation} outside 0..{AiExecutorRules.AnimationCount - 1}";
        var started = _session.StartGoal(new GoalStartRequest(npc, GoalStarters.Generic, frame), _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
        return started.Started ? "started" : $"not started: {started.Failure} {started.Outcome}";
    }

    /// <summary>
    /// ARC-DEV-236 (MIG13 S14e, GT187): a script's become prone (93) of <paramref name="npc"/>: the interrupt 0x424070 at level 4 (a refusal, a priority-5 run that will not yield, does nothing), then the art becomes the
    /// fall (animation 7) at its last frame. No goal starts, and no flag, combat mode, focus or follower changes; the object lies with no run until something starts the get-up.
    /// </summary>
    public string ScriptProne(string npc)
    {
        if (!Runs(npc)) return "not an NPC of this host";
        var (_, succeeded, _) = InterruptOwner(npc, ScriptProneLevel);
        if (!succeeded) return "refused by a run of the NPC";
        var last = Math.Max((Clip(npc, DyingAnimationRules.FallDown)?.Frames ?? 1) - 1, 0);
        ShowArt(npc, DyingAnimationRules.FallDown, last);
        return "lying";
    }

    private const int ScriptProneLevel = 4;

    /// <summary>
    /// ARC-SCRIPT-1294 (RM5, RM6): a script's stop spell on object (action 130) of <paramref name="spell"/> on <paramref name="obj"/> (an object of the shown map, the PC as its scheduler id): the cast host finds the first active run of the
    /// spell, in slot order, that holds the object as its target or in its run or summoned list, and interrupts it through the run rules; the script never sees the answer. The text says what happened.
    /// </summary>
    public string ScriptStopSpell(string obj, int spell)
    {
        if (_scene.Spells() is not { } spells) return "no cast host";
        // ARC-SCRIPT-1576: the script names the object by its own entity; the cast host's runs hold the cast id (they differ for a mobile row with no session entity).
        obj = spells.CastIdOf(obj);
        var run = spells.FindRunOnObject(spell, obj)?.Id;
        return spells.StopSpellOnObject(spell, obj) ? $"stopped, run {run}" : "no run of the spell holds the object";
    }

    /// <summary>
    /// ARC-DEV-241 (MIG13 S14f, GT183/GT184): a script's cast of <paramref name="spell"/> at <paramref name="target"/> (an NPC of this host or the PC's scheduler id) by <paramref name="caster"/>, an NPC or a companion of this host (ARC-SCRIPT-1996: the healer's spell of a follower), or by
    /// none (<c>null</c>: 61, 136 or an absent caster handle). The cast host's script entry point (<see cref="SessionSpellCaster.CastByScript"/>: no cost, no line of fire, free and unresistable flags) starts the run; with
    /// a caster its casting goal, 26 or 82 by the record's casting animation, starts as perform's cast does (queued under a running cast, refused at depth 4 or in a round, replacing the other runs by the generic
    /// starter's interrupt); without one no goal starts, the run begins by its event. A cast by the PC is not this host's (ARC-DEV-244: the viewer plays the hero's casting goal); the answer of the starter is never seen by the script.
    /// The text says what happened.
    /// </summary>
    public string ScriptCast(string? caster, string target, int spell, bool free, bool unresistable)
    {
        if (_scene.Spells() is not { } spells) return "no cast host";
        if (caster == Pc) return "the PC's cast is the hero's run host's";
        if (caster is null)
        {
            var bare = spells.CastByScript(null, spell, target, free, unresistable);
            return bare.Outcome == SpellCastAttemptOutcome.Started ? $"cast without a caster, run {bare.RunId}" : $"not cast: {bare.Outcome}";
        }
        if (!Walks(caster)) return "the caster is not an NPC or companion of this host";
        var current = RunOf(caster);
        _scriptCast = (free, unresistable);
        AiCastStart cast;
        try { cast = Cast(caster, new AiPassChoice(AiPassAction.Cast, spell, 0, null, target)); }
        finally { _scriptCast = null; }
        if (cast.Run is not { } run) return cast.Queued ? "queued under a running cast" : "not cast: the check refused it or the run was not started";
        var goal = cast.CastAnimation ? GoalType.CastSpellWithAnimation : GoalType.CastSpell;
        Started(caster, current, new AiPerformResult(AiPerformKind.Cast, new GoalRun(caster, default, new GoalFrame(goal, target) { SpellRun = run })) { Started = true });
        return $"cast, run {run}, goal {(int)goal}";
    }

    /// <summary>The coins a stack must hold for the script's steal to start (GT164).</summary>
    public const int ScriptStealMinimumCoins = 100;

    /// <summary>
    /// ARC-DEV-234 (MIG13 S14c, GT164): a script's try to steal 100 coins of <paramref name="thief"/> from <paramref name="victim"/> (an NPC or the PC's scheduler id): nothing happens unless the victim holds at least
    /// 100 coins; then the skill starter 0x4350F0 (start gate with the skill cost, goal 33 with skill 5, run flag 0x4000) starts the thief's pickpocket run. How much is taken is decided by goals 33 → 86, whose NPC attempt is
    /// not ready in the AI host (a Skill notice, no transfer). The text says what happened.
    /// </summary>
    public string ScriptSteal(string thief, string victim)
    {
        // ARC-SCRIPT-4225 (GT164: neither side has a leader test): a companion body steals and is stolen from as any NPC.
        if (!Runs(thief)) return "not an NPC of this host";
        if (victim != Pc && !Runs(victim)) return "the victim is not an NPC of this host";
        var coins = victim == Pc ? _session.QueryGold() : _session.QueryNpcGold(victim) ?? 0;
        if (coins < ScriptStealMinimumCoins) return $"the victim holds {coins} coins, fewer than {ScriptStealMinimumCoins}";
        var current = RunOf(thief);
        // A heartbeat repeats the action every beat and the attempt transfers nothing yet (so the coins never fall below 100): a thief already on this victim keeps its run instead of restarting it.
        if (current is { Bottom: { Goal: GoalType.UseSkill, Skill: AiExecutorRules.PickpocketSkill } bottom } && bottom.Target == victim) return "already stealing from the victim";
        var result = AiExecutorRules.StartUseSkill(this, thief, victim, AiExecutorRules.PickpocketSkill, null, current);
        Started(thief, current, result);
        return result.Started ? "started" : $"not started: {result.Refusal}";
    }

    // The 3 the script walks put in the frame's range slot (GT158, GT161): no node reads it.
    private const int ScriptWalkRange = 3;

    // The step's writes (a refusal leaves the fields as they were: the next step writes them again). Returns the refusal, or null when they were written or there was nothing to write.
    private GameSessionFailure? WriteRouteState(string npc, NpcRouteStep step, bool clearsLatch)
    {
        if (RouteOf(npc) is not { } route) return null;
        var open = new SessionMapId(step.TeleportMapSet ?? _scene.RuntimeMap);
        var result = _session.WriteRouteStep(_session.Version, npc, open, step.NewWaypointIndex, route.WaypointIndex, clearsLatch ? false : null, LatchData(route), step.TeleportMapSet is not null);
        return result.Failure == GameSessionFailure.None ? null : result.Failure;
    }

    // ---- ARC-DEV-116 (MIG11 S5): a former follower goes home ----

    // The requests of NPCs the session's one slot could not take yet (Steamwoven); the Original setting makes each at once and the slot keeps the last.
    private List<(string Npc, int Map, CellCoord Cell)> Homecomings => _scene.Homecomings;

    /// <summary>The NPCs waiting to ask for their change of place (Steamwoven: one request is made per frame, <see cref="FlushHomecomings"/>).</summary>
    public IReadOnlyList<string> PendingHomecomings => [.. Homecomings.Select(h => h.Npc)];

    private string SendHome(string npc, int map, RouteLocation target)
    {
        if (target.X > int.MaxValue || target.Y > int.MaxValue) return $"target {target.X},{target.Y} outside the cell range";
        var cell = new CellCoord((int)target.X, (int)target.Y);
        if (_session.Rules.Lifecycle.NonPlayerRequestsOverwriteEachOther) return Submit(npc, map, cell).Text;
        // Steamwoven: a request waits for the slot; the NPC's own earlier one is replaced (one request per NPC).
        Homecomings.RemoveAll(h => h.Npc == npc);
        Homecomings.Add((npc, map, cell));
        return "queued";
    }

    private (string Text, bool Accepted) Submit(string npc, int map, CellCoord cell, ChangeOfPlaceCaller caller = ChangeOfPlaceCaller.NpcWaypoint, ChangeOfPlaceFlags flags = ChangeOfPlaceFlags.None, int seconds = 0)
    {
        try
        {
            var submitted = _session.RequestChangeOfPlace(npc, caller, map, cell, flags, seconds, _scene.MapListed);
            return (submitted.Status + (submitted.Replaced is { } lost ? $" (lost {lost.Entity})" : ""), submitted.Accepted);
        }
        catch (ArgumentException)
        {
            return ("not a map NPC", false);
        }
    }

    /// <summary>
    /// ARC-DEV-116: makes the next waiting request when the slot is free (nothing pending or in progress); the viewer calls it once per frame before it pings
    /// (<see cref="GameSessionOwner.ProcessChangeOfPlace"/>). A request the project refuses (a map the viewer does not list, a pending hero request) is
    /// dropped with its reason in the NPC's trace. True when a request was made.
    /// </summary>
    public bool FlushHomecomings()
    {
        if ((Homecomings.Count == 0 && _scriptTeleports.Count == 0) || _session.QueryChangeOfPlace() is not null || _session.ChangeOfPlaceInProgress) return false;
        // ARC-WORLD-1837: a script's teleport and a homecoming take the slot in turn (one request is made per frame), so neither starves the other.
        var scriptsFirst = _scriptTeleports.Count > 0 && (Homecomings.Count == 0 || _scriptTurn);
        _scriptTurn = !scriptsFirst;
        if (scriptsFirst)
        {
            var (scripted, scriptedMap, scriptedCell, flags, seconds) = _scriptTeleports[0];
            _scriptTeleports.RemoveAt(0);
            var mapNow = scriptedMap == -1 ? _scene.RuntimeMap : scriptedMap;
            if (FollowerRefusal(scripted, mapNow) is { } followerRefusal)
            {
                Trace(scripted).Route += $" -> script teleport refused ({followerRefusal})";
                return false;
            }
            var (scriptedText, scriptedAccepted) = Submit(scripted, scriptedMap, scriptedCell, ChangeOfPlaceCaller.Script, flags, seconds);
            Trace(scripted).Route += $" -> script teleport {scriptedText}";
            return scriptedAccepted;
        }
        var (npc, map, cell) = Homecomings[0];
        Homecomings.RemoveAt(0);
        var (text, accepted) = Submit(npc, map, cell);
        Trace(npc).Route += $" -> {text}";
        return accepted;
    }

    // ---- ARC-WORLD-1837 (ledger TT20): a script's teleport of an NPC alone ----

    // The requests of scripts' teleports the session's one slot could not take yet (Steamwoven; the Original setting makes each at once and the slot keeps the last), the NPC's own earlier one replaced.
    private List<(string Npc, int Map, CellCoord Cell, ChangeOfPlaceFlags Flags, int Seconds)> _scriptTeleports => _scene.ScriptTeleports;
    private bool _scriptTurn;

    /// <summary>ARC-SCRIPT-3613, ARC-SCRIPT-3721: true while a script's teleport of an NPC or a homecoming request waits for its change of place, or an NPC's request stands in the session's slot, and no change runs.</summary>
    public bool NpcChangeOfPlaceWaits => !_session.ChangeOfPlaceInProgress && (_scriptTeleports.Count > 0 || Homecomings.Count > 0 || _session.QueryChangeOfPlace() is { IsPlayerCharacter: false });

    /// <summary>The script teleports waiting to ask for their change of place (<see cref="FlushHomecomings"/> makes one per frame).</summary>
    public IReadOnlyList<string> PendingScriptTeleports => [.. _scriptTeleports.Select(t => t.Npc)];

    /// <summary>ARC-SCRIPT-4281 (ledger STF1, FM1, TQ8): the followers a script's teleport of <paramref name="npc"/> takes with it: its direct followers that do not wait (the session's array leaves a waiting one out) and, recursively, theirs, in the order of the session's follower tree.</summary>
    public IReadOnlyList<string> ScriptFollowerTree(string npc)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        return _session.QueryFollowerTree(npc);
    }

    /// <summary>
    /// ARC-WORLD-1837 (ledger TT20, FM1): why a script's teleport of <paramref name="npc"/> to <paramref name="cell"/> of the shown map cannot be requested, or null. The NPC must be one this host runs here, a companion body included: the hero's follower is moved alone with its link kept
    /// (ARC-SCRIPT-4278; one that leads followers of its own is refused); a map shown whole must hold the cell, one shown as a window takes any cell of the map for an NPC and one its loaded sectors hold for a companion body (<see cref="TargetHeld"/>).
    /// </summary>
    public string? ScriptTeleportRefusal(string npc, CellCoord cell) => ScriptTeleportRefusal(npc, _scene.RuntimeMap, cell);

    // ARC-SCRIPT-4281: why a follower the mover leads now cannot go with it, or null. Asked again when the queued request is made (a follower may have joined since).
    private string? FollowerRefusal(string npc, int map)
    {
        foreach (var follower in ScriptFollowerTree(npc))
        {
            if (!Runs(follower)) return $"{npc} leads {follower}, which is not an NPC the AI host runs here";
            if (map != _scene.RuntimeMap && _created.Contains(follower)) return $"{npc} leads {follower}, a created critter: its departure to another map by a script is not modelled";
        }
        return null;
    }

    /// <summary>
    /// ARC-WORLD-2039 (ledger TT20, FM1): <see cref="ScriptTeleportRefusal(string, CellCoord)"/> for a destination map that may be another one. The NPC leaves the shown scene when the map is another (the original moves its record alone, FM1: it opens no map), so the
    /// destination must be one the viewer lists (<see cref="AreaAiScene.MapListed"/>) and the cell must fit the placement packing (<see cref="SessionNpcPlacement"/>); the shown map's own cell test (<see cref="PlaceHeld"/>) does not apply to a cell of a map the host does not hold.
    /// A map of -1 is the shown map.
    /// </summary>
    public string? ScriptTeleportRefusal(string npc, int map, CellCoord cell)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        if (map == -1) map = _scene.RuntimeMap;
        if (!Runs(npc)) return $"{npc} is not an NPC the AI host runs here";
        // ARC-SCRIPT-4278 (ledger STF1-STF4): the original moves a follower of the hero alone, its link kept. ARC-SCRIPT-4281 (STF1, FM1): it takes the mover's non-waiting followers, recursively, to the same tile; this host must run each.
        if (FollowerRefusal(npc, map) is { } follower) return follower;
        if (cell.X < 0 || cell.Y < 0) return $"target {cell.X},{cell.Y} outside the cell range";
        // An NPC a script already sent to another map no longer stands here (review of ARC-WORLD-2039: a second move would clear the wrong map's placement); its record moves again only when its own map's host runs it.
        if (_session.QueryMapChange(new SessionMapId(_scene.RuntimeMap), AreaCompanionPlacement.MapKey(npc)) is { } away and >= 1 && away != _scene.RuntimeMap) return $"{npc} already stands on map {away}: a second script teleport of it is not modelled";
        if (map == _scene.RuntimeMap) return RecordedPlaceHeld(cell, heroCellHeld: false) ? null : $"target {cell.X},{cell.Y} not held by the shown map";
        // Another map: the NPC's record moves there; a created critter has no home map data to name (its edits are the session's own, not built for a script's departure).
        if (_created.Contains(npc)) return $"{npc} is a created critter: its departure to another map by a script is not modelled";
        if (cell.X >= SessionNpcPlacement.Axis || cell.Y >= SessionNpcPlacement.Axis) return $"target {cell.X},{cell.Y} outside the placement range";
        return _scene.MapListed(map) ? null : $"map {map} is not one the viewer lists";
    }

    /// <summary>
    /// ARC-WORLD-1837 (ledger TT20): records a script's teleport of an NPC to a cell of the shown map as a request for the session's one change-of-place slot (the original's teleport action only records it, ledger TT20: the script goes on, the object moves at the next ping,
    /// <see cref="GameSessionOwner.ProcessChangeOfPlace"/>, whose payload the viewer completes with <see cref="PlaceTeleported"/>). Original: made at once, the slot keeps the last request; Steamwoven: queued, one request per frame (the homecomings' rule, VA18).
    /// Returns what became of it, for the NPC's trace.
    /// </summary>
    public string RequestScriptTeleport(string npc, CellCoord cell, ChangeOfPlaceFlags flags, int seconds) => RequestScriptTeleport(npc, _scene.RuntimeMap, cell, flags, seconds);

    /// <summary>ARC-WORLD-2039: <see cref="RequestScriptTeleport(string, CellCoord, ChangeOfPlaceFlags, int)"/> to a cell of a map that may be another one (-1 is the shown map; the ping carries the record to the other map, <see cref="ScriptDepartureEdits"/>).</summary>
    public string RequestScriptTeleport(string npc, int map, CellCoord cell, ChangeOfPlaceFlags flags, int seconds)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        if (map == -1) map = _scene.RuntimeMap;
        if (_session.Rules.Lifecycle.NonPlayerRequestsOverwriteEachOther) return Submit(npc, map, cell, ChangeOfPlaceCaller.Script, flags, seconds).Text;
        _scriptTeleports.RemoveAll(t => t.Npc == npc);
        _scriptTeleports.Add((npc, map, cell, flags, seconds));
        return "queued";
    }

    /// <summary>
    /// ARC-WORLD-2039 (ledger TT20, FM1, FM3): the session changes that record a free NPC of the shown map standing on <paramref name="destination"/> at <paramref name="arrival"/> after a script's teleport to another map: its placement on the shown map cleared, the
    /// destination cell, its home map's stored cell and its away change (the shown map is its home), and the original's teleported mark on the destination cell (<see cref="AreaCompanionGroup.Arrive(string, SessionMapId, CellCoord, SessionMapId, SessionMapId, CellCoord, NeighborDirection)"/>,
    /// as a former follower sent home alone or a follower that travels). Null for an NPC the host's map rows do not hold or one without a stored cell; a companion body's departure is the companion group's
    /// (<see cref="AreaCompanionGroup.Arrive(AreaCompanionTemplate, SessionMapId, SessionMapId, CellCoord, NeighborDirection)"/>).
    /// </summary>
    public IReadOnlyList<MapChangeEdit>? ScriptDepartureEdits(string npc, SessionMapId destination, CellCoord arrival)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        if (!_npcs.TryGetValue(npc, out var row) || row.Row.WorldX is not { } x || row.Row.WorldY is not { } y || x is < 0 or >= SessionNpcPlacement.Axis || y is < 0 or >= SessionNpcPlacement.Axis) return null;
        var home = new SessionMapId(_scene.RuntimeMap);
        var edits = AreaCompanionGroup.Arrive(npc, home, new((int)x, (int)y), home, destination, arrival, FacingOf(row));
        // ARC-RENDER-5384 (0x4D39A0, WO4): the relocation writes the pixel offsets 0, 0.
        return row.MapOffset == (0, 0) && _session.QueryNpcOffset(npc) is null ? edits : [.. edits, new(home, SessionNpcOffset.Key(npc), SessionNpcOffset.Encode((0, 0)))];
    }

    /// <summary>ARC-WORLD-1837: the placement a processed script teleport leaves to the host (the session's payload wrote nothing for the NPC's body): the NPC's run ends and it stands on the cell, as a route's relocation does (<see cref="Relocate"/>).</summary>
    public string PlaceTeleported(string npc, CellCoord cell)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        if (!Runs(npc)) return $"{npc} is not an NPC the AI host runs here";
        // The NPC may have died or been removed between the request and the ping: a body is not stood up, and no tile's script is told for it.
        if (GoneForTeleport(npc) || DeadCritter(npc)) return $"{npc} is gone or dead";
        return PlaceAt(npc, cell);
    }

    // ARC-WORLD-4812 (exe 0x4D3380, 0x4D3460, 0x4D39A0, 0x43E770; reading in docs/architecture/change-of-place.md): neither the request nor the ping nor the move tests the object's off flag (0x2),
    // only the destroyed bit; a switched-off object is moved and stays off on its new cell. So an NPC that is only switched off is placed here; one destroyed or sent to another map is gone.
    private bool GoneForTeleport(string npc)
    {
        // The destroyed bit (0x1) of the row's map data, as the script host's own test (AlreadyDestroyed) reads it: the session's removal alone does not see it.
        if (TryNpc(npc, out var row) && row.Row.EffectiveFields.FirstOrDefault(f => f.Slot == 18) is { Presence: AreaPresence.Value, Number: { } flags } && (flags & 1) != 0) return true;
        if (!Gone(npc)) return false;
        if (row is null) return true;
        var map = new SessionMapId(_scene.RuntimeMap);
        return AreaUseScriptHost.Destroyed(_session, _scene.RuntimeMap, npc)
            || _session.QueryMapChange(map, AreaCompanionPlacement.MapKey(npc)) is { } away and >= 1 && away != _scene.RuntimeMap;
    }

    /// <summary>
    /// ARC-INPUT-1946 (0x4445A0, the ordinary object move 0x43E770 with no offset): stands the body of the dead NPC <paramref name="npc"/> on <paramref name="cell"/>, the hero's own cell included (the hero's click pulls it there), and records the place in the session.
    /// The move notification runs the tile script of the new cell for the body (0x43E770 → 0x444270 modes 1/2, types 15 and 16 only, dead or not; ARC-INPUT-2563), told as a <see cref="AreaAiNoticeKind.Entered"/> notice marked <see cref="AreaAiNotice.Body"/>. False for an NPC the host does not hold, one that is gone or not dead, or a cell the shown map does not hold.
    /// </summary>
    public bool PlaceBody(string npc, CellCoord cell)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        if (!_npcs.TryGetValue(npc, out var row) || Gone(npc) || Status(npc) is not { IsDead: true } || Tile(npc) is not { } from || !PlaceHeld(cell, heroCellHeld: true)) return false;
        if (from == cell) return true;
        Movers.Restore(npc, row.Row.Key, row.Origin, cell, FacingOf(row), row.MapOffset);
        RecordPlace(npc);
        _notices.Add(new(AreaAiNoticeKind.Entered, npc, null) { Cell = cell, Body = true });
        return true;
    }

    // A companion of the shown map is a route NPC: its row is its home map's, its teleport map the session's. Its relocation is its walk's jump.
    private string RelocateFollower(string npc, RouteLocation target, NpcRouteFacts facts)
    {
        InterruptRuns(npc, FarPathLevel);
        if (target.X > int.MaxValue || target.Y > int.MaxValue) return $"target {target.X},{target.Y} outside the cell range";
        var cell = new CellCoord((int)target.X, (int)target.Y);
        if (Tile(npc) == cell) return $"already on {cell.X},{cell.Y}";
        if (!PlaceHeld(cell)) return $"target {cell.X},{cell.Y} not held by the shown map";
        if (!Stand(npc, cell)) return "the companion's walk refused the jump";
        return $"{facts.Location.X},{facts.Location.Y} -> {cell.X},{cell.Y}";
    }

    private AreaNpcRoute? RouteOf(string npc)
    {
        if (_routes.TryGetValue(npc, out var held)) return held;
        // An NPC no window has held yet has no row to read (ARC-DEV-119: a later window gives it), so that is no answer to keep.
        if (!TryNpc(npc, out var row)) return null;
        var route = AreaNpcRouteReader.Read(row.Row) is { Status: AreaNpcRouteStatus.Ready, Route: { } read } ? read : null;
        _routes[npc] = route;
        return route;
    }

    // The facts of one step; null when the host holds no NPC row of this id (a companion of another map's host, an unreadable route).
    private NpcRouteFacts? RouteFacts(string npc)
    {
        if (RouteOf(npc) is not { } route || Tile(npc) is not { } cell || cell.X < 0 || cell.Y < 0) return null;
        // ARC-DEV-116 (FM10): the teleport map is the session's; the row's own (field 243 of the stored object, 0 in every row of the installed maps) is the baseline.
        return new(Sleeping(npc), Hidden(npc), Leader(npc) is not null, _session.QueryClockSnapshot().Hour, route.NpcFlags, _session.QueryTeleportMap(npc) ?? route.TeleportMap, _scene.RuntimeMap,
            new((uint)cell.X, (uint)cell.Y), [.. route.Waypoints.Select(w => new RouteLocation(w.X, w.Y))], RouteIndex(npc, route),
            // ARC-SCRIPT-1163 (NS3): a script's set standpoint is the session's (the field is saved with the object), over the row's.
            Standpoint(npc, route, day: true), Standpoint(npc, route, day: false));
    }

    private RouteLocation Standpoint(string npc, AreaNpcRoute route, bool day)
    {
        var stand = AreaUseScriptHost.Standpoint(_session, _scene.RuntimeMap, npc, day) ?? (day ? route.StandpointDay : route.StandpointNight);
        return new(stand.X, stand.Y);
    }

    // The original's relocation (0x424070 at priority 4, then 0x43E770 with no offset): the run ends and the NPC stands on the target. A mover that
    // exists keeps its facing; an NPC that never moved is given the mover's default (+x), as after any first step or turn of the host (the original
    // keeps the object's own rotation: NOT READY, the rows' rotation is not read here). The original tests nothing of the place, so neither does this ask whether its sector is loaded (ledger R6844-2). A target the map cannot hold (off the map, not admitted on a map shown whole, the hero's own cell) leaves the NPC where it stands.
    private string Relocate(string npc, RouteLocation target, NpcRouteFacts facts)
    {
        InterruptRuns(npc, FarPathLevel);
        if (target.X > int.MaxValue || target.Y > int.MaxValue) return $"target {target.X},{target.Y} outside the cell range";
        var cell = new CellCoord((int)target.X, (int)target.Y);
        if (Tile(npc) == cell) return $"already on {cell.X},{cell.Y}";
        if (!RecordedPlaceHeld(cell, heroCellHeld: false)) return $"target {cell.X},{cell.Y} not held by the shown map";
        TouchArrival(cell);
        Place(npc, _npcs[npc], cell);
        return $"{facts.Location.X},{facts.Location.Y} -> {cell.X},{cell.Y}";
    }

    // The relocation's notification reads the tile the NPC lands on and so loads its sector (0x43E770 to 0x444270, ledger R6846-1): the loaded test after it passes and the others of that sector get their first tick. Here the
    // touch comes before the move, so the fold does not list the NPC itself; the original's does, and the tick that is running then puts its own next one in place of that (R6846-2). A map without a sector cache touches nothing.
    private void TouchArrival(CellCoord cell)
    {
        var map = new SessionMapId(_scene.RuntimeMap);
        if (_session.QuerySectors(map) is null) return;
        if (_session.TouchSectors(_session.Version, map, [cell]).Folds.Count > 0) _scene.SectorsTouched?.Invoke();
    }

    private string PlaceAt(string npc, CellCoord cell)
    {
        InterruptRuns(npc, FarPathLevel);
        if (Tile(npc) is not { } from) return "no tile";
        if (from == cell) return $"already on {cell.X},{cell.Y}";
        if (!RecordedPlaceHeld(cell, heroCellHeld: false)) return $"target {cell.X},{cell.Y} not held by the shown map";
        if (!Stand(npc, cell, byScript: true)) return "the companion's walk refused the jump";
        return $"{from.X},{from.Y} -> {cell.X},{cell.Y}";
    }

    // ARC-SCRIPT-4225: stands either kind of body on a cell: a map NPC by its mover, a companion body by its own walk's jump. Both notify like any move, so the cell's tile script runs (0x4ACBB0, 0x43E770; ARC-DEV-328, ledger TG2, TG9).
    // Only a script's teleport takes a companion out of the loaded window; a route's forced step and the step off a bed do not.
    private bool Stand(string npc, CellCoord cell, bool byScript = false)
    {
        if (!_followers.ContainsKey(npc))
        {
            Place(npc, _npcs[npc], cell);
            return true;
        }
        if (_scene.Shared.Followers is not { } followers || !followers.Jump(npc, cell) && !(byScript && _scene.ShowsWindow && followers.SendBeyond(_session, npc, cell))) return false;
        _notices.Add(new(AreaAiNoticeKind.Entered, npc, null) { Cell = cell });
        return true;
    }

    private void Place(string npc, AreaAiNpc row, CellCoord cell)
    {
        Movers.Restore(npc, row.Row.Key, row.Origin, cell, FacingOf(row), row.MapOffset);
        RecordPlace(npc);
        NoteEntered(npc, cell);
    }

    /// <summary>ARC-MAGIC-038 (ledger TP5): the viewer's runner of the tile scripts of the tiles an immediate path relocation (<see cref="RelocateAlongPath"/>) walks. The original runs them (0x4C0980) before it
    /// interrupts and places the object (0x455350); the hook gets the NPC and the tiles in walk order and runs them with the NPC still on its old tile. Without it the host queues <see cref="AreaAiNoticeKind.Entered"/> notices
    /// for them after the placement.</summary>
    public Action<string, IReadOnlyList<CellCoord>>? BeforeRelocationScripts { get; set; }

    /// <summary>
    /// ARC-MAGIC-036 (MA-5, MV1–MV3): the spell Movement component's immediate path relocation (0x455350) of an NPC or companion this host runs: the path request from its tile to <paramref name="destination"/>
    /// (<see cref="ImmediatePathWalk"/>, its owner kind by its leader: a PC's side with a PC leader, else an NPC's), the NPC's walk runs interrupted (the original's level-5 interrupt 0x424070; here
    /// the walk runs, as for a hold: the spell's own run is not the host's to end), the NPC placed on the last tile of the walk with its facing kept (a companion by its walk's jump), and the tile
    /// script run for every tile walked and once more for the last one, as the relocation's notification does (TG2, TG9). Answers what happened, for the log: nothing moves without a route or when the shown map
    /// does not hold the last tile.
    /// </summary>
    public (int Tiles, string Result) RelocateAlongPath(string npc, CellCoord destination, IDropMap map)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        ArgumentNullException.ThrowIfNull(map);
        var follower = _followers.ContainsKey(npc);
        if (!follower && !_npcs.ContainsKey(npc)) return (0, "not run by the host");
        if (Tile(npc) is not { } from) return (0, "no tile");
        var tiles = ImmediatePathWalk.Tiles(map, from, destination, PcLeader(npc) is null ? DropOwner.Npc : DropOwner.PcSide);
        if (tiles.Count == 0) return (0, "no route");
        var last = tiles[^1];
        if (!PlaceHeld(last)) return (tiles.Count, $"arrival {last.X},{last.Y} not held by the shown map");
        // 0x455350 runs the tile script of every tile it steps onto before it interrupts and places the object: the viewer's hook runs them now, with the NPC on its old tile. Without the hook the
        // notices below carry them after the placement (the project's earlier order).
        var scripted = BeforeRelocationScripts is not null;
        if (BeforeRelocationScripts is { } run)
        {
            run(npc, tiles);
            if (Gone(npc) || DeadCritter(npc)) return (tiles.Count, "gone during the walk's tile scripts");
            // A tile script may have made the NPC join or leave the group, or taken the destination tile.
            follower = _followers.ContainsKey(npc);
            if (!follower && !_npcs.ContainsKey(npc)) return (tiles.Count, "no longer run by the host after the walk's tile scripts");
            if (!PlaceHeld(last)) return (tiles.Count, $"arrival {last.X},{last.Y} not held by the shown map after the walk's tile scripts");
        }
        InterruptForHold(npc);
        if (follower)
        {
            if (_scene.Shared.Followers is not { } followers || !followers.Jump(npc, last)) return (tiles.Count, "the companion's walk refused the jump");
        }
        else
        {
            var row = _npcs[npc];
            Movers.Restore(npc, row.Row.Key, row.Origin, last, FacingOf(row), row.MapOffset);
            RecordPlace(npc);
        }
        if (!scripted) foreach (var tile in tiles) _notices.Add(new(AreaAiNoticeKind.Entered, npc, null) { Cell = tile });
        _notices.Add(new(AreaAiNoticeKind.Entered, npc, null) { Cell = last });
        return (tiles.Count, $"{from.X},{from.Y} -> {last.X},{last.Y}");
    }

    /// <summary>
    /// ARC-MAGIC-038 (ledger TP3, 0x4524C0 case 1): the spell Movement component's Random_Tile_In_Radius for an NPC or companion this host runs: the placement 0x4F4E40 once (<see cref="DropPlacementRules.PlaceOnce"/>) from its
    /// tile with the direction the cast host drew, its owner kind by its leader, then the same immediate path relocation to the tile it found (<see cref="RelocateAlongPath"/>). Nothing moves when a step of the radius walk leaves
    /// the map (the original's output stays zero) or when the placement keeps the NPC's own tile.
    /// </summary>
    public (int Tiles, string Result) RelocateToRandomTile(string npc, int radius, int direction, IDropMap map)
    {
        ArgumentException.ThrowIfNullOrEmpty(npc);
        ArgumentNullException.ThrowIfNull(map);
        if (!_followers.ContainsKey(npc) && !_npcs.ContainsKey(npc)) return (0, "not run by the host");
        if (Tile(npc) is not { } from) return (0, "no tile");
        if (radius < 0 || direction is < 0 or > DropPlacementRules.MaxDirection) return (0, $"radius {radius} direction {direction} out of range");
        var chosen = DropPlacementRules.PlaceOnce(from, radius, PcLeader(npc) is null ? DropOwner.Npc : DropOwner.PcSide, map, direction);
        if (chosen is not { } to) return (0, "a step of the radius walk leaves the map");
        return to == from ? (0, "the placement kept the tile") : RelocateAlongPath(npc, to, map);
    }

    // Whether the shown map holds a resident on this world cell: it lies on the chart (a map with a loaded-sector chart, the main map's windows: anywhere on the map, ARC-DEV-119),
    // its tile is admitted and the hero is not on it.
    // ARC-INPUT-1946: heroCellHeld = the hero's own cell counts as held (a body pulled onto it by the Alt click).
    private bool PlaceHeld(CellCoord world, bool heroCellHeld = false) =>
        (_scene.LoadedSteps is not null || _scene.Chart.Contains(ToChart(world))) && Admitted(new AreaStepCell(world.X, world.Y)) && (heroCellHeld || _scene.HeroCell() != world);

    // Whether an NPC is stood on the place the session recorded for it (ARC-WORLD-6786), or a route's relocation or a script's teleport can put it on (0x43E770 has one object and no window). A window shows nine sectors of the one map the NPC stands on, and the hero may come back to another window than the one
    // he left: a place in a sector that is not loaded is as good as any (the session recorded it when the NPC stood there), and an NPC put on its first cell instead would stay there. A map shown whole has the evidence of every cell.
    // Only a damaged value names a cell off the map; a host built with the map comes before the session's sector cache, which knows the extent, so the size of the main map, the largest shown as windows, stands in for it.
    private bool RecordedPlaceHeld(CellCoord world, bool heroCellHeld)
    {
        if (!_scene.ShowsWindow) return PlaceHeld(world, heroCellHeld);
        var extent = _session.QuerySectors(new SessionMapId(_scene.RuntimeMap))?.Map ?? new SectorMapExtent(WindowedMapSectors, WindowedMapSectors);
        var sector = ResidentSector.Of(world);
        return sector.X >= 0 && sector.Y >= 0 && sector.X < extent.SectorsX && sector.Y < extent.SectorsY && (heroCellHeld || _scene.HeroCell() != world);
    }

    // The sectors of the main map on each axis.
    private const int WindowedMapSectors = 2000;
}
