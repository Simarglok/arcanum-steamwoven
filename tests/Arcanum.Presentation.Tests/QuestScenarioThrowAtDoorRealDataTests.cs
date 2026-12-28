using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Shot = Arcanum.Presentation.Tests.QuestScenarioHeroShotRealDataTests;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-COMBAT-6465 scenario (<c>DAT_ROOT</c>; ledger R6465-1 to R6465-5): the hero throws the kit weapon from the game cursor at closed doors of the town, pressed on the door and pressed on its tile. A pressed door is hit without a roll and the
/// weapon lies on its tile; a press on the tile hits the door only when the line of fire crosses the door's own edge, else it rolls as a throw at the tile.
/// </summary>
[TestClass]
public sealed class QuestScenarioThrowAtDoorRealDataTests
{
    private const int Doors = 4;

    [TestMethod, TestCategory("RealData")]
    public void A_throw_at_a_closed_door_hits_it_without_a_roll_and_lands_on_its_tile()
    {
        if (Shot.Open(lendBow: false) is not { } scene) return;
        var world = scene.World;
        var session = world.Session;
        world.LentMissileArt = Shot.MissileArt;
        var item = session.QueryEquipment().Worn.Single(w => w.Slot == EquipmentSlot.Weapon).Entity!;
        var (pressedThrows, crossed, behind) = (0, 0, 0);
        foreach (var door in world.Portals.All.Where(p => p.OpenFrame != 0 && world.Portals.Frame(session, p) == 0).Take(40))
        {
            if (pressedThrows >= Doors && crossed > 0 && behind > 0) break;
            var at = new CellCoord(checked((int)door.Cell.X), checked((int)door.Cell.Y));
            foreach (var from in new CellCoord[] { new(at.X + 3, at.Y), new(at.X - 3, at.Y), new(at.X, at.Y + 3), new(at.X, at.Y - 3) })
            {
                if (world.LineOfFireNow() is not { } lines || !lines.Contains(from) || !world.Actions.Place(from)) continue;
                world.Frames(1);
                var blocker = LineOfFireRules.Trace(world.HeroCell, 0, 0, at, lines, session.Rules.Combat).Blocker;
                if (blocker is not null && blocker.Key != door.Key) continue;
                foreach (var pressed in new[] { true, false })
                {
                    Shot.Heal(scene);
                    world.Flights.Ends.Clear(); world.Flights.ThrownLandings.Clear();
                    var before = world.HeroThrows.Count;
                    Assert.IsTrue(world.ThrowItem(item, at, pressed: pressed ? door.Key : null), "the press starts the throw");
                    for (var frames = 0; frames < 4000 && world.HeroThrows.Count == before; frames++) world.Frames(1);
                    var thrown = world.HeroThrows[^1];
                    for (var frames = 0; frames < 1500 && world.ProjectilesInFlight > 0; frames++) world.Frames(1);
                    var resolution = thrown.Result!.Attack!.Resolution!;
                    var where = $"door {door.Entity} at {at} from {from} pressed={pressed} blocker={blocker is not null}";
                    var strikes = pressed || blocker is not null;
                    Assert.AreEqual((strikes, strikes), (thrown.Thing is not null, resolution.AttackCheck is null), where);
                    if (strikes)
                    {
                        Assert.IsTrue(thrown.Hit, where);
                        // The town's guards shoot at a hero who damages doors: only the throw's own flight counts.
                        var end = world.Flights.Ends.Single(e => e.Shot == thrown.Result.Shots.Single());
                        Assert.AreEqual((ProjectileStrikeKind.Target, door.Entity), (end.Strike, end.Struck), where);
                        Assert.AreEqual(at, session.QueryPlacedItems().Single(p => p.Entity == item).Cell, where);
                    }
                    if (pressed) pressedThrows++; else if (blocker is not null) crossed++; else behind++;
                    Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition, where);
                    world.Actions.Runs.LoseAll("TEST_STUN_CUT");
                }
            }
        }
        Console.WriteLine($"throw-at-door pressed={pressedThrows} crossed={crossed} behind={behind}");
        Assert.IsTrue(pressedThrows >= Doors && crossed > 0 && behind > 0, $"pressed={pressedThrows} crossed={crossed} behind={behind}");
    }

    // R6465-7: an NPC's goal holds a tile only, so the object on its line of fire is the one it hits, always without a roll.
    [TestMethod, TestCategory("RealData")]
    public void An_npcs_dagger_hits_what_stands_on_its_line_without_a_roll()
    {
        if (Shot.Open(lendBow: false) is not { } scene) return;
        var world = scene.World;
        var (session, flights) = (world.Session, world.Flights);
        var dagger = new AreaPrototypeItems(world.Stack).Fields(6072)!;
        var (thrown, struck) = (0, 0);
        foreach (var thrower in QuestScenarioNpcThrowRealDataTests.Throwers(world))
        {
            if (struck >= 3) break;
            if (world.Ai.Tile(thrower.Entity) is not { } at) continue;
            foreach (var tile in QuestScenarioNpcThrowRealDataTests.Starts(at))
            {
                if (world.LineOfFireNow() is not { } lines || !lines.Contains(tile) || QuestScenarioNpcThrowRealDataTests.LineObject(world, at, tile) is not { } thing) continue;
                world.Combat.LendItemFieldsForSmoke(thrower.Dagger, dagger);
                flights.NpcThrowLaunches.Clear(); flights.Ends.Clear(); flights.ThrownLandings.Clear();
                Assert.IsTrue(world.Ai.ThrowItem(thrower.Entity, thrower.Dagger, tile), world.Ai.TraceOf(thrower.Entity)?.Throw);
                var launch = flights.NpcThrowLaunches.Single();
                for (var frames = 0; frames < 1500 && world.ProjectilesInFlight > 0; frames++) world.Frames(1);
                world.Combat.LendItemFieldsForSmoke(thrower.Dagger, null);
                thrown++;
                Assert.IsTrue(launch.Hit && launch.To == tile, $"{thing.Key.Kind}:{thing.Key.SourceIndex} type={thing.Type} from {at} to {tile}");
                var end = flights.Ends.Single(e => e.Shot.Id == launch.Shot);
                if (end.Strike == ProjectileStrikeKind.Target)
                {
                    struck++;
                    Assert.IsNotNull(end.Struck);
                    Assert.AreEqual(Shot.At(thing), session.QueryMapInventory(new(world.MapNumber))!.Ground.Single(g => g.Item.Entity == thrower.Dagger).Cell, "it lies on the object's tile");
                }
                break;
            }
        }
        Assert.IsTrue(struck > 0, $"thrown={thrown} struck={struck}");
        Console.WriteLine($"npc-throw-at-object thrown={thrown} struck={struck}");
    }
}
