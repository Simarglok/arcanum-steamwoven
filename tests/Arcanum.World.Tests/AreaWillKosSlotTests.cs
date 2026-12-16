using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-3716 (ledger TZ22, TZ23): a run keeps the NPC's will-KOS slot (point 22) it writes, the will-KOS run reads it, also after save
/// and load, and a heartbeat slot written onto an NPC that loads no element at point 19 makes it. Synthetic scripts of the shapes of the installed
/// 2707 (first heartbeat) and 2053 (raise); the opt-in checks run those two on the original data.</summary>
[TestClass]
public sealed class AreaWillKosSlotTests
{
    private const byte Attachee = 1, Number = 3, GlobalFlag = 4;
    private const int HeartbeatFlag = 2430;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, params (int Point, int Script)[] attached) => Rows(index, 16, [.. attached.Select(a => new AreaSparseElement(a.Point, [0, 0, a.Script]))]);

    private static AreaObjectRecord Rows(int index, int type, List<AreaSparseElement> slots)
    {
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, slots, null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
        };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], fields, true, true, true);
    }

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));
    private static (Clause, Clause, Clause) Change(int point, int script) => Do(new(ScrCatalogue.Action.ChangeScript, (Attachee, -1), N(point), N(script)));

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
        var root = Directory.CreateTempSubdirectory("arc-script-3716-");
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
            // 940: 2707's shape: writes 941 at its own will-KOS point and 942 at its heartbeat point, removes itself.
            Write("scr/00940first.scr", Program(Change(ScrPoint.WillKos, 941), Change(ScrPoint.Heartbeat, 942), Do(new(ScrCatalogue.Action.RemoveThisScript)), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 941: a will-KOS script that vetoes and keeps local flag 1 in its slot; 944 one that lets the evaluation go on.
            Write("scr/00941veto.scr", Program(Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00944allow.scr", Program(Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00942beat.scr", Program(Do(new(ScrCatalogue.Action.Assign, (GlobalFlag, HeartbeatFlag), N(1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 943: 2053's shape: the raise script writes script 0 at its own will-KOS point.
            Write("scr/00943raise.scr", Program(Change(ScrPoint.WillKos, 0), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));

    private static GameSessionOwner SaveAndLoad(GameSessionOwner session)
    {
        var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture()));
        Assert.IsNotNull(decoded.Snapshot, decoded.ToString());
        var restored = GameSessionOwner.Restore(decoded.Snapshot, new(decoded.Snapshot.Identity, decoded.Snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
        Assert.IsNotNull(restored.Owner, restored.ToString());
        return restored.Owner;
    }

    private static bool Vetoes(AreaUseScriptHost host, AreaObjectRecord row, GameSessionOwner session) => AreaUseScriptHost.WillKosVetoes(host.RunWillKos(row, host.Pc, session.Rules.Scripts));

    [TestMethod]
    public void A_first_heartbeat_that_changes_the_will_kos_script_applies_and_the_will_kos_point_runs_it_also_after_save_and_load()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, (ScrPoint.FirstHeartbeat, 940), (ScrPoint.WillKos, 944));
            var entity = new ScrObjectRef(1, AreaUseScriptHost.EntityId(npc));
            var host = Host(session, content, npc);
            Assert.IsFalse(Vetoes(host, npc, session), "the loaded will-KOS script lets the evaluation go on");
            Assert.IsNull(host.Slot(entity, ScrPoint.Heartbeat), "no element at the heartbeat point");

            var ran = host.RunHeartbeat(npc, ScrPoint.FirstHeartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(941, host.Slot(entity, ScrPoint.WillKos)!.Value.Script);
            Assert.AreEqual(new ScrSlot(942, 0, 0), host.Slot(entity, ScrPoint.Heartbeat), "the written element was made from zeros");
            Assert.AreEqual(0, host.Slot(entity, ScrPoint.FirstHeartbeat)!.Value.Script);
            Assert.IsTrue(Vetoes(host, npc, session), "the will-KOS point runs the written script");
            Assert.AreEqual(new ScrSlot(941, 0b10, 0), host.Slot(entity, ScrPoint.WillKos), "the will-KOS run's own slot is written back (0x441980)");

            using var loaded = SaveAndLoad(session);
            var after = Host(loaded, content, npc);
            Assert.AreEqual(new ScrSlot(941, 0b10, 0), after.Slot(entity, ScrPoint.WillKos));
            Assert.IsTrue(Vetoes(after, npc, loaded));
            Assert.AreEqual(942, after.Slot(entity, ScrPoint.Heartbeat)!.Value.Script);
            var beat = after.RunHeartbeat(npc, ScrPoint.Heartbeat, loaded.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, 942), (beat.Outcome, beat.Run!.Script), beat.Detail);
        });
    }

    [TestMethod]
    public void A_raise_script_that_writes_no_script_at_the_will_kos_point_leaves_none_to_run_also_after_save_and_load()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, (ScrPoint.Raise, 943), (ScrPoint.WillKos, 941));
            var entity = new ScrObjectRef(1, AreaUseScriptHost.EntityId(npc));
            var host = Host(session, content, npc);
            Assert.IsTrue(Vetoes(host, npc, session));

            var ran = host.RunRaise(entity.Code, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, host.Slot(entity, ScrPoint.WillKos)!.Value.Script);
            Assert.IsNull(host.RunWillKos(npc, host.Pc, session.Rules.Scripts).Run);

            using var loaded = SaveAndLoad(session);
            var after = Host(loaded, content, npc);
            Assert.AreEqual(0, after.Slot(entity, ScrPoint.WillKos)!.Value.Script);
            Assert.IsFalse(Vetoes(after, npc, loaded));
        });
    }

    [TestMethod]
    public void A_heartbeat_element_is_made_only_for_an_npc_that_has_none_there()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // An element the reader cannot take as a slot (two words) is never replaced, and an NPC without a will-KOS element still refuses a write there (no installed script writes one).
            var broken = Rows(1, 16, [new(ScrPoint.FirstHeartbeat, [0, 0, 940]), new(ScrPoint.WillKos, [0, 0, 944]), new(ScrPoint.Heartbeat, [0, 0])]);
            var bare = Row(2, (ScrPoint.FirstHeartbeat, 940));
            var host = Host(session, content, broken, bare);
            foreach (var (row, point) in new[] { (broken, ScrPoint.Heartbeat), (bare, ScrPoint.WillKos) })
            {
                var held = session.Version;
                var ran = host.RunHeartbeat(row, ScrPoint.FirstHeartbeat, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
                StringAssert.Contains(ran.Detail, $"point {point} slot");
                // ARC-SCRIPT-4359: a slot write that is kept applies at its line, so only a run whose first write is the unkept one leaves the session as it was.
                if (row == bare) Assert.AreEqual(held, session.Version);
            }
        });
    }

    private static (ScriptContent Content, AreaObjectRecord Npc, int Map)? Installed(int prototype, int point, int script)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in will-KOS slot check; this is not a synthetic pass."); return null; }
        const string map = "Arcanum1-024-fixed";
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        long x, y;
        using (var stack = ContentStack.Open(discovery.Plan!).Stack!)
        {
            var catalog = WorldCatalog.Open(stack);
            var found = catalog.ReadMobiles(catalog.Maps.Single(m => string.Equals(m.Name, map, StringComparison.OrdinalIgnoreCase))).Objects.First(o => o.PrototypeNumber == prototype
                && o.Fields.TryGetValue(31, out var slots) && slots.Elements.Any(e => e.Key == point && e.Words.Count == 3 && e.Words[2] == script));
            (x, y) = (found.Location!.Value.X, found.Location!.Value.Y);
        }
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", map, "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);
        var snapshot = result.Area!.Snapshot;
        var npc = snapshot.Objects.Single(r => r.Type == 16 && r.PrototypeNumber == prototype && r.WorldX == x && r.WorldY == y);
        return (ConversationSessionFixture.Scripts(root), npc, snapshot.RuntimeMap);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_first_heartbeat_2707_applies_and_keeps_the_will_kos_and_heartbeat_slots()
    {
        if (Installed(17328, ScrPoint.FirstHeartbeat, 2707) is not var (content, npc, map)) return;
        using var _ = content;
        Assert.IsNull(AreaUseScriptHost.LoadedSlot(npc, ScrPoint.Heartbeat), "the NPC loads no heartbeat element");
        using var session = ConversationSessionFixture.Create(map);
        // 2707 leaves everything but line 5 out while the story state is 9 or less.
        Assert.AreEqual(GameSessionDisposition.Changed, session.RaiseStoryState(session.Version, 10).Disposition);
        var host = new AreaUseScriptHost(session, map, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));
        var entity = new ScrObjectRef(map, AreaUseScriptHost.EntityId(npc));
        var ran = host.RunHeartbeat(npc, ScrPoint.FirstHeartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(2047, host.Slot(entity, ScrPoint.WillKos)!.Value.Script);
        Assert.AreEqual(2706, host.Slot(entity, ScrPoint.Heartbeat)!.Value.Script);
        Assert.AreEqual(0, host.Slot(entity, ScrPoint.FirstHeartbeat)!.Value.Script);
        var beat = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, beat.Outcome, beat.Detail);
        var kos = host.RunWillKos(npc, host.Pc, session.Rules.Scripts);
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, 2047), (kos.Outcome, kos.Run!.Script), kos.Detail);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_raise_script_2053_applies_and_leaves_no_will_kos_script()
    {
        if (Installed(17220, ScrPoint.Raise, 2053) is not var (content, npc, map)) return;
        using var _ = content;
        Assert.AreEqual(2052, AreaUseScriptHost.LoadedSlot(npc, ScrPoint.WillKos)!.Value.Script);
        using var session = ConversationSessionFixture.Create(map);
        var host = new AreaUseScriptHost(session, map, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));
        var entity = new ScrObjectRef(map, AreaUseScriptHost.EntityId(npc));
        var ran = host.RunRaise(entity.Code, host.Pc, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(0, host.Slot(entity, ScrPoint.WillKos)!.Value.Script);
        Assert.IsNull(host.RunWillKos(npc, host.Pc, session.Rules.Scripts).Run);
    }
}
