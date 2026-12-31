using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (DAT_ROOT = the game folder): the NPCs the installed maps hold dead from the start. The session takes the life record of an NPC for the truth once there is one, so a record made of the
/// stored state of a body nobody raised must still say dead: all but one store the damage of a death. The one, in the lowest level of the Schuylers' cellars, stores 45, over its maximum: the session gives its first record
/// the damage of a death.
/// </summary>
[TestClass]
public sealed class BodiesDeadInDataCensusRealDataTests
{
    // Neither resurrected nor reanimated (0x1000000, 0x800000). No body has one of the two alone.
    private const uint RefusesARaise = 0x1800000;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void All_but_one_of_the_bodies_the_maps_hold_dead_store_the_damage_of_a_death()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        // Four maps at a time: a load takes over a second, and the loads share nothing but the keeper of what is loaded.
        var read = first.Destinations!.Values.AsParallel().WithDegreeOfParallelism(4).Select(destination =>
        {
            if (InteriorLoads.Load(root, destination.Name) is not { Steps: { } steps } load || AreaInventoryMap.Build(load.Snapshot, steps).Map is not { } map) return (Name: destination.Name, Damages: ((uint Flags, int? Damage, int Pose)[]?)null);
            (uint Flags, int? Damage, int Pose)[]? damages = [.. map.Seed.Holders.Where(holder => holder is { Kind: SessionHolderKind.Npc, Dead: true })
                .Select(holder => CombatFieldReader.Read(map.Row(holder.Entity)).Fields).Select(fields => (fields?.Critter?.Flags ?? RefusesARaise, fields?.Object.HitPointDamage, WeaponArtRules.AnimationOf(fields?.Object.CurrentArt ?? 0)))];
            return (Name: destination.Name, Damages: damages);
        }).ToArray();
        var maps = read.Count(map => map.Damages is not null);
        var bodies = read.Sum(map => map.Damages?.Length ?? 0);
        var where = read.Where(map => map.Damages is { Length: > 0 }).Select(map => $"{map.Name} {map.Damages!.Length}").Order();
        var other = read.SelectMany(map => (map.Damages ?? []).Where(body => body.Damage is not >= LifeLimits.DeathHitPointDamage).Select(body => $"{map.Name}: {body.Damage}")).ToArray();
        Console.WriteLine($"maps {maps}, bodies {bodies}: {string.Join(", ", where)}");
        Assert.AreEqual((79, 72), (maps, bodies));
        Assert.AreEqual(62, read.Sum(map => map.Damages?.Count(body => (body.Flags & RefusesARaise) == 0) ?? 0), "the bodies whose flags allow a raise");
        // The raise writes the standing pose (0x4B58C0): each of these is drawn lying before it.
        var poses = read.SelectMany(map => (map.Damages ?? []).Where(body => (body.Flags & RefusesARaise) == 0)).GroupBy(body => body.Pose).OrderBy(pose => pose.Key).Select(pose => $"{pose.Key}: {pose.Count()}").ToArray();
        CollectionAssert.AreEqual(new[] { "7: 62" }, poses, string.Join(", ", poses));
        CollectionAssert.AreEqual(new[] { "pschuylers lev 3-fixed: 45" }, other);
    }
}
