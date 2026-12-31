using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-5515: the kept sets of <see cref="AreaObjectTargets"/> and <see cref="AreaCreatedPieces"/> are read again when a property they depend on is written, never for another, and always equal a full reading.
/// Invented rows, no original data.</summary>
[TestClass]
public sealed class AreaObjectStandingStamp5515Tests
{
    private const int Other = 9, Wall = 4052;
    private static readonly SessionMapId Map = new(1);

    private static AreaObjectKey Key(int index, AreaSourceKind kind) => new(new string('a', 64), 1, kind, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, int type, long flags = 0) =>
        new(Key(index, type == 16 ? AreaSourceKind.Mobile : AreaSourceKind.Static), 0, type, 1000, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
            [new AreaFieldValue(18, AreaPresence.Value, AreaValueOrigin.Instance, flags, [], null)], true, true, true);

    private static readonly AreaObjectRecord Door = Row(0, 1), Chest = Row(1, 2), Statue = Row(2, 3), HiddenStatue = Row(3, 3, 0x2), Snare = Row(4, 17), HiddenSnare = Row(5, 17, TrapRules.DontDrawFlag),
        Npc = Row(6, 16), HiddenNpc = Row(7, 16, 0x2);
    private static readonly AreaObjectRecord[] Rows = [Door, Chest, Statue, HiddenStatue, Snare, HiddenSnare, Npc, HiddenNpc];

