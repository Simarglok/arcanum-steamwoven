using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4733 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the retired windowed smoke stage <c>npc-object</c> (ARC-AI-1757), headless over the kit's world on the town sector. A free NPC is put
/// into COMBAT_FOCUS on a scenery or container of the shown map by that object's attack event (0x4A9650, as a trap's shooter does), with the real map rows, the cast map's object facts and the session's object attack; no invented
/// rows. The pair is the scenery or container with the fewest hit points 2..9 cells from an NPC the hero can stand 4..6 cells from with a clear line of fire. The NPC walks to the object and damages it; the fight goes on until the
/// object is busted (else a script's damage deals the rest, printed), and the NPC drops the focus the break made invalid and has no attack goal on it left.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcObjectRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    private static CellCoord CellOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    [TestMethod, TestCategory("RealData")]
    public void An_npc_focused_on_an_object_damages_it_until_it_breaks_and_drops_the_focus()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.UseSpells();
        world.StartAi();
        var session = world.Session;
        var host = world.Ai;
        var map = new SessionMapId(world.MapNumber);
        var targets = world.ObjectTargetsNow()!;
        bool Trapped(AreaObjectRecord row) => world.Use.IsTrap(row) == true;

        var npcs = session.QueryMapInventory(map)!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Held: world.Map.TryGetRow(h.Entity, out var row), Row: row!))
            .Where(c => c.Held && c.Row is { Scope: AreaScope.Core, WorldX: not null, WorldY: not null })
            .Select(c => (c.Entity, c.Row, Life: world.Combat.Build(session, world.MapNumber, c.Entity).Combat?.Target))
            .Where(c => c.Life is { } life && session.QueryLife(life).View is { Status.IsDead: false })
            .Select(c => (c.Entity, c.Row, Cell: CellOf(c.Row), Life: c.Life!)).ToArray();
        var objects = world.Area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => (Row: row, Target: targets.Target(session, row.Key, Trapped), Cast: world.SpellCastMap.IdOf(row.Key)))
            .Where(c => c.Cast is not null && c.Target is { Refusal: null, Object: { } o } && c.Target.Kind is DamageableObjectKind.Scenery or DamageableObjectKind.Container
                && !o.Baseline.Invulnerable && !o.Baseline.Busted && !o.Baseline.JunkPile && host.Scene.ObjectFacts!(c.Cast!) is { Busted: false, Destroyed: false, Off: false, Invulnerable: false })
            .Select(c => (c.Row, Target: c.Target!, Cast: c.Cast!, State: session.QueryObject(c.Target!.Object!), Cell: CellOf(c.Row))).Where(c => c.State.HitPoints > 0).ToArray();
        var pairs = npcs.SelectMany(n => objects.Select(o => (Npc: n, Object: o, Distance: Distance(n.Cell, o.Cell)))).Where(p => p.Distance is >= 2 and <= 9)
            .OrderBy(p => p.Object.State.HitPoints).ThenBy(p => p.Distance).ThenBy(p => p.Npc.Entity, StringComparer.Ordinal).ThenBy(p => p.Object.Cast, StringComparer.Ordinal).Take(40).ToArray();
        Assert.IsTrue(pairs.Length > 0, $"a free NPC and a scenery or container 2..9 cells apart (NPCs {npcs.Length}, objects {objects.Length})");

        var chosen = -1;
        for (var i = 0; i < pairs.Length && chosen < 0; i++)
            foreach (var start in Starts(pairs[i].Npc.Cell))
            {
                if (!world.Chart.Contains(world.Chart.ToChart(new(start.X, start.Y))) || !world.Actions.Place(start)) continue;
                world.Frames(1);
                if (world.LineOfFireNow() is not { } lines) continue;
                var trace = LineOfFireRules.Trace(world.HeroCell, 0, 0, pairs[i].Npc.Cell, lines, session.Rules.Combat);
                if (trace.LineFailed || trace.Cost >= LineOfFireRules.ClearShotCover) continue;
                chosen = i;
                break;
            }
        Assert.IsTrue(chosen >= 0, $"an NPC and object whose NPC the hero can stand 4..6 cells from and see ({pairs.Length} pairs)");

        var npc = pairs[chosen].Npc; var obj = pairs[chosen].Object;
        Assert.IsNotNull(session.QueryAiTick(npc.Entity), "the NPC has its AI tick");
        session.Heal(session.Version, npc.Life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
        Assert.AreEqual(DangerState.None, session.QueryDanger(npc.Entity).State, "the NPC starts calm");
        var objectTarget = obj.Target.Object!;
        var before = session.QueryObject(objectTarget);
        var heroHp = session.QueryHeroLife()!.Status.HitPoints;

        string Trace() => $"event={host.TraceOf(npc.Entity)?.Event} perform={host.TraceOf(npc.Entity)?.Perform} step={host.TraceOf(npc.Entity)?.Step} hit={host.TraceOf(npc.Entity)?.Hit} object={host.TraceOf(obj.Cast)?.Event}";
        bool InFocus() => session.QueryDanger(npc.Entity) is { State: DangerState.CombatFocus, Focus.Entity: { } focus } && focus == obj.Cast;
        host.SpellAttacked(obj.Cast, npc.Entity);
        Assert.IsTrue(InFocus(), $"the attack event of the object {obj.Cast} gave the NPC {npc.Entity} COMBAT_FOCUS on it: {session.QueryDanger(npc.Entity).State}/{session.QueryDanger(npc.Entity).Focus} {Trace()}");
        Assert.IsTrue(!host.Gone(obj.Cast) && !host.DeadCritter(obj.Cast), "the host reads the object as standing, never as a dead critter");

        bool Struck() => world.NpcObjectStrikes.Any(s => s.Shooter == npc.Entity && s.Struck == obj.Target.Entity && s.Damage is > 0);
        var frames = 0;
        for (; frames < 2400 && !Struck(); frames++) world.Frames(1);
        Assert.IsTrue(Struck(), $"the NPC damaged the object within {frames} frames ({before.Damage}/{before.HitPoints}->{session.QueryObject(objectTarget).Damage}): {Trace()} danger={session.QueryDanger(npc.Entity).State}");

        bool Busted() => session.QueryObject(objectTarget).Condition != SessionObjectCondition.Whole || session.QueryObject(objectTarget).HitPoints <= 0 || targets.IsBusted(session, obj.Row.Key, Trapped) || host.Gone(obj.Cast);
        var bustFrames = 0; var forced = false;
        for (; bustFrames < 6000 && !Busted() && InFocus(); bustFrames++) world.Frames(1);
        if (!Busted() && InFocus())
        {
            forced = true;
            world.SpellCaster.ApplyScriptDamage(obj.Cast, Math.Max(session.QueryObject(objectTarget).HitPoints, 1) + 1, 0, true);
        }
        Assert.IsTrue(Busted(), $"the object is busted after the fight (damage {session.QueryObject(objectTarget).Damage}, condition {session.QueryObject(objectTarget).Condition}): {Trace()}");

        // The break makes the focus invalid: the danger update drops it within the NPC's next tick.
        var dropFrames = 0;
        for (; dropFrames < 400 && InFocus(); dropFrames++) world.Frames(1);
        var danger = session.QueryDanger(npc.Entity);
        Console.WriteLine($"npc-object npc={npc.Row.PrototypeNumber} object={obj.Row.PrototypeNumber} kind={obj.Target.Kind} distance={pairs[chosen].Distance} frames={frames} forced={forced} bustFrames={bustFrames} dropFrames={dropFrames} danger={danger.State}");
        Assert.IsFalse(InFocus(), $"the NPC dropped the focus on the busted object: {danger.State}/{danger.Focus} {Trace()}");
        Assert.IsFalse(host.RunsOf(npc.Entity).Any(run => run.Frames.Any(frame => frame.Target == obj.Cast)), "the NPC is no longer on an attack goal on the busted object: " + Trace());
        Assert.IsTrue(session.QueryHeroLife()!.Status.HitPoints >= heroHp, "the hero was not struck by the NPC's fight with the object");
    }

    // The cells 4..6 from the NPC the hero may stand on, the nearest ring first.
    private static IEnumerable<CellCoord> Starts(CellCoord at) =>
        from far in new[] { 4, 5, 6 }
        from dx in new[] { 0, 1, -1 }
        from dy in new[] { 0, 1, -1 }
        where dx != 0 || dy != 0
        select new CellCoord(at.X + dx * far, at.Y + dy * far);
}
