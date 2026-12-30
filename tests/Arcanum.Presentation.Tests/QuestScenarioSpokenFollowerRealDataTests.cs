using Arcanum.Data.Characters;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenarios (<c>DAT_ROOT</c>, the game folder): a dialog NPC of Shrouded Hills that joins the hero outside a dialog (Dominate Will, a script's join) has its companion body in the next frame,
/// while a join in a dialog is taken at the dialog's end (<see cref="AreaLedMapNpcBodies.Changed"/>). Ids only; no game text is read.
/// </summary>
[TestClass]
public sealed class QuestScenarioSpokenFollowerRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const int DominateWill = 39;
    private static readonly CellCoord Start = new(90226, 84176); // Shrouded Hills

    // The people near turn on the caster and the dominated NPC fights for them, so the walk begins at once: later it may be dead.
    [TestMethod, TestCategory("RealData")]
    [DataRow(1039, true)]
    [DataRow(1961, true)]
    [DataRow(1039, false)]
    [DataRow(1961, false)]
    public void A_dialog_npc_that_joins_outside_a_dialog_follows_the_hero(int script, bool spell)
    {
        using var world = Open();
        if (world is null) return;
        var npc = Npc(world, script);
        var stood = world.CellOf(npc)!.Value;
        Join(world, npc, spell);
        AssertCompanion(world, npc);
        WalkAway(world);
        Assert.IsTrue(world.WaitUntil(() => world.CellOf(npc) != stood, 200), $"it left its place: {stood} hero {world.HeroCell}");
        Assert.IsTrue(Distance(world.CellOf(npc)!.Value, world.HeroCell) < Distance(stood, world.HeroCell), $"towards the hero: {stood} -> {world.CellOf(npc)} hero {world.HeroCell}");
        if (spell) return;
        Leave(world, npc, spell);
        AssertRunByTheHost(world, npc);
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "one rebuild, not one a frame");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(1039, true)]
    [DataRow(1961, true)]
    [DataRow(1039, false)]
    [DataRow(1961, false)]
    public void A_dialog_npc_led_outside_a_dialog_has_its_body_and_its_pass_and_is_the_hosts_again_after_the_leave(int script, bool spell)
    {
        using var world = Open();
        if (world is null) return;
        var npc = Npc(world, script);
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == npc) && !InGroup(world, npc), "free, it is the AI host's own NPC");
        var host = world.Ai;
        Join(world, npc, spell);
        AssertCompanion(world, npc);
        Assert.AreSame(host, world.Ai, "the AI host goes on, so no other critter's run ends");
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "an unchanged party builds no new group");
        Leave(world, npc, spell);
        AssertRunByTheHost(world, npc);
        Join(world, npc, spell);
        AssertCompanion(world, npc);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_casters_death_ends_the_spell_and_the_dialog_npc_is_the_hosts_own_again()
    {
        using var world = Open();
        if (world is null) return;
        var npc = Npc(world, 1039);
        Dominate(world, npc, world.CellOf(npc)!.Value);
        Assert.IsTrue(InGroup(world, npc));
        world.SpellCaster.EndMaintainedSpells(SessionSpellCaster.Hero); // what the hero's death calls
        world.Frames(1);
        Assert.IsFalse(Follows(world, npc), "the spell is over");
        AssertRunByTheHost(world, npc);
    }

    [TestMethod, TestCategory("RealData")]
    public void A_dominated_dialog_npc_is_a_companion_after_a_load()
    {
        using var world = Open();
        if (world is null) return;
        var npc = Npc(world, 1039);
        Join(world, npc, spell: true);
        world.SaveAndLoad();
        world.StartAi();
        world.Frames(1);
        Assert.IsTrue(Follows(world, npc), "the load keeps it in the party");
        AssertCompanion(world, npc);
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "the load builds the group once");
    }

    // The map changes before anything else bound the group again.
    [TestMethod, TestCategory("RealData")]
    public void A_dominated_dialog_npc_goes_with_the_hero_to_another_place()
    {
        using var world = Open();
        if (world is null) return;
        var npc = Npc(world, 1039);
        Join(world, npc, spell: true);
        using var next = world.Land(new(92958, 82592));
        next.StartAi();
        next.Frames(1);
        Assert.IsTrue(Follows(next, npc), "it is in the party still");
        AssertCompanion(next, npc);
        Assert.IsTrue(Distance(next.CellOf(npc)!.Value, next.HeroCell) <= 6, $"it stands with the hero: {next.CellOf(npc)} hero {next.HeroCell}");
    }

    // Led by a script: a dominated one fights the people of the town, and a fighter refuses a talk.
    [TestMethod, TestCategory("RealData")]
    public void A_talk_with_a_dialog_npc_that_was_led_outside_a_dialog_leaves_its_body_in_the_group()
    {
        using var world = Open();
        if (world is null) return;
        var npc = Npc(world, 1039);
        Join(world, npc, spell: false);
        var bound = world.Group();
        world.Dialog.Request(world.Talk.Speakers.First(s => AreaConversationState.EntityId(s.Row) == npc));
        Assert.IsNotNull(world.Dialog.Open, world.Dialog.LastNotice);
        world.Frames(3);
        world.Dialog.Flow.EndConversation(world.Dialog.Open, resume: false);
        world.Frames(1);
        Assert.AreSame(bound, world.Group(), "a talk that changes nothing builds no new group");
        AssertCompanion(world, npc);
    }

    // The JO and LV of a line change the party while the window is open; the group follows at the dialog's end.
    [TestMethod, TestCategory("RealData")]
    public void A_join_and_a_leave_in_a_dialog_build_the_group_once_at_its_end()
    {
        using var world = Open();
        if (world is null) return;
        var session = world.Session;
        var npc = Npc(world, 1039);
        foreach (var joins in new[] { true, false })
        {
            var before = world.Group();
            world.Dialog.Request(world.Talk.Speakers.First(s => AreaConversationState.EntityId(s.Row) == npc));
            Assert.IsNotNull(world.Dialog.Open, world.Dialog.LastNotice);
            var party = joins ? session.ForceJoinParty(session.Version, npc).Disposition : session.LeaveParty(session.Version, npc, new(Force: true)).Disposition;
            Assert.AreEqual(GameSessionDisposition.Changed, party);
            world.Frames(3);
            Assert.AreSame(before, world.Group(), "the group waits for the dialog's end");
            world.Dialog.Flow.EndConversation(world.Dialog.Open, resume: false);
            var after = world.Group();
            Assert.AreNotSame(before, after, "the dialog's end builds it");
            Assert.AreEqual(joins, InGroup(world, npc));
            world.Frames(5);
            Assert.AreSame(after, world.Group(), "and nothing builds it a second time");
        }
    }

    private static QuestWorld? Open()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, Start, premade: "human-male");
        world.StartAi();
        world.Frames(2);
        return world;
    }

    private static string Npc(QuestWorld world, int script) =>
        AreaConversationState.EntityId(AreaConversationHost.FindSpeakers(world.Area.Snapshot).First(s => s.ScriptId == script).Row);

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // Asked in the frame after the join, once the AI host took the changed group.
    private static void AssertCompanion(QuestWorld world, string npc)
    {
        Assert.IsTrue(InGroup(world, npc), "it has a body in the companion group in the next frame");
        world.Frames(1);
        Assert.IsTrue(world.Ai.RunCompanions.Contains(npc), "the AI host runs it as a follower");
        var pass = world.Session.RunAiPass(world.Session.Version, npc, world.Ai);
        Assert.IsNotNull(pass.Pass, $"its pass ran: {pass.Failure}");
        Assert.AreNotEqual(AiGateStop.Dead, pass.Pass.Gate?.Stop, "its pass does not end as dead");
    }

    // One that left on its map data's cell is the host's own NPC; one that left elsewhere stays a free body of the group, which the host runs too.
    private static void AssertRunByTheHost(QuestWorld world, string npc)
    {
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == npc) || world.Ai.RunCompanions.Contains(npc), "the AI host runs it");
        Assert.IsFalse(world.Ai.Scene.LedOut.Contains(npc) || world.Ai.Gone(npc), "the AI host does not hold it as led or gone");
        Assert.IsNotNull(world.Session.RunAiPass(world.Session.Version, npc, world.Ai).Pass, "its pass runs");
    }

    private static void WalkAway(QuestWorld world)
    {
        var from = world.HeroCell;
        foreach (var (x, y) in new[] { (-10, 0), (10, 0), (0, -10), (0, 10), (-8, -8), (8, 8) })
        {
            world.WalkTo(new(from.X + x, from.Y + y), 300);
            if (Math.Max(Math.Abs(world.HeroCell.X - from.X), Math.Abs(world.HeroCell.Y - from.Y)) >= 6) return;
        }
        Assert.Fail($"the hero walks away from {from}: {world.HeroCell}");
    }

    // Returns in the frame after the leave.
    private static void Leave(QuestWorld world, string npc, bool spell)
    {
        if (spell) world.SpellCaster.EndMaintainedSpells(SessionSpellCaster.Hero);
        else Assert.AreEqual(GameSessionDisposition.Changed, world.Session.LeaveParty(world.Session.Version, npc, new(Force: true)).Disposition);
        world.Frames(1);
        Assert.IsFalse(Follows(world, npc), "it left the party");
    }

    // Returns in the frame after the join.
    private static void Join(QuestWorld world, string npc, bool spell)
    {
        if (spell) { Dominate(world, npc, world.CellOf(npc)!.Value); return; }
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ForceJoinParty(world.Session.Version, npc).Disposition, "it joins as a script joins it");
        world.Frames(1);
    }

    // Returns in the frame after the one the spell took hold in.
    private static void Dominate(QuestWorld world, string npc, CellCoord stood)
    {
        // Beside it: the spell needs a line of fire.
        world.Place(Enumerable.Range(0, 8).Select(d => Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(stood, (NeighborDirection)d)).First(world.Actions.Place));
        world.UseSpells();
        // The hero's willpower is below the spell's minimum: a made-up effect adds to it (a second one of the same id changes nothing).
        world.Session.AddHeroEffect(world.Session.Version, new(399, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 12)]), EffectCause.Item);
        var cast = world.HeroCast(DominateWill, npc, SpellLocation.None, byScript: true, unresistable: true);
        for (var step = 0; step < 200 && !Follows(world, npc); step++) world.Frames(1);
        Assert.IsTrue(Follows(world, npc), $"the spell made it the hero's follower: {cast}");
        world.Frames(1);
    }

    private static bool Follows(QuestWorld world, string npc) => world.Session.QueryParty().Followers.Any(f => f.Entity == npc);

    private static bool InGroup(QuestWorld world, string entity) => world.Group()?.Companions.Any(c => c.Entity == entity) == true;
}