    private static AreaObjectTargets Targets() => new(Map.RuntimeMap, Rows,
        new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)> { [Door.Key] = (AreaUseScriptHost.EntityId(Door), new(OpenableKind.Portal, LockRules.LockedBit, 7, 0)) }, null);

    private static SessionSummonPrototype? Prototype(int file) => file == Wall ? new(3, 0x4830) : null;

    private static void Write(GameSessionOwner session, AreaObjectRecord row, string property, long? value, int map = 1) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [new(new(map), MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(row), property), value)]).Disposition, property);

    private static void AskAll(AreaObjectTargets targets, GameSessionOwner session)
    {
        targets.Gone(session); targets.Undrawn(session); targets.SceneryOffStates(session); targets.Busted(session);
    }

    // The kept answers against those of targets that never kept any.
    private static void SameAsAFullWalk(AreaObjectTargets kept, GameSessionOwner session, string why)
    {
        var fresh = Targets();
        Assert.IsTrue(kept.Gone(session).SetEquals(fresh.Gone(session)), $"{why}: gone");
        Assert.IsTrue(kept.Gone(session).SetEquals(Rows.Where(row => fresh.IsGone(session, row.Key)).Select(row => row.Key)), $"{why}: gone, asked one by one");
        Assert.IsTrue(kept.Undrawn(session).SetEquals(fresh.Undrawn(session)), $"{why}: undrawn");
        CollectionAssert.AreEquivalent(fresh.SceneryOffStates(session).ToArray(), kept.SceneryOffStates(session).ToArray(), $"{why}: scenery off");
        CollectionAssert.AreEqual(fresh.Busted(session).ToArray(), kept.Busted(session).ToArray(), $"{why}: busted");
    }

    [TestMethod]
    public void Each_property_the_sets_read_changes_them_at_once_and_its_removal_gives_them_back()
    {
        using var session = ConversationSessionFixture.Create();
        var targets = Targets();
        void Moves(AreaObjectRecord row, string property, long value, Func<bool> holds)
        {
            Assert.IsFalse(holds(), $"{property} before");
            Write(session, row, property, value);
            Assert.IsTrue(holds(), $"{property} written");
            Write(session, row, property, null);
            Assert.IsFalse(holds(), $"{property} removed");
        }
        bool Gone(AreaObjectRecord row) => targets.Gone(session).Contains(row.Key) && targets.Undrawn(session).Contains(row.Key);
        foreach (var row in new[] { Door, Chest, Statue, Snare }) Moves(row, GameSessionOwner.ObjectConditionProperty, (long)SessionObjectCondition.Destroyed, () => Gone(row));
        Moves(Statue, GameSessionOwner.ObjectConditionProperty, (long)SessionObjectCondition.Busted, () => targets.Busted(session).Contains(Statue.Key));
        Moves(Statue, AreaUseScriptHost.OffProperty, 1, () => Gone(Statue) && targets.SceneryOffStates(session).GetValueOrDefault(Statue.Key));
        Moves(HiddenStatue, AreaUseScriptHost.OffProperty, 0, () => !Gone(HiddenStatue) && targets.SceneryOffStates(session).ContainsKey(HiddenStatue.Key));
        Moves(Npc, AreaUseScriptHost.OffProperty, 1, () => Gone(Npc));
        Moves(Npc, AreaUseScriptHost.DestroyedProperty, 1, () => Gone(Npc));
        Moves(Npc, AreaCompanionPlacement.MapProperty, Other, () => Gone(Npc));
        Moves(HiddenSnare, GameSessionOwner.TrapStateProperty, 1, () => !targets.Undrawn(session).Contains(HiddenSnare.Key));
        void Off(AreaObjectRecord row, bool on) =>
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, AreaUseScriptHost.EntityId(row), SessionObjectFlagField.Object, AreaUseScriptHost.OffObjectFlagBit, on).Disposition);
        Off(Npc, true);
        Assert.IsTrue(Gone(Npc), "the written off flag");
        Off(Npc, false);
        Assert.IsFalse(Gone(Npc), "the written off flag cleared");
        Assert.IsTrue(Gone(HiddenNpc));
        Off(HiddenNpc, false);
        Assert.IsFalse(Gone(HiddenNpc), "the data's off flag cleared");
    }

    // ARC-INPUT-6271 (R6271-4): only a trap that stands and that nobody spotted is there for the pick without a picture.
    [TestMethod]
    public void An_unspotted_trap_stands_undrawn_until_it_is_spotted_or_gone()
    {
        using var session = ConversationSessionFixture.Create();
        var targets = Targets();
        AreaObjectKey[] Undrawn() => [.. Rows.Select(row => row.Key).Where(key => targets.StandsUndrawn(session, key))];
        CollectionAssert.AreEqual(new[] { HiddenSnare.Key }, Undrawn(), "not the statue and the critter that are off, nor the trap drawn from the start");
        Write(session, HiddenSnare, GameSessionOwner.TrapStateProperty, 1);
        Assert.IsEmpty(Undrawn(), "spotted");
        Write(session, HiddenSnare, GameSessionOwner.TrapStateProperty, null);
        Write(session, HiddenSnare, GameSessionOwner.ObjectConditionProperty, (long)SessionObjectCondition.Destroyed);
        Assert.IsEmpty(Undrawn(), "destroyed");
    }

    [TestMethod]
    public void A_write_of_any_other_property_walks_no_object()
    {
        using var session = ConversationSessionFixture.Create();
        var targets = Targets();
        Write(session, Statue, GameSessionOwner.ObjectConditionProperty, (long)SessionObjectCondition.Destroyed);
        AskAll(targets, session);
        var (gone, undrawn, off, busted, walks) = (targets.Gone(session), targets.Undrawn(session), targets.SceneryOffStates(session), targets.Busted(session), targets.Walks);
        var stamp = session.ObjectStandingStamp;
        foreach (var (row, property) in new[] { (Npc, "use.lf"), (Npc, "scr19.counters"), (Npc, "npc.cell"), (Npc, "npc.faction"), (Door, "object.damage"), (Door, "lock.flags"), (Statue, "use.script"), (Snare, "unrouted") })
            Write(session, row, property, 1);
        foreach (var (field, mask) in new[] { (SessionObjectFlagField.Spell, 0x2), (SessionObjectFlagField.Critter, 0x2), (SessionObjectFlagField.Object, 0x400000) })
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, AreaUseScriptHost.EntityId(Npc), field, mask, true).Disposition);
        Assert.AreEqual(stamp, session.ObjectStandingStamp);
        Assert.AreSame(gone, targets.Gone(session));
        Assert.AreSame(undrawn, targets.Undrawn(session));
        Assert.AreSame(off, targets.SceneryOffStates(session));
        Assert.AreSame(busted, targets.Busted(session));
        Assert.AreEqual(walks, targets.Walks, "nothing was read again");
    }

    [TestMethod]
    [DataRow(1, RuleMode.Steamwoven)]
    [DataRow(2, RuleMode.Original)]
    [DataRow(3, RuleMode.Steamwoven)]
    public void After_a_long_series_of_random_writes_loads_and_map_changes_the_kept_sets_equal_a_full_walk(int seed, RuleMode rules)
    {
        var random = new Random(seed);
        var session = ConversationSessionFixture.Create(1, rules);
        try
        {
            var targets = Targets();
            var pieces = new AreaCreatedPieces();
            var made = new List<string>();
            string[] properties = [.. GameSessionOwner.ObjectStandingProperties, "object.damage", "lock.flags", "npc.cell", "npc.faction", "use.lf", "scr19.counters", "unrouted"];
            for (var step = 0; step < 3000; step++)
            {
                var why = $"seed {seed} step {step}";
                switch (random.Next(20))
                {
                    case < 13:
                        var row = Rows[random.Next(Rows.Length)];
                        var property = properties[random.Next(properties.Length)];
                        var map = random.Next(4) == 0 ? Other : 1;
                        long? value = random.Next(4) == 0 ? null : property == AreaCompanionPlacement.MapProperty ? random.Next(2) == 0 ? Other : 1 : random.Next(4);
                        session.ApplyChanges(session.Version, null, [new(new(map), MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(row), property), value)]);
                        break;
                    case < 16:
                        var npc = random.Next(2) == 0 ? Npc : HiddenNpc;
                        var field = random.Next(3) == 0 ? SessionObjectFlagField.Spell : SessionObjectFlagField.Object;
                        if (random.Next(6) == 0) session.AssignObjectFlag(session.Version, AreaUseScriptHost.EntityId(npc), field, random.Next(4));
                        else session.WriteObjectFlag(session.Version, AreaUseScriptHost.EntityId(npc), field, 1 << random.Next(3), random.Next(2) == 0, random.Next(3) switch { 0 => null, 1 => true, _ => false });
                        break;
                    case 16:
                        if (made.Count < 6 && session.CreateObject(session.Version, SessionCreatedKind.Scenery, Wall, Map, new CellCoord(random.Next(30), random.Next(30)), 0, 0, SessionCreatedObject.SummonedFlag).Object is { } created) made.Add(created.Entity);
                        break;
                    case 17:
                        if (made.Count == 0) break;
                        var piece = made[random.Next(made.Count)];
                        if (random.Next(3) == 0) { session.DestroyCreatedObject(session.Version, piece); made.Remove(piece); }
                        else session.ApplyChanges(session.Version, null, [new(Map, MapChangeKey.ForEntity(piece, GameSessionOwner.ObjectConditionProperty), random.Next(4))]);
                        break;
                    case 18:
                        session.ApplyChanges(session.Version, new ActorPlacement(new(session.QueryActor().Map.RuntimeMap == 1 ? Other : 1), new(random.Next(30), random.Next(30)), session.QueryActor().Facing), []);
                        break;
                    default:
                        if (random.Next(10) != 0) break;
                        var snapshot = session.Capture();
                        var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
                        Assert.IsNotNull(restored.Owner, $"{why}: {restored.Failure}");
                        session.Dispose();
                        session = restored.Owner;
                        break;
                }
                if (random.Next(3) == 0) continue; // several writes may come between two questions
                SameAsAFullWalk(targets, session, why);
                var now = new AreaCreatedPieces();
                Assert.IsTrue(pieces.Cells(session, 1, Prototype).SetEquals(now.Cells(session, 1, Prototype)), $"{why}: created pieces that block");
                CollectionAssert.AreEquivalent(now.Sceneries(session, 1, Prototype).Keys.ToArray(), pieces.Sceneries(session, 1, Prototype).Keys.ToArray(), $"{why}: created sceneries");
            }
        }
        finally { session.Dispose(); }
    }
}
