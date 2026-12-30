using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-6772 (ledger R6772-4): whom a guard attacks for a townsman beside it, through the host's own events: nobody for one that only ran from the hero's fight, the hero when he attacked or robbed the townsman (one attack event) or killed it.
/// Invented NPCs of one origin (the rebind tests' fixture), no original data: the townsman A at (62, 10), the guard B three tiles behind it, the hero at (58, 12). The attack is silent, so the guard itself is no witness of it.
/// </summary>
[TestClass]
public sealed class AreaAiFrightenedBystanderTests
{
    private const int SocialClassSlot = 85, GuardClass = 5;
    private static readonly CellCoord Post = new(65, 10);

    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host) Open(RuleMode rules)
    {
        var f = AreaAiHostRebindTests.Open(changeB: row => row with
        {
            WorldX = Post.X, WorldY = Post.Y, EffectiveFields = [.. row.EffectiveFields.Select(v => v.Slot == SocialClassSlot ? v with { Number = GuardClass } : v)],
        });
        if (rules != RuleMode.Steamwoven) f.Session.SelectRules(rules);
        foreach (var npc in new[] { f.A, f.B })
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.SetMapChange(f.Session.Version, new(AreaAiHostRebindTests.Map), SessionNpcOrigin.Key(npc), 3).Disposition);
        var steps = AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(0, 0), AreaAiHostRebindTests.Sector(1, 0)]);
        var scene = f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, Post)]) with { LineOfFire = () => new AreaAiHostSneakTests.OpenMap() };
        var host = f.Build(scene with { Shared = scene.Shared with { Parameters = Unprejudiced() } });
        Assert.IsTrue(host.Find(f.B)!.Guard, "B is a guard");
        Assert.AreEqual(KillOnSight.No, HostilityRules.KillOnSight(host, f.B, AiSchedulerRules.Pc, f.Session.Rules.Combat), "with nothing against the hero himself");
        Assert.AreNotEqual(Protection.No, HostilityRules.Protect(host, f.B, f.A), "of the townsman's town");
        return (f, host);
    }

    // The calm table with a hostile reaction no reaction reaches: the fixture's NPCs like the hero at 0, which would make him the guard's target by himself.
    private static AiParameterTable Unprejudiced() =>
        AiParameterTable.Create(Arcanum.Data.Messages.MesFile.Parse("{0}{0 0 0 0 0 0 0 0 0 0 -1000 5000 5000 0 0 0 0}"u8.ToArray()).File!, null);

    private static string? GuardsTarget(AreaAiHostRebindTests.Fixture f, AreaAiHost host)
    {
        Assert.AreEqual(DangerState.None, host.ReadDanger(f.B), "the guard is calm before its pass");
        host.UpdateDanger(f.B);
        return host.Danger(f.B).Focus;
    }

    [TestMethod]
    public void A_guard_leaves_the_hero_alone_whom_a_townsman_only_fears()
    {
        foreach (var rules in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var (f, host) = Open(rules);
            using var _ = f;
            Assert.IsTrue(host.SpellFlee(f.A, AiSchedulerRules.Pc), "the setter call of the witness rule");
            Assert.AreEqual(DangerState.Flee, host.ReadDanger(f.A));
            Assert.IsNull(GuardsTarget(f, host), $"{rules}: {host.TraceOf(f.B)?.Danger}");
        }
    }

    /// <summary>A noticed theft raises the same attack event as a blow. The Original setting's leaderless guard counts the leaderless hero as its party (HS9).</summary>
    [TestMethod]
    public void A_guard_attacks_the_hero_for_a_fleeing_townsman_he_attacked_or_robbed()
    {
        foreach (var rules in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var (f, host) = Open(rules);
            using var _ = f;
            host.HeroAttacked(f.A, Loudness.Silent);
            Assert.IsTrue(host.SpellFlee(f.A, AiSchedulerRules.Pc));
            Assert.AreEqual(DangerState.Flee, host.ReadDanger(f.A));
            Assert.AreEqual(rules == RuleMode.Steamwoven ? AiSchedulerRules.Pc : null, GuardsTarget(f, host), $"{rules}: {host.TraceOf(f.B)?.Danger}");
        }
    }

    /// <summary>The death writes the killer as the dead townsman's focus, which the avenge step reads in both settings, also for one that died in flight.</summary>
    [TestMethod]
    public void A_guard_attacks_the_hero_for_a_townsman_he_killed_in_both_settings()
    {
        foreach (var rules in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var (f, host) = Open(rules);
            using var _ = f;
            f.Session.KillNotice = request => host.NoticeKill(request.Victim, request.Killer);
            Assert.IsTrue(host.SpellFlee(f.A, AiSchedulerRules.Pc));
            var target = f.Combat.Build(f.Session, f.A).Combat?.Target ?? throw new AssertFailedException("the townsman has no combat build");
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, target, SessionSpellCaster.Hero).Disposition);
            Assert.AreEqual(AiSchedulerRules.Pc, GuardsTarget(f, host), $"{rules}: {host.TraceOf(f.B)?.Danger}");
        }
    }
}
