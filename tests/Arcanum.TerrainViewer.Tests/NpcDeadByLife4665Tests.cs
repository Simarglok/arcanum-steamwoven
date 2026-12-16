using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-WORLD-4665 (ledger LR12): the readers of the NPC death mark that implement a caller of the original's dead test 0x45D8D0 (maximum hit
/// points minus damage at or below 0) call an NPC whose maximum fell to or under its damage with no death dead: the session's
/// <see cref="GameSessionOwner.QueryNpcDeadByLife"/>, the script condition and the dialog gates (0x4451B0, 0x4449B0), the restock (0x463C60),
/// the can-speak test (0x4AD800) and the waiting followers' level step (0x4A69C0), in both rule modes. The invented NPC of
/// <see cref="AreaAiRouteTests"/> (constitution 20 takes no poison, so a stat write lowers it first) is poisoned under a damage it carried alive.
/// </summary>
[TestClass]
public sealed class NpcDeadByLife4665Tests
{
    private const int Map = AreaAiRouteTests.Map;

    private sealed record World(GameSessionOwner Session, AreaInventoryHost Inventory, AreaCombatHost Combat, AreaObjectRecord Row, string Npc) : IDisposable
    {
        public ScrObjectRef Ref => new(Map, Npc);
        public SessionLifeTarget Target => Combat.Build(Session, Npc).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
        public void Dispose() => Session.Dispose();
    }

