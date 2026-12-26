using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-5831 (0x42B9C0, ledger WA4, SHP4): an NPC's attack reads the target's object flags as they are now, so a target the Shrink spell shrank takes the low attack until the spell ends.
/// Invented sectors and NPCs, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostShrunkTargetTests
{
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) Open()
    {
        var f = AreaAiHostRebindTests.Open();
        return (f, f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))])));
    }

    private static void Shrink(GameSessionOwner session, string entity, bool on) => Assert.AreEqual(GameSessionFailure.None,
        session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Object, SessionSpellCaster.ObjectShrunk, on, dataHas: false).Failure);

    [TestMethod]
    public void An_npc_attacks_a_shrunk_npc_or_hero_low_until_the_flag_goes()
    {
        var (f, host) = Open();
        using var fixture = f;
        foreach (var target in new[] { f.B, AiSchedulerRules.Pc })
        {
            Assert.AreEqual(WeaponArtRules.AttackAnimation, host.AttackRequest(f.A, target).Animation, $"{target}: full size");
            Shrink(f.Session, target, true);
            Assert.AreEqual(WeaponArtRules.LowAttackAnimation, host.AttackRequest(f.A, target).Animation, $"{target}: shrunk");
            host.BeginAttack(f.A, target);
            Assert.AreEqual(WeaponArtRules.LowAttackAnimation, host.AttackPose(f.A, host.NowMs)!.Value.Play.Wanted.Animation, $"{target}: the attack that starts is the low one");
            Shrink(f.Session, target, false);
            Assert.AreEqual(WeaponArtRules.AttackAnimation, host.AttackRequest(f.A, target).Animation, $"{target}: the spell ended");
        }
    }

    [TestMethod]
    public void The_flags_now_are_the_written_ones_over_the_stored_ones()
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.IsTrue(AreaObjectFlags.IsShrunk(AreaObjectFlags.Of(null, f.B, 0x81)), "no session: the stored flags");
        Assert.AreEqual(0x1u, AreaObjectFlags.Of(f.Session, f.B, 0x1));
        Shrink(f.Session, f.B, true);
        Assert.AreEqual(0x81u, AreaObjectFlags.Of(f.Session, f.B, 0x1), "the written bit beside the stored one");
        Assert.IsTrue(AreaObjectFlags.IsShrunk(AreaObjectFlags.Of(f.Session, f.B, f.RowB)), "over the row's own flags");
        Assert.IsFalse(AreaObjectFlags.IsShrunk(AreaObjectFlags.Of(f.Session, f.A, f.RowA)), "another critter is not shrunk");
    }
}
