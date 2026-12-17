using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4552 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the windowed smoke stage <c>creature-item</c> (ARC-MAGIC-042, ledger TI4–TI6), now headless in the quest kit's world on the
/// town sector. The hero picks up one of the creature items and throws it through the throw goal 37, the projectile flight and the item's script of the viewer's own classes: the pet thrown at a tile of its own
/// becomes a critter that follows the hero and walks back to it, and the aggressor thrown at an NPC's tile becomes a critter that raises the attack event on the NPC. What stays out: the drawn flight and body.
/// </summary>
[TestClass]
public sealed class QuestScenarioCreatureItemRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int PetPrototype = 15086, AggressorPrototype = 15136, PetScript = 1022, AggressorScript = 29017;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    private static int Distance(CellCoord a, CellCoord b) => (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    [TestMethod, TestCategory("RealData")]
    public void A_thrown_creature_item_becomes_a_following_pet_or_an_attacker()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        var session = world.Session;
        var runtime = world.MapNumber;
        var items = new AreaPrototypeItems(world.Stack);
        AreaPrototypeItem Find(int basic, int script) => new[] { items.ScriptItem(basic), items.Item(basic) }.FirstOrDefault(i => i is not null && i.Scripts.Any(s => s.Point == ScrPoint.Hit && s.Script == script))
            ?? throw new AssertFailedException($"the item prototype {basic} with the creature script {script}");
        var pet = Find(PetPrototype, PetScript);
        var aggressor = Find(AggressorPrototype, AggressorScript);

        // A living NPC with combat values and a cell three to six cells from it the hero can be placed on with a clear line.
        var npcs = world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => world.Combat.Target(session, runtime, row.Key))
            .Where(t => t is { Dead: false, Follower: false, Build.Combat: not null } && session.QueryLife(t.Build.Combat!.Target).View?.Status.IsDead != true)
            .Select(t => t!).OrderBy(t => t.Entity, StringComparer.Ordinal).ToArray();
        CellCoord? stand = null;
        AreaCombatTarget? victim = null;
        CellCoord victimAt = default;
        foreach (var candidate in npcs)
        {
            var at = world.Ai.Tile(candidate.Entity) ?? new CellCoord(checked((int)candidate.Row.WorldX!.Value), checked((int)candidate.Row.WorldY!.Value));
            foreach (var hero in QuestScenarioNpcThrowRealDataTests.Starts(at).Where(c => Distance(c, at) >= 3))
            {
                if (world.LineOfFireNow() is not { } line || !line.Contains(hero) || LineOfFireRules.Trace(hero, 0, 0, at, line, session.Rules.Combat).LineFailed || !world.Actions.Place(hero)) continue;
                (stand, victim, victimAt) = (hero, candidate, at);
                break;
            }
            if (stand is not null) break;
        }
        Assert.IsTrue(stand is not null, $"a living NPC with a clear throwing cell among {npcs.Length}");
        var standAt = stand!.Value;
        var npc = victim!;
        session.Heal(session.Version, npc.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        world.Frames(3);

        // One throw: the item made on the hero's feet, into the pack, thrown at the tile; the flight and the script's run are played out.
        (string Item, AreaThrownItemRun Run) Throw(AreaPrototypeItem prototype, CellCoord tile, string label, ulong? seed = null)
        {
            var created = session.CreateGroundItem(session.Version, prototype.Kind, new SessionMapId(runtime), session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide);
            Assert.IsTrue(created.Disposition == GameSessionDisposition.Changed && created.Item is not null, $"{label}: the item was created ({created.Disposition} {created.Failure})");
            var item = created.Item!;
            var taken = world.Inventory.PickUp(session, item);
            Assert.IsTrue(AreaInventoryHost.Moved(taken) && session.QueryPlacedItems().All(placed => placed.Entity != item), $"{label}: the hero picked the item up ({taken.Disposition} {taken.Failure})");
            var thrown = world.HeroThrows.Count;
            var runs = world.ThrownItemRuns.Count;
            Assert.IsTrue(world.ThrowItem(item, tile, seed), $"{label}: the throw started");
            for (var frames = 0; frames < 1500 && world.HeroThrows.Count == thrown; frames++) world.Frames(1);
            Assert.IsTrue(world.HeroThrows.Count > thrown && world.HeroThrows[^1].Result is { Disposition: GameSessionDisposition.Changed }, $"{label}: the item was thrown");
            for (var frames = 0; frames < 1500 && world.ProjectilesInFlight > 0; frames++) world.Frames(1);
            Assert.AreEqual(0, world.ProjectilesInFlight, $"{label}: the flight ended");
            var run = world.ThrownItemRuns.Skip(runs).LastOrDefault(r => r.Item == item);
            Assert.IsNotNull(run, $"{label}: the landing ran the item's script");
            return (item, run);
        }

        // The pet: thrown at a tile of its own (no creature there), so its flight ends at its destination (the hit point, ARC-COMBAT-1223; the range end runs the miss point). The seed makes the roll hit (ARC-COMBAT-2435).
        var petTile = new CellCoord(standAt.X + Math.Sign(victimAt.X - standAt.X) * 2, standAt.Y + Math.Sign(victimAt.Y - standAt.Y) * 2);
        var (petItem, petRun) = Throw(pet, petTile, "pet", 727);
        Assert.AreEqual(ScrPoint.Hit, petRun.Point, "pet: the destination's landing runs the hit point");
        Assert.IsTrue(petRun.Outcome == AreaThrownItemOutcome.Applied && petRun.Critter is not null, $"pet: the script ran and made a critter ({petRun.Outcome}: {petRun.Detail})");
        var petCritter = petRun.Critter!;
        Assert.IsTrue(petRun.Followed && session.QueryCompanion(petCritter).LedByPc, "pet: the critter follows the hero");
        Assert.IsTrue(!session.QueryPlacedItems().Any(p => p.Entity == petItem) && !session.QueryPcInventory().Any(i => i.Entity == petItem), "pet: the item is gone");
        Assert.IsTrue(session.QueryCreatedObject(petCritter) is { Kind: SessionCreatedKind.Critter } made && made.Prototype == 28460 + AreaPrototypeItems.PrototypeOffset, "pet: the script's prototype (28460 + 20)");
        var petCell = session.QueryCreatedObject(petCritter)!.Cell;
        Assert.IsTrue(world.CreationNotices.Any(n => n.Entity == petCritter && n.Cell.X == petCell.X && n.Cell.Y == petCell.Y), "pet: the creation queued its location notification on its own cell");
        world.Frames(1);
        Assert.IsTrue(world.Ai.Scene.Npcs.All(n => n.Entity != petCritter) && world.Ai.RunCompanions.Contains(petCritter), "pet: the AI host runs it as a follower, not as an NPC");
        var companion = world.Group()?.Companions.FirstOrDefault(c => c.Entity == petCritter);
        Assert.IsTrue(companion is { Template.Created: true }, "pet: the created critter is a companion with a body template of its own");

        // Stood eight to ten cells from the hero (the follow goal starts beyond four), the pet walks back to it.
        var heroCell = world.HeroCell;
        CellCoord? far = null;
        for (var d = 8; d <= 10 && far is null; d++)
            for (var dy = -d; dy <= d && far is null; dy++)
                for (var dx = -d; dx <= d && far is null; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
                    var candidate = new CellCoord(heroCell.X + dx, heroCell.Y + dy);
                    // The hero stands there for the asking (the cell is one the map admits), then goes back.
                    if (!world.Actions.Place(candidate)) continue;
                    far = candidate;
                    Assert.IsTrue(world.Actions.Place(heroCell), "the hero goes back");
                }
        Assert.IsNotNull(far, "a cell eight to ten cells from the hero to stand the pet on");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [AreaCompanionPlacement.Edit(companion.Template, new SessionMapId(runtime), far.Value, NeighborDirection.XPlus)]).Disposition);
        world.RebindCompanions();
        Assert.AreEqual(far.Value, world.CellOf(petCritter), "pet: it stands on the recorded cell");
        world.Frames(800);
        Assert.IsFalse(world.TileNoticePending(petCritter), "pet: the creation notice was taken by the frame");
        var petCompanion = world.Group()!.Companions.First(c => c.Entity == petCritter);
        var walked = world.CellOf(petCritter)!.Value;
        Assert.IsTrue(Distance(walked, world.HeroCell) <= 6, $"pet: the pet stands near the hero after the follow ({walked.X},{walked.Y} hero {world.HeroCell.X},{world.HeroCell.Y}, {petCompanion.LastUpdate.Action})");

        // The aggressor: thrown at the NPC's tile; its critter raises the attack event on the NPC next to it.
        var npcNow = world.Ai.Tile(npc.Entity) ?? victimAt;
        // The same seed: a miss scattered onto the thrower's own tile pops at once and runs no item event (GT53).
        var (_, attackRun) = Throw(aggressor, npcNow, "aggressor", 727);
        Assert.IsTrue(attackRun.Outcome == AreaThrownItemOutcome.Applied && attackRun.Critter is not null, $"aggressor: the script ran and made a critter ({attackRun.Outcome}: {attackRun.Detail})");
        var attacker = attackRun.Critter!;
        Assert.IsTrue(!attackRun.Followed && !session.QueryCompanion(attacker).LedByPc, "aggressor: the critter does not follow");
        Assert.IsTrue(attackRun.Attacks.Any(a => a.Victim == npc.Entity) && attackRun.Attacks.All(a => a.Attacker == attacker), "aggressor: the critter raised the attack event on the NPC next to it");
        Assert.AreEqual(27391 + AreaPrototypeItems.PrototypeOffset, session.QueryCreatedObject(attacker)?.Prototype, "aggressor: the script's prototype (27391 + 20)");
        Assert.IsTrue(world.CreationNotices.Any(n => n.Entity == attacker), "aggressor: the creation queued its location notification");
        Console.WriteLine($"creature-item pet={petCritter} aggressor={attacker} attacks={attackRun.Attacks.Count}");
    }
}
