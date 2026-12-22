using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-1815 (ledger SC21–SC23): the heartbeat set admits the focus kinds every scenery in the vicinity (15) and object variable (11), assign object (15) and float line (23). The main map's script 2231 (21 heartbeats of point 19) loops over the scenery
/// around its NPC and stops a script eye candy on each; the scenery focus was the one thing the set lacked for it. Synthetic scripts of its shape run through the use-script host (no original data); the opt-in check
/// (<c>AreaScriptSpellTests</c>) counts the installed scripts.
/// </summary>
[TestClass]
public sealed class AreaHeartbeatSceneryLoopTests
{
    private const byte Attachee = 1, Number = 3, Looped = 10, LocalObject = 11, EveryScenery = 15, EveryPortal = 19;
    private const int LoopScript = 830, AssignScript = 831, ToggleScript = 835, PortalToggleScript = 836, MixedToggleScript = 837, SceneryToggleScript = 838, TwiceScript = 839, LoopFlag = 2360, AssignFlag = 2361;

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-1815-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            // 830 has the shape of the main map's heartbeat 2231: loop over every scenery in the vicinity, set a flag and stop script eye candy 2 on each, then run the default.
            Write("scr/00830loop.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (EveryScenery, -1))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(LoopFlag))),
                Do(new(ScrCatalogue.Action.StopScriptEyeCandy, N(2), (Looped, -1))),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 831: assign the attachee to object variable 0, float DLG line 1 over it (the PC stands near), then set a flag.
            Write("scr/00831assign.scr", Program(
                Do(new(ScrCatalogue.Action.AssignObject, (LocalObject, 0), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.FloatLine, N(1), (LocalObject, 0))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AssignFlag))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("dlg/00831assign.dlg", Encoding.Latin1.GetBytes("{1}{Mind the gears.}{}{}{}{}{}"));
            // ARC-SCRIPT-2248: 835 toggles its attachee (a use click's object); 836 has the shape of the ground rune tile script 2221 at line 15 to 20: for every portal in the vicinity, toggle the looped portal.
            Write("scr/00835toggle.scr", Program(Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00836portals.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (EveryPortal, -1))),
                Do(new(ScrCatalogue.Action.ToggleState, (Looped, -1))),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 837: toggle the attachee, then every portal around it: a run whose first toggle the host could apply and whose second it cannot.
            Write("scr/00837mixed.scr", Program(
                Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.LoopFor, (EveryPortal, -1))),
                Do(new(ScrCatalogue.Action.ToggleState, (Looped, -1))),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-2324: 838 has the shape of the NPC scripts 1179 and 2407: for every scenery in the vicinity, toggle the looped scenery.
            Write("scr/00838scenery.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (EveryScenery, -1))),
                Do(new(ScrCatalogue.Action.ToggleState, (Looped, -1))),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 839: toggle the attachee twice in one run.
            Write("scr/00839twice.scr", Program(
                Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaObjectRecord Npc(int script) => AreaHeartbeatScriptTests.Row(1, 16, script);
    private static AreaObjectRecord Scenery(int index, long? worldX = null) => AreaHeartbeatScriptTests.Row(index, 3, 0) with { WorldX = worldX ?? 10 + index };

    private static AreaObjectRecord Container(int index, long? worldX = null) => AreaHeartbeatScriptTests.Row(index, 2, 0) with { WorldX = worldX ?? 10 + index };

    private static AreaObjectRecord Portal(int index, long? worldX = null) => AreaHeartbeatScriptTests.Row(index, 1, 0) with { WorldX = worldX ?? 10 + index };

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, Func<AreaObjectRecord, bool> gone, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => new CellCoord(12, 21), gone, _ => null, () => null));

    [TestMethod]
    public void The_event_set_admits_the_scenery_focus_assign_object_and_float_line()
    {
        var set = AreaUseScriptHost.Admission;
        Assert.IsTrue(set.FocusKinds.Contains(ScrFocusKind.EverySceneryInVicinity) && set.FocusKinds.Contains(ScrFocusKind.LocalObject));
        Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.AssignObject) && set.Actions.Contains(ScrCatalogue.Action.FloatLine));
        Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest));
        // The placed set already held all three; the use click's set gained float line for script 2862 (ARC-RENDER-2197).
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.FloatLine));
    }

    [TestMethod]
    public void A_heartbeat_loops_over_the_scenery_around_its_npc_and_a_far_or_gone_one_is_left_out()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(LoopScript);
            var near = Scenery(2);
            var gone = Scenery(3);
            var far = Scenery(4, 60);
            var host = Host(session, content, row => row.Key == gone.Key, npc, near, gone, far);
            Assert.AreEqual(1, host.SceneryInVicinity(new(1, AreaUseScriptHost.EntityId(npc))).Count, "only the near one counts");
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(LoopFlag), "the loop body ran for the near scenery");
            // The loop's stop eye candy (124) is asked once, for the near scenery only: not for the gone or the far one, nor for the NPC.
            CollectionAssert.AreEqual(new[] { (2, ScrEyeCandyKind.StopScript, AreaUseScriptHost.EntityId(near)) }, ran.Run!.Effects.EyeCandies.Select(e => (e.Number, e.Kind, e.Object.Code)).ToArray());
            // ARC-SCRIPT-1828: the host hands the stop on to the viewer as a stop request of the same entry and object.
            CollectionAssert.AreEqual(new[] { new AreaScriptEyeCandy(new(1, AreaUseScriptHost.EntityId(near)), 2, Stop: true) }, host.TakeEyeCandies().ToArray());
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(LoopScript);
            var host = Host(session, content, _ => false, npc, Scenery(4, 60));
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsFalse(host.GlobalFlag(LoopFlag), "no scenery near: the loop body did not run");
        });
    }

    [TestMethod]
    public void A_heartbeat_assigns_an_object_variable_and_floats_a_line_over_it_once()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(AssignScript);
            var host = Host(session, content, _ => false, npc);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(AssignFlag));
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(new(1, AreaUseScriptHost.EntityId(npc)), "Mind the gears.", host.Pc, Script: AssignScript, Line: 1) }, host.TakeFloats().ToArray());
            Assert.AreEqual(0, host.TakeFloats().Count, "taken once");
        });
    }

    // ARC-SCRIPT-2321 (AS3): the focus kind any scenery in the vicinity (16), the list of kind 15 read as "one is enough", for the tile script 2561 and the bust script 1734.
    [TestMethod]
    public void Every_script_host_set_that_admits_the_scenery_focus_admits_the_any_scenery_focus_too()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission })
        {
            Assert.IsTrue(set.FocusKinds.Contains(ScrFocusKind.EverySceneryInVicinity), set.Id);
            Assert.IsTrue(set.FocusKinds.Contains(ScrFocusKind.AnySceneryInVicinity), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
    }

    // ARC-SCRIPT-2041 (PV1–PV4): the focus kind every portal in the vicinity (19) of the four ground rune tile scripts.
    [TestMethod]
    public void The_use_placed_and_event_sets_admit_the_portal_focus()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission })
        {
            Assert.IsTrue(set.FocusKinds.Contains(ScrFocusKind.EveryPortalInVicinity), set.Id);
            Assert.IsFalse(set.FocusKinds.Contains(ScrFocusKind.AnyPortalInVicinity), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
        Assert.IsTrue(AreaUseScriptHost.Admission.FocusKinds.Contains(ScrFocusKind.EveryPortalInVicinity));
    }

    [TestMethod]
    public void The_portals_around_an_object_are_the_near_portals_that_are_not_gone_whatever_their_state()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(LoopScript);
            var near = Portal(2);
            var nearToo = Portal(3, 14);
            var gone = Portal(4);
            var far = Portal(5, 60);
            var scenery = Scenery(6);
            var host = Host(session, content, row => row.Key == gone.Key, npc, near, nearToo, gone, far, scenery);
            var around = host.PortalsInVicinity(new(1, AreaUseScriptHost.EntityId(npc)));
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near), AreaUseScriptHost.EntityId(nearToo) }, around.Select(o => o.Code).ToArray(), "snapshot order; no scenery, NPC, gone or far portal");
            Assert.AreEqual(0, host.PortalsInVicinity(new(2, AreaUseScriptHost.EntityId(npc))).Count, "an object of another map has no place here");
        });
    }

    // ARC-SCRIPT-2322 (ledger CV1–CV5): the focus kinds every container (17) and any container (18) in the vicinity, in the use, placed, dying, combat-point and heartbeat sets.
    [TestMethod]
    public void Every_set_that_runs_a_script_on_an_object_admits_the_container_focus_kinds()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission })
        {
            Assert.IsTrue(set.FocusKinds.Contains(ScrFocusKind.EveryContainerInVicinity), set.Id);
            Assert.IsTrue(set.FocusKinds.Contains(ScrFocusKind.AnyContainerInVicinity), set.Id);
            Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
        }
    }

    [TestMethod]
    public void The_containers_around_an_object_are_the_near_containers_that_are_not_gone()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(LoopScript);
            var near = Container(2);
            var nearToo = Container(3, 14);
            var gone = Container(4);
            var far = Container(5, 60);
            var portal = Portal(6);
            var host = Host(session, content, row => row.Key == gone.Key, npc, near, nearToo, gone, far, portal);
            var around = host.ContainersInVicinity(new(1, AreaUseScriptHost.EntityId(npc)));
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(nearToo), AreaUseScriptHost.EntityId(near) }, around.Select(o => o.Code).ToArray(), "newest first inside the sector (ledger VL3); no portal, NPC, gone or far container");
            Assert.AreEqual(0, host.ContainersInVicinity(new(2, AreaUseScriptHost.EntityId(npc))).Count, "an object of another map has no place here");
        });
    }

    // ARC-SCRIPT-2975 (ledger VL2, VL3): the vicinity lists the sectors by row from the low y, by column from the low x, and inside a sector newest first (the reverse of the snapshot order).
    [TestMethod]
    public void The_containers_and_critters_around_an_object_list_by_sector_and_newest_first()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            static AreaObjectRecord At(AreaObjectRecord row, long x, long y) => row with { WorldX = x, WorldY = y };
            var centre = At(Npc(LoopScript), 62, 62);
            var south = At(Container(2), 62, 66);
            var east = At(Container(3), 66, 62);
            var oldWest = At(Container(4), 60, 60);
            var newWest = At(Container(5), 61, 61);
            var host = Host(session, content, _ => false, centre, south, east, oldWest, newWest);
            var centreRef = new ScrObjectRef(1, AreaUseScriptHost.EntityId(centre));
            CollectionAssert.AreEqual(new[] { newWest, oldWest, east, south }.Select(AreaUseScriptHost.EntityId).ToArray(), host.ContainersInVicinity(centreRef).Select(o => o.Code).ToArray(), "row 0: sector 0 newest first, then sector 1; then row 1");
            var southNpc = At(AreaHeartbeatScriptTests.Row(7, 16, 0), 62, 66);
            var eastNpc = At(AreaHeartbeatScriptTests.Row(8, 16, 0), 66, 62);
            var firstNpc = At(AreaHeartbeatScriptTests.Row(9, 16, 0), 60, 60);
            var lastNpc = At(AreaHeartbeatScriptTests.Row(10, 16, 0), 61, 61);
            var critters = Host(session, content, _ => false, southNpc, eastNpc, firstNpc, centre, lastNpc).CrittersInVicinity(centreRef);
            CollectionAssert.AreEqual(new[] { lastNpc, centre, firstNpc, eastNpc, southNpc }.Select(AreaUseScriptHost.EntityId).ToArray(), critters.Where(o => o.Code != host.Pc.Code).Select(o => o.Code).ToArray(), "sector 0 newest first, sector 1, then the next row");
        });
    }

    // ARC-SCRIPT-2976 (ledger VL5, SO2): the scenery and portal lists walk tile rows from the low y, then the low x across sector edges (not by sector); inside a tile the flats first (a flat scenery with flag 0x200 at the very front), then by the second and the first rank of the offsets,
    // a portal by the fixed offset of its art rotation, an equal pair in snapshot order.
    [TestMethod]
    public void The_scenery_and_portals_around_an_object_list_by_tile_then_by_the_tile_lists_draw_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            static AreaObjectRecord At(AreaObjectRecord row, long x, long y) => row with { WorldX = x, WorldY = y };
            static AreaObjectRecord With(AreaObjectRecord row, int slot, long value) => row with { EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot != slot), new AreaFieldValue(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null)] };
            var centre = At(Npc(LoopScript), 62, 62);
            // Tile row 62: x 66 (sector 1) comes after x 63 (sector 0) in the raster, and row 61 comes first although its sector column is higher.
            var rowAbove = At(Scenery(2), 66, 61);
            var west = At(Scenery(3), 63, 62);
            var east = At(Scenery(4), 66, 62);
            // One tile (64, 62): upright scenery at offset (0, 0), one at offset (0, 10), whose second rank is higher, a flat one, a front flat one, an equal pair in snapshot order.
            var tile = At(Scenery(5), 64, 62);
            var lower = With(At(Scenery(6), 64, 62), 3, 10);
            var flat = With(At(Scenery(7), 64, 62), 18, 0x4);
            var front = With(With(At(Scenery(8), 64, 62), 18, 0x4), 36, 0x200);
            var twin = At(Scenery(9), 64, 62);
            var host = Host(session, content, _ => false, centre, east, lower, flat, tile, front, twin, west, rowAbove);
            var centreRef = new ScrObjectRef(1, AreaUseScriptHost.EntityId(centre));
            CollectionAssert.AreEqual(new[] { rowAbove, west, front, flat, tile, twin, lower, east }.Select(AreaUseScriptHost.EntityId).ToArray(), host.SceneryInVicinity(centreRef).Select(o => o.Code).ToArray());
            // A portal of rotation 0 (offset (0, -20)) is before the scenery at (0, 0); one of rotation 2 (offset (0, 19)) after it. Art id bits 11..13 hold the rotation (art type 1).
            var early = With(At(Portal(11), 64, 62), 0, 0x10000000);
            var late = With(At(Portal(10), 64, 62), 0, 0x10000000 | 2 << 11);
            CollectionAssert.AreEqual(new[] { early, late }.Select(AreaUseScriptHost.EntityId).ToArray(), Host(session, content, _ => false, centre, late, early).PortalsInVicinity(centreRef).Select(o => o.Code).ToArray());
        });
    }

    // ARC-SCRIPT-2975 (ledger VL3, VL6): a row that crossed into a sector (its live cell lies in another sector than its row's) is newer there than the rows loaded in it, and the hero is newer than both.
    [TestMethod]
    public void A_critter_that_crossed_into_a_sector_is_listed_before_the_rows_loaded_there_and_after_the_hero()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            static AreaObjectRecord At(AreaObjectRecord row, long x, long y) => row with { WorldX = x, WorldY = y };
            var centre = At(Npc(LoopScript), 62, 62);
            var loadedEast = At(AreaHeartbeatScriptTests.Row(7, 16, 0), 66, 62);
            var crossed = At(AreaHeartbeatScriptTests.Row(8, 16, 0), 62, 61);
            var loadedLater = At(AreaHeartbeatScriptTests.Row(9, 16, 0), 67, 62);
            var world = new AreaScriptWorld(() => new CellCoord(66, 63), _ => false, _ => null, () => null, CritterCell: obj => obj.Code == AreaUseScriptHost.EntityId(crossed) ? new CellCoord(66, 61) : null);
            var host = new AreaUseScriptHost(session, 1, [centre, loadedEast, crossed, loadedLater], [], content, world);
            var around = host.CrittersInVicinity(new(1, AreaUseScriptHost.EntityId(centre)));
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(centre), host.Pc.Code, AreaUseScriptHost.EntityId(crossed), AreaUseScriptHost.EntityId(loadedLater), AreaUseScriptHost.EntityId(loadedEast) }, around.Select(o => o.Code).ToArray(),
                "the centre's sector (a lower x) first; then the east sector: the hero, the crossed row, the loaded rows newest first");
        });
    }

    // ARC-SCRIPT-2335 (ledger IV2, IV5): an insert-item script's vicinity is the scan around the item's own tile (a held item keeps the tile its map data gave it), not around its holder; an item without a row, or of
    // another map, has no known tile (the session then refuses the move), and a change art number of an object the host holds no row for is refused (no plan), the hero's is an empty plan.
    [TestMethod]
    public void The_containers_around_an_item_are_the_near_containers_of_its_own_tile_and_a_made_item_has_none()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var item = AreaHeartbeatScriptTests.Row(9, 11, 0) with { WorldX = 12 };
            var near = Container(2);
            var far = Container(5, 60);
            var host = Host(session, content, _ => false, item, near, far);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near) }, host.ContainersNearItem(new(1, AreaUseScriptHost.EntityId(item)))!.Select(o => o.Code).ToArray());
            Assert.IsNull(host.ContainersNearItem(new(1, "made:3")), "a made item has no row and so no known tile");
            Assert.IsNull(host.ContainersNearItem(new(2, AreaUseScriptHost.EntityId(item))), "another map");
            Assert.IsNull(host.PlanObjectArt(new(1, "made:3"), 4), "no row, no plan");
            Assert.IsNull(host.PlanObjectArt(host.Pc, 4)!.Art, "the hero's art is a critter class: a plan that changes nothing is still a plan");
            Assert.IsNull(host.PlanObjectArt(new(1, AreaUseScriptHost.EntityId(far)), 4), "no art index in this host: the plan is refused");
        });
    }

    // ARC-SCRIPT-4010 (ledger IV80): where an insert-item script made the hero the attachee, the item host's container vicinity is the scan around the hero's live cell.
    [TestMethod]
    public void The_item_hosts_containers_around_the_hero_are_the_near_containers_of_the_hero_tile()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var near = Container(2);
            var host = Host(session, content, _ => false, near, Container(5, 60));
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near) }, items.ContainersInVicinity(host.Pc)!.Select(o => o.Code).ToArray());
            Assert.IsNull(items.ContainersInVicinity(new(2, host.Pc.Code)), "a hero named on another map");
            Assert.IsNull(host.ContainersNearHero(new(1, AreaUseScriptHost.EntityId(near))), "only the hero");
        });
    }

    // ARC-SCRIPT-2594 (ledger IV8): an item the session dropped and took up again keeps the tile it lay on as its location field: the vicinity scans and distance between of its insert-item run centre on it (before, a made item had no tile and the move was refused),
    // also while the shown map is another one (the scan is of the shown map around the stale coordinates), and a drop again lets the placed cell answer.
    [TestMethod]
    public void A_made_item_the_hero_dropped_and_took_up_again_scans_around_its_drop_tile()
    {
        WithContent(content =>
        {
            using var session = AreaMadeItemFactsTests.HeroWithProducts();
            var host0 = new AreaInventoryHost([], prototypeFields: AreaMadeItemFactsTests.ProductFields);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, "made:1", host0.GridMoveItem(session, "made:1", null)!).Disposition);
            var cell = session.QueryPlacedItems().Single().Cell;
            var near = Container(2, cell.X + 1) with { WorldY = cell.Y };
            var far = Container(3, cell.X + 60) with { WorldY = cell.Y };
            var item = new ScrObjectRef(1, "made:1");
            AreaUseScriptHost Host1() => Host(session, content, _ => false, near, far);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near) }, Host1().ContainersNearItem(item)!.Select(o => o.Code).ToArray(), "lying on the ground: the placed cell");
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, "made:1", AreaInventoryHost.DiagnosticInsertCheck).Disposition);
            Assert.AreEqual(0, session.QueryPlacedItems().Count);
            var host = Host1();
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near) }, host.ContainersNearItem(item)!.Select(o => o.Code).ToArray(), "held again: the drop tile, not the hero's cell");
            Assert.AreEqual(((long)cell.X, (long)cell.Y), host.LocationOfObject(item), "distance between reads the same location field");
            Assert.IsNotNull(host.SceneryNearItem(item));
            Assert.IsNotNull(host.CrittersNearItem(item));
            Assert.IsNull(host.ContainersNearItem(new(1, "made:2")), "an item never dropped has no tile");
            // The scan is of the shown map around the stale coordinates: an item ref of another map reads the tile too.
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near) }, host.ContainersNearItem(new(2, "made:1"))!.Select(o => o.Code).ToArray());
        });
    }

    // ARC-SCRIPT-2701 (ledger IV8): a map-data item that a push left on another tile than its data holds scans around that tile, in the insert-item run of its own pickup and after it (the stale location field of the held item).
    [TestMethod]
    public void A_pushed_map_data_item_scans_around_the_tile_it_lay_on_before_and_after_its_pickup()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var item = AreaHeartbeatScriptTests.Row(9, 11, 0) with { WorldX = 12 };
            var entity = AreaUseScriptHost.EntityId(item);
            var dataTile = Container(2);
            var pushedTile = Container(3, 41) with { WorldY = 20 };
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([], [new SessionSeedItem(entity, new(new(SessionItemType.Generic, 1, 10, 20), 0, 0, 0, null, []), new(12, 20))])).Disposition);
            AreaUseScriptHost Host1() => Host(session, content, _ => false, item, dataTile, pushedTile);
            var at = new ScrObjectRef(1, entity);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(dataTile) }, Host1().ContainersNearItem(at)!.Select(o => o.Code).ToArray(), "on its data tile");
            Assert.AreEqual(GameSessionDisposition.Changed, session.MoveGroundItem(session.Version, entity, new(40, 20)).Disposition);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(pushedTile) }, Host1().ContainersNearItem(at)!.Select(o => o.Code).ToArray(), "lying where the push left it: the loose cell, before the pickup commits");
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, entity, _ => SessionInsertVerdict.Accepted).Disposition);
            var host = Host1();
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(pushedTile) }, host.ContainersNearItem(at)!.Select(o => o.Code).ToArray(), "held: the tile it last lay on");
            Assert.AreEqual((40L, 20L), host.LocationOfObject(at), "distance between reads the same location field");
        });
    }

    // ARC-SCRIPT-2426 (ledger IV36-IV39, HW3): distance between on an insert-item run reads each object's location field: an item its own tile (never the holder's), a critter its tile, the hero its live cell; an object without a place (a made item, an item of
    // another map, an unknown entity) has no answer, and the item host passes the shown map's answers on (without a shown map none).
    [TestMethod]
    public void Distance_between_reads_an_items_own_tile_a_critters_tile_and_the_heros_cell()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var item = AreaHeartbeatScriptTests.Row(9, 11, 0) with { WorldX = 12 };
            var critter = Npc(0) with { WorldX = 15 };
            var host = Host(session, content, _ => false, item, critter);
            Assert.AreEqual((12L, 20L), host.LocationOfObject(new(1, AreaUseScriptHost.EntityId(item))), "the item's own tile");
            Assert.AreEqual((15L, 20L), host.LocationOfObject(new(1, AreaUseScriptHost.EntityId(critter))), "the critter's row tile");
            Assert.AreEqual((12L, 21L), host.LocationOfObject(host.Pc), "the hero's live cell");
            Assert.IsNull(host.LocationOfObject(new(1, "made:3")), "a made item has no row and so no known tile");
            Assert.IsNull(host.LocationOfObject(new(2, AreaUseScriptHost.EntityId(item))), "another map");
            Assert.IsNull(host.LocationOfObject(new(1, "nothing")), "an unknown entity");
            var items = new AreaItemScriptHost(session, [], null, null, () => host);
            Assert.AreEqual((12L, 21L), items.LocationOf(host.Pc));
            Assert.IsNull(new AreaItemScriptHost(session, [], null, null, () => null).LocationOf(host.Pc), "no shown map");
        });
    }

    // ARC-SCRIPT-2376 (ledger IV25, PG3, TG4): the scenery and the critters of an insert-item script's vicinity are the scans around the item's own tile as well; an item without a known tile gets no answer (the session then refuses the move).
    [TestMethod]
    public void The_scenery_and_the_critters_around_an_item_are_those_near_its_own_tile()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var item = AreaHeartbeatScriptTests.Row(9, 11, 0) with { WorldX = 12 };
            var near = Scenery(2);
            var far = Scenery(5, 60);
            var gone = Scenery(4);
            var container = Container(3);
            var critter = Npc(0);
            var farCritter = AreaHeartbeatScriptTests.Row(7, 16, 0) with { WorldX = 60 };
            var host = Host(session, content, row => row.Key == gone.Key, item, near, far, gone, container, critter, farCritter);
            var at = new ScrObjectRef(1, AreaUseScriptHost.EntityId(item));
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(near) }, host.SceneryNearItem(at)!.Select(o => o.Code).ToArray(), "no container, far or gone scenery");
            CollectionAssert.AreEqual(new[] { host.Pc.Code, AreaUseScriptHost.EntityId(critter) }, host.CrittersNearItem(at)!.Select(o => o.Code).ToArray(), "the hero (the host's world puts it at (12, 21), next to the item) is newest in the sector (ledger VL3, VL4), then the near NPC; no far critter, no scenery");
            foreach (var around in new Func<ScrObjectRef, IReadOnlyList<ScrObjectRef>?>[] { host.SceneryNearItem, host.CrittersNearItem, host.ContainersNearItem })
            {
                Assert.IsNull(around(new(1, AreaUseScriptHost.EntityId(critter))), "an NPC is no item: no centre from its map row");
                Assert.IsNull(around(new(1, "made:3")), "a made item has no row and so no known tile");
                Assert.IsNull(around(new(2, AreaUseScriptHost.EntityId(item))), "another map");
            }
        });
    }

    // ARC-SCRIPT-2248 (ledger OT1–OT5): toggle state (56), which the use host's one set holds.
    [TestMethod]
    public void The_use_hosts_set_admits_toggle_state()
    {
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.ToggleState));
        Assert.IsTrue(AreaUseScriptHost.Admission.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest));
        Assert.IsTrue(ScrAdmission.Admit(ProgramOf(ToggleScript), AreaUseScriptHost.Admission).IsAdmitted);
        Assert.IsTrue(ScrAdmission.Admit(ProgramOf(PortalToggleScript), AreaUseScriptHost.Admission).IsAdmitted);
    }

    private static ScrProgram ProgramOf(int number)
    {
        ScrProgram? read = null;
        WithContent(content => read = content.Script(number).Program);
        return read!;
    }

    // The use click's script toggles its object: an NPC of the shown map switches off, a second run switches it back on (the heartbeat host's answer, shared).
    [TestMethod]
    public void A_use_script_toggles_an_NPC_of_the_shown_map_off_and_back_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = AreaHeartbeatScriptTests.Row(1, 16, ToggleScript, point: ScrPoint.Use);
            var host = Host(session, content, _ => false, npc);
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, entity));
            var first = host.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, first.Outcome, first.Detail);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, entity), "switched off by the toggle");
            var second = host.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, second.Outcome, second.Detail);
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, entity), "and on again");
        });
    }

    // The shape of 2221: a loop over the portals around the attachee. With none around nothing is toggled; with one the run is refused whole (a portal's off flag is not modelled), so nothing applies.
    [TestMethod]
    public void A_use_script_that_toggles_the_portals_around_it_runs_over_none_and_is_refused_over_one()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = AreaHeartbeatScriptTests.Row(1, 16, PortalToggleScript, point: ScrPoint.Use);
            var alone = Host(session, content, _ => false, npc);
            var none = alone.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, none.Outcome, none.Detail);
            var portal = Portal(2);
            var host = Host(session, content, _ => false, npc, portal);
            var refused = host.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, refused.Outcome, refused.Detail);
            StringAssert.Contains(refused.Detail, "toggle state of " + AreaUseScriptHost.EntityId(portal) + " is not modelled");
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, AreaUseScriptHost.EntityId(portal)));
        });
    }

    // ARC-SCRIPT-2324 (ledger OT8): the shape of the NPC scripts 1179 and 2407, a loop over the sceneries around the attachee that toggles each. The view reads a switched-off scenery as gone (not drawn, no block, not picked,
    // out of the vicinity lists).
    [TestMethod]
    public void A_script_that_toggles_the_sceneries_around_it_switches_them_off()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = AreaHeartbeatScriptTests.Row(1, 16, SceneryToggleScript, point: ScrPoint.Use);
            var near = Scenery(2);
            var targets = new AreaObjectTargets(1, [npc, near], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            var host = Host(session, content, row => targets.Gone(session).Contains(row.Key), npc, near);
            var entity = AreaUseScriptHost.EntityId(near);
            Assert.AreEqual(false, host.IsSwitchedOff(new(1, entity)), "on to begin with");
            Assert.AreEqual(1, host.SceneryInVicinity(new(1, AreaUseScriptHost.EntityId(npc))).Count);
            var first = host.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, first.Outcome, first.Detail);
            Assert.IsTrue(host.IsSwitchedOff(new(1, entity)), "switched off by the toggle");
            Assert.IsTrue(targets.Gone(session).Contains(near.Key), "the view reads it as gone");
            Assert.IsNull(targets.Target(session, near.Key), "and it is no target");
            Assert.AreEqual(0, host.SceneryInVicinity(new(1, AreaUseScriptHost.EntityId(npc))).Count, "and it is in no vicinity list");
            // A second run finds no scenery in its vicinity (the original's lists leave a switched-off object out), so it toggles nothing: only a script that names the object itself brings it back (the next test).
            var second = host.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, second.Outcome, second.Detail);
            Assert.AreEqual(true, host.IsSwitchedOff(new(1, entity)), "still off");
            Assert.AreEqual(1L, session.QueryObjectChange(new SessionMapId(1), SessionItemOff.Key(entity)), "the record of the toggle");
        });
    }

    // ARC-SCRIPT-2324: the same scenery toggled twice in one run ends as it began, with no record, over a data that stores it on and over one that stores it off.
    [TestMethod]
    public void A_scenery_toggled_twice_in_one_run_ends_as_it_began()
    {
        WithContent(content =>
        {
            foreach (var dataFlags in new uint[] { 0, AreaUseScriptHost.OffObjectFlagBit })
            {
                using var session = ConversationSessionFixture.Create();
                var scenery = AreaHeartbeatScriptTests.Row(2, 3, TwiceScript, objectFlags: dataFlags, point: ScrPoint.Use) with { WorldX = 12 };
                var targets = new AreaObjectTargets(1, [scenery], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
                var host = Host(session, content, row => targets.Gone(session).Contains(row.Key), scenery);
                var entity = AreaUseScriptHost.EntityId(scenery);
                var run = host.Run(scenery, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
                Assert.AreEqual(dataFlags != 0, host.IsSwitchedOff(new(1, entity)), $"data flags {dataFlags}");
                Assert.AreEqual(dataFlags != 0, targets.Gone(session).Contains(scenery.Key));
                Assert.IsNull(session.QueryObjectChange(new SessionMapId(1), SessionItemOff.Key(entity)), "no record");
            }
        });
    }

    // A scenery the map data stores off (object flag 0x2) is gone for the view and out of the vicinity lists (so a loop never reaches it); a script that names it (here its own use script's toggle of its attachee) switches it on,
    // a record of 0 over the data, and a second one off again, which clears the record.
    [TestMethod]
    public void A_scenery_the_map_data_stores_off_is_gone_until_a_toggle_switches_it_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = AreaHeartbeatScriptTests.Row(1, 16, SceneryToggleScript, point: ScrPoint.Use);
            var hidden = AreaHeartbeatScriptTests.Row(2, 3, ToggleScript, objectFlags: AreaUseScriptHost.OffObjectFlagBit, point: ScrPoint.Use) with { WorldX = 12 };
            var targets = new AreaObjectTargets(1, [npc, hidden], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            var host = Host(session, content, row => targets.Gone(session).Contains(row.Key), npc, hidden);
            var entity = AreaUseScriptHost.EntityId(hidden);
            Assert.IsTrue(targets.Gone(session).Contains(hidden.Key), "off in the data");
            Assert.IsTrue(host.IsSwitchedOff(new(1, entity)));
            Assert.AreEqual(0, host.SceneryInVicinity(new(1, AreaUseScriptHost.EntityId(npc))).Count, "so a loop does not reach it");
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(hidden, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, session.QueryObjectChange(new SessionMapId(1), SessionItemOff.Key(entity)), "the record of 'on' over the data");
            Assert.IsFalse(targets.Gone(session).Contains(hidden.Key), "switched on");
            Assert.IsFalse(host.IsSwitchedOff(new(1, entity)) ?? true);
            Assert.AreEqual(1, host.SceneryInVicinity(new(1, AreaUseScriptHost.EntityId(npc))).Count, "and a loop reaches it now");
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(hidden, session.Rules.Scripts).Outcome);
            Assert.IsTrue(targets.Gone(session).Contains(hidden.Key), "off again");
            Assert.IsNull(session.QueryObjectChange(new SessionMapId(1), SessionItemOff.Key(entity)), "back at the data's state: no record");
        });
    }

    // ARC-SCRIPT-4370 (IAT17): an NPC toggle that comes before a portal toggle the host cannot plan applied at its line (IAD4), so the use run is refused at the portal and the NPC stays off.
    [TestMethod]
    public void A_use_run_that_toggles_an_NPC_and_then_a_portal_is_refused_at_the_portal_and_the_NPC_stays_off()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = AreaHeartbeatScriptTests.Row(1, 16, MixedToggleScript, point: ScrPoint.Use);
            var host = Host(session, content, _ => false, npc, Portal(2));
            var run = host.Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, run.Outcome, run.Detail);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, AreaUseScriptHost.EntityId(npc)), "the NPC toggle applied at its line");
        });
    }

    // An NPC the map data stores off (object flag 0x2) is switched on by a use script's toggle, through the session's flag change, and off again by a second one.
    [TestMethod]
    public void A_use_script_switches_on_an_NPC_the_map_data_stores_off()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = AreaHeartbeatScriptTests.Row(1, 16, ToggleScript, objectFlags: AreaUseScriptHost.OffObjectFlagBit, point: ScrPoint.Use);
            var host = Host(session, content, _ => false, npc);
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, entity, AreaUseScriptHost.OffObjectFlagBit), "off in the data");
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(npc, session.Rules.Scripts).Outcome);
            Assert.IsFalse(AreaUseScriptHost.NpcOff(session, 1, entity, AreaUseScriptHost.OffObjectFlagBit), "switched on");
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(npc, session.Rules.Scripts).Outcome);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, entity, AreaUseScriptHost.OffObjectFlagBit), "and off again");
        });
    }
}
