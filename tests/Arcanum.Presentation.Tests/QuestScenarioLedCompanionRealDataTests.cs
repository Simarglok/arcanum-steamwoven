using Arcanum.Data.Area;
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
/// Opt-in ARC-AI-6528 scenarios (<c>DAT_ROOT</c>, the game folder): a map NPC without a dialog that joins the hero outside a dialog, and a companion that a script destroys, change the quest kit's companion
/// group in the next frame, as the viewer's (<c>SyncLedMapNpcCompanions</c>, <c>SyncDestroyedCompanions</c>).
/// </summary>
[TestClass]
public sealed class QuestScenarioLedCompanionRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    // The cave and the critter of ARC-RENDER-5795's Dominate Will scenario.
    private const string Cave = "Void - Cave of Kriggyrd's Falchion";
    private const int DominateWill = 39, Cavern = 27337;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static int Distance(CellCoord a, CellCoord b) => (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    [TestMethod, TestCategory("RealData")]
    [DataRow(true)]
    [DataRow(false)]
    public void A_map_npc_that_joined_outside_a_dialog_runs_its_pass_and_follows_the_hero(bool spell)
    {
        using var world = Open(spell ? Cave : Map);
        if (world is null) return;
        var session = world.Session;
        var npc = (spell ? Dominated(world) : world.LedCandidate("")) ?? throw new AssertFailedException("the window has an NPC without a dialog to lead");
        var stood = world.CellOf(npc)!.Value;
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == npc) && !InGroup(world, npc), "free, it is the AI host's own NPC");
        var host = world.Ai;
        if (spell) Dominate(world, npc, stood);
        else Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition, "it joins as a script joins it");
        world.Frames(1);
        Assert.IsTrue(InGroup(world, npc), "it has a body in the companion group");
        Assert.IsTrue(world.Ai.RunCompanions.Contains(npc), "the AI host runs it as a follower");
        var pass = session.RunAiPass(session.Version, npc, world.Ai);
        Assert.IsNotNull(pass.Pass, $"its pass ran: {pass.Failure}");
        Assert.AreNotEqual(AiGateStop.Dead, pass.Pass.Gate?.Stop, "its pass does not end as dead");
        Assert.AreSame(host, world.Ai, "the AI host goes on, so no other critter's run ends");
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "an unchanged party builds no new group");
        if (spell) return; // the spell ends before a longer walk does

        var start = world.HeroCell;
        // West: the way east ends beside a taken tile, where a creature attacks the waiting hero.
        Assert.IsTrue(world.WalkTo(new(start.X - 14, start.Y), 600), $"the hero walked away: {start} to {world.HeroCell}");
        Assert.IsTrue(world.WaitUntil(() => Distance(world.CellOf(npc)!.Value, world.HeroCell) <= 6, 400), $"it followed the hero: {world.CellOf(npc)} hero {world.HeroCell}");
        var stands = world.CellOf(npc)!.Value;
        Assert.AreNotEqual(stood, stands, "it left its place");
        Assert.IsTrue(Distance(stood, world.HeroCell) > 6, $"where it stood is far from the hero: {stood}");
        Console.WriteLine($"ARC-AI-6528 apart={Distance(stood, start)} {stood} -> {stands} hero {world.HeroCell}");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(true)]
    [DataRow(false)]
    public void A_companion_that_a_script_destroyed_leaves_the_group_in_the_next_frame(bool speaks)
    {
        using var world = Open(Map);
        if (world is null) return;
        var session = world.Session;
        var gone = speaks ? Speaker(world) : world.JoinLedNpc("") ?? throw new AssertFailedException("the window has an NPC without a dialog to lead");
        var stays = world.JoinLedNpc(gone) ?? throw new AssertFailedException("the window has a second NPC to lead");
        world.Frames(20);
        Assert.IsTrue(InGroup(world, gone) && InGroup(world, stays), "both are companions");
        var host = world.Ai;
        var stood = world.CellOf(stays);
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyMapNpc(session.Version, new(world.MapNumber), gone, world.CellOf(gone)!.Value, scripts: world.Inventory.ItemScripts(session)).Disposition, "a script destroys it");
        world.Frames(1);
        Assert.IsFalse(InGroup(world, gone), "the group holds it no more");
        Assert.IsFalse(world.Ai.RunCompanions.Contains(gone), "the AI host runs it as a follower no more");
        Assert.IsTrue(world.Ai.Gone(gone) && world.Ai.HoldsNoCell(gone), "to the AI host it is gone and holds no cell");
        Assert.IsTrue(InGroup(world, stays) && Distance(world.CellOf(stays)!.Value, stood!.Value) <= 1, "the other companion goes on from where it stood");
        Assert.AreSame(host, world.Ai, "the AI host goes on");
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "one rebuild, not one a frame");
    }

    // It leaves on its map data's cell and facing, so no placement keeps it in the group; the set of NPCs the hero has led stays the same through the leave and the second join.
    [TestMethod, TestCategory("RealData")]
    [DataRow(true)]
    [DataRow(false)]
    public void A_map_npc_that_left_and_joins_again_outside_a_dialog_has_its_body_again(bool boundBetween)
    {
        using var world = Open(Map);
        if (world is null) return;
        var session = world.Session;
        var npc = world.LedCandidate("") ?? throw new AssertFailedException("the window has an NPC without a dialog to lead");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition, "it joins as a script joins it");
        world.Frames(1);
        Assert.IsTrue(InGroup(world, npc), "it has a body in the companion group");
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, npc, new(Force: true)).Disposition, "it leaves as at a spell's end");
        world.Frames(1);
        if (boundBetween) world.CompanionsChanged(); // a dialog's end
        world.Frames(1);
        Console.WriteLine($"after the leave: in the group {InGroup(world, npc)}, the AI host's own {world.Ai.Scene.Npcs.Any(n => n.Entity == npc)}");
        Assert.IsTrue(!InGroup(world, npc) && world.Ai.Scene.Npcs.Any(n => n.Entity == npc), "free on its own cell, it is the AI host's own NPC again");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition, "it joins again");
        world.Frames(1);
        Assert.IsTrue(InGroup(world, npc), "it has a body in the companion group again");
        Assert.IsTrue(world.Ai.RunCompanions.Contains(npc), "the AI host runs it as a follower again");
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "an unchanged party builds no new group");
    }

    // The hero led it away from its map data's cell first, so the cell it lies on is the one it died on and no other.
    [TestMethod, TestCategory("RealData")]
    [DataRow(true)]
    [DataRow(false)]
    public void A_companion_that_dies_leaves_the_group_in_the_next_frame_and_one_that_is_raised_comes_back(bool speaks)
    {
        using var world = Open(Map);
        if (world is null) return;
        var session = world.Session;
        var npc = speaks ? Speaker(world) : world.JoinLedNpc("") ?? throw new AssertFailedException("the window has an NPC without a dialog to lead");
        var stays = world.JoinLedNpc(npc) ?? throw new AssertFailedException("the window has a second NPC to lead");
        world.Frames(1);
        var stood = world.CellOf(npc)!.Value;
        var start = world.HeroCell;
        Assert.IsTrue(world.WalkTo(new(start.X - 14, start.Y), 600), $"the hero walked away: {start} to {world.HeroCell}");
        Assert.IsTrue(world.WaitUntil(() => world.CellOf(npc)!.Value != stood, 400), "it followed the hero");
        Assert.IsTrue(InGroup(world, npc) && InGroup(world, stays), "both are companions");
        var host = world.Ai;
        var life = world.Combat.Build(session, npc).Combat!.Target;

        var died = world.CellOf(npc)!.Value;
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, life).Disposition);
        world.Frames(1);
        Assert.IsFalse(InGroup(world, npc), "the group holds the dead one no more");
        Assert.IsFalse(world.Ai.RunCompanions.Contains(npc), "the AI host runs it as a follower no more");
        Assert.AreEqual(died, world.CellOf(npc), "it lies on the cell it died on");
        Assert.AreEqual(died, AreaCompanionPlacement.Decode(session.QueryMapChange(new(world.MapNumber), AreaCompanionPlacement.Key(npc))!.Value)!.Value.World, "and is recorded there");
        Assert.IsTrue(InGroup(world, stays), "the other companion stays");
        var bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "one rebuild, not one a frame");
        Assert.AreEqual(died, world.CellOf(npc), "it lies there still");

        Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        world.Frames(1);
        Assert.IsTrue(InGroup(world, npc), "raised, it is a companion again");
        Assert.IsTrue(world.Ai.RunCompanions.Contains(npc), "the AI host runs it as a follower again");
        Assert.IsTrue(Distance(died, world.CellOf(npc)!.Value) <= 1, $"it goes on from where it lay: {died} to {world.CellOf(npc)}");
        Assert.AreSame(host, world.Ai, "the AI host goes on");
        bound = world.Group();
        world.Frames(5);
        Assert.AreSame(bound, world.Group(), "one rebuild, not one a frame");

        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, life).Disposition);
        world.Frames(1);
        Assert.IsFalse(InGroup(world, npc), "a second death counts as the first");
    }

    // A script of a line can kill or raise a companion while the window is open.
    [TestMethod, TestCategory("RealData")]
    public void A_companion_that_dies_or_is_raised_during_a_dialog_leaves_and_comes_back_while_it_is_open()
    {
        using var world = Open(Map);
        if (world is null) return;
        var session = world.Session;
        var talks = Speaker(world);
        var npc = world.JoinLedNpc(talks) ?? throw new AssertFailedException("the window has an NPC without a dialog to lead");
        world.Frames(1);
        world.Dialog.Request(world.Talk.Speakers.First(s => AreaConversationState.EntityId(s.Row) == talks));
        Assert.IsNotNull(world.Dialog.Open, world.Dialog.LastNotice);
        var life = world.Combat.Build(session, npc).Combat!.Target;
        var died = world.CellOf(npc);
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, life).Disposition);
        world.Frames(1);
        Assert.AreEqual((false, died), (InGroup(world, npc), world.CellOf(npc)));
        Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        world.Frames(1);
        Assert.IsTrue(InGroup(world, npc) && InGroup(world, talks));
        Assert.IsNotNull(world.Dialog.Open, "the talk goes on");
    }

    private static QuestWorld? Open(string map)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, map, map == Map ? CrashSite : QuestWorld.MapStart(root, map), premade: "human-male");
        world.StartAi();
        world.Frames(2);
        return world;
    }

    // The first dialog speaker of the window the group can hold once it joined.
    private static string Speaker(QuestWorld world)
    {
        foreach (var speaker in AreaConversationHost.FindSpeakers(world.Area.Snapshot))
        {
            var entity = AreaConversationState.EntityId(speaker.Row);
            if (world.Session.ForceJoinParty(world.Session.Version, entity).Disposition != GameSessionDisposition.Changed) continue;
            world.BindFollowers();
            if (InGroup(world, entity)) return entity;
            world.Session.LeaveParty(world.Session.Version, entity, new(Force: true));
        }
        throw new AssertFailedException("the window has a speaker that can be a companion");
    }

    private static string? Dominated(QuestWorld world) => world.Area.Snapshot.Objects.Where(o => o.PrototypeNumber == Cavern && o.Scope == AreaScope.Core && o.WorldX is not null)
        .OrderBy(o => Math.Abs(o.WorldX!.Value - world.HeroCell.X) + Math.Abs(o.WorldY!.Value - world.HeroCell.Y)).Select(AreaConversationState.EntityId).FirstOrDefault();

    private static void Dominate(QuestWorld world, string npc, CellCoord stood)
    {
        // Beside it: the spell needs a line of fire.
        world.Place(new(stood.X + 1, stood.Y));
        world.UseSpells();
        // The hero's willpower is below the spell's minimum: a made-up effect adds to it.
        Assert.AreEqual(GameSessionFailure.None, world.Session.AddHeroEffect(world.Session.Version, new(399, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 12)]), EffectCause.Item).Failure);
        var cast = world.HeroCast(DominateWill, npc, SpellLocation.None, byScript: true, unresistable: true);
        for (var step = 0; step < 200 && !Follows(world, npc); step++) world.Frames(1);
        Assert.IsTrue(Follows(world, npc), $"the spell made it the hero's follower: {cast}");
    }

    private static bool Follows(QuestWorld world, string npc) => world.Session.QueryParty().Followers.Any(f => f.Entity == npc);

    private static bool InGroup(QuestWorld world, string entity) => world.Group()?.Companions.Any(c => c.Entity == entity) == true;
}
