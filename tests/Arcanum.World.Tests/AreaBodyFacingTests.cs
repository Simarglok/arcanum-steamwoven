using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A creature falls and lies in the facing it had when it was struck down, not in the one its map data draws it in. Invented ARTs, sectors and NPCs, no original data.</summary>
[TestClass]
public sealed class AreaBodyFacingTests
{
    private const int Map = AreaAiHostRebindTests.Map;

    [TestMethod]
    [DataRow(AreaFallenPoses.FallDown, 8)]
    [DataRow(AreaFallenPoses.Stunned, 8)]
    [DataRow(AreaFallenPoses.GetUp, 8)]
    [DataRow(AreaFallenPoses.Decapitation, 8)]
    [DataRow(AreaFallenPoses.FallDown, 1)]
    public void A_fallen_body_is_drawn_in_each_facing_as_a_walking_one(int animation, int groups)
    {
        var art = AreaBodyMoveTests.Art(3, 10, 5, 1, groups);
        AreaBodyMoveTests.WithArchive([("art/critter/hmm/hmmuwxaa.art", AreaBodyMoveTests.Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxab.art", art), ("art/critter/hmm/hmmuwxah.art", art), ("art/critter/hmm/hmmuwxai.art", art),
            ("art/critter/hmm/hmmuwxar.art", art), ("art/critter/hmm/hmmuwxbx.art", art)], (path, identity) =>
        {
            var visual = AreaBodyMoveTests.Visual(identity(0));
            var body = AreaCombatTests.Body();
            var walk = AreaBodyMoveArt.Load(visual, path);
            var command = AreaScenePlan.PlaceRow(new AreaChart(0, 0, new(6, 1), "test"), body, visual);
            foreach (var facing in Enum.GetValues<NeighborDirection>())
            {
                var load = AreaFallenPoses.Load(visual, path, animation, facing: facing);
                Assert.AreEqual((AreaFallenStatus.Ready, facing, 3), (load.Status, load.Facing, load.Frames.Count), load.Detail);
                var lying = AreaFallenPoses.Place(command, body, visual, load.Pose!);
                var walking = AreaBodyMoveArt.Animate(command, body, visual, walk, ActorDiagnosticAction.Walk, (int)facing, 2).Command;
                Assert.AreEqual((walking.Frame.Group, walking.FlipX, walking.Destination), (lying.Frame.Group, lying.FlipX, lying.Destination), $"{facing}");
            }
            // Without a facing it is the one the visual is drawn in.
            Assert.AreEqual((visual.PhysicalGroup, visual.Mirrored, (NeighborDirection)visual.NominalFacing), AreaFallenPoses.Load(visual, path, animation) is var own && groups == 8
                ? (own.Pose!.Key.Group, own.Pose.FlipX, own.Facing) : (visual.PhysicalGroup, own.Pose!.FlipX, own.Facing));
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_facing_of_a_dead_creature_stays_after_a_load_and_without_the_host(bool load)
    {
        using var f = AreaAiHostRebindTests.Open();
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        var npc = AreaAiHostRebindTests.NpcA(f);
        host.BeginCritterUntestedStep(f.A, new(npc.Origin.X, npc.Origin.Y + 1), false);
        var fell = host.FacingOf(f.A)!.Value;
        Assert.AreNotEqual(npc.MapFacing, fell, "setup: it turned away from its first facing");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(f.A, new LifeFacts(), LifeState.Unharmed)).Disposition);
        Assert.AreEqual(fell, AreaBodyFacing.Of(host, f.Session, Map, f.A));
        using var loaded = load ? f.Reload() : null;
        var session = (loaded ?? f).Session;
        Assert.AreEqual(fell, AreaBodyFacing.Of(null, session, Map, f.A), "the session's record");
        if (load) Assert.AreEqual(fell, AreaBodyFacing.Of(host, session, Map, f.A), "a host of another session is not asked");
        Assert.IsNull(AreaBodyFacing.Of(null, session, Map + 1, f.A), "it does not lie on another map");
        Assert.IsNull(AreaBodyFacing.Of(null, session, Map, f.B), "one nobody moved lies as its map data draws it");
    }

    [TestMethod]
    public void A_dead_companion_lies_in_the_facing_of_its_placement()
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyChanges(f.Session.Version, null, [new(new SessionMapId(Map), AreaCompanionPlacement.Key(f.B), AreaCompanionPlacement.Encode(new(5, 6), NeighborDirection.YMinus))]).Disposition);
        Assert.AreEqual(NeighborDirection.YMinus, AreaBodyFacing.Of(null, f.Session, Map, f.B));

        // The group is built anew without the dead one before the host is: the host still lists it, the group no longer knows its stance.
        var b = new AreaAiNpc(f.B, f.RowB, new CellCoord(5, 6));
        var walks = new AreaAiRouteTests.Walks(b);
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]);
        var host = f.Build(scene with { Shared = scene.Shared with { Companions = () => [(f.B, f.RowB.Key, b.Origin)], Followers = walks } });
        Assert.AreNotEqual(NeighborDirection.YMinus, b.MapFacing, "setup");
        Assert.AreEqual(NeighborDirection.YMinus, AreaBodyFacing.Of(host, f.Session, Map, f.B));
        walks.Stood = ((0, 0), NeighborDirection.YPlus);
        Assert.AreEqual(NeighborDirection.YPlus, AreaBodyFacing.Of(host, f.Session, Map, f.B), "the group's own while it holds it");
    }
}
