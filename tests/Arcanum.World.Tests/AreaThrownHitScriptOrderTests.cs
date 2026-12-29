using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The hero's thrown item lands and runs its hit script before the damage of the blow (0x4B2690, 0x4B2F60; ledger R6517-1, R6517-2). The throw and the NPC of <see cref="AreaThrowAtBedTests"/>.</summary>
[TestClass]
public sealed class AreaThrownHitScriptOrderTests
{
    [TestMethod]
    public void The_hit_script_runs_on_the_landed_item_before_the_damage_and_after_the_attack_event()
    {
        var (night, _) = AreaThrowAtBedTests.Until(hit: true);
        using var _ = night;
        var (session, live, before) = (night.World.Session, night.World.Live, night.HitPoints);
        var seen = new List<string>();
        live.OnThrownScript = (point, target) => seen.Add($"{point} {target == night.Npc} hp={night.HitPoints == before} lands={night.World.Flights.ThrownLandings.Count}"
            + $" flying={session.QueryShotsInFlight().Count} told={live.Ai!.TraceOf(night.Npc)?.Event is not null}");
        live.HeroHits = hit => seen.Add($"others {hit.Thrown} hp={night.HitPoints == before}");

        night.World.Fly();

        CollectionAssert.AreEqual(new[] { $"{ScrPoint.Hit} True hp=True lands=1 flying=0 told=True", "others True hp=True" }, seen);
        Assert.IsTrue(night.HitPoints < before, "then the blow hurts");
        Assert.AreEqual(1, night.World.Flights.ThrownLandings.Count, "it lands once");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_blow_takes_nothing_from_a_target_the_script_killed_or_destroyed(bool destroyed)
    {
        var (night, _) = AreaThrowAtBedTests.Until(hit: true);
        using var _ = night;
        var session = night.World.Session;
        var target = night.World.Fixture.Combat.Target(session, night.Npc)!.Build.Combat!.Target;
        LifeState? left = null;
        night.World.Live.OnThrownScript = (_, _) =>
        {
            if (destroyed) session.ApplyChanges(session.Version, null, [new(session.QueryActor().Map, MapChangeKey.ForEntity(night.Npc, AreaUseScriptHost.DestroyedProperty), 1)]);
            else session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = 100_000 });
            left = session.QueryLife(target).View!.Record.State;
        };

        night.World.Fly();

        Assert.IsNotNull(left, "the script ran");
        Assert.AreEqual(left, session.QueryLife(target).View!.Record.State);
        CollectionAssert.AreEqual(Array.Empty<string>(), night.World.Live.Asked, "Steamwoven asks a gone target no taking-damage script");
    }

    [TestMethod]
    public void A_miss_runs_only_the_miss_script()
    {
        var (night, _) = AreaThrowAtBedTests.Until(hit: false);
        using var _ = night;
        night.World.Fly();
        Assert.IsFalse(night.World.Live.ThrownScripts.Any(run => run.Point == ScrPoint.Hit));
    }
}
