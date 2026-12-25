using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-5606 (ledger RT13): an NPC whose attack ART has its action frame past the last frame: Steamwoven hits on the last frame, the Original setting
/// plays the swing to its end without a hit. Invented sectors and NPCs, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostPastLastActionFrameTests
{
    private static (AiAttackSwing Swing, IReadOnlyList<AttackMoment> Moments) Swing(RuleMode mode, int frames, int action)
    {
        using var f = AreaAiHostRebindTests.Open();
        f.Session.SelectRules(mode);
        Assert.AreSame(GameRules.For(mode), f.Session.Rules);
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))])
            with { AttackArt = (_, wanted) => new AreaAiAttackArt(wanted.Animation, 4, 0, frames, action, 14) };
        var host = f.Build(scene);
        var swing = host.BeginAttack(f.A, AiSchedulerRules.Pc);
        var play = host.AttackPose(f.A, host.NowMs);
        Assert.IsNotNull(play, "the swing is drawn in both modes");
        return (swing, play.Value.Play.Moments);
    }

    [TestMethod]
    public void TheHitComesOnTheLastFrameInSteamwovenAndNeverInTheOriginal()
    {
        foreach (var action in new[] { 7, 12 })
        {
            var last = Swing(RuleMode.Steamwoven, 7, 6);
            var steamwoven = Swing(RuleMode.Steamwoven, 7, action);
            Assert.AreEqual(last.Swing, steamwoven.Swing);
            Assert.AreEqual(6, steamwoven.Moments.Single(m => m.Kind == AttackUpdateKind.Hit).Frame);
            var original = Swing(RuleMode.Original, 7, action);
            Assert.IsTrue(original.Swing.NoHit);
            Assert.IsFalse(original.Moments.Any(m => m.Kind == AttackUpdateKind.Hit));
            Assert.AreEqual(steamwoven.Moments[^1], original.Moments[^1], "the swing ends at the same time");
        }
        Assert.AreEqual(Swing(RuleMode.Steamwoven, 7, 6).Swing, Swing(RuleMode.Original, 7, 6).Swing, "an action frame on the last frame hits in both");
    }
}
