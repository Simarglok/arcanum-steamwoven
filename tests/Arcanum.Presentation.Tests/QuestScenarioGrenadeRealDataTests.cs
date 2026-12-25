using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4754 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the windowed smoke stage <c>grenade</c> (ARC-DEV-249, B14, smoke plan SM12), now headless in the quest kit's
/// world on "crash site cave", which lays grenades on the ground. The hero takes a map grenade whose spell carries the attacks-a-location trigger (0x800000) and throws it through the throw goal 37 at
/// the tile of a living NPC that has another living NPC within two cells; the viewer's flight and cast host run the item's end event. The event starts the item's spell, the spell reaches one of the two
/// NPCs and the grenade is gone. Where the grenade lands is the flight's and is not judged.
/// </summary>
[TestClass]
public sealed class QuestScenarioGrenadeRealDataTests
{
    private const string Map = "crash site cave";

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private static CellCoord At(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    // ARC-MAGIC-5723: "npc": the hero hands the grenade to the first NPC, which throws it at the tile the hero stood on.
    [TestMethod, TestCategory("RealData")]
    [DataRow("hero")]
    [DataRow("npc")]
    public void A_thrown_grenade_explodes_where_it_lands_and_is_gone(string by)
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, QuestWorld.MapStart(root, Map));
        world.UseSpells();
        world.StartAi();
        var session = world.Session;
        var runtime = world.MapNumber;
        var records = world.SpellRecords;

        // The grenades: item rows of the map (on the ground or in a holder) whose spells carry the trigger; one whose spell has a damage is taken before a summoning one.
        var inventory = world.Inventory.Map(runtime);
        Assert.IsNotNull(inventory, "the map's inventory");
        var found = new List<(AreaObjectRecord Row, string Entity, int Spell)>();
        foreach (var row in world.Area.Snapshot.Objects.Where(row => row.Type == 14 && row.Scope == AreaScope.Core))
            if (inventory.TryGetEntity(row.Key, out var entity) && CombatFieldReader.Read(row).Fields is { Item: { } item })
                foreach (var candidate in item.Spells.Where(s => s >= 0 && s < records.Length && records[s] is { } r && (r.Data.ItemTriggers & 0x800000) != 0).Take(1))
                    found.Add((row, entity, candidate));
        Assert.IsTrue(found.Count > 0, "a grenade item row with the trigger on the map");
        var (grenadeRow, grenade, spellNumber) = found
            .OrderByDescending(f => records[f.Spell]!.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.Damage && c.Damage!.Maximum > 0))
            .ThenBy(f => f.Entity, StringComparer.Ordinal).First();

        // The pair: a living NPC with combat values and another within two cells of it.
        var npcs = world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => world.Combat.Target(session, runtime, row.Key))
            .Where(t => t is { Dead: false, Follower: false, Build.Combat: not null } && session.QueryLife(t.Build.Combat!.Target).View?.Status.IsDead != true)
            .Select(t => t!).OrderBy(t => t.Entity, StringComparer.Ordinal).ToArray();
        var pair = npcs.SelectMany(a => npcs.Where(b => b.Entity != a.Entity && Distance(At(a.Row), At(b.Row)) <= 2).Take(1).Select(b => (A: a, B: b))).FirstOrDefault();
        Assert.IsNotNull(pair.A, $"two living NPCs within two cells of each other among {npcs.Length}");
        var aAt = At(pair.A.Row);

        // A cell three to six cells from the first NPC with a clear line, that the hero can stand on.
        CellCoord? stand = null;
        for (var d = 3; d <= 6 && stand is null; d++)
            for (var dy = -d; dy <= d && stand is null; dy++)
                for (var dx = -d; dx <= d && stand is null; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
                    var cell = new CellCoord(aAt.X + dx, aAt.Y + dy);
                    if (world.LineOfFireNow() is { } line && line.Contains(cell) && !LineOfFireRules.Trace(cell, 0, 0, aAt, line, session.Rules.Combat).LineFailed && world.Actions.Place(cell)) stand = cell;
                }
        Assert.IsNotNull(stand, "a clear throwing cell three to six cells from the first NPC");
        session.Heal(session.Version, pair.A.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        session.Heal(session.Version, pair.B.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });

        // Into the pack and thrown at the first NPC's tile.
        var holder = session.QueryMapInventory(new(runtime))!.Holders.FirstOrDefault(h => h.Items.Any(i => i.Entity == grenade))?.Entity;
        var taken = holder is null ? world.Inventory.PickUp(session, grenade) : world.Inventory.Loot(session, holder, grenade);
        Assert.IsTrue(AreaInventoryHost.Moved(taken) && session.QueryPcInventory().Any(i => i.Entity == grenade), $"the hero picked the grenade up ({taken.Disposition} {taken.Failure})");
        var logStart = world.SpellCaster.Log.Count;
        if (by == "npc")
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.GiveItemToNpc(session.Version, pair.A.Entity, grenade, _ => SessionInsertVerdict.Accepted).Disposition, "the NPC was handed the grenade");
            Assert.IsTrue(world.Ai.ThrowItem(pair.A.Entity, grenade, stand.Value), world.Ai.TraceOf(pair.A.Entity)?.Throw);
            Assert.IsFalse(session.QueryHolderItems(pair.A.Entity)!.Any(i => i.Entity == grenade), "it left the NPC's list");
            Assert.IsTrue(world.Flights.NpcThrowLaunches.Any(l => l.Item == grenade && l.InFlight), "it flies");
        }
        else
        {
            Assert.IsTrue(world.ThrowItem(grenade, aAt), "the throw started");
            for (var frames = 0; frames < 1500 && world.HeroThrows.Count == 0; frames++) world.Frames(1);
            Assert.IsTrue(world.HeroThrows.Count == 1 && world.HeroThrows[0].Result is { Disposition: GameSessionDisposition.Changed }, "the grenade was thrown");
        }
        for (var frames = 0; frames < 1500 && world.ProjectilesInFlight > 0; frames++) world.Frames(1);
        Assert.AreEqual(0, world.ProjectilesInFlight, "the flight ended");
        // The item's event starts the spell as a run, which the frames play out.
        for (var frames = 0; frames < 400 && world.SpellCaster.Log.Count == logStart; frames++) world.Frames(1);
        world.Frames(200);

        var events = world.Flights.ShotEndItemEvents;
        Assert.IsTrue(events.Any(e => e.Item == grenade && e.Started > 0), $"the grenade's item event started a spell run (events {events.Count}, started {string.Join(",", events.Select(e => e.Started))})");
        var log = world.SpellCaster.Log.Skip(logStart).ToArray();
        var hurt = log.Where(e => e.Kind is SpellCastEventKind.Damaged or SpellCastEventKind.Resisted && e.Object is not null && e.Object != SessionSpellCaster.Hero).Select(e => e.Object!).Distinct().ToArray();
        if (by == "hero") Assert.IsTrue(hurt.Contains(pair.A.Entity) || hurt.Contains(pair.B.Entity), $"the grenade's spell reaches one of the two NPCs near the aimed tile (hit {hurt.Length}; log {string.Join(",", log.Select(e => e.Kind))})");
        Assert.IsTrue(!session.QueryPlacedItems().Any(p => p.Entity == grenade) && !session.QueryPcInventory().Any(i => i.Entity == grenade) && session.IsItemDestroyed(grenade),
            "the grenade is gone after the explosion");
        Console.WriteLine($"grenade item={grenadeRow.PrototypeNumber} spell={spellNumber} stood={stand.Value.X},{stand.Value.Y} aimed={aAt.X},{aAt.Y} hurt={hurt.Length}");
    }
}
