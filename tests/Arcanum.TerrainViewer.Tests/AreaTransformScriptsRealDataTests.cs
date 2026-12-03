using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-3915 opt-in (<c>DAT_ROOT</c>, the game folder; ledger TZ50-TZ53): the installed scripts that transform a placed NPC at a point of the use-script host, run on an invented NPC row against a session with a hero:
/// the dying scripts 1528 and 2339 and the enter-combat script 2794. The world's callbacks are stubs that record what they are asked. Numbers only; no text is read or printed.
/// </summary>
[TestClass]
public sealed class AreaTransformScriptsRealDataTests
{
    private static AreaObjectRecord Npc(int index, int point, int script)
    {
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(point, [0, 0, script])], null) };
        return new(key, 0, 16, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(1528, ScrPoint.Dying, "heal fatigue,heal 124")]
    [DataRow(2339, ScrPoint.Dying, "prone,kill")]
    [DataRow(2794, ScrPoint.EnterCombat, "")]
    public void An_installed_script_that_transforms_a_placed_npc_runs_whole(int script, int point, string madeActions)
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        var npc = Npc(1, point, script);
        var asked = new List<string>();
        var world = new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null, Critter: _ => true, CreatedRow: _ => Npc(2, point, 0),
            Vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), CanKill: _ => true, Kill: _ => { asked.Add("kill"); return true; },
            HealFatigue: (_, _) => { asked.Add("heal fatigue"); return true; }, ScriptHeal: (_, amount) => { asked.Add("heal " + amount); return "healed"; }, ScriptProne: _ => { asked.Add("prone"); return "lying"; });
        var host = new AreaUseScriptHost(session, 1, [npc], [], content, world);
        var entity = AreaUseScriptHost.EntityId(npc);
        var ran = point == ScrPoint.Dying ? host.RunDying(entity, host.Pc, session.Rules.Scripts) : host.RunDangerPoint(point, entity, host.Pc, session.Rules.Scripts);
        Console.WriteLine($"script {script}: outcome {ran.Outcome}, run {ran.Run?.Outcome}/{ran.Run?.Stop}, asked {string.Join(",", asked)}, detail {ran.Detail}");
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsNotNull(host.LastTransformed);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, entity));
        Assert.AreEqual(madeActions, string.Join(",", asked));
        Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
    }
}
