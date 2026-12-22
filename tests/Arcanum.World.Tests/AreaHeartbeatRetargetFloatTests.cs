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
/// ARC-SCRIPT-1905 (leftovers of ARC-SCRIPT-1815, ledger HPS7): assign object into the run's triggerer or attachee, and the float line of a heartbeat, dying, bust or taking-damage run, through the use-script host.
/// Synthetic scripts of the shapes the installed data reaches (heartbeats 1355 and 2798 assign the triggerer, the bust script 1734 the attachee; floats at heartbeat, dying 1528 and 1961, taking damage 1811).
/// </summary>
[TestClass]
public sealed class AreaHeartbeatRetargetFloatTests
{
    private const byte Triggerer = 0, Attachee = 1, Number = 3, Player = 21;
    private const int TriggererScript = 840, AttacheeScript = 841, FloatScript = 842, Flag = 2370;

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

    private static void With(Action<GameSessionOwner, ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-1905-");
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
            // 840 has the shape of the heartbeats 1355 and 2798: assign the triggerer (the player here), then set a flag.
            Write("scr/00840triggerer.scr", Program(Do(new(ScrCatalogue.Action.AssignObject, (Triggerer, -1), (Player, -1))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(Flag))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 841 has the shape of the bust script 1734: assign the attachee (the player here), then set a flag.
            Write("scr/00841attachee.scr", Program(Do(new(ScrCatalogue.Action.AssignObject, (Attachee, -1), (Player, -1))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(Flag))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 842: float DLG line 1 over the attachee.
            Write("scr/00842float.scr", Program(Do(new(ScrCatalogue.Action.FloatLine, N(1), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("dlg/00842float.dlg", Encoding.Latin1.GetBytes("{1}{Mind the gears.}{}{}{}{}{}"));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var session = ConversationSessionFixture.Create();
            test(session, content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => new CellCoord(12, 21), _ => false, _ => null, () => null));

    [TestMethod]
    public void A_heartbeat_that_assigns_its_triggerer_runs_and_keeps_the_npcs_own_slot()
    {
        With((session, content) =>
        {
            var npc = AreaHeartbeatScriptTests.Row(1, 16, TriggererScript);
            var host = Host(session, content, npc);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(Flag));
        });
    }

    [TestMethod]
    public void A_heartbeat_that_assigns_its_attachee_runs_and_the_slot_write_stays_the_npcs_own()
    {
        With((session, content) =>
        {
            var npc = AreaHeartbeatScriptTests.Row(1, 16, AttacheeScript);
            var host = Host(session, content, npc);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(Flag));
        });
    }

    [TestMethod]
    public void A_bust_script_that_assigns_its_attachee_runs_and_the_slot_write_stays_the_objects_own()
    {
        With((session, content) =>
        {
            var scenery = AreaHeartbeatScriptTests.Row(1, 3, AttacheeScript, point: ScrPoint.Bust);
            var host = Host(session, content, scenery);
            var ran = host.RunBust(AreaUseScriptHost.EntityId(scenery), host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(Flag));
        });
    }

    [TestMethod]
    public void A_dying_and_a_taking_damage_run_float_a_line_to_the_viewer_drain_once()
    {
        foreach (var point in new[] { ScrPoint.Dying, ScrPoint.TakingDamage })
            With((session, content) =>
            {
                var npc = AreaHeartbeatScriptTests.Row(1, 16, FloatScript, point: point);
                var host = Host(session, content, npc);
                var entity = AreaUseScriptHost.EntityId(npc);
                var ran = point == ScrPoint.Dying ? host.RunDying(entity, host.Pc, session.Rules.Scripts) : host.RunTakingDamage(entity, host.Pc, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{point}: {ran.Detail}");
                CollectionAssert.AreEqual(new[] { new AreaScriptFloat(new(1, entity), "Mind the gears.", host.Pc, Script: FloatScript, Line: 1) }, host.TakeFloats().ToArray(), point.ToString());
                Assert.AreEqual(0, host.TakeFloats().Count, "taken once");
            });
    }

    /// <summary>HPS7 (opt-in, <c>DAT_ROOT</c>): the installed scripts at the heartbeat, dying, taking-damage and bust points that assign object or float a line, reached by line and by call.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_assign_or_float_at_these_points_are_the_ones_the_ledger_names()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var contexts = census.Walk();
        int[] Scripts(int point, int action) => contexts.Where(c => c.Kind == "point " + point && census.Reaches(c, action)).Select(c => c.Script).Distinct().Order().ToArray();
        var assign = ScrCatalogue.Action.AssignObject;
        var floatLine = ScrCatalogue.Action.FloatLine;
        CollectionAssert.AreEqual(new[] { 1355, 2798 }, Scripts(ScrPoint.Heartbeat, assign));
        CollectionAssert.AreEqual(new[] { 1734 }, Scripts(ScrPoint.Bust, assign));
        CollectionAssert.AreEqual(new[] { 1159, 1296, 1310, 1329, 1355, 1453, 1462, 1465, 1488, 1503, 1504, 1505, 1759, 1903, 2034 }, Scripts(ScrPoint.Heartbeat, floatLine));
        CollectionAssert.AreEqual(new[] { 1528, 1961 }, Scripts(ScrPoint.Dying, floatLine));
        CollectionAssert.AreEqual(new[] { 1811 }, Scripts(ScrPoint.TakingDamage, floatLine));
        Assert.AreEqual(0, Scripts(ScrPoint.Bust, floatLine).Length, "no installed bust script floats a line");
    }
}
