using Arcanum.Data.Objects;
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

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

    // ARC-SCRIPT-3941: the installed scripts that transform a critter that is itself created (a Kerghan form, the blue bunny of random encounter 55400): the attachee is a critter the session created.
    [TestMethod, TestCategory("RealData")]
    [DataRow(2796, ScrPoint.Heartbeat, 800, 800, 27388)]
    [DataRow(2796, ScrPoint.Heartbeat, 40, 800, 0)]
    [DataRow(2867, ScrPoint.ExitCombat, 40, 40, 27387)]
    [DataRow(3087, ScrPoint.TakingDamage, 40, 800, 27389)]
    [DataRow(3087, ScrPoint.TakingDamage, 800, 800, 0)]
    [DataRow(2908, ScrPoint.EnterCombat, 40, 40, 27395)]
    [DataRow(2909, ScrPoint.Dying, 0, 40, 27395)]
    public void An_installed_script_on_a_created_critter_runs_whole(int script, int point, int hitPoints, int maxHitPoints, int becomes)
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        var critter = session.CreateObject(session.Version, SessionCreatedKind.Critter, 27408, new(1), new(14, 20)).Object!;
        var row = Npc(1, point, script) with { Key = new("created", 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(critter.Entity), 0) };
        var asked = new List<string>();
        var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), Critter = _ => true, CreatedRow = entity => entity == critter.Entity ? row : Npc(2, point, 0),
            Vitals = _ => new AreaScriptVitals(hitPoints, maxHitPoints, 20, 20, 0), CarryVitals = (_, _, _) => true, CanKill = _ => true, Kill = _ => { asked.Add("kill"); return true; },
            HealFatigue = (_, _) => { asked.Add("heal fatigue"); return true; }, ScriptHeal = (_, amount) => { asked.Add("heal " + amount); return "healed"; }, ScriptProne = _ => { asked.Add("prone"); return "lying"; },
            ScriptAttack = (_, _) => { asked.Add("attack"); return "attacked"; }, ScriptCast = (caster, _, spell, _, _) => { asked.Add("cast " + spell + " by " + caster); return "cast"; } };
        var host = new AreaUseScriptHost(session, 1, [], [], content, world);
        var rules = session.Rules.Scripts;
        var ran = point switch
        {
            ScrPoint.Heartbeat => host.RunHeartbeat(row, point, rules),
            ScrPoint.Dying => host.RunDying(critter.Entity, host.Pc, rules),
            ScrPoint.TakingDamage => host.RunTakingDamage(critter.Entity, host.Pc, rules),
            _ => host.RunDangerPoint(point, critter.Entity, host.Pc, rules),
        };
        var made = host.LastTransformed?.Prototype;
        Console.WriteLine($"script {script} hp {hitPoints}: outcome {ran.Outcome}, run {ran.Run?.Outcome}/{ran.Run?.Stop}, made {made}, asked {string.Join(",", asked)}, detail {ran.Detail}");
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(becomes, made ?? 0);
        Assert.AreEqual(becomes != 0, AreaUseScriptHost.Destroyed(session, 1, critter.Entity));
        Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
    }

    // ARC-SCRIPT-3941: the installed first heartbeat 1525 of the critter the dying script 1528 makes calls its own line 3 later, which destroys the critter (the deferred-call half is the synthetic test of AreaTalkStateTests).
    [TestMethod, TestCategory("RealData")]
    public void The_installed_first_heartbeat_of_a_made_critter_queues_its_own_destroy()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        var critter = session.CreateObject(session.Version, SessionCreatedKind.Critter, 27408, new(1), new(14, 20)).Object!;
        var row = Npc(1, ScrPoint.FirstHeartbeat, 1525) with { Key = new("created", 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(critter.Entity), 0) };
        var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), CreatedRow = entity => entity == critter.Entity ? row : null };
        var host = new AreaUseScriptHost(session, 1, [], [], content, world);
        var ran = host.RunHeartbeat(row, ScrPoint.FirstHeartbeat, session.Rules.Scripts);
        Console.WriteLine($"script 1525: outcome {ran.Outcome}, run {ran.Run?.Outcome}/{ran.Run?.Stop}, detail {ran.Detail}");
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        var call = session.QueryScriptCalls().Single().Call;
        Assert.AreEqual((1525, 3, critter.Entity), (call.Script, call.Line, call.Attachee?.Entity));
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
        var gone = new List<string>();
        var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), ObjectDestroyed = obj => gone.Add(obj.Code), Critter = _ => true, CreatedRow = _ => Npc(2, point, 0),
            Vitals = _ => new AreaScriptVitals(40, 40, 20, 20, 0), CanKill = _ => true, Kill = _ => { asked.Add("kill"); return true; },
            HealFatigue = (_, _) => { asked.Add("heal fatigue"); return true; }, ScriptHeal = (_, amount) => { asked.Add("heal " + amount); return "healed"; }, ScriptProne = _ => { asked.Add("prone"); return "lying"; } };
        var host = new AreaUseScriptHost(session, 1, [npc], [], content, world);
        var entity = AreaUseScriptHost.EntityId(npc);
        // ARC-SCRIPT-3959: a run the old NPC held before the transform.
        Assert.IsTrue(session.StartGoal(new(entity, GoalStarters.Walk, new GoalFrame(GoalType.MoveToTile)), new AnyStart()).Started);
        var ran = point == ScrPoint.Dying ? host.RunDying(entity, host.Pc, session.Rules.Scripts) : host.RunDangerPoint(point, entity, host.Pc, session.Rules.Scripts);
        Console.WriteLine($"script {script}: outcome {ran.Outcome}, run {ran.Run?.Outcome}/{ran.Run?.Stop}, asked {string.Join(",", asked)}, detail {ran.Detail}");
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsNotNull(host.LastTransformed);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, entity));
        Assert.AreEqual(madeActions, string.Join(",", asked));
        Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
        Assert.AreEqual(0, session.QueryGoals().RunsOf(entity).Count(), "no run of the old NPC is left");
        CollectionAssert.AreEqual(new[] { entity }, gone, "the hosts are told once (spell runs, overlays)");
    }

    // The hit script 1175 of an installed weapon damages the throw's target without a condition, so a thrown one raises the target's taking-damage and dying scripts inside its own run: Kerghan's 3087 and the dying scripts 1528 and 2339.
    [TestMethod, TestCategory("RealData")]
    [DataRow(3087, ScrPoint.TakingDamage, 27389)]
    [DataRow(1528, ScrPoint.Dying, 28358)]
    [DataRow(2339, ScrPoint.Dying, 17101)]
    public void An_installed_script_raised_by_a_thrown_weapon_s_damage_transforms_its_npc(int script, int point, int becomes)
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        const int WeaponScript = 1175;
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        var kind = new SessionItemKind(SessionItemType.Generic, 15086, 7001, 15086);
        session.AttachItemScripts(prototype => prototype == kind.Prototype ? [new(ScrPoint.Hit, WeaponScript, 0, 0)] : null);
        var item = session.CreateGroundItem(session.Version, kind, new(1), new(14, 20), new AreaThrownItemScriptsTests.OpenMap()).Item!;
        var npc = Npc(1, point, script);
        var entity = AreaUseScriptHost.EntityId(npc);
        AreaUseScriptHost? host = null;
        var raised = new List<AreaScriptedUse>();
        var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), Critter = _ => true, CreatedRow = _ => Npc(2, point, 0),
            Vitals = _ => new AreaScriptVitals(40, 800, 20, 20, 0), CarryVitals = (_, _, _) => true, CanKill = _ => true, Kill = _ => true, HealFatigue = (_, _) => true, ScriptHeal = (_, _) => "healed",
            ScriptProne = _ => "lying", ScriptAttack = (_, _) => "attacked", ScriptCast = (_, _, _, _, _) => "cast",
            ScriptDamage = (victim, _, _, _) =>
            {
                if (victim == entity && raised.Count == 0) raised.Add(point == ScrPoint.Dying ? host!.RunDying(entity, null, session.Rules.Scripts) : host!.RunTakingDamage(entity, null, session.Rules.Scripts));
                return "damaged";
            } };
        host = new AreaUseScriptHost(session, 1, [npc], [], content, world);
        var thrown = new AreaThrownItemScripts(session, new AreaItemScriptHost(session, [], content), new(_ => true, (_, _) => [], () => new(12, 20)), host)
            .Run(ScrPoint.Hit, item, session.QueryPlacedItems().Single().Cell, entity);
        Console.WriteLine($"thrown {thrown.Outcome} {thrown.Detail}; raised {raised.Count}, {raised.FirstOrDefault()?.Detail}, made {host.LastTransformed?.Prototype}");
        Assert.AreEqual(AreaThrownItemOutcome.Applied, thrown.Outcome, thrown.Detail);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, raised.Single().Outcome, raised[0].Detail);
        Assert.AreEqual(becomes, host.LastTransformed?.Prototype);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, entity));
        // The blow's own damage step asks point 23 of the old critter again (ledger ARC-SCRIPT-6633): one more in the Original setting, refused in Steamwoven's (which never asks it: R6517-3).
        if (point != ScrPoint.TakingDamage) return;
        var first = host.LastTransformed!.Entity;
        host.RunTakingDamage(entity, host.Pc, session.Rules.Scripts);
        Assert.AreEqual(first, host.LastTransformed?.Entity);
        session.SelectRules(RuleMode.Original);
        var again = host.RunTakingDamage(entity, host.Pc, session.Rules.Scripts);
        Assert.AreEqual(script, again.Run?.Script);
        Assert.AreNotEqual(first, host.LastTransformed?.Entity, again.Detail);
        Assert.AreEqual(becomes, host.LastTransformed?.Prototype);
    }

    private sealed class AnyStart : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }
}
