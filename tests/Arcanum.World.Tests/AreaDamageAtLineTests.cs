using Arcanum.Data.Scripts;
using Arcanum.Data.Characters;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4360 (ledger IAT14, NSC1): the damage, heal, attack and add effect or remove effect requests of the heartbeat run apply at their line, in action order, through the paths the finish uses (invented content and map, no original
/// data): each hook sees the state the earlier lines left and not the later ones, nothing of these groups is collected, and a request the host cannot plan is collected and holds the later ones back.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private const int MarkerFlag = 2353;

    private static EffectRule StrengthEffect(int number) => new(number, true, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 1)]);

    private static (AreaUseScriptHost Host, AreaScriptedUse Run, GameSessionOwner Session) RunWith(ScriptContent content, int script, Func<AreaUseScriptHost, GameSessionOwner, AreaScriptWorld> world, bool effects = false)
    {
        var session = ConversationSessionFixture.CreateWithHero();
        var npc = Row(2, NpcType, ScrPoint.Heartbeat, script);
        AreaUseScriptHost? host = null;
        var hooks = world(null!, session);
        host = new(session, 1, [npc], [], content, hooks) { ItemScripts = effects ? new AreaItemScriptHost(session, [], content, StrengthEffect) : null };
        var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        return (host, run, session);
    }

    private static void AssertNothingStateCollected(AreaScriptedUse run)
    {
        var effects = Effects(run);
        Assert.AreEqual(0, effects.ObjectStates.Count, "applied at their line, not collected");
        Assert.AreEqual(0, effects.EffectChanges.Count, "applied at their line, not collected");
    }

    [TestMethod]
    public void A_damage_applies_at_its_line_before_the_flag_write_after_it()
    {
        WithContent(content =>
        {
            var log = new List<string>();
            AreaUseScriptHost? host = null;
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 930);
            var world = World() with { ScriptDamage = (victim, amount, _, _) => { log.Add($"damage {amount} flag={host!.GlobalFlag(MarkerFlag)}"); return "damaged"; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { "damage 5 flag=False" }, log, "the damage ran before the flag line, not after it as the finish's order would give");
            Assert.IsTrue(host.GlobalFlag(MarkerFlag));
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void A_damage_and_the_kill_after_it_both_apply_at_their_line_in_action_order()
    {
        WithContent(content =>
        {
            var log = new List<string>();
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 931);
            var world = World() with { ScriptDamage = (_, amount, _, _) => { log.Add("damage"); return "damaged"; }, Kill = _ => { log.Add("kill"); return true; } };
            var run = new AreaUseScriptHost(session, 1, [npc], [], content, world).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { "damage", "kill" }, log);
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void A_heal_applies_at_its_line_before_the_flag_write_after_it()
    {
        WithContent(content =>
        {
            var log = new List<string>();
            AreaUseScriptHost? host = null;
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 932);
            var world = World() with { ScriptHeal = (_, amount) => { log.Add($"heal {amount} flag={host!.GlobalFlag(MarkerFlag)}"); return "healed"; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { "heal 3 flag=False" }, log);
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void A_heal_of_fatigue_applies_at_its_line_before_the_flag_write_after_it()
    {
        WithContent(content =>
        {
            var log = new List<string>();
            AreaUseScriptHost? host = null;
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 936);
            var world = World() with { ScriptHealLife = (_, fatigue, _) => { log.Add($"fatigue {fatigue} flag={host!.GlobalFlag(MarkerFlag)}"); return "healed"; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { "fatigue 3 flag=False" }, log);
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void An_attack_applies_at_its_line_before_the_flag_write_after_it()
    {
        WithContent(content =>
        {
            var log = new List<string>();
            AreaUseScriptHost? host = null;
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 933);
            var world = World() with { ScriptAttack = (attacker, victim) => { log.Add($"attack flag={host!.GlobalFlag(MarkerFlag)}"); return "attacked"; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { "attack flag=False" }, log);
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void An_add_effect_applies_at_its_line_before_the_kill_after_it()
    {
        WithContent(content =>
        {
            var seen = new List<int>();
            GameSessionOwner? owner = null;
            var (_, run, session) = RunWith(content, 934, (_, s) => { owner = s; return World() with { Kill = _ => { seen.Add(owner!.QueryHeroEffects()!.Effects.Count(e => e.Number == 5)); return true; } }; }, effects: true);
            using var _ = session;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { 1 }, seen, "the effect was on the hero's list when the kill ran");
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void A_damage_runs_before_the_add_effect_after_it()
    {
        WithContent(content =>
        {
            var seen = new List<int>();
            GameSessionOwner? owner = null;
            var (_, run, session) = RunWith(content, 935, (_, s) => { owner = s; return World() with { ScriptDamage = (_, _, _, _) => { seen.Add(owner!.QueryHeroEffects()!.Effects.Count(e => e.Number == 5)); return "damaged"; } }; }, effects: true);
            using var _ = session;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { 0 }, seen, "the finish applies effects before object states; at the line the damage comes first");
            Assert.AreEqual(1, session.QueryHeroEffects()!.Effects.Count(e => e.Number == 5));
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void An_add_effect_the_host_cannot_plan_is_collected_and_holds_the_damage_after_it_back()
    {
        WithContent(content =>
        {
            var damaged = 0;
            var (_, run, session) = RunWith(content, 937, (_, _) => World() with { ScriptDamage = (_, _, _, _) => { damaged++; return "damaged"; } }, effects: false);
            using var _ = session;
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, run.Outcome, run.Detail);
            Assert.AreEqual(0, damaged, "the refused run applied nothing of its collected requests");
            Assert.AreEqual(1, Effects(run).EffectChanges.Count);
            Assert.AreEqual(1, Effects(run).ObjectStates.Count, "the damage after the collected effect stays collected (action order)");
        });
    }

    [TestMethod]
    public void A_later_line_reads_the_hit_points_the_damage_left_in_the_host()
    {
        WithContent(content =>
        {
            var hp = 20;
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 938);
            var entity = AreaUseScriptHost.EntityId(npc);
            var world = World() with { ScriptDamage = (_, amount, _, _) => { hp -= amount; return "damaged"; }, Vitals = code => code == entity ? new AreaScriptVitals(hp, 20, 0, 0, 0) : null };
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.IsTrue(host.GlobalFlag(AtLineFlag), "the line after the damage read 15 hit points");
            AssertNothingStateCollected(run);
        });
    }

    [TestMethod]
    public void An_unresistable_damage_and_a_heal_of_poison_apply_at_their_line()
    {
        WithContent(content =>
        {
            var log = new List<string>();
            AreaUseScriptHost? host = null;
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 939);
            var world = World() with { ScriptDamage = (_, _, _, unresistable) => { log.Add($"damage unresistable={unresistable} flag={host!.GlobalFlag(MarkerFlag)}"); return "damaged"; } };
            host = new(session, 1, [npc], [], content, world);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { "damage unresistable=True flag=False" }, log);
            AssertNothingStateCollected(run);

            using var session2 = ConversationSessionFixture.CreateWithHero();
            var poison = new List<string>();
            var npc2 = Row(2, NpcType, ScrPoint.Heartbeat, 940);
            AreaUseScriptHost? host2 = null;
            var world2 = World() with { ScriptHealLife = (_, fatigue, level) => { poison.Add($"poison {level} flag={host2!.GlobalFlag(MarkerFlag)}"); return "healed"; } };
            host2 = new(session2, 1, [npc2], [], content, world2);
            var run2 = host2.RunHeartbeat(npc2, ScrPoint.Heartbeat, session2.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run2.Outcome, run2.Detail);
            CollectionAssert.AreEqual(new[] { "poison 2 flag=False" }, poison);
            AssertNothingStateCollected(run2);
        });
    }

    [TestMethod]
    public void A_remove_effect_applies_at_its_line_after_the_add_before_the_kill()
    {
        WithContent(content =>
        {
            var seen = new List<int>();
            GameSessionOwner? owner = null;
            var (_, run, session) = RunWith(content, 941, (_, s) => { owner = s; return World() with { Kill = _ => { seen.Add(owner!.QueryHeroEffects()!.Effects.Count(e => e.Number == 5)); return true; } }; }, effects: true);
            using var _ = session;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { 0 }, seen, "added and removed before the kill ran");
            AssertNothingStateCollected(run);
        });
    }
}
