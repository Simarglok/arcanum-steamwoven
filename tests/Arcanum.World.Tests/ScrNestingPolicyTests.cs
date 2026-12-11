using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-3529: the nesting policy of triggered scripts against the exe reading (ledger NSC1-NSC9).</summary>
[TestClass]
public sealed class ScrNestingPolicyTests
{
    [TestMethod]
    public void A_damage_dealt_anywhere_under_a_taking_damage_script_skips_the_script_until_it_returns()
    {
        var policy = new ScrNestingPolicy();
        using (var outer = policy.Enter(ScrPoint.TakingDamage, "a"))
        {
            Assert.AreEqual(ScrNestingVerdict.Run, outer.Verdict);
            // One flag, not per object: another victim's damage, and one dealt by a dying script started under it, skip theirs.
            Assert.AreEqual(ScrNestingVerdict.DamageGuard, policy.Check(ScrPoint.TakingDamage, "b"));
            using (policy.Enter(ScrPoint.Dying, "b")) Assert.AreEqual(ScrNestingVerdict.DamageGuard, policy.Check(ScrPoint.TakingDamage, "c"));
            // A refused entry holds nothing: ending it leaves the running script's flag.
            using (var refused = policy.Enter(ScrPoint.TakingDamage, "a")) Assert.AreEqual(ScrNestingVerdict.DamageGuard, refused.Verdict);
            Assert.IsTrue(policy.IsRunning(ScrPoint.TakingDamage));
        }
        Assert.AreEqual(ScrNestingVerdict.Run, policy.Check(ScrPoint.TakingDamage, "a"));
        Assert.AreEqual(0, policy.Depth);
    }

    [TestMethod]
    public void Dying_danger_and_the_other_triggers_nest_with_no_guard_of_their_own()
    {
        var policy = new ScrNestingPolicy();
        foreach (var point in new[] { ScrPoint.Dying, ScrPoint.EnterCombat, ScrPoint.ExitCombat, ScrPoint.StartCombat, ScrPoint.LeaderKilling, ScrPoint.Raise, ScrPoint.Bust })
        {
            using var first = policy.Enter(point, "a");
            using var again = policy.Enter(point, "a");
            Assert.AreEqual(ScrNestingVerdict.Run, again.Verdict, $"point {point}");
        }
        Assert.AreEqual(0, policy.Depth);
    }

    [TestMethod]
    public void The_destroy_and_unlock_scripts_of_one_object_do_not_run_inside_themselves()
    {
        var policy = new ScrNestingPolicy();
        foreach (var point in new[] { ScrPoint.Destroy, ScrPoint.Unlock })
        {
            using var running = policy.Enter(point, "a");
            Assert.AreEqual(ScrNestingVerdict.SameObject, policy.Check(point, "a"));
            Assert.AreEqual(ScrNestingVerdict.Run, policy.Check(point, "b"), "another object's script runs");
        }
        Assert.AreEqual(ScrNestingVerdict.Run, policy.Check(ScrPoint.Destroy, "a"));
    }

    [TestMethod]
    public void One_depth_bound_counts_every_triggered_script_whatever_its_point()
    {
        var policy = new ScrNestingPolicy();
        var held = new List<ScrNestingPolicy.Lease>();
        var points = new[] { ScrPoint.Dying, ScrPoint.EnterCombat, ScrPoint.Raise, ScrPoint.LeaderKilling };
        for (var i = 0; i < ScrNestingPolicy.MaxDepth; i++) held.Add(policy.Enter(points[i % points.Length], "o" + i));
        Assert.AreEqual(ScrNestingPolicy.MaxDepth, policy.Depth);
        foreach (var point in new[] { ScrPoint.Dying, ScrPoint.Bust, ScrPoint.Destroy, ScrPoint.TakingDamage })
            Assert.AreEqual(ScrNestingVerdict.DepthBound, policy.Check(point, "next"), $"point {point}");
        held[^1].Dispose();
        Assert.AreEqual(ScrNestingVerdict.Run, policy.Check(ScrPoint.Bust, "next"));
        held[0].Dispose();
        Assert.AreEqual(0, policy.Depth, "ending an outer script ends what it still holds");
    }

    // ARC-SCRIPT-4475: a triggered-script chain on a stack too small for the depth bound is refused as the depth bound refuses it, not run into an overflow.
    [TestMethod]
    public void A_chain_on_a_stack_too_small_for_the_depth_bound_is_refused_as_depth_bound()
    {
        var policy = new ScrNestingPolicy();
        ScrNestingVerdict refusal = ScrNestingVerdict.Run;
        var entered = 0;
        void Nest()
        {
            // Eight kilobytes a level stand for the frames of a host-nested run (about 25 KB in the game).
            Span<byte> frame = stackalloc byte[8192];
            frame[0] = (byte)entered;
            using var lease = policy.Enter(ScrPoint.Use, "o" + entered);
            if (lease.Verdict != ScrNestingVerdict.Run) { refusal = lease.Verdict; return; }
            entered++;
            Nest();
            frame[1] = frame[0];
        }
        var thread = new Thread(Nest, 192 * 1024);
        thread.Start();
        thread.Join();
        Assert.AreEqual(ScrNestingVerdict.DepthBound, refusal);
        Assert.IsTrue(entered is > 0 and < ScrNestingPolicy.MaxDepth, $"the stack budget ended the chain at {entered} levels, before the depth bound");
    }
}