    private sealed class NoScreen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (0, 0);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    private static World Open(RuleMode rules, bool linked = true)
    {
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(Map), AreaAiRouteTests.HeroCell, NeighborDirection.XPlus), Hero: hero, Rules: rules, AutoLevel: AreaAdvancementTests.Rules()));
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        var row = AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1));
        var npc = "oid:" + row.Key.ObjectIdSha256;
        var map = new AreaInventoryMap(Map, new([new(npc, SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [npc] = row });
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        if (linked) WorldAssembly.LinkNpcLives(session, () => combat);
        return new(session, inventory, combat, row, npc);
    }

    // One hit point left, then poison lowers the maximum under the damage: no death runs, so no mark.
    private static void Fall(World world)
    {
        var session = world.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, new SessionMapId(Map), world.Npc, (int)CharacterStat.Constitution, 5).Disposition);
        var max = session.QueryLife(world.Target).View!.Status.MaxHitPoints;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, world.Target, new LifeDamage { HitPoints = max - 1 }).Disposition);
        Assert.IsFalse(session.QueryNpcDeadByLife(world.Npc), "one hit point left is alive");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetPoisonLevel(session.Version, world.Target, 500).Disposition);
        Assert.IsTrue(session.QueryLife(world.Target).View!.Status.IsDead);
        Assert.IsFalse(session.QueryNpcDead(world.Npc), "no death ran, so no mark");
    }

    private static void Cure(World world) =>
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetPoisonLevel(world.Session.Version, world.Target, 0).Disposition);

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_session_dead_test_counts_a_fallen_maximum_once_per_change(RuleMode rules)
    {
        using var world = Open(rules);
        var session = world.Session;
        Fall(world);
        Assert.IsTrue(session.QueryNpcDeadByLife(world.Npc));
        var evaluations = session.NpcLifeEvaluations;
        for (var i = 0; i < 50; i++) Assert.IsTrue(session.QueryNpcDeadByLife(world.Npc));
        Assert.AreEqual(evaluations, session.NpcLifeEvaluations, "evaluated once per change of the life, not per call");
        Cure(world);
        Assert.IsFalse(session.QueryNpcDeadByLife(world.Npc), "a cured NPC is alive again");
        Assert.AreEqual(evaluations + 1, session.NpcLifeEvaluations);

        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, world.Target).Disposition);
        Assert.IsTrue(session.QueryNpcDeadByLife(world.Npc), "the death mark answers first");
        Assert.AreEqual(evaluations + 1, session.NpcLifeEvaluations, "a marked NPC builds no life");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void Without_a_life_target_the_mark_alone_answers(RuleMode rules)
    {
        using var world = Open(rules, linked: false);
        WorldAssembly.LinkNpcLives(world.Session, () => world.Combat);
        Fall(world);
        world.Session.NpcLifeTarget = null;
        Assert.IsFalse(world.Session.QueryNpcDeadByLife(world.Npc), "no host to build the life: the mark alone");
        WorldAssembly.LinkNpcLives(world.Session, () => null);
        Assert.IsFalse(world.Session.QueryNpcDeadByLife(world.Npc), "no combat host built yet");
        WorldAssembly.LinkNpcLives(world.Session, () => world.Combat);
        Assert.IsTrue(world.Session.QueryNpcDeadByLife(world.Npc), "a new hook forgets the answers known");
    }

    // The same hook whose host is not built yet, then is: a miss is not kept, so the built host answers with no change of the life.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_host_built_after_a_miss_answers_under_the_same_hook(RuleMode rules)
    {
        using var world = Open(rules);
        Fall(world);
        AreaCombatHost? host = null;
        WorldAssembly.LinkNpcLives(world.Session, () => host);
        var evaluations = world.Session.NpcLifeEvaluations;
        Assert.IsFalse(world.Session.QueryNpcDeadByLife(world.Npc), "no host yet: the mark alone");
        Assert.AreEqual(evaluations, world.Session.NpcLifeEvaluations, "a miss is no evaluation kept");
        host = world.Combat;
        Assert.IsTrue(world.Session.QueryNpcDeadByLife(world.Npc));
        Assert.AreEqual(evaluations + 1, world.Session.NpcLifeEvaluations);
    }

    // 0x4451B0 case 22 (is dead) and 0x4449B0's dead gate of point 9.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_script_condition_and_the_dialog_gates_call_it_dead(RuleMode rules)
    {
        using var world = Open(rules);
        var use = new AreaUseScriptHost(world.Session, Map, [world.Row], [], null, null);
        var speaker = new AreaSpeaker(0, world.Row, 0, world.Row.WorldX!.Value, world.Row.WorldY!.Value);
        var map = new SessionMapId(Map);
        var talk = new AreaScriptHost(world.Session, map, [speaker], new AreaConversationState(world.Session, map, [world.Npc], 50), null);
        Assert.AreEqual(false, use.IsDead(world.Ref));
        Assert.AreEqual(ScrDialogState.Normal, use.DialogState(world.Ref));
        Assert.AreEqual(ScrDialogState.Normal, talk.DialogState(world.Ref));
        Fall(world);
        Assert.AreEqual(true, use.IsDead(world.Ref));
        Assert.AreEqual(ScrDialogState.Dead, use.DialogState(world.Ref));
        Assert.AreEqual(ScrDialogState.Dead, talk.DialogState(world.Ref), "the speaker's own dead gate");
        Cure(world);
        Assert.AreEqual(false, use.IsDead(world.Ref));
        Assert.AreEqual(ScrDialogState.Normal, talk.DialogState(world.Ref));
    }

    // 0x463C60: the restock skips a dead NPC holder.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_restock_calls_the_holder_dead(RuleMode rules)
    {
        using var world = Open(rules);
        var restock = new AreaRestockHost(world.Session, world.Inventory, null, new NoScreen());
        Assert.IsFalse(restock.Facts(new(Map), world.Npc)!.Value.Dead);
        Fall(world);
        Assert.IsTrue(restock.Facts(new(Map), world.Npc)!.Value.Dead);
    }

    // 0x4AD800: the can-speak test's head asks the dead test (a dead NPC speaks only with the spoken-with-dead flag).
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_can_speak_test_calls_it_dead(RuleMode rules)
    {
        using var world = Open(rules);
        var speaker = new AreaSpeaker(0, world.Row, 0, world.Row.WorldX!.Value, world.Row.WorldY!.Value);
        var test = new AreaCanSpeak(() => world.Session, () => world.Combat, () => null, _ => false);
        Assert.IsFalse(test.Facts(world.Session, speaker, world.Npc).Dead);
        Assert.AreEqual(1, test.LifeEvaluations, "one life evaluation per call");
        Fall(world);
        var session = world.Session.NpcLifeEvaluations;
        Assert.IsTrue(test.Facts(world.Session, speaker, world.Npc).Dead);
        Assert.AreEqual(2, test.LifeEvaluations, "the dead and the unconscious test share the one evaluation");
        Assert.AreEqual(session, world.Session.NpcLifeEvaluations, "no second evaluation through the session");
    }

    // 0x4A69C0: the waiting followers' pass skips a dead follower (its sheet is never asked); the array loop has no dead test (left as it was).
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_waiting_follower_with_a_fallen_maximum_gets_no_level_step(RuleMode rules)
    {
        using var world = Open(rules);
        var session = world.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, world.Npc).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, world.Npc).Disposition);
        var award = new SessionExperienceAward(2100, 1, 1, new(1, 2));
        var asked = new List<string>();
        (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)? Sheet(string entity) { asked.Add(entity); return null; }
        AreaWaitingPlace Place(string entity) => new(false, (1, 0));
        Fall(world);
        var report = AreaAdvancement.LevelFollowers(session, award, Sheet, Place);
        Assert.AreEqual(0, asked.Count, "the dead follower's sheet is not read");
        Assert.AreEqual(0, report.Raised.Count + report.Deferred.Count);
        Cure(world);
        AreaAdvancement.LevelFollowers(session, award, Sheet, Place);
        CollectionAssert.Contains(asked, world.Npc, "a living waiting follower next to the PC is asked for its sheet");
    }
}
