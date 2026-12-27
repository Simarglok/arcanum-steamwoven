using System.Globalization;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) of a follower's loyalty on a long way with the hero (ledger OL18 to OL21): a townsman with the ordinary limits of the installed AI rows joins unforced and goes round the square of Shrouded Hills
/// with him, before and after an evil deed or a fall of his reaction. He keeps following as long as his follow check passes and leaves at the first pass without a run once it refuses. (Virgil's row has limits no
/// alignment and no ordinary reaction reaches.) The NPCs' AI is held, so no fight ends the way.
/// </summary>
[TestClass]
public sealed class QuestScenarioCompanionLoyaltyRealDataTests
{
    private const int Townsman = 1960, StallFrames = 200;
    private static readonly CellCoord Town = new(90226, 84176);
    // Tiles in the open around the hero's first one, a way of about 80 tiles in all.
    private static readonly CellCoord[] Tour = [new(12, 3), new(16, 12), new(3, 12), new(-8, -8), new(8, -8), new(0, 0)];

    [TestMethod, TestCategory("RealData")]
    public void An_evil_deed_costs_the_follower_only_when_his_check_refuses_in_Original() => Play(RuleMode.Original, evil: true);

    [TestMethod, TestCategory("RealData")]
    public void A_low_reaction_costs_the_follower_only_when_his_check_refuses_in_Original() => Play(RuleMode.Original, evil: false);

    [TestMethod, TestCategory("RealData")]
    public void An_evil_deed_costs_the_follower_only_when_his_check_refuses_in_Steamwoven() => Play(RuleMode.Steamwoven, evil: true);

    [TestMethod, TestCategory("RealData")]
    public void A_low_reaction_costs_the_follower_only_when_his_check_refuses_in_Steamwoven() => Play(RuleMode.Steamwoven, evil: false);

    private static void Play(RuleMode mode, bool evil)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, Town);
        world.UseRules(mode);
        var follower = world.JoinSpeaker(Townsman);
        AreaCompanion Now() => world.Group()!.Companions.Single(c => c.Entity == follower);
        PartyConsentFacts Facts() => AreaCompanionLoyalty.Facts(world.Session, Now(), world.Talk.State!) ?? throw new AssertFailedException("no facts");
        // A forced follower never leaves: he joins again by the check.
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.LeaveParty(world.Session.Version, follower, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.JoinParty(world.Session.Version, follower, Facts(), force: false).Disposition);
        world.StartAi();
        world.NpcsAct = false;
        world.Actions.UseGait(MovementGait.Run);
        world.Group()!.HeldByAi = _ => false;

        int passes = 0, steps = 0, frames = 0;
        var tick = Now().NextAiTick;
        void Frame()
        {
            world.Frames(1); frames++;
            world.Session.Heal(world.Session.Version, world.Combat.Build(world.Session, world.MapNumber, follower).Combat!.Target, new LifeHeal { Full = true });
            if (Now().NextAiTick is not { } next || next.Equals(tick)) return;
            tick = next; passes++;
            if (!Now().FollowGoal) steps++;
        }
        void Way()
        {
            foreach (var next in Tour.Select(d => new CellCoord(Town.X + d.X, Town.Y + d.Y)))
            {
                for (var tries = 0; tries < 4 && FollowDistanceRules.Distance(world.HeroCell, next) > 2; tries++)
                {
                    world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(next.X, next.Y)), false));
                    for (var i = 0; i < StallFrames && world.Actions.Runs.WalkRun is not null; i++) Frame();
                }
                Assert.IsTrue(FollowDistanceRules.Distance(world.HeroCell, next) <= 2, $"the hero stands at {world.HeroCell} on the way to {next}");
            }
            for (var i = 0; i < 40; i++) Frame();
        }
        int Settled(string what) => world.Log.Of("loyalty").Count(e => e.Detail.Contains(what, StringComparison.Ordinal));
        void Set(int to)
        {
            if (evil) { Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ChangeHeroAlignment(world.Session.Version, to).Disposition); return; }
            var state = world.Talk.State!;
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetReaction(world.Session.Version, follower, state.NpcFactsOf(follower), state.PcFacts, to).Disposition);
        }

        Way();
        Assert.IsTrue(Now().Standing == CompanionStanding.Following && steps > 1, $"{steps} steps of {passes} passes, {Now().Standing}");
        var (quietPasses, quietSteps, quietFrames) = (passes, steps, frames);

        // The last value at which the check still passes: he follows the whole way, and the armed check is settled by one step.
        var t = Facts().Thresholds;
        var last = evil ? Facts().NpcAlignment - t.MaxAlignmentBelow : t.DislikeReaction + 1;
        Console.WriteLine(FormattableString.Invariant($"loyalty {mode} {(evil ? "evil deed" : "reaction")}: facts {Facts()}"));
        Set(last);
        var before = Settled("Stayed");
        Way();
        Assert.AreEqual(CompanionStanding.Following, Now().Standing, "the original keeps him");
        Assert.AreEqual(1, Settled("Stayed") - before, $"one deed is settled by one step; {world.Session.QueryCompanion(follower)} danger {world.Session.QueryDanger(follower).State} talk {world.Ai.Conversation(follower)}");
        Assert.AreEqual(CompanionLoyalty.None, world.Session.QueryCompanion(follower).Loyalty);

        // One more: the check refuses, and he leaves at the first pass without a run.
        Set(last - 1);
        for (var i = 0; i < 200 && Now().Standing == CompanionStanding.Following; i++) Frame();
        Assert.AreEqual((CompanionStanding.Free, true, 1), (Now().Standing, world.Session.QueryCompanion(follower).Jilted, Settled("Left")));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"loyalty {mode} {(evil ? "evil deed" : "reaction")}: the way {quietFrames * 0.05:F1} s, {quietPasses} passes, {quietSteps} with the step; stays at {last}, leaves at {last - 1}"));
    }
}
