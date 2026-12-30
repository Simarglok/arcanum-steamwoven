using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Shot = Arcanum.Presentation.Tests.QuestScenarioHeroShotRealDataTests;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-COMBAT-6245 scenario (<c>DAT_ROOT</c>; ledger R6245-3): the hero throws the kit weapon from the game cursor at an item on the ground that a script made, that came from the starting kit and that the map laid and the hero dropped
/// elsewhere. Each is struck without a roll on the tile it lies on, and damaged; the item can still be picked up.
/// </summary>
[TestClass]
public sealed class QuestScenarioThrowAtItemRealDataTests
{
    private const int MadePrototype = 15100;

    [TestMethod, TestCategory("RealData")]
    public void A_throw_at_an_item_on_the_ground_strikes_it_whoever_laid_it_there()
    {
        if (Shot.Open(spells: true, lendBow: false) is not { } scene) return;
        var world = scene.World;
        var session = world.Session;
        world.LentMissileArt = Shot.MissileArt;
        session.AttachItemWeights(world.Schematics.WeightOf);
        var weapon = session.QueryEquipment().Worn.Single(w => w.Slot == EquipmentSlot.Weapon).Entity!;
        var stand = world.HeroCell;
        var told = new List<string>();

        string Made(CellCoord at) => session.CreateGroundItem(session.Version, world.Schematics.Kind(MadePrototype)!.Value, new(world.MapNumber), at, world.DropMap(), DropOwner.PcSide).Item ?? throw new AssertFailedException("made");
        string Dropped(string item, CellCoord at)
        {
            Assert.IsTrue(world.Actions.Place(at)); world.Frames(1);
            var drop = session.DropHeroItem(session.Version, item, world.Inventory.GridMoveItem(session, item, null) ?? new(session.QueryHeroKit().Single(k => k.Entity == item).Kind, false, []));
            Assert.AreEqual(GameSessionDisposition.Changed, drop.Disposition, $"{item} {drop.Failure}");
            return item;
        }
        string OfTheMap(CellCoord at)
        {
            var item = world.MapInventory()!.Ground.First(g => session.QueryJunkPiles().All(p => p.Items.All(i => i.Entity != g.Item.Entity)) && world.SpellCastMap.LyingTarget(g.Item.Entity)?.Item is { Invulnerable: false }).Item.Entity;
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition);
            return Dropped(item, at);
        }
        // The hero's own weapon lies there then, and a made one is thrown.
        string OfTheKit(CellCoord at)
        {
            var kit = weapon;
            weapon = Made(stand);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, weapon, _ => SessionInsertVerdict.Accepted).Disposition);
            return Dropped(kit, at);
        }

        foreach (var (name, lay) in new (string, Func<CellCoord, string>)[] { ("made", Made), ("map", OfTheMap), ("kit", OfTheKit) })
        {
            // A clear tile some steps away with nothing on it.
            var lines = world.LineOfFireNow()!;
            var tile = Enumerable.Range(0, 81).Select(i => new CellCoord(stand.X + i % 9 - 4, stand.Y + i / 9 - 4))
                .First(c => ProjectileRules.Distance(stand, c) is >= 2 and <= 4 && lines.Contains(c) && LineOfFireRules.Trace(stand, 0, 0, c, lines, session.Rules.Combat).Blocker is null
                    && world.Steps.Terrain(new(c.X, c.Y))?.Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open && world.MapInventory()!.Ground.All(g => g.Cell != c) && world.Actions.Place(c));
            var item = lay(tile);
            var at = session.QueryMapInventory(new(world.MapNumber))!.Ground.Single(g => g.Item.Entity == item).Cell;
            var target = world.SpellCastMap.LyingTarget(item)!;
            Assert.IsTrue(world.Actions.Place(stand)); world.Frames(1);
            var baseline = target.Item!.Baseline;
            for (var tries = 0; ; tries++)
            {
                Shot.Heal(scene);
                world.Flights.Ends.Clear();
                var before = world.HeroThrows.Count;
                Assert.IsTrue(world.ThrowItem(weapon, at, pressed: target.Row.Key), name);
                for (var frames = 0; frames < 4000 && world.HeroThrows.Count == before; frames++) world.Frames(1);
                var thrown = world.HeroThrows[^1];
                Shot.Fly(world, 1500);
                Assert.AreEqual(item, thrown.Thing?.Object?.Entity, $"{name}: the throw is launched at the item");
                Assert.IsNull(thrown.Result!.Attack!.Resolution!.AttackCheck, $"{name}: no roll");
                var end = world.Flights.Ends.Single(e => e.Shot == thrown.Result.Shots.Single());
                Assert.AreEqual((ProjectileStrikeKind.Target, item), (end.Strike, end.Struck), name);
                Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, weapon, _ => SessionInsertVerdict.Accepted).Disposition, name);
                world.Actions.Runs.LoseAll("TEST_STUN_CUT");
                var state = session.QueryItemCondition(item, baseline);
                if (state is { Damage: > 0 } or { Broken: true }) { told.Add($"{name}:{item} at {at} damage={state.Value.Damage} broken={state.Value.Broken} throws={tries + 1}"); break; }
                Assert.IsTrue(tries < 5, $"{name}: unhurt after {tries + 1} throws");
            }
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition, $"{name}: it can be picked up");
        }
        Console.WriteLine(string.Join("\n", told));
    }

    /// <summary>What becomes of the item while the weapon flies at it: taken or laid elsewhere it is not hurt; a flight saved and loaded strikes it as the live one.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow("taken")]
    [DataRow("moved")]
    [DataRow("saved")]
    public void An_item_changed_while_the_weapon_flies_at_it(string change)
    {
        if (Shot.Open(spells: true, lendBow: false) is not { } scene) return;
        var world = scene.World;
        var session = world.Session;
        world.LentMissileArt = Shot.MissileArt;
        session.AttachItemWeights(world.Schematics.WeightOf);
        var weapon = session.QueryEquipment().Worn.Single(w => w.Slot == EquipmentSlot.Weapon).Entity!;
        var hero = world.HeroCell;
        var lines = world.LineOfFireNow()!;
        var tile = Enumerable.Range(0, 169).Select(i => new CellCoord(hero.X + i % 13 - 6, hero.Y + i / 13 - 6))
            .First(c => ProjectileRules.Distance(hero, c) is >= 4 and <= 6 && lines.Contains(c) && LineOfFireRules.Trace(hero, 0, 0, c, lines, session.Rules.Combat).Blocker is null
                && world.Steps.Terrain(new(c.X, c.Y))?.Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open && world.MapInventory()!.Ground.All(g => g.Cell != c));
        var item = session.CreateGroundItem(session.Version, world.Schematics.Kind(MadePrototype)!.Value, new(world.MapNumber), tile, world.DropMap(), DropOwner.PcSide).Item!;
        var target = world.SpellCastMap.LyingTarget(item)!;
        var baseline = target.Item!.Baseline;
        var at = new CellCoord(checked((int)target.Row.WorldX!.Value), checked((int)target.Row.WorldY!.Value));
        Assert.IsTrue(world.ThrowItem(weapon, at, pressed: target.Row.Key));
        for (var frames = 0; frames < 4000 && world.HeroThrows.Count == 0; frames++) world.Frames(1);
        Assert.AreEqual(item, world.HeroThrows.Single().Thing?.Object?.Entity);
        world.Flights.Ends.Clear();
        Assert.AreEqual(1, world.ProjectilesInFlight, "it still flies");
        int Damage() => world.Session.QueryItemCondition(item, baseline)?.Damage ?? 0;
        if (change != "saved")
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition);
            if (change == "moved") Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, item, world.Inventory.GridMoveItem(session, item, null)!).Disposition);
            Shot.Fly(world, 1500);
            Assert.AreEqual((0, 0), (world.ProjectilesInFlight, Damage()), "nothing lies where the weapon lands");
            Assert.IsTrue(session.QueryPlacedItems().Any(p => p.Entity == weapon), "the weapon lies on the ground");
            return;
        }
        var directory = Directory.CreateTempSubdirectory("quest-throw-").FullName;
        try
        {
            var slot = world.QuickSave(directory);
            Shot.Fly(world, 1500);
            var (live, hurt) = (world.Flights.Ends.Single(), Damage());
            Assert.AreEqual((ProjectileStrikeKind.Target, item), (live.Strike, live.Struck));
            Assert.IsTrue(hurt > 0);
            world.Load(slot);
            world.StartAi();
            Assert.AreEqual(0, Damage(), "the save is from before the strike");
            for (var frames = 0; frames < 1500 && (world.Flights.Ends.Count == 0 || world.ProjectilesInFlight > 0); frames++) world.Frames(1);
            var restored = world.Flights.Ends.Single();
            Assert.AreEqual((live.Strike, live.Struck, hurt), (restored.Strike, restored.Struck, Damage()), "the restored throw strikes the item");
        }
        finally { Directory.Delete(directory, true); }
    }
}
