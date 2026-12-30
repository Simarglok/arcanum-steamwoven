using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// Issue #6245 (ledger R6245-3, R6245-4): the hero's throw at an item on the ground names it wherever it came from, on the cell it lies on. Invented rows and prototypes.
public sealed partial class AreaTrapsTests
{
    private static AreaProjectileFlights ThrowsAt(GameSessionOwner session, AreaSpellCastMap casts, params AreaObjectRecord[] rows)
    {
        var program = DispatchProxy.Create<IProjectileLive, AreaHeroThrowThingTests.ThingLive>();
        var live = (AreaHeroThrowThingTests.ThingLive)(object)program;
        (live.Session, live.Casts, live.Rows) = (session, casts, rows);
        live.Objects = new(1, rows, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        return new(program);
    }

    [TestMethod]
    public void A_throw_names_a_made_item_on_the_ground_but_none_in_a_pile_or_held()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (_, _, map, _) = Ground(session, content, null, Shown(session));
            var sword = MakeAt(session, Sword);
            var key = map.LyingTarget(sword)!.Row.Key;
            var flights = ThrowsAt(session, map);
            var cell = new CellCoord(9, 9);
            var named = flights.HeroThrowThing(session, cell, cell, key);
            Assert.AreEqual((AreaHeroBlockerKind.Object, sword), (named?.Kind, named?.Object?.Entity));
            Assert.AreEqual((DamageableObjectKind.Item, sword), (named!.Object!.Kind, named.Thrown.Item!.Entity));
            Assert.AreEqual((9L, 9L), (named.Row.WorldX, named.Row.WorldY));
            Assert.AreEqual(sword, flights.RowEntity(named.Row), "a save names it");
            // The view draws it under a key of its own.
            var drawn = new AreaObjectKey("placed", 1, AreaSourceKind.Mobile, null, 0, 0, "drawn", 0);
            Assert.IsNull(flights.HeroThrowThing(session, cell, cell, drawn));
            map.DrawnEntityOfKey = asked => asked == drawn ? sword : null;
            Assert.AreEqual(sword, flights.HeroThrowThing(session, cell, cell, drawn)?.Object?.Entity);

            // Held it is none; dropped on a tile with another one, both lie in a junk pile (JP1).
            var other = MakeAt(session, Sword);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = new(1), Cell = cell }).Disposition);
            foreach (var item in new[] { sword, other }) Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition);
            Assert.IsNull(flights.HeroThrowThing(session, cell, cell, key), "held");
            Assert.IsNull(flights.HeroThrowThing(session, cell, cell, drawn), "held");
            foreach (var item in new[] { sword, other }) Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, item, new(Sword, false, [])).Disposition);
            CollectionAssert.IsSubsetOf(new[] { sword, other }, session.QueryJunkPiles().Single().Items.Select(item => item.Entity).ToArray());
            Assert.IsNull(flights.HeroThrowThing(session, cell, cell, key), "in a pile");
            Assert.IsNull(flights.HeroThrowThing(session, cell, cell, drawn), "in a pile");
        });
    }

    [TestMethod]
    public void A_throw_names_an_item_of_the_map_dropped_again_and_one_of_another_map_where_they_lie()
    {
        WithContent(content =>
        {
            foreach (var home in new[] { 1, 2 })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var row = AreaSpellCastItemDamageTests.Item(1, 0, 3, 3) is var item ? item with { Key = item.Key with { RuntimeMap = home } } : null!;
                var id = AreaUseScriptHost.EntityId(row);
                var seed = new SessionMapInventorySeed([], [new SessionSeedItem(id, new SessionItemFacts(Device, 5, 0, -1, null, []), new CellCoord(3, 3))]);
                Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(home), seed).Failure);
                var own = new AreaInventoryMap(home, seed, new Dictionary<string, AreaObjectRecord>(StringComparer.Ordinal) { [id] = row });
                var (_, _, map, _) = Ground(session, content, null, home == 1 ? [own] : [Shown(session), own]);
                var flights = ThrowsAt(session, map, home == 1 ? [row] : []);
                map.DrawnEntityOfKey = asked => asked == row.Key ? id : null;
                void Stand(int on, int x) => Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = new(on), Cell = new(x, 4) }).Disposition);
                Stand(home, 3);
                Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, id, _ => SessionInsertVerdict.Accepted).Disposition);
                var cell = new CellCoord(7, 4);
                Assert.IsNull(flights.HeroThrowThing(session, cell, cell, row.Key), "held");
                Stand(1, 7);
                Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, id, new(Device, false, [])).Disposition);
                var lies = session.QueryPlacedItems().Single(placed => placed.Entity == id).Cell;
                Assert.AreNotEqual(new CellCoord(3, 3), lies);

                var named = flights.HeroThrowThing(session, lies, lies, row.Key);
                Assert.AreEqual(id, named?.Object?.Entity, $"home {home}");
                Assert.AreEqual(((long?)lies.X, (long?)lies.Y), (named!.Row.WorldX, named.Row.WorldY), "where it lies, not where the data laid it");
                Assert.AreEqual(((long?)lies.X, (long?)lies.Y), flights.PressedRow(session, row.Key) is { } pressed ? (pressed.WorldX, pressed.WorldY) : (null, null));
            }
        });
    }
}
