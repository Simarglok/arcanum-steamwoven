using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>An NPC's bow, pistol or rifle fires on within one swing (ledger ARC-COMBAT-6797): the drawn play goes back and the shooter turns to where the target stands now. Invented sectors and NPCs, no original data.</summary>
[TestClass]
public sealed class AreaAiHostFiresOnTests
{
    private static AreaAiHost Host(AreaAiHostRebindTests.Fixture f, int weapon, Func<CellCoord>? hero = null) =>
        f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))])
            with { AttackArt = (_, wanted) => new AreaAiAttackArt(wanted.Animation, weapon, 0, 12, 5, 10), HeroCell = () => hero?.Invoke() ?? AreaAiHostRebindTests.HeroCell });

    [TestMethod]
    public void TheSwingGoesBackAndTheShooterTurnsToTheTargetsNewTile()
    {
        foreach (var weapon in new[] { 6, 8, 10 })
        {
            using var f = AreaAiHostRebindTests.Open();
            var heroAt = AreaAiHostRebindTests.HeroCell;
            var host = Host(f, weapon, () => heroAt);
            Assert.IsNull(host.FireOnTiming(f.A), "no swing plays");
            Assert.IsFalse(host.SuppliedToFireOn(f.A));
            host.BeginAttack(f.A, AiSchedulerRules.Pc);
            var timing = host.FireOnTiming(f.A)!.Value;
            Assert.AreEqual((weapon == 8 ? 2 : 4, 4 * timing.PauseMs), (timing.Frame, timing.TestMs + timing.HitMs));
            Assert.IsTrue(host.SuppliedToFireOn(f.A), "a weapon without ammunition is always supplied");
            var here = host.Tile(f.A)!.Value;
            var before = (int)host.FacingOf(f.A)!.Value;
            heroAt = new(2 * here.X - heroAt.X, 2 * here.Y - heroAt.Y);
            host.Frame(5_000);
            host.FireOn(f.A, AiSchedulerRules.Pc);
            Assert.AreEqual((before + 4) % 8, (int)host.FacingOf(f.A)!.Value, "it turns to the other side");
            Assert.AreEqual(timing.Frame, host.AttackPose(f.A, 5_000)!.Value.Frame);
            Assert.AreEqual(timing.Frame, host.AttackPose(f.A, 5_000 + timing.PauseMs - 1)!.Value.Frame);
            Assert.AreEqual(timing.Frame + 1, host.AttackPose(f.A, 5_000 + timing.PauseMs)!.Value.Frame);
            Assert.AreEqual(5, host.AttackPose(f.A, 5_000 + timing.HitMs)!.Value.Frame, "the action frame comes with the next hit");
        }
        using var sword = AreaAiHostRebindTests.Open();
        var melee = Host(sword, 3);
        melee.BeginAttack(sword.A, AiSchedulerRules.Pc);
        Assert.IsNull(melee.FireOnTiming(sword.A));
    }
}
