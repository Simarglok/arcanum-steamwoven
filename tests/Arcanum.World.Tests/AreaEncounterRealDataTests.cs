using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Opt-in check of the installed module's encounter tables (ARC-WORLD-1159, <c>DAT_ROOT</c> = the game folder): the census, selected group identities and live hosting on a synthetic sector.</summary>
[TestClass]
public sealed class AreaEncounterRealDataTests
{
    private static ContentStack Open()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in encounter check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root, "Arcanum");
        return ContentStack.Open(discovery.Plan!).Stack!;
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_module_loads_its_charts_and_tables()
    {
        using var stack = Open();
        var tables = AreaWorldMap.ReadEncounterTables(stack);
        Assert.AreEqual(EncounterTablesStatus.Loaded, tables.Status, tables.Detail);
        // The census of the installed file: the 54 terrain tables and the two special ones, 211 rows of 297 groups in all, 45 rows behind a global flag and one row with a use cap.
        Assert.AreEqual((56, 23, 19, 2), (tables.Tables.Count, tables.Frequency.Count, tables.Power.Count, tables.Override.Count));
        Assert.AreEqual((211, 0, 45, 1, 297), (tables.Tables.Sum(t => t.Count), tables.Tables.Count(t => t.Count == 0), tables.Tables.SelectMany(t => t).Count(r => r.GlobalFlag >= 0),
            tables.Tables.SelectMany(t => t).Count(r => r.TriggerCap >= 0), tables.Tables.SelectMany(t => t).Sum(r => r.Groups.Count)));
    }

    [TestMethod, TestCategory("RealData")]
    public void Dernholm_approach_checks_the_actual_remote_sector_before_the_anchor()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the installed marker controls.");
        var loaded = AreaWorldMap.LoadData(Path.Combine(root, "modules", "Arcanum.dat"));
        var data = loaded.Data ?? throw new AssertFailedException(loaded.Detail);
        Assert.AreEqual(6, data.AreaTownMaps[new(1236, 1650)]);
        Assert.IsFalse(data.AreaTownMaps.ContainsKey(new(1236, 1649)));
        Assert.IsTrue(AreaStartMapAreas.InTownMapSector(data, [], new(79136, 105568)));
        Assert.IsFalse(AreaStartMapAreas.InTownMapSector(data, [], new(79200, 105504)));
    }

    private sealed class Draws(params int[] values) : IEncounterRolls
    {
        private readonly Queue<int> _remaining = new(values);
        public int Roll(int min, int max)
        {
            var value = _remaining.Dequeue();
            Assert.IsTrue(value >= min && value <= max);
            return value;
        }
        public int Left => _remaining.Count;
    }

    private sealed class World(EncounterTables tables) : ISessionEncounterWorld
    {
        public EncounterTables EncounterTables => tables;
        public SessionEncounterSite EncounterSite() => new(new(1), new(new(30, 30), 4, 4, false, false), new(30, 30));
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    [TestMethod, TestCategory("RealData")]
    public void Installed_rows_resolve_before_creation_and_the_ai_hosts_the_survivors()
    {
        using var stack = Open();
        var tables = AreaWorldMap.ReadEncounterTables(stack);
        var files = ContentPrototypes.Open(stack);
        var names = ObjectDescriptionCatalog.Load(stack).Catalog!;
        Assert.AreEqual(PrototypeFileStatus.Found, files.Read(27336).Status, "the wrong raw candidate also exists");
        Check(53600, 92448, 83360, 14, new(1, 1, 87), [1], [28419], ["Black Bear"]);
        Check(53700, 88864, 86816, 23, new(1, 31, 2, 87), [2], [27356], ["Kite Scout"]);
        Check(53700, 88864, 86816, 23, new(1, 40, 2, 77), [2], [27356], ["Kite Scout"]);
        Check(53801, 83872, 96800, 11, new(1, 50, 3, 87), [1, 3], [28419, 28423], ["Black Bear", "Black Bear Cub"]);
        Check(53802, 85088, 93600, 9, new(1, 100, 4, 87), [4], [28339], ["Wolf"]);

        void Check(int line, int x, int y, int hour, Draws draws, int[] sizes, int[] ids, string[] descriptions)
        {
            var roll = EncounterRules.Roll(tables, new(new(x, y), 4, 4, false, false), new(hour, 8, flag => flag == 2626, _ => 0), draws);
            Assert.AreEqual(line, roll.UsedRow);
            Assert.AreEqual(0, draws.Left);
            Assert.IsFalse(roll.West);
            CollectionAssert.AreEqual(sizes, roll.Sizes!.ToArray());
            CollectionAssert.AreEqual(ids, roll.Prototypes!.ToArray());

            // Force the installed basic numbers and rolled sizes through the live event on an open synthetic sector.
            // Three cubs exercise both the first-spot collision and surviving cubs, unlike the one-cub save.
            var groups = tables.Tables[roll.Table].Single(r => r.Line == line).Groups;
            var row = $"10%, First: {groups[0].BasicNumber}, {sizes[0]}";
            if (groups.Count == 2) row += $", Second: {groups[1].BasicNumber}, {sizes[1]}";
            var world = new World(EncounterTables.Parse([(10000, "30, 30, 100, 100%"), (20000, "30, 30, 100, Easy"),
                (30000, $"30, 30, 100, {roll.Table}"), (49999, "0"), (50000 + roll.Table * 100, row)]));
            using var f = AreaAiHostRebindTests.Open();
            var owner = f.Session;
            Assert.AreEqual(GameSessionFailure.None, owner.ProcessEvents(world).Failure);
            Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token,
                EncounterRules.MaxDelayMinutes * EncounterRules.MinuteMs + 1, ClockAdvanceReason.ExplicitWait).Disposition);
            Assert.AreEqual(GameSessionFailure.None, owner.ProcessEvents(world).Failure);
            var notice = owner.TakeEncounterNotices().Single();
            Assert.AreEqual(groups.Count - 1, notice.Lost);
            var expected = ids.SelectMany((id, i) => Enumerable.Repeat(id, sizes[i] - (i == 0 ? 0 : 1))).ToArray();
            CollectionAssert.AreEqual(expected, notice.Made.Select(m => m.Prototype).ToArray());
            var created = new AreaCreatedCritters(owner, files.Read);
            var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
            f.Inventory.Resolver.SetCreated(created.Maps(new(1)));
            Assert.AreEqual(0, created.TakeNewRefusals().Count);
            Assert.AreEqual(expected.Length, host.SyncCreated(created.Npcs(new(1))));
            foreach (var made in notice.Made)
            {
                var record = created.Row(new(1), made.Entity)!;
                var number = (int)record.EffectiveFields.Single(field => field.Slot == 22).Number!.Value;
                var message = names.Find(number).Message!;
                Assert.AreEqual(descriptions[Array.IndexOf(ids, made.Prototype)], System.Text.Encoding.ASCII.GetString(message.Bytes.Span));
            }
        }
    }
}
