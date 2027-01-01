using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4742 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the game state of the windowed smoke stage <c>ai-follower</c> (ARC-WORLD-115), headless at the Crash Site with Virgil. The follower heals the
/// hurt hero with a healing item (skill goal 33), fights the NPC the hero attacks, backs off and attacks on order with its acknowledgement line, says its near-death comment for a hit and for a burn step, is cursed into a free
/// NPC the host keeps and can push; an NPC without a dialog that the hero leads follows as a companion. The drawn attack frames stay in the windowed stage.
/// </summary>
[TestClass]
public sealed class QuestScenarioAiFollowerRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int Virgil = 1324;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    private static CellCoord CellOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    private static bool Frames(QuestWorld world, int limit, Func<bool> done)
    {
        for (var frame = 0; frame < limit && !done(); frame++) world.Frames(1);
        return done();
    }

    // The hero next to the cell, on a side it can stand on.
    private static bool PlaceBeside(QuestWorld world, CellCoord at) => new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }
        .Any(d => world.Chart.Contains(world.Chart.ToChart(new(at.X + d.X, at.Y + d.Y))) && world.Actions.Place(new(at.X + d.X, at.Y + d.Y)));

    [TestMethod, TestCategory("RealData")]
    public void The_follower_heals_fights_takes_orders_comments_is_cursed_free_and_a_led_npc_follows()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, CrashSite);
        world.UseSpells();
        var follower = world.JoinSpeaker(Virgil);
        world.SpendOpeningHeartbeat(follower);
        world.StartAi();
        var session = world.Session;
        var map = new SessionMapId(world.MapNumber);
        SessionLifeTarget FollowerLife() => world.Combat.Build(session, world.MapNumber, follower).Combat!.Target;
        void HealAll()
        {
            session.Heal(session.Version, FollowerLife(), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        }

        world.Frames(3);
        var host = world.Ai; // the join before the host was built makes the first frame build it again
        string Trace() => $"perform={host.TraceOf(follower)?.Perform} item={host.TraceOf(follower)?.Item} skill={host.TraceOf(follower)?.Skill} hit={host.TraceOf(follower)?.Hit} danger={session.QueryDanger(follower).State}";
        Assert.IsTrue(host.RunCompanions.Contains(follower) && !host.Holds(follower), "the AI host runs the follower, whose own walk follows the hero");

        // ARC-WORLD-116: the follower heals the hero hurt to half through the heal step's heal-skill rung (0x4A8AA0) with a healing item it is given.
        // The given item must be the tool: a healing item of the follower's own leaves it first.
        for (var own = 0; own < 16 && host.HealingItem(follower) is { } carried; own++) session.RemoveItemFromNpc(session.Version, follower, carried);
        var prototypes = ContentPrototypes.Open(world.Stack);
        CombatFields? Prototype(int number) => CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields;
        var kitNumber = Enumerable.Range(6049, 15213 - 6049 + 1).FirstOrDefault(n => Prototype(n) is { } p
            && AreaHealingItems.From("kit", p) is { } healing && !healing.ScriptPoints.Contains(SessionHealingItem.UseScript) && !healing.ScriptPoints.Contains(SessionHealingItem.DestroyScript));
        Assert.AreNotEqual(0, kitNumber, "an installed healing item");
        var fields = Prototype(kitNumber)!;
        var given = session.AddItemToNpc(session.Version, follower, new SessionItemKind(SessionItemType.Generic, kitNumber, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted);
        Assert.IsTrue(given.Failure == GameSessionFailure.None && given.Item is not null, $"the follower took the healing item: {given.Failure}");
        var heroMax = session.QueryHeroLife()!.Status.MaxHitPoints;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = heroMax / 2 }).Disposition, "the hero was hurt");
        var hurt = session.QueryHeroLife()!.Status.HitPoints;
        Assert.AreEqual(given.Item, host.HealingItem(follower), "the given item is the follower's first healing item");
        Assert.IsTrue(host.Heal(follower), "the heal step chose: " + Trace());
        Assert.IsTrue(host.TraceOf(follower)?.Item?.StartsWith($"heal {AiSchedulerRules.Pc} {AiHealStep.HealSkill} ", StringComparison.Ordinal) == true, "the heal skill's rung on the hero: " + Trace());
        var skillBefore = host.TraceOf(follower)?.Skill;
        host.Perform(follower);
        Assert.AreEqual(GoalType.UseSkill, host.RunOf(follower)?.Bottom.Goal, "perform started goal 33: " + Trace());
        Assert.IsTrue(Frames(world, 2000, () => !ReferenceEquals(host.TraceOf(follower)?.Skill, skillBefore)), "the attempt reached its action frame: " + Trace());
        var heal = host.TraceOf(follower)!.Skill!;
        var healed = session.QueryHeroLife()!.Status.HitPoints;
        Assert.IsTrue(heal.StartsWith($"heal {AiSchedulerRules.Pc} {GameSessionDisposition.Changed} ", StringComparison.Ordinal), "the session healed with the item: " + heal);
        Assert.IsTrue(heal.Contains("success=True", StringComparison.Ordinal) ? healed > hurt : healed == hurt, $"a success heals, a failure does not: {hurt}->{healed}: {heal}");
        if (!session.IsItemDestroyed(given.Item!)) Assert.AreEqual(GameSessionDisposition.Changed, session.RemoveItemFromNpc(session.Version, follower, given.Item!).Disposition, "the healing item left the follower");
        HealAll();
        Assert.IsTrue(Frames(world, 100, () => !host.Holds(follower)), "after the heal its own walk follows the hero again: " + Trace());

        // ARC-DEV-089: the victim is the nearest living free NPC the follower is not upset by (0x4ADCC0), not a pre-made hero's NPC (their heartbeats 1781-1792).
        var home = host.Tile(follower)!.Value;
        var candidates = session.QueryMapInventory(map)!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && h.Entity != follower && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!, Combat: world.Combat.Build(session, world.MapNumber, h.Entity).Combat))
            .Where(c => c.Held && c.Row is { WorldX: not null, WorldY: not null } && c.Combat is not null && session.QueryLife(c.Combat.Target).View is { Status.IsActive: true }
                && AreaUseScriptHost.LoadedSlot(c.Row, Arcanum.Scripting.Scr.ScrPoint.Heartbeat)?.Script is not (>= 1781 and <= 1792)
                && HostilityRules.Upset(host, follower, c.Entity, AiSchedulerRules.Pc, session.Rules.Combat) == UpsetReason.None)
            .OrderBy(c => Distance(CellOf(c.Row), home)).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(candidates.Length > 0, "an NPC with combat values the follower is not upset by");
        // ARC-DEV-118: the NPCs and the follower start calm (an earlier fight leaves its danger on them).
        void Calm()
        {
            foreach (var entity in candidates.Select(c => c.Entity).Append(follower))
                if (session.QueryDanger(entity).State != DangerState.None) session.SetDangerState(session.Version, new SessionDangerRequest { Entity = entity, State = DangerState.None });
        }
        // The nearest of them that leaves the follower at peace once the hero stands beside it (an NPC that attacks on sight starts the fight by itself).
        bool AtPeaceBeside((string Entity, bool Held, Arcanum.Data.Area.AreaObjectRecord Row, SessionCritterCombat? Combat) c)
        {
            Calm();
            if (!PlaceBeside(world, host.Tile(c.Entity) ?? CellOf(c.Row)) || !Frames(world, 600, () => Distance(host.Tile(follower)!.Value, world.HeroCell) <= 4)) return false;
            return !host.Holds(follower) && session.QueryDanger(follower).State == DangerState.None;
        }
        // The fight may begin in the middle of the follower's step, which then ends on a cell a wall corner or another critter cuts off from the NPC: the attack is impossible there (0x4294F0) and the next NPC is taken.
        string enemy = ""; SessionLifeTarget enemyLife = default!; CellCoord start = default; int apart = 0; bool swing = false, struck = false; var victim = candidates[0]; var cutOff = new List<string>();
        for (var next = 0; !struck; next++)
        {
            next = Array.FindIndex(candidates, next, AtPeaceBeside);
            Assert.IsTrue(next >= 0, "the follower came up to the hero beside an NPC, and before the fight its own walk follows the hero: " + Trace() + $" cut off: {string.Join("; ", cutOff)}");
            victim = candidates[next];
            enemy = victim.Entity;
            enemyLife = victim.Combat!.Target;
            start = host.Tile(follower)!.Value;
            apart = Distance(start, host.Tile(enemy)!.Value);
            Assert.IsTrue(apart <= 1 || host.PlanPath(follower, new AiPathRequest(AiPathKind.Attack, enemy, null, 1, false, false)) is not null, "the follower's attack path reaches the NPC");

            host.HeroAttacked(enemy);
            Assert.IsTrue(session.QueryDanger(follower) is { State: DangerState.CombatFocus, Source.Entity: { } source } && source == enemy, "the follower fights the hero's victim: " + Trace());
            Assert.IsTrue(host.Holds(follower), "the fighting follower is held by the AI host");
            swing = false;
            struck = Frames(world, 1000, () => { swing |= host.RunOf(follower)?.Top.Goal == GoalType.AttemptAttack; return host.TraceOf(follower)?.Hit is not null; });
            if (struck) continue;
            Assert.IsTrue(host.TraceOf(follower)?.Step?.Contains(nameof(AiExecutorReason.AttackImpossible), StringComparison.Ordinal) == true || host.TraceOf(follower)?.Reason == AiExecutorReason.AttackImpossible, "the follower's blow was resolved: " + Trace());
            cutOff.Add($"{enemy[^6..]} from {host.Tile(follower)}");
        }
        Assert.IsFalse(host.TraceOf(follower)!.Hit!.StartsWith(nameof(GameSessionDisposition.Rejected), StringComparison.Ordinal), Trace());
        Assert.IsTrue(swing, "its attempt-attack goal ran");
        Assert.IsTrue(apart <= 1 || host.Tile(follower) != start, "it walked up");
        Assert.AreEqual(1, Distance(host.Tile(follower)!.Value, host.Tile(enemy)!.Value), "it struck from the cell next to the NPC");
        Assert.IsTrue(session.QueryCombatMode(SessionCombatant.Critter(follower)), "the attempt put it into combat mode (goal 19 node 5)");

        // ARC-WORLD-117: a back off stops the fight and runs the follower's pass (FO5, FO1); an attack order locks it on the NPC (FO3) and its pass starts the attack, which strikes again.
        session.Heal(session.Version, enemyLife, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        HealAll(); // out of danger the pass's heal step would cast on a hurt follower or hero (ARC-DEV-129)
        var said = world.Barks.Count;
        var backOff = world.Order(new(CompanionOrderType.BackOff, CompanionOrderAddressing.All, [])).Outcomes.SingleOrDefault(o => o.Entity == follower);
        Assert.IsTrue(world.BarkTextsReady, "the generated NPC files loaded");
        Assert.AreEqual(said + 1, world.Barks.Count, "the back-off order's acknowledgement line was said once");
        Assert.IsTrue(backOff is { Effect: CompanionOrderEffect.Stopped, Stop.Interrupted: true, Pass: { Failure: GameSessionFailure.None, Pass.Gate.Passed: true } }
            // ARC-WORLD-5416: a follower at peace on the tile of its leader is asked to step apart by the pass's follow start (0x4346A0, 0x4364D0; ledger TS9, ARC-AI-1351); no other run is left.
            && session.QueryDanger(follower).State == DangerState.None
            && (host.RunOf(follower) is null || host.RunOf(follower) is { Bottom.Goal: GoalType.PleaseMove } && host.Tile(follower) == host.Tile(AiSchedulerRules.Pc)), $"back off stopped the fight and ran the pass: {(backOff is null ? "none" : AreaCompanionOrders.Describe(backOff))}");
        var ordered = world.Order(new(CompanionOrderType.Attack, CompanionOrderAddressing.All, []) { Target = AreaCompanionOrders.Target(world.Combat, session, world.MapNumber, victim.Row.Key) })
            .Outcomes.SingleOrDefault(o => o.Entity == follower);
        Assert.IsTrue(ordered is { Effect: CompanionOrderEffect.AttackLocked, Locked: true, Pass.Pass.Performed: true }, $"the attack order locked the follower: {(ordered is null ? "none" : AreaCompanionOrders.Describe(ordered))}");
        Assert.IsTrue(session.QueryDanger(follower) is { State: DangerState.CombatFocus } focus && focus.Focus == SessionCombatant.Critter(enemy), "the follower's focus is the ordered target");
        Assert.IsTrue(host.RunOf(follower) is { Bottom.Goal: GoalType.Attack } orderRun && orderRun.Bottom.Target == enemy, "the pass started the attack: " + Trace());
        var hitBefore = host.TraceOf(follower)?.Hit;
        var offTarget = false;
        Assert.IsTrue(Frames(world, 4000, () => { offTarget |= host.RunOf(follower) is { } now && now.Bottom.Target != enemy; return !ReferenceEquals(host.TraceOf(follower)?.Hit, hitBefore); }), "the ordered follower struck again: " + Trace());
        Assert.IsFalse(host.TraceOf(follower)!.Hit!.StartsWith(nameof(GameSessionDisposition.Rejected), StringComparison.Ordinal), Trace());
        Assert.IsFalse(offTarget, "its runs aimed at the ordered target only");

        // ARC-AI-1527: the near-death comment (0x4AEAB0) of a hit from a half to 15 % of its hit points.
        said = world.Barks.Count;
        var nearDeath = host.Hurt(follower, 10, 3, 20, died: false);
        Assert.IsTrue(nearDeath is { Lines: { First: 5500, Last: 5599 } } comment && comment.Speaker == follower, $"the hurt follower commented: {nearDeath?.Lines}");
        Assert.AreEqual(said + 1, world.Barks.Count, "the near-death comment was said");
        // ARC-AI-1638, ARC-AI-1680: a real burn step that takes it below a fifth says the line once.
        HealAll();
        world.AskNearDeathOfCastSteps();
        world.SpellCaster.TakeDamageSteps();
        said = world.Barks.Count;
        var left = session.QueryLife(FollowerLife()).View!.Status.MaxHitPoints / 10;
        for (var burns = 0; burns < 12 && session.QueryLife(FollowerLife()).View!.Status is { IsDead: false } status && status.HitPoints * 5 >= status.MaxHitPoints; burns++)
        {
            world.SpellCaster.ApplyBurn(follower, DamageByType.Zero.With(DamageType.Fire, Math.Max(1, status.HitPoints - left)));
            world.SpellCaster.TakeDamageSteps();
        }
        var burnt = session.QueryLife(FollowerLife()).View!.Status;
        Assert.IsTrue(!burnt.IsDead && burnt.HitPoints * 5 < burnt.MaxHitPoints, $"the burn steps took the follower below a fifth: {burnt.HitPoints}/{burnt.MaxHitPoints}");
        Assert.AreEqual(said + 1, world.Barks.Count, "the burn step said the near-death line once");
        HealAll();

        // ARC-WORLD-119: the curse frees the follower (FO20), the hero's attack event on it asks its reaction, and the host runs it on as a free NPC.
        if (session.QueryDanger(follower).State is DangerState.CombatFocus or DangerState.Flee) world.Order(new(CompanionOrderType.BackOff, CompanionOrderAddressing.All, []));
        said = world.Barks.Count;
        var refused = session.QueryDanger(follower).State is DangerState.CombatFocus or DangerState.Flee;
        var cursed = world.Order(new(CompanionOrderType.Curse, CompanionOrderAddressing.All, [])).Outcomes.SingleOrDefault(o => o.Entity == follower);
        Assert.IsTrue(cursed is { Effect: CompanionOrderEffect.Cursed, CurseAttack: not null, Pass.Failure: GameSessionFailure.None } && !session.QueryCompanion(follower).LedByPc,
            $"the curse freed the follower and its pass ran: {(cursed is null ? "none" : AreaCompanionOrders.Describe(cursed))}");
        Assert.AreEqual(said + (refused ? 0 : 1), world.Barks.Count, "the curse's race line was said once unless refused");
        Assert.IsTrue(host.RunCompanions.Contains(follower), "the leave kept the host, which runs the free companion");
        Assert.IsTrue(host.TraceOf(follower) is { Event: nameof(AttackEventStop.None), Reaction: not null }, $"the hero's attack event on it ran and asked its reaction: {host.TraceOf(follower)?.Event} {host.TraceOf(follower)?.Reaction}");
        world.Frames(200);
        Assert.IsTrue(host.RunCompanions.Contains(follower) && !session.QueryCompanion(follower).LedByPc, "it stays a free companion the host runs");
        // ARC-DEV-285: a companion the host runs is pushed by the knockback as any NPC.
        // Where its walk left it beside the hero a wall may end every push, so it stands on the nearest tile with four open ones in a row.
        HealAll();
        var near = host.Tile(follower)!.Value;
        bool FourOpen(CellCoord from, int dx, int dy) => Enumerable.Range(0, 4).All(i => host.JumpStepOpen(follower, new(from.X + i * dx, from.Y + i * dy), new(from.X + (i + 1) * dx, from.Y + (i + 1) * dy)));
        var lanes = from x in Enumerable.Range(-10, 21) from y in Enumerable.Range(-10, 21) orderby Math.Max(Math.Abs(x), Math.Abs(y))
            from way in new[] { (X: 1, Y: 0), (X: -1, Y: 0), (X: 0, Y: 1), (X: 0, Y: -1) }
            let cell = new CellCoord(near.X + x, near.Y + y) where FourOpen(cell, way.X, way.Y) select (Cell: cell, Way: way);
        var pushed = false;
        foreach (var (at, way) in lanes.Take(8).ToArray())
        {
            HealAll();
            if (!world.Group()!.JumpTo(follower, world.Chart.ToChart(new(at.X, at.Y))) || !world.Knockbacks.Start(follower, new(at.X - way.X, at.Y - way.Y))) continue;
            Assert.IsTrue(Frames(world, 600, () => world.Knockbacks.Count == 0), "the push ended");
            if (world.KnockbackEnds[^1].Outcome == KnockbackOutcome.Exhausted) { pushed = true; break; }
        }
        Assert.IsTrue(pushed, "the free companion was pushed four tiles by the knockback");

        // ARC-AI-1622: an NPC without a dialog that the hero leads is a companion and a follower the host runs; it walks up to the hero.
        HealAll();
        var led = world.JoinLedNpc(follower, farthest: true) ?? throw new AssertFailedException("the Crash Site has an NPC without a dialog to lead");
        Assert.IsTrue(world.Map.TryGetRow(led, out var ledRow));
        var hero = world.HeroCell;
        var rowApart = Distance(CellOf(ledRow), hero);
        world.Frames(3);
        Assert.IsTrue(world.Group()?.Companions.Any(c => c.Entity == led && c.Speaker.ScriptId == 0) == true, "the led NPC is a companion of the group");
        host = world.Ai; // the party changed, so the map's host was built again
        Assert.IsTrue(host.RunCompanions.Contains(led) && host.AiLifeTarget(led) is not null, "the host runs it as a follower");
        var before = Distance(host.Tile(led)!.Value, host.Tile(AiSchedulerRules.Pc)!.Value);
        Frames(world, 600, () => Distance(host.Tile(led)!.Value, host.Tile(AiSchedulerRules.Pc)!.Value) <= 4);
        var after = Distance(host.Tile(led)!.Value, host.Tile(AiSchedulerRules.Pc)!.Value);
        // Farther than 30 tiles from the hero (the original's follower catch-up, 0x4AD4D0) it is put on the hero's tile at once; nearer it walks up.
        Assert.IsTrue(after <= 4 || rowApart <= 30 && after < before, $"the led NPC follows the hero: its map cell was {rowApart} tiles away, {before} -> {after}");
        Console.WriteLine($"ai-follower kit={kitNumber} victim={victim.Row.PrototypeNumber} apart={apart} led-apart={rowApart} led={before}->{after}");
    }
}
