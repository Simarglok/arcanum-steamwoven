using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5587 (ledger VL2, VL3, VL9; 0x440FF0, 0x440B40, 0x4E3D30): a script's critters in vicinity (focus kinds 8 and 9) hold the critters the session created on the shown map, each once, where the original's sector list
/// has them. Synthetic rows on invented cells; the last test is opt-in (<c>DAT_ROOT</c>) and runs installed scripts by number.
/// </summary>
[TestClass]
public sealed class VicinityCreatedCritter5587Tests
{
    private const int Map = 1, Prototype = 28359, FlagsSlot = 18, NameSlot = 21, Off = 0x2, Critter = 16;

    private static AreaObjectRecord Field(AreaObjectRecord row, int slot, long value) => row with
    {
        EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot != slot), new AreaFieldValue(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null)],
    };

    private static AreaObjectRecord At(int index, int x, int y) => AreaHeartbeatScriptTests.Row(index, Critter, 0) with { WorldX = x, WorldY = y };

    private static AreaObjectRecord RowOf(SessionCreatedObject made) => At(1, made.Cell.X, made.Cell.Y) with { Key = new("created", made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0) };

    private static string Make(GameSessionOwner session, int x, int y, int map = Map) =>
        session.CreateObject(session.Version, SessionCreatedKind.Critter, Prototype, new(map), new(x, y)).Object?.Entity ?? throw new AssertFailedException("not made");

    private static AreaScriptWorld World(GameSessionOwner session, Func<string, AreaObjectRecord?>? row = null) => AreaScriptEmptyWorld.World with { PcCell = () => new CellCoord(66, 63), DropMap = () => new AreaUseScriptHostTests.OpenMap(), Critter = _ => true,
        CreatedRow = row ?? (entity => session.QueryCreatedObject(entity) is { } made ? RowOf(made) : null) };

    private static string[] Around(AreaUseScriptHost host, AreaObjectRecord centre) => [.. host.CrittersInVicinity(new(Map, AreaUseScriptHost.EntityId(centre))).Select(o => o.Code)];

    [TestMethod]
    public void The_created_critters_of_a_sector_are_listed_once_the_newest_first_after_the_hero_and_before_the_maps_own()
    {
        AreaHeartbeatScriptTests.WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            AreaObjectRecord centre = At(2, 62, 62), east = At(7, 66, 62), later = At(8, 67, 62);
            var host = new AreaUseScriptHost(session, Map, [centre, east, later], [], content, World(session));
            string west = Make(session, 61, 62), first = Make(session, 66, 61), second = Make(session, 68, 62);
            CollectionAssert.AreEqual(new[] { west, AreaUseScriptHost.EntityId(centre), host.Pc.Code, second, first, AreaUseScriptHost.EntityId(later), AreaUseScriptHost.EntityId(east) }, Around(host, centre));
            // A created critter is a centre like any other (a generator copy's own heartbeat).
            CollectionAssert.AreEqual(Around(host, centre), host.CrittersInVicinity(new(Map, west)).Select(o => o.Code).ToArray());
        });
    }

    [TestMethod]
    public void A_created_critter_out_of_reach_on_another_map_destroyed_switched_off_or_without_a_row_is_not_listed_and_a_dead_one_is()
    {
        AreaHeartbeatScriptTests.WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var centre = At(2, 62, 62);
            string far = Make(session, 62 + ScrWorld.VicinityReach + 1, 62), away = Make(session, 62, 61, map: 2), gone = Make(session, 62, 61), off = Make(session, 62, 61), rowless = Make(session, 62, 61),
                scriptOff = Make(session, 62, 61), edge = Make(session, 62 - ScrWorld.VicinityReach, 62), dead = Make(session, 60, 61);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, gone).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(dead, new(), default)).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(Map), MapChangeKey.ForEntity(scriptOff, AreaUseScriptHost.OffProperty), 1).Disposition);
            var host = new AreaUseScriptHost(session, Map, [centre], [], content, World(session, entity => entity == rowless || session.QueryCreatedObject(entity) is not { } made ? null : entity == off ? Field(RowOf(made), FlagsSlot, Off) : RowOf(made)));
            var around = Around(host, centre);
            CollectionAssert.AreEqual(new[] { dead, edge }, around.Where(code => code.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal)).ToArray(), string.Join(", ", around) + $" without {far}, {away}, {gone}, {off}, {scriptOff}, {rowless}");
        });
    }

    // A summon that follows the hero has a companion body: the party's list names it, so it is not listed again.
    [TestMethod]
    public void A_created_critter_of_the_party_is_listed_once()
    {
        AreaHeartbeatScriptTests.WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var centre = At(2, 62, 62);
            string summon = Make(session, 61, 62), other = Make(session, 60, 62);
            var world = World(session) with { Companions = () => [new(summon, RowOf(session.QueryCreatedObject(summon)!), Map)] };
            CollectionAssert.AreEqual(new[] { summon, other, AreaUseScriptHost.EntityId(centre) }, Around(new AreaUseScriptHost(session, Map, [centre], [], content, world), centre).Where(code => code != AreaScriptHost.PcCode).ToArray());
        });
    }

    // Three installed heartbeats (VL9) make a creature every hundredth pass while no more than a few of its name stand in vicinity; without the made ones in the list they never stop.
    [TestMethod, TestCategory("RealData")]
    [DataRow(30098, 6676, 8)]
    [DataRow(30128, 6680, 5)]
    [DataRow(30129, 6681, 8)]
    public void An_installed_nest_stops_at_its_number_of_made_creatures(int script, int name, int most)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        var nest = At(2, 62, 62) with { EffectiveFields = [new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Heartbeat, [0, 0, script])], null)] };
        var host = new AreaUseScriptHost(session, Map, [nest], [], content, World(session, entity => session.QueryCreatedObject(entity) is { } made ? Field(RowOf(made), NameSlot, name) : null));
        var counts = new List<int>();
        for (var pass = 1; pass <= 2500; pass++)
        {
            var ran = host.RunHeartbeat(nest, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            if (pass % 500 == 0) counts.Add(session.QueryCreatedObjects(new(Map)).Count);
        }
        Console.WriteLine($"ARC-MAGIC-5587 nest {script}: {string.Join(", ", counts)}");
        Assert.AreEqual(most, counts[^1]);
    }
}
