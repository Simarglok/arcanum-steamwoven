using Arcanum.Simulation.Items;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4456 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules S1c): the game-state halves of the retired windowed smoke stages <c>inv-carry</c> (ARC-DEV-305: the hero's items and worn slots
/// across a window move, a quick save and load and a map change and back, and the window's list of them) and <c>take-return</c> (ARC-WORLD-3122: a taken ground item or looted holder item stays hidden and no pickup
/// target across the same moves), headless over the kit's world: the host's decisions (<see cref="AreaInventoryHost"/>: <c>Hidden</c>, <c>Target</c>, <c>View</c>, <c>Wearable</c>, <c>UseFacts</c>) are the viewer's own.
/// What stays in the windowed stubs: the window's drawing, the use icon opening the reading window, the pixels. Ids, counts and the window's own text only; the text is compared, not printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioInventoryRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly CellCoord CrashSite = new(92958, 82592), TownArea = new(90226, 84176);
    // The written item of the report's save (prototype 14083): a note taken from the holder of the Crash Site that lists it (ARC-DEV-336, B51, B32).
    private const string ReportNote = "oid:385e7e885ab0ea9f85b35e3fb2b0fef166e70562766f5d163d7aa1ddcd72cc7a";

    private static bool Admitted(SessionInventoryItem item) => item.Facts.Kind.Type is not (SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing or SessionItemType.Ammo);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    // The multiset of (prototype, units, place) of everything the hero holds.
    private static string[] Held(GameSessionOwner session)
    {
        var worn = session.QueryEquipment().Worn.ToDictionary(item => item.Entity, item => item.Slot);
        return session.QueryHeroKit().Select(item => (item.Entity, item.Kind)).Concat(session.QueryPcInventory().Select(item => (item.Entity, item.Kind)))
            .Concat(session.QueryMadeItems().Select(item => (item.Entity, item.Kind)))
            .Select(item => $"{item.Kind.Prototype}|{session.QueryAmmo(item.Entity)?.Units ?? 1}|{(worn.TryGetValue(item.Entity, out var at) ? "worn:" + at : "bag")}")
            .OrderBy(line => line, StringComparer.Ordinal).ToArray();
    }

    [TestMethod, TestCategory("RealData")]
    public void The_heros_items_and_worn_slots_are_unchanged_across_a_window_move_a_save_and_a_map_change()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        var session = world.Session;
        var mapId = new SessionMapId(world.MapNumber);
        // Step 1a: what a dead body holds, taken one item at a time through the host (at most six, as the Take all button does).
        var body = world.MapInventory()!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && h.Dead && h.Items.Any(Admitted)).OrderBy(h => h.Entity, StringComparer.Ordinal).FirstOrDefault();
        Assert.IsNotNull(body, "the Crash Site holds a dead body with an item to take");
        var taken = body.Items.Where(Admitted).Take(6).Where(item => AreaInventoryHost.Moved(world.Inventory.Loot(session, body.Entity, item.Entity))).ToArray();
        Assert.IsTrue(taken.Length > 0, $"an item of {body.Entity} was taken");
        // The report's note, taken from the holder that lists it; its use facts and reading are checked after every step.
        var noteSource = world.MapInventory()!.Holders.SelectMany(h => h.Items.Where(i => i.Entity == ReportNote && i.Facts.Kind.Type == SessionItemType.Written).Select(i => (Holder: h, Item: i))).FirstOrDefault();
        Assert.IsNotNull(noteSource.Item, "the Crash Site lists the report's note");
        Assert.IsTrue(AreaInventoryHost.Moved(world.Inventory.Loot(session, noteSource.Holder.Entity, ReportNote)), "the report's note was taken");
        // Step 1b: a made item with wear facts (B36): a copy of a wearable kind the map holds, laid down next to the hero and picked up again.
        var kind = world.MapInventory()!.Holders.SelectMany(h => h.Items).Concat(world.MapInventory()!.Ground.Select(g => g.Item))
            .Where(item => world.Inventory.HolderItemWearable(session, item.Entity, item.Facts.Kind) is not null && item.Facts.Kind.Type is not SessionItemType.Ammo).Select(item => item.Facts.Kind).First();
        var created = session.CreateGroundItem(session.Version, kind, mapId, session.QueryActor().Cell, world.DropMap(), DropOwner.PcSide);
        Assert.IsTrue(created.Disposition == GameSessionDisposition.Changed && created.Item is { } made && made.StartsWith("made:", StringComparison.Ordinal), $"the made item was created: {created.Disposition} {created.Failure}");
        var madeEntity = created.Item!;
        var pick = world.Inventory.PickUp(session, madeEntity);
        Assert.IsTrue(AreaInventoryHost.Moved(pick), $"the made item was picked up: {pick.Failure}");
        Assert.IsTrue(session.QueryMadeItems().Any(item => item.Entity == madeEntity), "the picked-up item is in the hero's made list");
        // Step 1c: worn through the window's own step (the wear check, the insert check, the item's scripts; the triggers are the cast host's and not here).
        var wearable = world.Inventory.Wearable(session, madeEntity, null);
        Assert.IsNotNull(wearable, "the made item has wear facts (B36)");
        var slot = AreaInventoryHost.WearSlots(wearable)[0];
        var worn = session.Equip(session.Version, madeEntity, slot, wearable, (_, _) => true, world.Inventory.InsertCheck, world.Inventory.ItemScripts(session));
        Assert.AreNotEqual(GameSessionDisposition.Rejected, worn.Disposition, $"the made item was worn as {slot}: {worn.Failure} {worn.Refusal}");
        Assert.IsTrue(session.QueryEquipment().Worn.Any(item => item.Entity == madeEntity && item.Slot == slot), "the made item is worn");

        var baseline = Held(session);
        var wornBaseline = session.QueryEquipment().Worn.Count;
        Assert.IsTrue(baseline.Length >= 2 && baseline.Any(line => line.EndsWith("|bag", StringComparison.Ordinal)) && baseline.Any(line => line.Contains("|worn:", StringComparison.Ordinal)), $"the hero holds worn and bag items: {baseline.Length}");

        string[]? baselineTexts = null;
        void Check(QuestWorld at, string when)
        {
            var now = at.Session;
            var held = Held(now);
            Assert.IsTrue(held.SequenceEqual(baseline), $"the held items changed {when}: {string.Join(", ", baseline.Except(held))} lost, {string.Join(", ", held.Except(baseline))} new");
            Assert.AreEqual(wornBaseline, now.QueryEquipment().Worn.Count, $"the worn slots changed {when}");
            // The window lists every held item with the same text as before.
            var view = at.Inventory.View(now, null, at.MapNumber);
            var listed = view.Pc.Select(line => line.Entity).ToHashSet(StringComparer.Ordinal);
            var entities = now.QueryHeroKit().Select(item => item.Entity).Concat(now.QueryPcInventory().Select(item => item.Entity)).Concat(now.QueryMadeItems().Select(item => item.Entity)).ToArray();
            Assert.IsTrue(entities.All(listed.Contains), $"every held item is listed {when}: {string.Join(", ", entities.Where(entity => !listed.Contains(entity)))}");
            var texts = view.Pc.Where(line => entities.Contains(line.Entity, StringComparer.Ordinal)).Select(line => line.Text).OrderBy(t => t, StringComparer.Ordinal).ToArray();
            baselineTexts ??= texts;
            Assert.IsTrue(texts.SequenceEqual(baselineTexts), $"the window's text of the held items changed {when}: {string.Join(" / ", baselineTexts.Except(texts))} lost, {string.Join(" / ", texts.Except(baselineTexts))} new");
            Assert.IsTrue(now.QueryMadeItems().Any(item => item.Entity == madeEntity), $"the made item is still held {when}");
            Assert.IsNotNull(at.Inventory.Wearable(now, madeEntity, null), $"the made item has wear facts {when}");
            // The note's use facts read (a written item with the use box) and the note is still held.
            Assert.IsTrue(now.QueryPcInventory().Any(item => item.Entity == ReportNote), $"the note is still held {when}");
            var facts = at.Inventory.UseFacts(now, ReportNote, null);
            Assert.IsTrue(facts is { CanUseBox: true, Type: AreaItemUseFacts.WrittenType }, $"the note's use facts read {when}: {(facts is null ? "none" : $"type {facts.Type} flags 0x{facts.ItemFlags:X}")}");
        }
        Check(world, "before the move");

        // Step 3: the window moves to another window of the main map (the debug travel's Teleport: the window rebuilds over the session carried).
        world = world.MoveWindow(Map, TownArea);
        Assert.AreSame(session, world.Session, "the far window carries the session");
        Check(world, "after the window moved");

        // Step 4: the quick save and quick load there (a new session).
        world.SaveAndLoad();
        Assert.AreNotSame(session, world.Session, "the load published a new session");
        Check(world, "after the quick load");

        // Step 5 (ARC-DEV-314, B01): the report's own map change: a map exit used and the exit back, a quick save and load inside it.
        var home = world.MapNumber;
        var inside = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        Check(inside, "in the other map");
        inside.SaveAndLoad();
        Check(inside, "after the quick load in the other map");
        var outside = QuestScenarioMapChangeRealDataTests.UseExit(inside, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
        Assert.AreEqual(home, outside.MapNumber);
        Check(outside, "back from the other map");

        // Step 6 (ARC-DEV-354): a load into another window, as a fresh run loads the save: saved in the town window, loaded from the Crash Site's one. The load opens the town window with a new host and no rows
        // handed over, and the town window does not list the note, so its row has to be read by identity from the window it was taken in.
        var saves = Directory.CreateTempSubdirectory("arc-dev-4456-").FullName;
        try
        {
            var save = outside.QuickSave(saves);
            var far = outside.MoveWindow(Map, CrashSite);
            var loaded = far.LoadInto(Map, TownArea, save);
            Assert.IsFalse(loaded.Inventory.Maps.Any(shown => shown.TryGetRow(ReportNote, out _)), "the town window does not list the note (its row is read, not shown)");
            Assert.IsNotNull(loaded.Inventory.KnownRow(ReportNote), "the note's row was read from the window it was taken in");
            Check(loaded, "after a load into another window");
        }
        finally { Directory.Delete(saves, true); }
    }
    /// <summary>
    /// <c>take-return</c> (ARC-WORLD-3122): the hero takes up to three ground items of the Crash Site window and loots up to three holder items, gives one taken item to a living NPC; they stay hidden, no pickup
    /// target and off the session's ground after the exit into another map and back (twice) and after the window moved away and back, and an item not taken is still a pickup target.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void Taken_and_looted_items_stay_hidden_and_no_pickup_target_across_map_changes_and_window_moves()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        var session = world.Session; var home = world.MapNumber;
        var window = world.Inventory.Map(home) ?? throw new AssertFailedException("the shown map has an inventory window");
        var inventory = world.MapInventory()!;
        var candidates = inventory.Ground.Select(ground => ground.Item.Entity).Where(entity => window.TryGetRow(entity, out _)
            && world.Inventory.Target(session, home, window.Row(entity).Key) is { Kind: AreaInventoryTargetKind.GroundItem }).OrderBy(e => e, StringComparer.Ordinal).ToArray();
        var taken = new List<string>();
        foreach (var entity in candidates)
        {
            if (taken.Count == 3) break;
            if (AreaInventoryHost.Moved(world.Inventory.PickUp(session, entity))) taken.Add(entity);
        }
        var looted = new List<string>();
        foreach (var holder in inventory.Holders.Where(h => h.Items.Any(Admitted) && window.TryGetRow(h.Entity, out _)).OrderBy(h => h.Entity, StringComparer.Ordinal))
        {
            if (looted.Count >= 3) break;
            foreach (var item in holder.Items.Where(Admitted).Take(3 - looted.Count).ToArray())
                if (window.TryGetRow(item.Entity, out _) && AreaInventoryHost.Moved(world.Inventory.Loot(session, holder.Entity, item.Entity))) looted.Add(item.Entity);
        }
        Assert.IsTrue(taken.Count > 0, "a ground item of the window can be taken");
        // One taken ground item goes to a living NPC of the window: it leaves the hero's list, and the window still must not draw it (the report: items given to a companion in the cave lay on the ground again).
        var receiver = inventory.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && window.TryGetRow(h.Entity, out _)).OrderBy(h => h.Entity, StringComparer.Ordinal).FirstOrDefault();
        var giveable = taken.FirstOrDefault(entity => inventory.Ground.Any(g => g.Item.Entity == entity && Admitted(g.Item)));
        if (receiver is not null && giveable is not null)
        {
            var give = session.GiveItemToNpc(session.Version, receiver.Entity, giveable, world.Inventory.InsertCheck);
            Assert.AreEqual(GameSessionDisposition.Changed, give.Disposition, $"the hero's item was given to {receiver.Entity}: {give.Failure}");
            Assert.IsTrue(session.QueryGivenItems().Any(g => g.Entity == giveable), "the given item is in the NPC's list");
            Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == giveable), "the given item left the hero's list");
        }
        var rest = candidates.Except(taken).ToArray();
        var keys = taken.Concat(looted).Select(entity => window.Row(entity).Key).ToArray();

        void Hidden(QuestWorld at, string when)
        {
            var now = at.Inventory.Map(at.MapNumber);
            Assert.IsNotNull(now, $"the window has an inventory {when}");
            Assert.IsTrue(at.Inventory.Taken(at.Session, at.MapNumber).IsSupersetOf(keys), $"the taken items are in the host's taken set {when}");
            var hidden = at.Hidden();
            Assert.IsTrue(keys.All(hidden.Contains), $"the taken items are hidden from the drawn set {when}");
            Assert.IsTrue(keys.All(key => at.Inventory.Target(at.Session, at.MapNumber, key) is null), $"a taken item is no pickup target {when}");
            var lying = at.MapInventory()?.Ground.Select(g => g.Item.Entity).ToHashSet(StringComparer.Ordinal) ?? [];
            Assert.IsFalse(taken.Concat(looted).Any(lying.Contains), $"a taken item is on the session's ground {when}: {string.Join(",", taken.Concat(looted).Where(lying.Contains))}");
            var still = rest.Where(entity => now!.TryGetRow(entity, out _)).ToArray();
            Assert.IsTrue(still.Length > 0 && still.Any(entity => at.Inventory.Target(at.Session, at.MapNumber, now!.Row(entity).Key) is { Kind: AreaInventoryTargetKind.GroundItem }), $"an item not taken is still a pickup target {when}");
        }
        Hidden(world, "after the pickup");

        for (var round = 1; round <= 2; round++)
        {
            var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the window has a usable exit to another map");
            Assert.AreSame(session, there.Session, $"the session was carried out (round {round})");
            world = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
            Assert.AreEqual(home, world.MapNumber, $"the session was carried back to the home map (round {round})");
            Hidden(world, $"after the return {round}");
        }
        // The window moves away and back.
        world = world.MoveWindow(Map, TownArea);
        world = world.MoveWindow(Map, CrashSite);
        Assert.AreEqual(home, world.MapNumber, "the window is the first map's again");
        Hidden(world, "after the window moved away and back");
    }
}
