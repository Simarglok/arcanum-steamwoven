using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4742 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the game state of the windowed smoke stage <c>ai</c> (ARC-WORLD-092), headless at the Crash Site. The living monstrous NPC with the fewest hit
/// points that the hero can stand 3..4 cells from and see: a press on it enters combat mode only once its first run attacks the hero; told of the hero's attack it focuses the hero, walks up and its bite is resolved; its place is
/// session state a second host stands it on; in combat mode it fidgets and uses a skill; the hero walks up and strikes it; it and the hero are knocked back; it backs off. The drawn walk and attack frames, the pick of the moving
/// body, the status line, the combat-exit inputs and the pushed ground item stay in the windowed stage.
/// </summary>
[TestClass]
public sealed class QuestScenarioAiFightRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    private static long Apart(CellCoord a, CellCoord b) => (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);
    private static CellCoord CellOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    private static bool Frames(QuestWorld world, int limit, Func<bool> done)
    {
        for (var frame = 0; frame < limit && !done(); frame++) world.Frames(1);
        return done();
    }

    [TestMethod, TestCategory("RealData")]
    public void An_animal_told_of_the_heros_attack_fights_is_struck_knocked_back_and_backs_off()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartAi();
        var session = world.Session;
        var host = world.Ai;
        var map = new SessionMapId(world.MapNumber);
        var candidates = session.QueryMapInventory(map)!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!, Combat: world.Combat.Build(session, world.MapNumber, h.Entity).Combat))
            .Where(c => c.Held && c.Row is { Scope: AreaScope.Core, WorldX: not null, WorldY: not null } && c.Combat is { Monstrous: true })
            .OrderBy(c => LifeRules.MaxHitPoints(c.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal).Take(24).ToArray();
        Assert.IsTrue(candidates.Length > 0, "a monstrous NPC stands on the map");

        var chosen = -1;
        for (var i = 0; i < candidates.Length && chosen < 0; i++)
            foreach (var start in Starts(CellOf(candidates[i].Row)))
            {
                if (!world.Chart.Contains(world.Chart.ToChart(new(start.X, start.Y))) || !world.Actions.Place(start)) continue;
                world.Frames(1);
                // A start with a clear line (nothing else stands in it) that the NPC's attack path reaches, so the fight is not refused on the way (ARC-DEV-089).
                if (host.AttackFacts(candidates[i].Entity, AiSchedulerRules.Pc).ForeignBlocker || host.PlanPath(candidates[i].Entity, new AiPathRequest(AiPathKind.Attack, AiSchedulerRules.Pc, null, 1, false, false)) is null) continue;
                chosen = i;
                break;
            }
        Assert.IsTrue(chosen >= 0, $"the hero can stand near and see one of {candidates.Length} animals");
        var entity = candidates[chosen].Entity;
        var life = candidates[chosen].Combat!.Target;
        string Trace() => $"perform={host.TraceOf(entity)?.Perform} step={host.TraceOf(entity)?.Step} hit={host.TraceOf(entity)?.Hit} danger={session.QueryDanger(entity).State}";

        // ARC-COMBAT-1944 (0x54ED30): the press on an NPC that does not attack the hero leaves combat mode off.
        session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        bool Press() => AreaHeroAttackerClick.EntersCombatMode(session, session.QueryHeroLife()!.Status.IsActive, entity, false, false, false);
        Assert.IsFalse(Press(), "a press on an NPC that does not attack the hero leaves combat mode off");
        host.PerformAttack(entity, AiSchedulerRules.Pc);
        Assert.IsTrue(host.RunOf(entity) is { Bottom.Goal: GoalType.Attack or GoalType.AttemptAttack }, "the NPC's first run attacks the hero: " + Trace());
        Assert.IsTrue(Press(), "a press on an NPC about to attack the hero enters combat mode");
        host.InterruptAnimations(entity);

        session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime);
        Assert.IsNotNull(session.QueryAiTick(entity), "the NPC has its AI tick");
        host.HeroAttacked(entity);
        Assert.IsTrue(session.QueryDanger(entity) is { State: DangerState.CombatFocus, Focus.IsHero: true }, "the NPC fights the hero: " + Trace());
        var swing = false;
        Assert.IsTrue(Frames(world, 4000, () => { swing |= host.RunOf(entity)?.Top.Goal == GoalType.AttemptAttack; return host.TraceOf(entity)?.Hit is not null; }), "the NPC's bite was resolved: " + Trace());
        Assert.IsFalse(host.TraceOf(entity)!.Hit!.StartsWith(nameof(GameSessionDisposition.Rejected), StringComparison.Ordinal), Trace());
        Assert.IsTrue(swing, "the attempt-attack goal ran");
        Assert.AreEqual(1, Distance(host.Tile(entity)!.Value, world.HeroCell), "it bit from the cell next to the hero");
        // ARC-DEV-094 (MIG7c): where it walked is session state, and a host built again (a load, a map change, a window move) stands it there.
        var walked = host.Movers.Of(entity)!;
        Assert.IsTrue(session.QueryNpcPlace(entity) is { } recorded && recorded.World == walked.Cell && recorded.Facing == walked.Facing && recorded.Map.RuntimeMap == world.MapNumber,
            $"the session holds where it stands: {session.QueryNpcPlace(entity)} against {walked.Cell}");
        var notice = session.ConcealmentNotice;
        var rebuilt = new AreaAiHost(session, host.Scene, world.Events, new AreaCombatWorld(world.MapNumber, () => [], _ => null)) { ViolenceFilter = host.ViolenceFilter };
        session.ConcealmentNotice = notice; // the probe host took the session's notice by being built
        Assert.IsTrue(rebuilt.Movers.Of(entity) is { } back && back.Cell == walked.Cell && back.Facing == walked.Facing, $"a host built again stands it on that cell: {rebuilt.Movers.Of(entity)?.Cell} against {walked.Cell}");
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Critter(entity)), "the attempt put it into combat mode (goal 19 node 5)");

        // ARC-WORLD-099: a done attack run outside a round starts its fidget (0x4B4320).
        var acts = world.AiActs.Count;
        bool Fidgeted() => world.AiActs.Skip(acts).Any(n => n.Kind == AreaAiNoticeKind.Fidget && n.Npc == entity);
        Assert.IsTrue(Frames(world, 6000, Fidgeted), $"its done attack run was followed by its fidget: art={host.ArtOf(entity)} run={host.RunOf(entity)?.Bottom.Goal} " + Trace());

        // ARC-WORLD-109: a skill run (pickpocket on itself, which the session refuses: ARC-DEV-246) walks goal 33 into 86 and reaches the host's caller.
        Assert.IsTrue(session.QueryLife(life).View is { Status.IsActive: true }, "the animal can still act after its bite");
        acts = world.AiActs.Count;
        host.PerformSkill(entity, entity, AiExecutorRules.PickpocketSkill, null);
        Assert.AreEqual(GoalType.UseSkill, host.RunOf(entity)?.Bottom.Goal, "the skill starter begins goal 33: " + Trace());
        Assert.IsTrue(Frames(world, 200, () => world.AiActs.Skip(acts).Any(n => n.Kind == AreaAiNoticeKind.Skill && n.Npc == entity)), "the skill attempt was told: " + host.TraceOf(entity)?.Skill);

        // The hero hits back where the NPC stands now.
        session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        var target = world.Combat.Target(session, candidates[chosen].Row.Key);
        Assert.IsNotNull(target, "the NPC is an attack target");
        var revision = session.Version.Revision;
        Assert.IsTrue(world.AttackCritterClick(target), "the click started the hero's attack");
        var goal = world.HeroAttack!;
        Assert.IsTrue(Frames(world, 1200, () => goal.Attacks > 0), $"the hero's attack struck the walked NPC (revision {revision}->{session.Version.Revision}): " + Trace());
        world.Actions.Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "scenario");

        Knockback(world, entity, life);
        HeroKnockback(world);

        // ARC-AI-1512 (VBG1): a back-off moves the NPC farther from the hero; with no line clear the bit is cleared and no run starts.
        session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        session.KillGoals(entity); // a dying or push run of the fight above is over
        if (session.QueryDanger(entity).State != DangerState.CombatFocus) host.HeroAttacked(entity);
        var near = host.Tile(entity)!.Value;
        var hero = world.HeroCell;
        Assert.AreEqual(GameSessionDisposition.Changed, session.StartBackOff(session.Version, entity).Disposition, "BACKING_OFF was set");
        // ARC-AI-1607: the line is asked before the pass, so "no line" passes only where the away path is really blocked, and a line that exists must be run (the outcome is in the output line).
        var step = host.BackOff(entity, null);
        Assert.AreEqual(BackOffRunStep.Runs, step.Step, "the NPC is short of the range, so the pass asks for an away line: " + Trace());
        var expected = host.AwayTile(entity, null, step.Range);
        string backOff;
        host.Perform(entity);
        if (host.RunOf(entity) is not { } run)
        {
            Assert.IsNull(expected, "an away line exists, so the back-off pass must run to it: " + Trace());
            Assert.AreEqual(default, session.QueryDanger(entity).Flags & DangerFlags.BackingOff, "with no run the back-off ended: " + Trace());
            backOff = "no-line";
        }
        else
        {
            Assert.IsNotNull(expected, "a run started though no away line was clear: " + Trace());
            Assert.IsTrue(run.Bottom.Goal == GoalType.RunToTile && run.Bottom.Tile == expected && Apart(expected.Value, hero) > Apart(near, hero),
                $"the back-off pass started a run to the away tile, farther from the hero: {run.Bottom.Goal} {run.Bottom.Tile} expected {expected} from {near}, hero {hero}; {Trace()}");
            Frames(world, 600, () => host.RunOf(entity)?.Bottom.Goal != GoalType.RunToTile);
            Assert.IsTrue(Apart(host.Tile(entity)!.Value, hero) > Apart(near, hero), $"the NPC backed away from the hero: {near} -> {host.Tile(entity)}, hero {hero}; {Trace()}");
            backOff = $"moved {near.X},{near.Y}->{host.Tile(entity)!.Value.X},{host.Tile(entity)!.Value.Y}";
        }
        Console.WriteLine($"ai back-off={backOff} npc={candidates[chosen].Row.PrototypeNumber} max-hp={LifeRules.MaxHitPoints(candidates[chosen].Combat!.Facts, 0)} attacks={goal.Attacks}");
    }

    // ARC-DEV-141 (MIG13 S8c): the NPC pushed from the first free side slides up to four tiles as a goal run of its own.
    private static void Knockback(QuestWorld world, string npc, SessionLifeTarget life)
    {
        var session = world.Session; var host = world.Ai;
        Assert.IsTrue(host.CanBePushed(npc), "the NPC can be pushed");
        var before = host.Tile(npc)!.Value;
        Assert.IsTrue(world.Knockbacks.Start(npc, world.HeroCell), $"the push started (npc {before}, hero {world.HeroCell})");
        Assert.IsTrue(session.QueryGoals().RunsOf(npc).Any(r => r.Bottom.Goal == GoalType.Knockback), "the push is a goal run of the NPC");
        var ended = world.KnockbackEnds.Count;
        Assert.IsTrue(Frames(world, 600, () => world.Knockbacks.Count == 0), "the push ended");
        Assert.IsFalse(session.QueryGoals().RunsOf(npc).Any(r => r.Bottom.Goal == GoalType.Knockback), "no knockback run is left");
        Assert.AreEqual(ended + 1, world.KnockbackEnds.Count, "the push was reported once");
        var end = world.KnockbackEnds[^1];
        Assert.IsTrue(end.Knockback.Target == npc && end.Outcome is KnockbackOutcome.Exhausted or KnockbackOutcome.Blocked, $"the push ran its line or met a block: {end.Outcome}");
        var path = end.Knockback.Path;
        Assert.IsTrue(end.Tile == (path.Count > 0 ? path[^1] : before) && Distance(before, end.Tile) <= KnockbackRules.Distance, $"the NPC was left on the last tile it reached: {before} -> {end.Tile}");
        Assert.IsTrue(end.Outcome != KnockbackOutcome.Exhausted || Distance(before, end.Tile) == KnockbackRules.Distance, "a free push goes four tiles");
        // ARC-DEV-294: a hit NPC may take its first step in the very frame the push ended.
        Assert.IsTrue(Distance(end.Tile, host.Tile(npc)!.Value) <= 1, $"the NPC moved on at most one tile on its own goal: {end.Tile} -> {host.Tile(npc)}");
        session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
    }

    // ARC-DEV-287 (MIG13 tail T6): the hero pushed from the first free side; the grid, the session's place and the AI host agree on the last tile and the hero walks again.
    private static void HeroKnockback(QuestWorld world)
    {
        var session = world.Session; var host = world.Ai;
        Assert.IsTrue(host.CanBePushed(AiSchedulerRules.Pc), "the hero can be pushed");
        KnockbackFinished? free = null;
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, 1), (-1, 1), (1, -1) })
        {
            var at = world.HeroCell;
            if (!world.Knockbacks.Start(AiSchedulerRules.Pc, new(at.X + dx, at.Y + dy))) continue;
            Assert.IsTrue(Frames(world, 600, () => world.Knockbacks.Count == 0), "the hero's push ended");
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (world.KnockbackEnds[^1] is { Outcome: KnockbackOutcome.Exhausted } end) { free = end; break; }
        }
        Assert.IsNotNull(free, "the hero has a free side to be pushed from");
        Assert.AreEqual(KnockbackRules.Distance, free.Knockback.Path.Count, "the hero's push went four tiles");
        var last = free.Knockback.Path[^1];
        var actor = session.QueryActor();
        Assert.IsTrue(world.HeroCell == last && new CellCoord(actor.Cell.X, actor.Cell.Y) == last && host.Tile(AiSchedulerRules.Pc) == last,
            $"the grid, the session and the AI host agree on the last tile {last}: {world.HeroCell}, {actor.Cell}, {host.Tile(AiSchedulerRules.Pc)}");
        var grid = (AreaGridSession)world.Hero.Session!;
        world.Frames(2);
        Assert.AreEqual(0, world.HeroEntriesWaiting, "every tile the push entered was handled by the map-transfer step");
        Assert.IsTrue(grid.State.Phase == MovementPhase.Settled && grid.State.Segment is null, "the hero stands settled");
        Assert.IsTrue(new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }.Any(d => world.WalkTo(new(last.X + d.X, last.Y + d.Y), 200)), "the hero walks again");
    }

    // The cells 3..4 from the NPC the hero may stand on, the farther ring first, so it walks up before it bites.
    private static IEnumerable<CellCoord> Starts(CellCoord at) =>
        from far in new[] { 4, 3 }
        from dx in new[] { 0, 1, -1 }
        from dy in new[] { 0, 1, -1 }
        where dx != 0 || dy != 0
        select new CellCoord(at.X + dx * far, at.Y + dy * far);
}
