using Arcanum.Data.Area;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A creature that has not moved stands where it stands after its first step, also in a facing drawn mirrored (ledger R6792-4). Invented ARTs and rows, no original data.</summary>
[TestClass]
public sealed class AreaMirroredBodyTests
{
    private const int Width = 7, HotX = 1, HotY = 1;

    private static void WithBody(uint artClass, int facing, int scale, uint flags, Action<AreaObjectRecord, AreaVisualRecord, AreaBodyMoves> test) =>
        AreaBodyMoveTests.WithArchive([("art/critter/hmm/hmmuwxaa.art", AreaBodyMoveTests.Art(1, 10, Width, HotX)), ("art/critter/hmm/hmmuwxab.art", AreaBodyMoveTests.Art(4, 10, Width, HotX))], (path, identity) =>
        {
            var mirrored = facing is 1 or 2 or 3; var group = mirrored ? 8 - facing : facing;
            var body = AreaCombatTests.Body(scale, flags);
            var stand = AreaCombatTests.Visual(body, identity(0), Width, 2, HotX, HotY, scale);
            var moves = AreaBodyMoveArt.Load(stand, path);
            Assert.AreEqual(AreaBodyMoveStatus.Ready, moves.Status, moves.Detail);
            test(body, stand with { RawArt = (artClass << 28) | ((uint)facing << 11), NominalFacing = facing, SourceGroup = group, PhysicalGroup = group, Mirrored = mirrored }, moves);
        });

    [TestMethod]
    [DataRow(2u, 100, 0u)]
    [DataRow(12u, 100, 0u)]
    [DataRow(13u, 100, 0u)]
    [DataRow(2u, 60, 0u)]
    [DataRow(12u, 130, 0x80u)]
    public void A_body_stands_at_its_first_cell_as_after_a_step_in_every_facing(uint artClass, int scale, uint flags)
    {
        for (var facing = 0; facing < 8; facing++)
            WithBody(artClass, facing, scale, flags, (body, visual, moves) =>
            {
                var name = $"class {artClass} facing {facing} scale {scale}";
                var map = AreaScenePlan.Create([], [body], [visual]);
                var first = map.Commands.Single();
                var hot = facing is 1 or 2 or 3 ? Width - HotX - 1 : HotX;
                Assert.AreEqual((AreaBodyStyleRules.Sized(hot, scale, flags != 0), AreaBodyStyleRules.Sized(HotY, scale, flags != 0)), first.Hot, name);

                var after = AreaBodyMoveArt.Animate(first, body, visual, moves, ActorDiagnosticAction.Idle, facing, 0, moved: true).Command;
                Assert.AreEqual((first.Destination, first.Hot, first.FlipX), (after.Destination, after.Hot, after.FlipX), name + ": the stand after a step");

                var placed = AreaScenePlan.PlaceRow(map.Chart, body, visual);
                Assert.AreEqual((first.Destination, first.Hot, first.FlipX), (placed.Destination, placed.Hot, placed.FlipX), name + ": a body placed from its row");

                // Turned about, it keeps the anchor: the tile's centre stays under the hot spot.
                var turned = AreaBodyMoveArt.Animate(first, body, visual, moves, ActorDiagnosticAction.Walk, (facing + 4) % 8, 1).Command;
                Assert.AreEqual((first.Destination.X + first.Hot!.Value.X, first.Destination.Y + first.Hot.Value.Y), (turned.Destination.X + turned.Hot!.Value.X, turned.Destination.Y + turned.Hot.Value.Y), name + ": the anchor");
            });
    }

    [TestMethod]
    public void A_redressed_body_stands_where_the_map_would_put_one_of_that_art()
    {
        foreach (var from in new[] { 2, 6 })
            foreach (var to in new[] { 2, 6 })
                WithBody(2, from, 100, 0, (body, was, moves) =>
                {
                    var command = AreaScenePlan.Create([], [body], [was]);
                    var pose = moves.Walk!.Pose(to, 2);
                    // The visual of the other art names the hot spot as its file does, for a mirrored facing too.
                    var worn = was with { Key = was.Key with { SourceIndex = 99 }, NominalFacing = to, PhysicalGroup = 6, Mirrored = to == 2, Width = Width, HotX = HotX, HotY = HotY };
                    var dressed = AreaBodyMoveArt.Redress(command.Commands.Single(), body, was, worn, pose);
                    var map = AreaScenePlan.PlaceRow(command.Chart, body, worn);
                    Assert.AreEqual((map.Destination, map.Hot, map.FlipX, worn.Key, pose.Key), (dressed.Destination, dressed.Hot, dressed.FlipX, dressed.Visual, dressed.Frame), $"{from} to {to}");
                });
    }

    [TestMethod]
    public void Only_critter_art_mirrors_its_hot_spot()
    {
        WithBody(2, 1, 100, 0, (_, visual, _) =>
        {
            Assert.AreEqual((Width - HotX - 1, HotY), AreaScenePlan.Hotspot(visual));
            Assert.AreEqual((HotX, HotY), AreaScenePlan.Hotspot(visual with { Mirrored = false }));
            foreach (var other in new uint[] { 4, 5, 6, 14 }) Assert.AreEqual((HotX, HotY), AreaScenePlan.Hotspot(visual with { RawArt = other << 28 }), $"class {other}");
        });
    }
}
