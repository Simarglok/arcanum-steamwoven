using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4734 scenario (<c>DAT_ROOT</c>; viewer rules slice S4): the retired windowed smoke stage <c>npc-door</c> (ARC-DEV-209, GT49, ARC-AI-4169), headless over the kit's world on the town sector. An NPC the AI
/// host walks across a closed door it can open pushes the opener goals, the door gets its own opening run and is open when the NPC's step enters its cell; then the same walk across a door locked to the hero.
/// The stage was a known flake (ARC-DEV-4523, cause not found).
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcDoorRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    [TestMethod, TestCategory("RealData")]
    public void An_npc_walks_across_a_closed_door_it_opens_and_across_a_locked_one()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        world.Frames(40);
        var session = world.Session;
        var host = world.Ai;
        var portals = world.Portals;
        var doors = world.Doors;

        var candidates = Crossings(world);
        Assert.IsTrue(candidates.Count > 0, $"a closed openable door with an open step across it among {portals.All.Count} portals");
        var heroCell = world.HeroCell;
        // The NPCs the map data stores off beside the first doors are switched on, as a script's toggle does (ARC-BUG-1503).
        var nearCells = candidates.OrderBy(c => AiExecutorRules.Distance(c.From, heroCell)).Take(6).Select(c => c.From).ToArray();
        if (SwitchOnStoredOffNpcs(world, n => host.Tile(n) is { } at && nearCells.Any(c => AiExecutorRules.Distance(at, c) <= 8)) > 0) { world.Frames(5); host = world.Ai; }
        var npcs = host.Scene.Npcs.Where(n => !host.RunCompanions.Contains(n.Entity) && !host.Gone(n.Entity) && host.Tile(n.Entity) is not null).Select(n => n.Entity).ToArray();

        // One walk of npc across the door; false when the planner went round it or did not start (try the next pair).
        bool Walks(string npc, AreaPortal door, CellCoord to)
        {
            if (host.OrderWalk(npc, to) is not ("started" or "retargeted")) return false;
            var pushed = false; var runSeen = false; var openAtEntry = true; var entered = false;
            for (var frame = 0; frame < 600; frame++)
            {
                world.Frames(1);
                if (host.RunOf(npc) is { } run && run.Frames.Any(f => f.Goal is GoalType.OpenDoor or GoalType.AttemptOpenDoor && f.Target == door.Entity)) pushed = true;
                if (doors.GoalOf(door) is not null) runSeen = true;
                if (!entered && host.Tile(npc) == to) { entered = true; openAtEntry = portals.Frame(session, door) != 0 || doors.GoalOf(door) is not null; }
                if (host.Tile(npc) == to && host.RunOf(npc) is null) break;
            }
            var arrived = host.Tile(npc) == to;
            for (var frame = 0; frame < 200 && portals.Frame(session, door) == 0; frame++) world.Frames(1);
            var doorOpen = portals.Frame(session, door) != 0;
            Console.WriteLine($"npc-door npc={npc} door={door.Entity} pushed={pushed} doorRun={runSeen} entered={entered} openAtEntry={openAtEntry} arrived={arrived} doorOpen={doorOpen}");
            if (!pushed && !entered) return false;
            Assert.IsTrue(pushed, $"{npc} pushed the opener goals at the closed door {door.Entity}");
            Assert.IsTrue(runSeen, $"the door {door.Entity} got its own opening run");
            Assert.IsTrue(arrived, $"{npc} walked on across the door to {to.X},{to.Y}");
            Assert.IsTrue(openAtEntry, $"the door {door.Entity} was open or opening when {npc} stepped across it");
            Assert.IsTrue(doorOpen, $"the door {door.Entity} ended open");
            return true;
        }

        var open = false;
        foreach (var (door, from, to) in candidates.OrderBy(c => AiExecutorRules.Distance(c.From, heroCell)).Take(6))
        {
            foreach (var npc in npcs.OrderBy(n => AiExecutorRules.Distance(host.Tile(n)!.Value, from)).Take(4))
            {
                if (!Settle(world, npc, from)) continue;
                if (portals.Frame(session, door) != 0 || doors.GoalOf(door) is not null) break;
                if (open = Walks(npc, door, to)) break;
            }
            if (open) break;
        }
        Assert.IsTrue(open, "a free NPC crossed one of the first 6 closed doors");

        // ARC-AI-4169 (ledger DN2): a free NPC passes a door that is locked to the hero (not always locked).
        // The town's one such portal is a window, which a calm NPC goes round in Steamwoven (ledger R5777), so the walks are the original's from here.
        world.UseRules(RuleMode.Original);
        var locked = portals.All.Where(p => p.OpenFrame != 0 && !p.UnlockScript && portals.Frame(session, p) == 0 && doors.GoalOf(p) is null
            && portals.Decide(session, p) == AreaPortalUse.Locked && (session.QueryOpenable(portals.Openable(p), p.Baseline).Flags & LockRules.AlwaysLockedBit) == 0)
            .OrderBy(p => AiExecutorRules.Distance(new((int)p.Cell.X, (int)p.Cell.Y), heroCell)).Take(8).ToArray();
        foreach (var door in locked)
        {
            var at = new CellCoord(checked((int)door.Cell.X), checked((int)door.Cell.Y));
            foreach (var npc in npcs.Where(n => host.Tile(n) is not null).OrderBy(n => AiExecutorRules.Distance(host.Tile(n)!.Value, at)).Take(4))
            {
                var pairs = (from dx in Enumerable.Range(-2, 5) from dy in Enumerable.Range(-2, 5) from direction in Enum.GetValues<NeighborDirection>()
                             let near = new CellCoord(at.X + dx, at.Y + dy)
                             let far = RoutePlanner.Neighbor(near, direction)
                             where host.ClosedDoorBetween(npc, near, far) == door.Entity
                             select (Near: near, Far: far)).ToArray();
                foreach (var (near, far) in pairs.Take(3))
                {
                    if (!Settle(world, npc, near)) continue;
                    if (portals.Frame(session, door) != 0 || doors.GoalOf(door) is not null) break;
                    if (Walks(npc, door, far)) return;
                }
            }
        }
        Assert.Fail($"no free NPC crossed any of {locked.Length} locked doors");
    }

    /// <summary>Ledger R5882-4: an NPC turned to stone with its walk's first step across a closed door: the door stays closed in Steamwoven and opens in Original; the NPC stands still and its walk ends in both.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_stoned_npc_at_a_closed_door_opens_it_in_Original_only()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        world.Frames(40);
        var session = world.Session;
        var heroCell = world.HeroCell;
        var candidates = Crossings(world).OrderBy(c => AiExecutorRules.Distance(c.From, heroCell)).Take(6).ToArray();
        if (SwitchOnStoredOffNpcs(world, n => world.Ai.Tile(n) is { } at && candidates.Any(c => AiExecutorRules.Distance(at, c.From) <= 8)) > 0) world.Frames(5);
        var host = world.Ai;
        var npcs = host.Scene.Npcs.Where(n => !host.RunCompanions.Contains(n.Entity) && !host.Gone(n.Entity) && host.Tile(n.Entity) is not null).Select(n => n.Entity).ToArray();
        void Stone(string npc, bool on) => Assert.AreEqual(GameSessionDisposition.Changed,
            session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag, on).Disposition);
        bool Closed(AreaPortal door) => world.Portals.Frame(session, door) == 0 && world.Doors.GoalOf(door) is null;

        foreach (var (door, from, to) in candidates)
            foreach (var npc in npcs.OrderBy(n => AiExecutorRules.Distance(host.Tile(n)!.Value, from)).Take(4).ToArray())
            {
                if (!Settle(world, npc, from) || !Closed(door)) continue;
                foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
                {
                    world.UseRules(mode);
                    Assert.IsTrue(host.OrderWalk(npc, to) is "started" or "retargeted", $"{mode}: the walk starts");
                    Stone(npc, true);
                    var opened = false;
                    for (var frame = 0; frame < 200; frame++) { world.Frames(1); opened |= !Closed(door); }
                    Console.WriteLine($"held-door mode={mode} npc={npc} door={door.Entity} opened={opened} at={host.Tile(npc)} trace={host.TraceOf(npc)?.Step}");
                    Assert.AreEqual(mode == RuleMode.Original, opened, $"{mode}: {door.Entity}");
                    Assert.AreEqual(from, host.Tile(npc), $"{mode}: no step was taken");
                    Assert.IsNull(host.RunOf(npc), $"{mode}: the walk ended");
                    Stone(npc, false);
                }
                return;
            }
        Assert.Fail("no free NPC reached one of the first 6 closed doors");
    }

    /// <summary>Ledger R6808: an NPC's step across both shut leaves of a double door of the town uses one of them; the other stays shut in Original and opens in Steamwoven.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void An_npc_uses_one_leaf_of_a_double_door(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.UseRules(mode);
        world.StartAi();
        world.Frames(40);
        var (session, portals, doors) = (world.Session, world.Portals, world.Doors);
        var steps = ((AreaGridSession)world.Hero.Session!).Snapshot;
        // The steps whose doors are two shut ones the walker may open.
        AreaPortal[] Leaves(CellCoord from, CellCoord to) => [.. portals.CrossedClosed(session, steps.Assess(steps.Request(new(from.X, from.Y), new(to.X, to.Y),
            GridReplay.MapDirection(RoutePlanner.Toward(from, to))), portals.Passages(session, "oid:x")), open: true)];
        var candidates = Crossings(world).Where(c => Leaves(c.From, c.To).Length == 2).OrderBy(c => AiExecutorRules.Distance(c.From, world.HeroCell)).ToArray();
        Console.WriteLine($"double-door steps={candidates.Length} doors={candidates.Select(c => c.Door.Entity).Distinct().Count()}");
        Assert.IsTrue(candidates.Length > 0, "the town has a double door a step crosses whole");
        if (SwitchOnStoredOffNpcs(world, n => world.Ai.Tile(n) is { } at && candidates.Take(12).Any(c => AiExecutorRules.Distance(at, c.From) <= 8)) > 0) world.Frames(5);
        var host = world.Ai;
        var npcs = host.Scene.Npcs.Where(n => !host.RunCompanions.Contains(n.Entity) && !host.Gone(n.Entity) && host.Tile(n.Entity) is not null).Select(n => n.Entity).ToArray();
        var uses = new List<(string Opener, string Door)>();
        var script = doors.OpenerScript;
        doors.OpenerScript = (opener, door) => { uses.Add((opener, door.Entity)); return script?.Invoke(opener, door) == true; };
        foreach (var (_, from, to) in candidates.Take(12))
            foreach (var npc in npcs.OrderBy(n => AiExecutorRules.Distance(host.Tile(n)!.Value, from)).Take(3))
            {
                // The townsman is stood before the door: his own ways seldom lead to such a step.
                if (host.RunOf(npc) is not null || !host.JumpTo(npc, host.Tile(npc)!.Value, from) || Leaves(from, to) is not { Length: 2 } leaves || leaves.Any(l => doors.GoalOf(l) is not null)) continue;
                uses.Clear();
                var order = host.OrderWalk(npc, to);
                if (order is not ("started" or "retargeted")) { Console.WriteLine($"double-door npc={npc} order={order}"); continue; }
                var opened = new HashSet<string>();
                for (var frame = 0; frame < 300 && !(host.Tile(npc) == to && host.RunOf(npc) is null); frame++)
                {
                    world.Frames(1);
                    foreach (var leaf in leaves) if (portals.Frame(session, leaf) != 0 || doors.GoalOf(leaf) is not null) opened.Add(leaf.Entity);
                }
                var used = uses.Where(u => u.Opener == npc).Select(u => u.Door).ToArray();
                Console.WriteLine($"double-door mode={mode} npc={npc} from={from} to={to} uses={used.Length} opened={opened.Count}");
                if (host.Tile(npc) != to || uses.Count != used.Length) continue;
                CollectionAssert.AreEqual(new[] { leaves[0].Entity }, used, "one use, of the first leaf");
                Assert.AreEqual(mode == RuleMode.Original ? 1 : 2, opened.Count, "the leaves that moved");
                return;
            }
        Assert.Fail("no NPC crossed one of the first 12 double door steps");
    }

    // The closed doors the hero may open, each with the steps that cross it.
    private static List<(AreaPortal Door, CellCoord From, CellCoord To)> Crossings(QuestWorld world)
    {
        var (session, host, portals, doors) = (world.Session, world.Ai, world.Portals, world.Doors);
        var candidates = new List<(AreaPortal Door, CellCoord From, CellCoord To)>();
        foreach (var door in portals.All.Where(p => p.OpenFrame != 0 && !p.UnlockScript && portals.Frame(session, p) == 0 && portals.Decide(session, p) == AreaPortalUse.Opened && doors.GoalOf(p) is null))
            for (var dx = -2; dx <= 2; dx++)
                for (var dy = -2; dy <= 2; dy++)
                {
                    var from = new CellCoord(checked((int)door.Cell.X) + dx, checked((int)door.Cell.Y) + dy);
                    foreach (var direction in Enum.GetValues<NeighborDirection>())
                    {
                        var to = RoutePlanner.Neighbor(from, direction);
                        if (host.ClosedDoorBetween(from, to) == door.Entity) candidates.Add((door, from, to));
                    }
                }
        return candidates;
    }

    private static bool Settle(QuestWorld world, string npc, CellCoord to)
    {
        if (world.Ai.OrderWalk(npc, to) is not ("started" or "retargeted")) return false;
        for (var frame = 0; frame < 1500; frame++)
        {
            world.Frames(1);
            if (world.Ai.Tile(npc) == to && world.Ai.RunOf(npc) is null) return true;
        }
        return false;
    }

    // The smokes' set-up: switches on the NPCs of the AI host the map data stores off (object flag 0x2), as a script's toggle state does.
    private static int SwitchOnStoredOffNpcs(QuestWorld world, Func<string, bool> pick)
    {
        var host = world.Ai; var session = world.Session; var switched = 0;
        var stored = world.Area.Snapshot.Objects.Where(r => r.Type == 16 && r.EffectiveFields.FirstOrDefault(f => f.Slot == 18) is { Presence: AreaPresence.Value, Number: { } flags } && (flags & 0x2) != 0)
            .Select(AreaUseScriptHost.EntityId).ToHashSet();
        foreach (var npc in host.Scene.Npcs.Where(n => stored.Contains(n.Entity) && host.Gone(n.Entity) && pick(n.Entity)).Select(n => n.Entity).ToArray())
            if (session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Object, 0x2, false, dataHas: true).Disposition == GameSessionDisposition.Changed) switched++;
        return switched;
    }
}
