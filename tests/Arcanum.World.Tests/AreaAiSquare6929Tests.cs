using Arcanum.Session;
using Arcanum.Simulation.Residency;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaAiHostRebindTests;

namespace Arcanum.World.Tests;

/// <summary>
/// Whom the AI's square lists (0x4AE4E0 over 0x440B40: nobody destroyed or switched off, the dead ones too) and what an NPC without combat values does to the scan of another (ARC-AI-6929). Invented map, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiSquare6929Tests
{
    private const int HitPointPoints = 26, ObjectFlags = 18, OffFlag = 0x2;
    private static readonly CellCoord Beside = new(63, 11), AcrossTheEdge = new(66, 10);

    // Field `slot` of the NPC's row with another value; the fixture's NPC B, moved beside NPC A.
    private static (Fixture Fixture, AreaAiHost Host, List<string> Log) Setup(int slot, long value)
    {
        var f = Open(changeB: row => row with { WorldX = Beside.X, WorldY = Beside.Y, EffectiveFields = [.. row.EffectiveFields.Select(field => field.Slot == slot ? field with { Number = value } : field)] });
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f), new AreaAiNpc(f.B, f.RowB, Beside)]));
        var log = new List<string>();
        host.Log = log.Add;
        return (f, host, log);
    }

    private static void Off(Fixture f, bool off) =>
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.B, SessionObjectFlagField.Object, OffFlag, off, dataHas: !off).Disposition);

    [TestMethod]
    public void The_square_lists_nobody_who_is_switched_off()
    {
        var (f, host, _) = Setup(ObjectFlags, OffFlag);
        using var _1 = f;
        CollectionAssert.AreEquivalent(new[] { AiSchedulerRules.Pc, f.A }, host.Square(f.A, 10).ToArray(), "the map stores B switched off");
        Assert.IsTrue(host.Find(f.B) is { Off: true }, "it is known all the same");
        Assert.AreEqual(TargetValidity.Gone, HostilityRules.Validate(host, f.A, f.B, CombatAnomalyProfile.Original), "and is no target (0x4AB990)");
        Off(f, false);
        CollectionAssert.AreEquivalent(new[] { AiSchedulerRules.Pc, f.A, f.B }, host.Square(f.A, 10).ToArray(), "a script switched it on");
        Assert.AreEqual(TargetValidity.Valid, HostilityRules.Validate(host, f.A, f.B, CombatAnomalyProfile.Original));
        Off(f, true);
        CollectionAssert.AreEquivalent(new[] { AiSchedulerRules.Pc, f.A }, host.Square(f.A, 10).ToArray(), "and off again");
    }

    [TestMethod]
    public void The_square_lists_a_critter_of_a_sector_that_is_not_loaded()
    {
        using var f = Open(changeB: row => row with { WorldX = AcrossTheEdge.X, WorldY = AcrossTheEdge.Y });
        var host = f.Build(f.Scene(0, Arcanum.Data.Traversal.AreaStepSnapshot.Union([Sector(0, 0), Sector(1, 0)]), [NpcA(f), new AreaAiNpc(f.B, f.RowB, AcrossTheEdge)]));
        var opened = AreaResidency.OpenWhole(f.Session, new(Map), new("test", new(MapResidentRowsStatus.Ready, [new(f.A, SessionResidentKind.Npc, new(62, 10)), new(f.B, SessionResidentKind.Npc, AcrossTheEdge)], ""), new(8, 8)), null);
        Assert.AreEqual(ResidencyStatus.Open, opened!.Residency.Status, opened.Residency.Detail);
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map), [new(62, 10)]).Failure);
        Assert.AreEqual(false, f.Session.QuerySectorLoaded(new(Map), ResidentSector.Of(AcrossTheEdge)), "only the sector of A is loaded");
        CollectionAssert.AreEquivalent(new[] { AiSchedulerRules.Pc, f.A, f.B }, host.Square(f.A, 10).ToArray());
    }

    [TestMethod]
    public void The_square_leaves_out_a_hero_who_is_switched_off()
    {
        using var f = Open();
        var scene = f.Scene(0, Sector(0, 0), [NpcA(f)]);
        CollectionAssert.AreEquivalent(new[] { AiSchedulerRules.Pc, f.A }, f.Build(scene).Square(f.A, 10).ToArray());
        CollectionAssert.AreEquivalent(new[] { f.A }, f.Build(scene with { HeroSwitchedOff = () => true }).Square(f.A, 10).ToArray());
    }

    [TestMethod]
    public void An_npc_with_negative_hit_point_points_has_combat_values()
    {
        var (f, host, log) = Setup(HitPointPoints, -9);
        using var _ = f;
        Assert.AreEqual(SessionCritterCombatFailure.None, f.Combat.Build(f.Session, f.B).Failure);
        Assert.IsTrue(host.Find(f.B) is { Kind: HostilityKind.Npc, Dead: false });
        Assert.AreEqual(0, log.Count, string.Join('\n', log));
    }

    [TestMethod]
    public void An_npc_without_combat_values_is_left_out_of_the_scan_and_logged_once()
    {
        var (f, host, log) = Setup(HitPointPoints, LifeLimits.MaxPoolPoints + 1);
        using var _ = f;
        Assert.AreEqual(SessionCritterCombatFailure.InvalidLife, f.Combat.Build(f.Session, f.B).Failure);
        CollectionAssert.Contains(host.Square(f.A, 10).ToArray(), f.B, "it stands there");
        for (var pass = 0; pass < 3; pass++) HostilityRules.DangerUpdate(host, f.A, f.Session.AiRolls, CombatAnomalyProfile.Original);
        Assert.AreEqual(1, log.Count, string.Join('\n', log));
        StringAssert.Contains(log[0], f.B);
        StringAssert.Contains(log[0], nameof(SessionCritterCombatFailure.InvalidLife));
        Assert.AreEqual(Beside, host.Tile(f.B), "the host still holds it");
    }
}
