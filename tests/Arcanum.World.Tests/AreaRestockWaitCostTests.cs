using System.Diagnostics;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What the restock events that wait for another window of the main map cost while the hero travels and plays (ARC-WORLD-6231): each is asked once, then held without a firing or a log line.</summary>
[TestClass]
public sealed class AreaRestockWaitCostTests
{
    private const int JourneyHours = 240, PlayFrames = 3_600, FrameMs = 16;
    private const uint GeneratedOnce = RestockRules.GeneratedOnceFlag;

    private sealed record Cost(int Firings, int MostInOneFrame, double JourneyMs, double WorstStepMs, double PlayMs, double WindowMs, int Pending);

    // A window that lists none of the holders; ten days on the world map in one-hour steps, then a minute of ordinary play at 60 frames a second.
    private static Cost Measure(IReadOnlyList<string> holders)
    {
        using var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1).Owner!;
        var inventory = new AreaInventoryHost([new AreaInventoryMap(1, new([], []) { Window = true }, new Dictionary<string, Arcanum.Data.Area.AreaObjectRecord>())]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        foreach (var holder in holders)
            Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRestock(session.Version, holder, true).Disposition);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var restock = new AreaRestockHost(session, inventory, null, new Screen());
        var step = new FrameStep(session, new AreaEventWorld(() => combat, () => null, restock: () => restock));
        long host = 1_000;
        int firings = 0, most = 0;
        double worst = 0;
        void Frame()
        {
            var fired = step.Run(host += FrameMs).Restocks.Count;
            firings += fired;
            most = Math.Max(most, fired);
        }
        Frame();
        var journey = Stopwatch.StartNew();
        for (var hour = 0; hour < JourneyHours; hour++)
        {
            var started = journey.Elapsed.TotalMilliseconds;
            Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, 3_600_000).Disposition);
            Frame();
            worst = Math.Max(worst, journey.Elapsed.TotalMilliseconds - started);
        }
        var travelled = journey.Elapsed.TotalMilliseconds;
        var play = Stopwatch.StartNew();
        for (var frame = 0; frame < PlayFrames; frame++) Frame();
        var played = play.Elapsed.TotalMilliseconds;
        // Another window that lists none of them: every event is looked up once more, and none fires.
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new([], []) { Window = true }).Failure);
        play.Restart();
        Frame();
        return new(firings, most, travelled, worst, played, play.Elapsed.TotalMilliseconds, session.QueryRestocks().Count);
    }

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => 1;
        public AreaPixelRect? GameWindow => new(0, 0, 800, 600);
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(Arcanum.Data.Area.AreaObjectKey key) => null;
    }

    [TestMethod]
    public void A_waiting_event_is_asked_once_in_a_journey_of_ten_days_and_not_in_play()
    {
        var cost = Measure(["chest:1", "chest:2", "smith:1"]);
        Assert.AreEqual((3, 3), (cost.Firings, cost.Pending));
    }

    /// <summary>Opt-in (DAT_ROOT = the game folder): with every holder of the main map that a trade or loot window can schedule: a source of its own, and no container that is generated once (it has none after its first open, RK12).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_holder_of_the_main_map_waits_at_the_cost_of_one_line_each()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        int containers = 0, once = 0, npcs = 0;
        var holders = new List<string>();
        foreach (var item in catalog.ReadMobiles(catalog.Find("arcanum1-024-fixed")!).Objects)
        {
            long Number(int slot) => item.Fields.TryGetValue(slot, out var own) && own is { Presence: WorldFieldPresence.Value, Number: { } value } ? value
                : item.PrototypeNumber is { } number && catalog.ReadPrototype(number).Prototype is { } prototype && prototype.Fields.TryGetValue(slot, out var field)
                    && field is { Presence: WorldFieldPresence.Value, Number: { } given } ? given : 0;
            // The source is slot 41 of a container and 57 of an NPC; the container flags are slot 36.
            if (item.Type is not (2 or 16) || Number(item.Type == 2 ? 41 : 57) == 0) continue;
            if (item.Type == 2 && (Number(36) & GeneratedOnce) != 0) { once++; continue; }
            if (item.Type == 2) containers++; else npcs++;
            holders.Add("oid:" + item.OwnIdSha256);
        }
        Measure(["chest:1"]);
        var none = Measure([]);
        var all = Measure(holders);
        Console.WriteLine($"restock holders: containers={containers} (generated once, never waiting: {once}) npcs={npcs} total={holders.Count}");
        foreach (var (name, cost) in new[] { ("no event", none), ("all waiting", all) })
            Console.WriteLine($"{name}: firings={cost.Firings} mostInOneFrame={cost.MostInOneFrame} journey={cost.JourneyMs:F1} ms worstStep={cost.WorstStepMs:F2} ms play of {PlayFrames} frames={cost.PlayMs:F1} ms first frame of another window={cost.WindowMs:F2} ms");
        Assert.AreEqual((114, 96), (containers, npcs), "the census changed: update docs/world/barter-runtime.md");
        Assert.AreEqual((holders.Count, holders.Count), (all.Firings, all.Pending));
    }
}
