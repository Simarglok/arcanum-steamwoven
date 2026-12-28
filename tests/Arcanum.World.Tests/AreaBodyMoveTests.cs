using System.Buffers.Binary;
using System.Security.Cryptography;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-WORLD-111: the walk, run and stand ARTs of a critter walking off its T0 cell (a following companion, an NPC the AI walks),
// their facing groups and mirroring, the cycle frame and its clock, and the AI movers' gait. Archives and ART are synthetic.
[TestClass]
public sealed class AreaBodyMoveTests
{
    [TestMethod]
    public void TheMoveArtsAreTheBodysNameWithTheGaitLetters()
    {
        WithArchive([("art/critter/hmm/hmmuwsba.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxbb.art", Art(3, 10, 4, 1)),
            ("art/critter/hmm/hmmuwxag.art", Art(2, 20, 4, 1)), ("art/critter/hmm/hmmuwsad.art", Art(5, 10, 4, 1))], (path, identity) =>
        {
            var moves = AreaBodyMoveArt.Load(Visual(identity(0)), path);
            Assert.AreEqual(AreaBodyMoveStatus.Ready, moves.Status, moves.Detail);
            // ARC-RENDER-2539: the stealth walk (animation 3, letter d) keeps the shield like the stand, and weapon 1 becomes weapon 0 (MA2).
            Assert.AreEqual("art/critter/hmm/hmmuwsad.art", moves.Sneak!.Name);
            Assert.AreEqual(3, moves.Sneak.Animation);
            Assert.AreSame(moves.Sneak, moves.For(ActorDiagnosticAction.Sneak));
            Assert.AreEqual("art/critter/hmm/hmmuwxbb.art", moves.Walk!.Name, "walk clears the shield, keeps the weapon");
            Assert.AreEqual("art/critter/hmm/hmmuwxag.art", moves.Run!.Name, "run clears shield and weapon");
            Assert.AreEqual("art/critter/hmm/hmmuwsba.art", moves.Stand!.Name, "stand keeps both");
            Assert.AreEqual((1, 6, 0), (moves.Walk.Animation, moves.Run.Animation, moves.Stand.Animation));
            Assert.AreEqual((3, 10, 20), (moves.Walk.FramesPerGroup, moves.Walk.FramesPerSecond, moves.Run.FramesPerSecond));
            Assert.AreSame(moves.Run, moves.For(ActorDiagnosticAction.Run));
            Assert.AreSame(moves.Walk, moves.For(ActorDiagnosticAction.Vault));
            Assert.AreSame(moves.Stand, moves.For(ActorDiagnosticAction.Idle));
            Assert.IsNull(moves.For(ActorDiagnosticAction.Attack));
        });
    }

    [TestMethod]
    public void AMissingRunIsTheWalkAndAMissingArmedWalkTheUnarmedOne()
    {
        WithArchive([("art/critter/hmm/hmmuwsda.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxab.art", Art(4, 10, 4, 1))], (path, identity) =>
        {
            var moves = AreaBodyMoveArt.Load(Visual(identity(0)), path);
            Assert.AreEqual(AreaBodyMoveStatus.Ready, moves.Status, moves.Detail);
            Assert.AreEqual("art/critter/hmm/hmmuwxab.art", moves.Walk!.Name);
            Assert.IsNull(moves.Run);
            Assert.AreSame(moves.Walk, moves.For(ActorDiagnosticAction.Run), "the missing-art repair draws the walk");
            // ARC-RENDER-2539: a body without the stealth ART draws the walk (MA1 pair 3 to 1).
            Assert.IsNull(moves.Sneak);
            Assert.AreSame(moves.Walk, moves.For(ActorDiagnosticAction.Sneak));
        });
        WithArchive([("art/critter/hmm/hmmuwsba.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxag.art", Art(2, 20, 4, 1))], (path, identity) =>
        {
            var visual = Visual(identity(0));
            Assert.AreEqual(AreaBodyMoveStatus.WalkMissing, AreaBodyMoveArt.Load(visual, path).Status);
            Assert.AreEqual(AreaBodyMoveStatus.EntryMismatch, AreaBodyMoveArt.Load(visual with { Entry = visual.Entry with { Offset = 9 } }, path).Status);
            Assert.AreEqual(AreaBodyMoveStatus.SourceUnavailable, AreaBodyMoveArt.Load(visual, null).Status);
            Assert.AreEqual(AreaBodyMoveStatus.SourceUnavailable, AreaBodyMoveArt.Load(visual, path + ".absent").Status);
            Assert.AreEqual(AreaBodyMoveStatus.NotACritterArt, AreaBodyMoveArt.Load(visual with { RawArt = 0x40000000 }, path).Status);
            Assert.AreEqual(AreaBodyMoveStatus.NotACritterArt, AreaBodyMoveArt.Load(visual with { Policy = "original-badart-v1" }, path).Status);
        });
    }

    [TestMethod]
    public void AFacingDrawsItsGroupAndRotationsOneToThreeMirrorTheHotspot()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxab.art", Art(3, 10, 6, 2))], (path, identity) =>
        {
            var walk = AreaBodyMoveArt.Load(Visual(identity(0)), path).Walk!;
            var straight = walk.Pose(5, 4);
            Assert.AreEqual((5, 1, false, 2), (straight.Key.Group, straight.Key.Frame, straight.FlipX, straight.HotX), "frame 4 of a 3-frame cycle is frame 1");
            Assert.AreEqual(AreaBodyMoveArt.Policy, straight.Key.Policy);
            Assert.AreEqual(1, straight.Key.Entry.Ordinal);
            var mirrored = walk.Pose(2, 0);
            Assert.AreEqual((6, 0, true, 6 - 2 - 1), (mirrored.Key.Group, mirrored.Key.Frame, mirrored.FlipX, mirrored.HotX), "rotation 2 is group 6 mirrored");
            Assert.AreEqual((7, true), (walk.Pose(1, 0).Key.Group, walk.Pose(1, 0).FlipX));
            Assert.AreEqual((0, false), (walk.Pose(0, 0).Key.Group, walk.Pose(0, 0).FlipX));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => walk.Pose(8, 0));
        });
    }

    [TestMethod]
    public void AWalkingBodyIsDrawnWithItsCycleFrameAtItsAnchor()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxab.art", Art(4, 10, 6, 2))], (path, identity) =>
        {
            var body = AreaCombatTests.Body();
            var visual = Visual(identity(0));
            var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
            var moves = AreaBodyMoveArt.Load(visual, path);
            var anchorX = command.Destination.X + visual.HotX; var anchorY = command.Destination.Y + visual.HotY;

            var (standing, none) = AreaBodyMoveArt.Animate(command, body, visual, moves, ActorDiagnosticAction.Idle, visual.NominalFacing, 0);
            Assert.AreSame(command, standing, "standing with its T0 facing it keeps its T0 frame");
            Assert.IsNull(none);

            var (walking, pose) = AreaBodyMoveArt.Animate(command, body, visual, moves, ActorDiagnosticAction.Walk, 5, 6);
            Assert.AreEqual((2, 5), (pose!.Key.Frame, pose.Key.Group));
            Assert.AreEqual(pose.Key, walking.Frame);
            Assert.AreEqual((anchorX - 2, anchorY - 1, 6, 2), (walking.Destination.X, walking.Destination.Y, walking.Destination.Width, walking.Destination.Height));
            Assert.AreEqual((command.MapX, command.MapY, command.Identity, command.Visual), (walking.MapX, walking.MapY, walking.Identity, walking.Visual));
            Assert.IsFalse(walking.FlipX);

            var (turned, mirror) = AreaBodyMoveArt.Animate(command, body, visual, moves, ActorDiagnosticAction.Walk, 3, 0);
            Assert.AreEqual((5, 0, true), (mirror!.Key.Group, mirror.Key.Frame, turned.FlipX));
            Assert.AreEqual(anchorX - (6 - 2 - 1), turned.Destination.X, "a mirrored frame is placed by its mirrored hotspot");

            var (stood, stand) = AreaBodyMoveArt.Animate(command, body, visual, moves, ActorDiagnosticAction.Idle, 1, 900);
            Assert.AreEqual((0, 0, 7, true), (stand!.Key.Entry.Ordinal, stand.Key.Frame, stand.Key.Group, stood.FlipX), "turned, it stands on frame 0 of its stand ART");

            var refused = moves with { Status = AreaBodyMoveStatus.Unreadable };
            Assert.AreSame(command, AreaBodyMoveArt.Animate(command, body, visual, refused, ActorDiagnosticAction.Walk, 5, 6).Command);

            var (back, again) = AreaBodyMoveArt.Animate(command, body, visual, moves, ActorDiagnosticAction.Idle, visual.NominalFacing, 0, moved: true);
            Assert.AreEqual((0, 5), (again!.Key.Frame, again.Key.Group), "once moved it stands on its stand ART with its T0 facing too");
            Assert.AreEqual(again.Key, back.Frame);

            // The object's own flip (blit bit 1) stays: it flips a straight pose and unflips a mirrored one.
            var flipped = command with { FlipX = true };
            Assert.IsTrue(AreaBodyMoveArt.Animate(flipped, body, visual, moves, ActorDiagnosticAction.Walk, 5, 0).Command.FlipX);
            Assert.IsFalse(AreaBodyMoveArt.Animate(flipped, body, visual, moves, ActorDiagnosticAction.Walk, 2, 0).Command.FlipX);
            var mirroredT0 = visual with { Mirrored = true };
            // The T0 plan draws a mirrored frame flipped; that flip is the frame's, not the object's.
            Assert.IsFalse(AreaBodyMoveArt.Animate(command with { Visual = mirroredT0.Key, FlipX = true }, body, mirroredT0, moves, ActorDiagnosticAction.Walk, 5, 0).Command.FlipX,
                "a mirrored T0 frame is no object flip");
        });
    }

    [TestMethod]
    public void BytesAfterTheLastFrameAreNoPartOfTheArtAndAOneRotationArtMirrors()
    {
        var walk = Art(2, 10, 6, 2, groups: 1);
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxab.art", [.. walk, 7, 7, 7])], (path, identity) =>
        {
            var moves = AreaBodyMoveArt.Load(Visual(identity(0)), path);
            Assert.AreEqual(AreaBodyMoveStatus.Ready, moves.Status, moves.Detail);
            var straight = moves.Walk!.Pose(5, 1);
            Assert.AreEqual((0, 1, false, walk.Length), (straight.Key.Group, straight.Key.Frame, straight.FlipX, straight.Key.ViewLength));
            var mirrored = moves.Walk.Pose(3, 1);
            Assert.AreEqual((0, true, 6 - 2 - 1), (mirrored.Key.Group, mirrored.FlipX, mirrored.HotX), "rotation 3 mirrors group 0, as the T0 body");
        });
    }

    // A sneaking NPC shows the weapon and shield 0x465020 gives it, not the letters of its map art, and its picture is the file its step is timed by (#6340).
    [TestMethod]
    public void AStealthWalkIsDrawnFromTheArtOfTheShownWeaponThatTimesIt()
    {
        const uint human = 2u << 28 | 1u << 27; // hmm, no armour
        // The map art holds a sword and a shield; every file has another width, so a picture names its file.
        (string Name, byte[] Payload)[] Files(params string[] letters) => [("art/critter/hmm/hmmuwsda.art", Art(1, 10, 40, 1)), .. letters.Select((l, i) =>
            ($"art/critter/hmm/hmmuw{l}.art", Art(2, 10, 10 + i, 1, offset: _ => (4 * (i + 2), 2 * (i + 2)))))];
        void Check(string[] letters, int weapon, int shield, string expected)
        {
            var files = Files(letters);
            WithArchive(files, (path, identity) =>
            {
                var visual = Visual(identity(0));
                var moves = AreaBodyMoveArt.Load(visual, path);
                var shown = moves.Showing(ActorDiagnosticAction.Sneak, weapon, shield, (a, w, s) => AreaBodyMoveArt.LoadArmed(visual, path, a, w, s));
                var label = $"weapon {weapon} shield {shield} of {string.Join(' ', letters)}";
                Assert.AreEqual($"art/critter/hmm/hmmuw{expected}.art", shown.For(ActorDiagnosticAction.Sneak)!.Name, label);
                byte[]? Payload(string name) => files.FirstOrDefault(f => f.Name.Equals(name.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase)).Payload;
                var timing = new AreaCritterArtFiles((_, _) => null, name => Payload(name) is not null, (name, count) => Payload(name) is { } bytes ? bytes[..Math.Min(count, bytes.Length)] : null).Timing(human, weapon, shield)!;
                Assert.AreEqual(GaitStride.Of(ArtDecoder.InspectFrameTable(Payload($"art/critter/hmm/hmmuw{expected}.art")!)), timing.Sneak, "timed by the same file: " + label);
            });
        }
        string[] all = ["xab", "xdb", "xhb", "xad", "sad", "xdd", "sdd", "xhd"];
        Check(all, 0, 0, "xad");
        Check(all, 3, 0, "xdd");
        Check(all, 3, 1, "sdd");
        Check(all, 1, 1, "sad"); // weapon 1 is weapon 0 in the stealth walk (MA2)
        Check(["xab", "xdb", "xad", "xdd", "sdd"], 7, 1, "sdd"); // a two-handed sword with a shield is written as the sword
        Check(["xab", "xdb", "xhb", "xad", "xhd"], 7, 1, "xhd");
        Check(["xab", "xdb", "xad", "sdd"], 8, 1, "xad");
        Check(["xab", "xdb", "sdd"], 0, 0, "xab"); // the map art's stealth walk is no other weapon's
        Check(["xab", "xdb"], 3, 1, "xdb");
        Check(["xab", "xdb"], 5, 0, "xab"); // no walk of that weapon either: the bare one, not the map art's
    }

    // The crouch (animation 5) keeps the weapon and shield, weapon 1 is weapon 0 (0x41D510); a file the body lacks is its bare crouch, never the stand's.
    [TestMethod]
    public void ACrouchIsDrawnFromTheArtOfTheShownWeapon()
    {
        void Check(string[] letters, int weapon, int shield, string? expected) =>
            WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 4, 1)), .. letters.Select(l => ($"art/critter/hmm/hmmuw{l}.art", Art(1, 10, 4, 1)))], (path, identity) =>
                Assert.AreEqual(expected is null ? null : $"art/critter/hmm/hmmuw{expected}.art", AreaBodyMoveArt.LoadArmed(Visual(identity(0)), path, AreaBodyMoveArt.Concealed, weapon, shield).Art?.Name, $"{weapon}/{shield}"));
        string[] all = ["xaf", "saf", "xdf", "sdf", "xhf"];
        Check(all, 0, 0, "xaf");
        Check(all, 1, 0, "xaf");
        Check(all, 1, 1, "saf");
        Check(all, 3, 1, "sdf");
        Check(all, 7, 1, "sdf"); // a two-handed sword with a shield is written as the sword
        Check(["xaf"], 8, 1, "xaf");
        Check([], 3, 0, null);
    }

    // The walk keeps the weapon alone, the run its own ART; without one it is the shown walk.
    [TestMethod]
    public void AWalkShowsTheWeaponAndARunOnlyWhenItIsTheWalk()
    {
        WithArchive([("art/critter/hmm/hmmuwsda.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxab.art", Art(2, 10, 4, 1)), ("art/critter/hmm/hmmuwxdb.art", Art(3, 10, 4, 1))], (path, identity) =>
        {
            var visual = Visual(identity(0));
            var moves = AreaBodyMoveArt.Load(visual, path);
            AreaBodyMoves Shown(AreaBodyMoves of, ActorDiagnosticAction action, int weapon) => of.Showing(action, weapon, 1, (a, w, s) => AreaBodyMoveArt.LoadArmed(visual, path, a, w, s));
            Assert.AreEqual("art/critter/hmm/hmmuwxab.art", Shown(moves, ActorDiagnosticAction.Walk, 0).Walk!.Name);
            Assert.AreEqual("art/critter/hmm/hmmuwxab.art", Shown(moves, ActorDiagnosticAction.Run, 0).For(ActorDiagnosticAction.Run)!.Name);
            Assert.AreSame(moves, Shown(moves, ActorDiagnosticAction.Walk, 5), "no walk of that weapon: the body's own");
            Assert.AreSame(moves, Shown(moves, ActorDiagnosticAction.Idle, 0));
            var runs = moves with { Run = moves.Walk };
            Assert.AreSame(runs, Shown(runs, ActorDiagnosticAction.Run, 0));
        });
    }

    // A body on a new gait clock (its group was built again on another map or by a load) is its T0 frame only while it stands in the facing of its map data; in any other it is drawn turned (ARC-RENDER-5871).
    [TestMethod]
    public void AnUnmovedBodyIsItsT0FrameOnlyInItsMapFacing()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxab.art", Art(4, 10, 6, 2))], (path, identity) =>
        {
            var body = AreaCombatTests.Body();
            var visual = Visual(identity(0));
            var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
            var moves = AreaBodyMoveArt.Load(visual, path);
            for (var facing = 0; facing < 8; facing++)
            {
                var cycle = new AreaBodyCycle();
                var frame = cycle.Observe(ActorDiagnosticAction.Idle, 100);
                var t0 = facing == visual.NominalFacing;
                Assert.AreEqual(t0, AreaBodyMoveArt.StandsAtT0(visual, ActorDiagnosticAction.Idle, facing, cycle.Moved));
                var (drawn, pose) = AreaBodyMoveArt.Animate(command, body, visual, moves, ActorDiagnosticAction.Idle, facing, frame, cycle.Moved);
                if (t0) { Assert.AreSame(command, drawn); Assert.IsNull(pose); }
                else Assert.AreEqual((facing is 1 or 2 or 3 ? 8 - facing : facing, 0), (drawn.Frame.Group, drawn.Frame.Frame), "facing " + facing);
                Assert.IsFalse(AreaBodyMoveArt.StandsAtT0(visual, ActorDiagnosticAction.Walk, facing, false));
                cycle.Turn();
                Assert.IsFalse(AreaBodyMoveArt.StandsAtT0(visual, ActorDiagnosticAction.Idle, facing, cycle.Moved), "turned in place it stays on its stand ART");
            }
        });
    }

    [TestMethod]
    public void TheGaitClockRunsThroughAWalkAndRestartsOnAChange()
    {
        var cycle = new AreaBodyCycle();
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Idle, 100));
        Assert.IsFalse(cycle.Moved);
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Walk, 200, 50));
        Assert.IsTrue(cycle.Moved);
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Walk, 249, 50));
        Assert.AreEqual(7, cycle.Observe(ActorDiagnosticAction.Walk, 550, 50), "the walk's steps share one cycle");
        // ARC-WORLD-5458: another pace goes on from the frame shown.
        Assert.AreEqual(7, cycle.Observe(ActorDiagnosticAction.Walk, 575, 100));
        Assert.AreEqual(7, cycle.Observe(ActorDiagnosticAction.Walk, 610, 100), "7.5 frames and 0.35 of one");
        Assert.AreEqual(8, cycle.Observe(ActorDiagnosticAction.Walk, 630, 100));
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Run, 700, 50), "a new gait restarts it");
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Idle, 750));
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Run, 800, 50), "a new walk restarts it");
        Assert.AreEqual(0, cycle.Observe(ActorDiagnosticAction.Run, 100, 50), "a clock set back restarts it");
        Assert.AreEqual(1, cycle.Observe(ActorDiagnosticAction.Run, 150, 50));
    }

    [TestMethod]
    public void AnAiMoverStepsWithItsGaitUntilTheStepEnds()
    {
        var movers = new AreaAiMovers();
        var key = AreaCombatTests.Body().Key;
        movers.Step("npc", key, new(5, 5), new(6, 5), 1000, 500, running: true);
        var mover = movers.Of("npc")!;
        Assert.IsTrue(mover.Running);
        Assert.AreEqual(NeighborDirection.XPlus, mover.Facing);
        Assert.IsTrue(mover.Stepping(1000) && mover.Stepping(1499));
        Assert.IsFalse(mover.Stepping(1500));
        movers.Settle(1500);
        Assert.IsFalse(movers.Of("npc")!.Stepping(1500));
        movers.Step("npc", key, new(5, 5), new(7, 5), 1500, 500);
        Assert.IsFalse(movers.Of("npc")!.Running, "a walked step");
    }

    [TestMethod]
    public void AnAiMoversBodyCommandCarriesTheOffsetItsStepLeavesInsideTheCell()
    {
        // ARC-RENDER-4992, ARC-RENDER-5143: the step offset is the projected distance from the present cell (the one under the anchor, 0x4B9420) to the anchor:
        // it grows from the cell left to the border, half way from (5,5) to (6,5), and there is re-based on the cell entered; zero at both ends.
        var movers = new AreaAiMovers();
        var body = AreaCompositionFixture.Body(0);
        var command = AreaScenePlan.Create([], [body], [AreaCompositionFixture.Visual(body, 160, 160, 40, 80)]).Commands.Single();
        movers.Step("npc", body.Key, new(5, 5), new(6, 5), 1000, 500);
        AreaDrawCommand At(long now) => movers.Commands(key => key == body.Key ? command : null, now).Single();
        (int, int, int, int) Placed(long now) => At(now) is var c ? (c.MapX, c.MapY, c.StepOffsetX, c.StepOffsetY) : default;
        Assert.AreEqual((5, 5, 0, 0), Placed(1000));
        Assert.AreEqual((5, 5, -10, 5), Placed(1125));
        Assert.AreEqual((5, 5, -20, 10), Placed(1249));
        Assert.AreEqual((6, 5, 20, -10), Placed(1250));
        Assert.AreEqual((6, 5, 10, -5), Placed(1375));
        Assert.AreEqual((6, 5, 0, 0), Placed(1500));
    }

    // ARC-RENDER-5144 (ledger WO1 to WO4): an NPC whose map data stands it off its tile's centre.
    private static readonly (int X, int Y) MapOffset = (8, -5);

    private static AreaDrawCommand Shifted(AreaAiMovers movers, long now, out (int X, int Y) shift)
    {
        var body = AreaCompositionFixture.Body(0);
        var visual = AreaCompositionFixture.Visual(body, 160, 160, 40, 80) with { ObjectOffsetX = MapOffset.X, ObjectOffsetY = MapOffset.Y };
        var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
        var moved = movers.Commands(key => key == body.Key ? command : null, now).Single();
        shift = (moved.Destination.X - command.Destination.X, moved.Destination.Y - command.Destination.Y);
        var pose = movers.Poses(now).Single();
        Assert.AreEqual(shift, (pose.ShiftX, pose.ShiftY), "the pose is the body's shift");
        return moved;
    }

    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(-1, 0)]
    [DataRow(1, 1)]
    [DataRow(0, -1)]
    public void WhatIsDrawnOnAWalkingNpcStandsAtItsBodysAnchorInEveryFrameOfAStep(int dx, int dy)
    {
        // ARC-RENDER-5382 (0x43B390, ledger WO5): the body and its eye candy share one anchor, the present cell with the pixel offsets there.
        var movers = new AreaAiMovers();
        var body = AreaCompositionFixture.Body(0);
        Assert.IsNull(movers.StandOf("npc", 0), "never moved");
        var home = Arcanum.Data.Terrain.TerrainGeometry.Project(5, 5);
        var ends = 1000 + movers.Step("npc", body.Key, new(5, 5), new(5 + dx, 5 + dy), 1000, 500, mapOffset: MapOffset);
        for (var now = 1000L; now <= ends; now += 25)
        {
            var command = Shifted(movers, now, out var shift);
            var stand = movers.StandOf("npc", now)!.Value;
            Assert.AreEqual((stand.CellX, stand.CellY, stand.OffsetX, stand.OffsetY, movers.Of("npc")!.RestPixels(now)), AreaBodyStand.Moved("npc", null, movers, now), "ARC-UI-5699: the text asks the same place");
            Assert.AreEqual((command.MapX, command.MapY), ((int)stand.CellX, (int)stand.CellY), $"the body's cell at {now}");
            var tile = Arcanum.Data.Terrain.TerrainGeometry.Project((int)stand.CellX, (int)stand.CellY);
            Assert.AreEqual((home.X + MapOffset.X + shift.X, home.Y + MapOffset.Y + shift.Y), (tile.X + stand.OffsetX, tile.Y + stand.OffsetY), $"the body's anchor at {now}");
        }
        movers.Settle(ends);
        Assert.AreEqual((5L + dx, 5L + dy, 0, 0), movers.StandOf("npc", ends), "the walk is over: the tile's centre");
    }

    [TestMethod]
    public void AWalkKeepsTheMapOffsetWhileItGoesStraightAndDropsItAtItsEnd()
    {
        var movers = new AreaAiMovers();
        var key = AreaCompositionFixture.Body(0).Key;
        movers.Step("npc", key, new(5, 5), new(6, 5), 1000, 500, mapOffset: MapOffset);
        Shifted(movers, 1000, out var shift);
        Assert.AreEqual((0, 0), shift, "no jump at the first step");
        // ARC-RENDER-5384 (WO8): down-left past both centre lines: 5 pixels more down (a quarter of the step), so 10 more to the left: (8, -5) becomes (-2, 0).
        movers.Settle(1624, _ => true);
        Assert.IsNotNull(movers.Of("npc")!.From, "the step is a quarter longer");
        movers.Settle(1625, _ => true);
        Shifted(movers, 1625, out shift);
        Assert.AreEqual((-50, 25), shift, "between two steps of the walk what is left of the offset stays");
        Assert.AreEqual(500, movers.Step("npc", key, new(5, 5), new(7, 5), 1625, 500, mapOffset: MapOffset), "the next step is a whole one");
        Shifted(movers, 2125, out shift);
        Assert.AreEqual((-90, 45), shift, "the same direction keeps it");
        CollectionAssert.AreEqual(Array.Empty<string>(), movers.Settle(2125, _ => true).ToArray());
        var version = movers.Version;
        movers.Settle(2130, _ => true);
        Assert.AreEqual(version, movers.Version, "a waiting walk changes nothing");
        CollectionAssert.AreEqual(new[] { "npc" }, movers.Settle(2140, _ => false).ToArray());
        var ended = Shifted(movers, 2140, out shift);
        Assert.AreEqual((-80 - MapOffset.X, 40 - MapOffset.Y), shift, "the walk's end puts it on the tile's centre");
        Assert.AreEqual((-MapOffset.X, -MapOffset.Y), (ended.StepOffsetX, ended.StepOffsetY), "so the light's anchor (visual offset plus step offset) is the centre too");
        Assert.AreEqual(AreaScenePlan.SameCellRanks(0, 0), (ended.FirstRank, ended.SecondRank));
        movers.Step("npc", key, new(5, 5), new(8, 5), 3000, 500, mapOffset: MapOffset);
        Shifted(movers, 3000, out shift);
        Assert.AreEqual((-80 - MapOffset.X, 40 - MapOffset.Y), shift, "a later walk does not bring it back");
    }

    [TestMethod]
    public void AWalkDropsTheMapOffsetAtItsFirstChangeOfDirection()
    {
        var movers = new AreaAiMovers();
        var key = AreaCompositionFixture.Body(0).Key;
        movers.Step("npc", key, new(5, 5), new(6, 5), 1000, 500, mapOffset: MapOffset);
        movers.Settle(1500, _ => true);
        movers.Step("npc", key, new(5, 5), new(6, 6), 1500, 500, mapOffset: MapOffset);
        Assert.AreEqual((0, 0), movers.Of("npc")!.Rest);
    }

    [TestMethod]
    public void AnNpcThatWalkedBackToItsMapCellIsStillMovedByItsDroppedOffset()
    {
        var movers = new AreaAiMovers();
        var key = AreaCompositionFixture.Body(0).Key;
        movers.Step("npc", key, new(5, 5), new(6, 5), 1000, 500, mapOffset: MapOffset);
        movers.Settle(1700);
        movers.Step("npc", key, new(5, 5), new(5, 5), 1700, 500, mapOffset: MapOffset);
        movers.Settle(2200);
        Assert.IsTrue(movers.IsMoved("npc"), "its T0 body is not where it stands");
        Shifted(movers, 2200, out var shift);
        Assert.AreEqual((-MapOffset.X, -MapOffset.Y), shift);
    }

    [TestMethod]
    public void ATurnInPlaceKeepsTheMapOffsetAndARelocationDropsIt()
    {
        var movers = new AreaAiMovers();
        var key = AreaCompositionFixture.Body(0).Key;
        movers.Face("npc", key, new(5, 5), new(5, 6), MapOffset);
        movers.Settle(1000);
        Assert.IsFalse(movers.IsMoved("npc"));
        Shifted(movers, 1000, out var shift);
        Assert.AreEqual((0, 0), shift);
        movers.Restore("npc", key, new(5, 5), new(5, 5), NeighborDirection.XPlus, MapOffset, keepOffset: true);
        Assert.IsFalse(movers.IsMoved("npc"));
        movers.Restore("npc", key, new(5, 5), new(6, 5), NeighborDirection.XPlus, MapOffset);
        Shifted(movers, 1000, out shift);
        Assert.AreEqual((-40 - MapOffset.X, 20 - MapOffset.Y), shift);
        movers.Step("npc", key, new(5, 5), new(7, 5), 1000, 500, mapOffset: MapOffset);
        movers.Clear();
        movers.Step("npc", key, new(5, 5), new(6, 5), 1000, 500, mapOffset: MapOffset);
        movers.Face("npc", key, new(5, 5), new(6, 6), MapOffset);
        Assert.AreEqual((0, 0), movers.Of("npc")!.Rest, "a turn that cuts a walk ends it");
    }

    // ARC-RENDER-5384 (0x42EF60, ledger WO8): where a step that begins off the tile's centre ends, for the eight screen directions.
    [TestMethod]
    [DataRow(-1, -1, 6, 10, 1.25, 6, 0)] // up: y alone
    [DataRow(-1, -1, 6, -10, 0.75, 6, 0)]
    [DataRow(1, 1, 6, 10, 0.75, 6, 0)] // down
    [DataRow(-1, 1, 20, 7, 0.75, 0, 7)] // right: x alone
    [DataRow(1, -1, 20, 7, 1.25, 0, 7)] // left
    [DataRow(1, 0, -10, 0, 1.0, -10, 0)] // down-left: ahead on one axis only, the other decides
    [DataRow(1, 0, -10, 5, 0.75, 0, 0)] // ahead on both by the same share
    [DataRow(1, 0, 0, -5, 1.25, -10, 0)]
    [DataRow(0, 1, 0, -5, 1.25, 10, 0)] // down-right
    [DataRow(-1, 0, 0, 5, 1.25, 10, 0)] // up-right
    [DataRow(0, -1, 0, 5, 1.25, -10, 0)] // up-left
    public void AStepEndsWhereTheAnchorPassesTheCentreAlongTheWalk(int du, int dv, int x, int y, double share, int leftX, int leftY)
    {
        var end = AreaAiMover.StepEnd((x, y), new(5, 5), new(5 + du, 5 + dv));
        Assert.AreEqual(share, end.Share, 1e-9);
        Assert.AreEqual((leftX, leftY), end.Left);
        Assert.AreEqual((1d, (0, 0)), AreaAiMover.StepEnd((0, 0), new(5, 5), new(5 + du, 5 + dv)));
    }

    [TestMethod]
    public void APushKeepsTheOffsetAndACentringDropsItWhereTheNpcStands()
    {
        var movers = new AreaAiMovers();
        var key = AreaCompositionFixture.Body(0).Key;
        Assert.IsFalse(movers.Centre("npc", key, new(5, 5), NeighborDirection.YPlus, (0, 0)), "nothing to drop");
        Assert.IsNull(movers.Of("npc"));
        Assert.AreEqual(35, movers.Step("npc", key, new(5, 5), new(6, 5), 1000, 35, keepFacing: true, mapOffset: MapOffset));
        movers.Settle(1035);
        Assert.AreEqual(MapOffset, movers.Of("npc")!.Rest, "a push keeps it (WO9)");
        Assert.IsTrue(movers.Centre("npc", key, new(5, 5), NeighborDirection.YPlus, MapOffset));
        Assert.IsFalse(movers.Centre("npc", key, new(5, 5), NeighborDirection.YPlus, MapOffset), "once");
        Shifted(movers, 1035, out var shift);
        Assert.AreEqual((-40 - MapOffset.X, 20 - MapOffset.Y), shift);
        movers.Clear();
        Assert.IsTrue(movers.Centre("npc", key, new(5, 5), NeighborDirection.YPlus, MapOffset), "an NPC that never moved");
        Assert.AreEqual((new CellCoord(5, 5), NeighborDirection.YPlus, (0, 0)), (movers.Of("npc")!.Cell, movers.Of("npc")!.Facing, movers.Of("npc")!.Rest));
        Assert.IsTrue(movers.IsMoved("npc"));
    }

    [TestMethod]
    public void TheTileUnderAWalkingNpcCountsItsMapOffset()
    {
        // 0x4B9420 looks the tile up at the anchor with the pixel offsets: (-19, 10) is almost half a tile toward +X, so the tile changes at once.
        var movers = new AreaAiMovers();
        movers.Step("npc", AreaCombatTests.Body().Key, new(5, 5), new(6, 5), 1000, 500, mapOffset: (-19, 10));
        Assert.AreEqual(new CellCoord(5, 5), movers.Of("npc")!.CellAt(1000));
        Assert.AreEqual(new CellCoord(6, 5), movers.Of("npc")!.CellAt(1050));
    }

    [TestMethod]
    [DataRow(1, 0, true)]
    [DataRow(0, 1, true)]
    [DataRow(1, 1, true)]
    [DataRow(-1, 0, false)]
    [DataRow(0, -1, false)]
    [DataRow(-1, -1, false)]
    public void AnAiMoverChangesTileAtTheHalfStepInEveryDirection(int du, int dv, bool atTheBorder)
    {
        // ARC-RENDER-5143 (HL1), the six directions whose two axes move the same way: the border point itself belongs to the higher cell (0x4B8730 floors), so a step down leaves its cell just after it.
        CellCoord from = new(5, 5), to = new(5 + du, 5 + dv);
        var movers = new AreaAiMovers();
        movers.Step("npc", AreaCombatTests.Body().Key, from, to, 1000, 500);
        var mover = movers.Of("npc")!;
        Assert.AreEqual(to, mover.Cell, "the goal machine holds the destination from the start");
        Assert.AreEqual(from, mover.CellAt(1000));
        Assert.AreEqual(from, mover.CellAt(1249));
        Assert.AreEqual(atTheBorder ? to : from, mover.CellAt(1250));
        Assert.AreEqual(to, mover.CellAt(1251));
        Assert.AreEqual(to, mover.CellAt(1500));
        movers.Settle(1500);
        Assert.AreEqual(to, movers.Of("npc")!.CellAt(1500));
    }

    [TestMethod]
    public void AnAiMoversPoseIsTheShiftItsBodyCommandCarries()
    {
        // ARC-DEV-353: the carried light of an NPC is stood by the pose, so the pose must be the shift Commands applies to the body.
        var movers = new AreaAiMovers();
        var body = AreaCompositionFixture.Body(0);
        var command = AreaScenePlan.Create([], [body], [AreaCompositionFixture.Visual(body, 160, 160, 40, 80)]).Commands.Single();
        movers.Step("npc", body.Key, new(5, 5), new(6, 5), 1000, 500);
        foreach (var now in new long[] { 1000, 1250, 1500 })
        {
            var moved = movers.Commands(key => key == body.Key ? command : null, now).Single();
            var pose = movers.Poses(now).Single();
            Assert.AreEqual(body.Key, pose.Key);
            Assert.AreEqual((moved.Destination.X - command.Destination.X, moved.Destination.Y - command.Destination.Y), (pose.ShiftX, pose.ShiftY));
            Assert.AreEqual((moved.MapX, moved.MapY), (pose.CellX, pose.CellY));
        }
    }

    // ARC-RENDER-038: an NPC's armed ARTs (its combat stand and attacks) are named as the original resolves them (MA2, MA3) and repaired
    // (MA1), then fall back as the hero's do (WA8 not ready).
    [TestMethod]
    public void AnArmedArtIsNamedByShieldWeaponAndAnimationAndRepaired()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwsdu.art", Art(7, 12, 6, 2, action: 4)),
            ("art/critter/hmm/hmmuwxao.art", Art(5, 9, 6, 2, action: 3)), ("art/critter/hmm/hmmuwxbu.art", Art(9, 15, 6, 2, action: 6)),
            ("art/critter/hmm/hmmuwsda.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxju.art", Art(9, 15, 6, 2, action: 6))], (path, identity) =>
        {
            var visual = Visual(identity(0));
            var low = AreaBodyMoveArt.LoadArmed(visual, path, 21, 3, 1);
            Assert.AreEqual(AreaBodyMoveStatus.Ready, low.Status, low.Detail);
            Assert.AreEqual("art/critter/hmm/hmmuwsdu.art", low.Art!.Name, "a missing low attack is the attack (MA1)");
            Assert.AreEqual((20, 3, 1, 7, 4, 12), (low.Animation, low.Weapon, low.Shield, low.Art.FramesPerGroup, low.Art.ActionFrame, low.Art.FramesPerSecond));
            var twoHanded = AreaBodyMoveArt.LoadArmed(visual, path, 20, 7, 1);
            Assert.AreEqual(("art/critter/hmm/hmmuwsdu.art", 7, 1), (twoHanded.Art!.Name, twoHanded.Weapon, twoHanded.Shield),
                "a two-handed sword with a shield is written as the sword (MA3)");
            var thrown = AreaBodyMoveArt.LoadArmed(visual, path, 14, 5, 1);
            Assert.AreEqual(("art/critter/hmm/hmmuwxao.art", 14, 0, 0), (thrown.Art!.Name, thrown.Animation, thrown.Weapon, thrown.Shield),
                "the throw clears weapon and shield (MA2)");
            var bare = AreaBodyMoveArt.LoadArmed(visual, path, 20, 4, 1);
            Assert.AreEqual(("art/critter/hmm/hmmuwxbu.art", 20, 1, 0), (bare.Art!.Name, bare.Animation, bare.Weapon, bare.Shield),
                "an axe and shield without their ARTs attack bare-handed");
            var unrepaired = AreaBodyMoveArt.LoadArmed(visual, path, 21, 9, 0);
            Assert.AreEqual(("art/critter/hmm/hmmuwxbu.art", 20, 1), (unrepaired.Art!.Name, unrepaired.Animation, unrepaired.Weapon),
                "weapon 9's low attack is not repaired to its attack (WA10): bare hands attack");
            var stand = AreaBodyMoveArt.LoadArmed(visual, path, AreaBodyMoveArt.Stand, 3, 1);
            Assert.AreEqual(("art/critter/hmm/hmmuwsda.art", 0), (stand.Art!.Name, stand.Animation), "the combat stand keeps weapon and shield");
            var missing = AreaBodyMoveArt.LoadArmed(visual, path, AreaBodyMoveArt.Stand, 2, 0);
            Assert.AreEqual(AreaBodyMoveStatus.ArtMissing, missing.Status);
            Assert.IsNull(missing.Art);
            Assert.AreEqual(AreaBodyMoveStatus.SourceUnavailable, AreaBodyMoveArt.LoadArmed(visual, null, 20, 1, 0).Status);
            Assert.AreEqual(AreaBodyMoveStatus.NotACritterArt, AreaBodyMoveArt.LoadArmed(visual with { RawArt = 0x40000000 }, path, 20, 1, 0).Status);
            Assert.AreEqual(AreaBodyMoveStatus.EntryMismatch, AreaBodyMoveArt.LoadArmed(visual with { Entry = visual.Entry with { Offset = 9 } }, path, 20, 1, 0).Status);
            Assert.IsNull(AreaBodyMoveArt.LoadArmed(visual, path, 20, 15, 0).Art, "no ART names weapon part 15");

            // The attack frame is placed as a move frame is.
            var body = AreaCombatTests.Body();
            var command = AreaScenePlan.Create([], [body], [visual]).Commands.Single();
            var (posed, pose) = AreaBodyMoveArt.Pose(command, body, visual, low.Art, 5, 3)!.Value;
            Assert.AreEqual((3, 5, "art/critter/hmm/hmmuwsdu.art"), (pose.Key.Frame, pose.Key.Group, low.Art.Name));
            Assert.AreEqual((command.Destination.X + visual.HotX - 2, pose.Key), (posed.Destination.X, posed.Frame));
            Assert.IsNull(AreaBodyMoveArt.Pose(command with { Visual = visual.Key with { SourceIndex = 99 } }, body, visual, low.Art, 5, 0));
        });
    }

    private static uint ItemArt(int part) => (6u << 28) | ((uint)part << 6);

    // ARC-COMBAT-2800: a companion (an NPC) wielding a reach weapon (the installed spear case, part 2) or a ranged one (bow 8, firearms 6, 10, 13) asks for the attack (20) with its weapon part, and the
    // load names that part's ART; a returning throw (14) draws no weapon (WA1, WA4, MA2, MA3). The installed parts and bodies are pinned by CompanionWeaponAttackArtCensusRealDataTests.
    [TestMethod]
    public void AReachOrRangedWeaponAttackWantsAndLoadsItsOwnPartsAttackArt()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 6, 2)), ("art/critter/hmm/hmmuwxcu.art", Art(5, 9, 6, 2, action: 2)), ("art/critter/hmm/hmmuwxgu.art", Art(5, 9, 6, 2, action: 3)),
            ("art/critter/hmm/hmmuwxiu.art", Art(6, 9, 6, 2, action: 3)), ("art/critter/hmm/hmmuwxku.art", Art(7, 9, 6, 2, action: 4)), ("art/critter/hmm/hmmuwxnu.art", Art(8, 9, 6, 2, action: 5))], (path, identity) =>
        {
            var visual = Visual(identity(0));
            var critter = 2u << 28;
            foreach (var (part, letter, frames) in new[] { (2, 'c', 5), (6, 'g', 5), (8, 'i', 6), (10, 'k', 7), (13, 'n', 8) })
            {
                var request = AreaAiAttackArtRules.Request(critter, ItemArt(part), 0, null, 0, 0, critter);
                Assert.AreEqual(new AreaAiAttackArtRequest(WeaponArtRules.AttackAnimation, part, 0), request, $"part {part}");
                var load = AreaBodyMoveArt.LoadArmed(visual, path, request.Animation, request.Weapon, request.Shield);
                Assert.AreEqual(AreaBodyMoveStatus.Ready, load.Status, load.Detail);
                Assert.AreEqual(($"art/critter/hmm/hmmuwx{letter}u.art", WeaponArtRules.AttackAnimation, part, frames), (load.Art!.Name, load.Animation, load.Weapon, load.Art.FramesPerGroup));
            }
            var thrown = AreaAiAttackArtRules.Request(critter, ItemArt(1), WeaponArtRules.ReturningWeaponFlag, null, 0, 0, critter);
            Assert.AreEqual(new AreaAiAttackArtRequest(WeaponArtRules.ThrowAnimation, 1, 0), thrown, "a returning weapon throws");
        });
    }

    // ARC-RENDER-038: the weapon and animation an NPC's attack wants (WA1, WA4), its rate and the frame its play shows.
    [TestMethod]
    public void AnNpcAttackWantsItsWeaponAndAnimationAndPlaysItsFrames()
    {
        const uint dagger = (6u << 28) | (2u << 6), critter = 2u << 28;
        Assert.AreEqual(new AreaAiAttackArtRequest(20, 1, 0), AreaAiAttackArtRules.Request(critter, null, 0, null, 0, 0, critter), "bare hands");
        Assert.AreEqual(new AreaAiAttackArtRequest(20, 2, 1), AreaAiAttackArtRules.Request(critter, dagger, 0, 7, 0, 0, critter), "a dagger and a shield");
        Assert.AreEqual(0, AreaAiAttackArtRules.Request(critter, dagger, 0, 5, 0, 0, critter).Shield, "only an armour item shows as a shield");
        Assert.AreEqual(14, AreaAiAttackArtRules.Request(critter, dagger, 0x40, null, 0, 0, critter).Animation, "a returning weapon is thrown");
        Assert.AreEqual(21, AreaAiAttackArtRules.Request(critter, dagger, 0, null, 0, AreaAiAttackArtRules.LyingAnimation, critter).Animation, "a lying target");
        Assert.AreEqual(21, AreaAiAttackArtRules.Request(critter, null, 0, null, 0x80, 0, critter).Animation, "a shrunk target");
        Assert.AreEqual(21, AreaAiAttackArtRules.Request(critter, null, 0, null, 0, 0, 12u << 28).Animation, "a short monster (species 0)");
        // ARC-RENDER-3678: the parts are those 0x465020 leaves in the attacker's art (WA2): the setters keep 0..14, and an art that holds no
        // weapon shows none; a monster and a unique NPC art show theirs as a critter's.
        const uint subtype15 = (6u << 28) | (15u << 6), scenery = 4u << 28;
        Assert.AreEqual(new AreaAiAttackArtRequest(20, 0, 1), AreaAiAttackArtRules.Request(critter, subtype15, 0, 7, 0, 0, critter), "a part of 15 sets 0");
        Assert.AreEqual(new AreaAiAttackArtRequest(14, 0, 0), AreaAiAttackArtRules.Request(scenery, dagger, 0x40, 7, 0, 0, critter), "no weapon art class");
        foreach (var attacker in new[] { 12u << 28, 13u << 28 })
            Assert.AreEqual(new AreaAiAttackArtRequest(20, 2, 1), AreaAiAttackArtRules.Request(attacker, dagger, 0, 7, 0, 0, critter), $"{attacker:X8}");

        Assert.AreEqual(10, AreaAiAttackArtRules.FramesPerSecond(new(20, 2, 0, 9, 6, 15), 20, 8), "the dagger's attack rate");
        Assert.AreEqual(13, AreaAiAttackArtRules.FramesPerSecond(new(21, 1, 0, 9, 6, 15), 21, 8), "the bare hands' low attack rate");
        Assert.AreEqual(14, AreaAiAttackArtRules.FramesPerSecond(new(20, 3, 0, 9, 6, 15), 21, 8), "a low attack drawn with the attack's file keeps the low-attack rate");
        Assert.AreEqual(9, AreaAiAttackArtRules.FramesPerSecond(new(14, 0, 0, 9, 6, 9), 14, 8), "the throw plays at its ART's own rate");
        Assert.AreEqual(Arcanum.Simulation.Combat.AttackArtWeapon.NoWeapon, AreaAiAttackArtRules.ClipWeapon(new(14, 0, 0, 9, 6, 9)));

        var moments = Arcanum.Simulation.Combat.RealTimeCombatRules.Schedule(new(4, 2, 100, Arcanum.Simulation.Combat.AttackArtWeapon.Dagger));
        var play = new AreaAiAttackPlay("npc", 1000, new(20, 2, 0), new(20, 2, 0, 4, 2, 10), moments);
        Assert.IsNull(play.Frame(999));
        Assert.AreEqual(moments[0].Frame, play.Frame(1000 + moments[0].AtMs), "frame 1 shows at the first update");
        Assert.AreEqual(moments[1].Frame, play.Frame(1000 + moments[1].AtMs));
        Assert.AreEqual(3, play.Frame(play.EndMs - 1), "the last frame shows until the play ends");
        Assert.IsNull(play.Frame(play.EndMs));
    }

    internal static AreaVisualRecord Visual(AreaEntryIdentity entry) =>
        AreaCombatTests.Visual(AreaCombatTests.Body(), entry, width: 6, height: 2, hotX: 2, hotY: 1);

    // ARC-RENDER-3414: the loads of one owner share an open archive; a changed file is opened again, and the results are those of a
    // load that opens the archive itself.
    [TestMethod]
    public void HeldArchivesAreOpenedOnceUntilTheFileChanges()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxab.art", Art(3, 10, 4, 1))], (path, identity) =>
        {
            var visual = Visual(identity(0));
            using var archives = new AreaArtArchives();
            var moves = AreaBodyMoveArt.Load(visual, path, archives);
            var stand = AreaBodyMoveArt.LoadArmed(visual, path, AreaBodyMoveArt.Stand, 0, 0, archives);
            Assert.AreEqual((AreaBodyMoveStatus.Ready, AreaBodyMoveStatus.Ready, 1), (moves.Status, stand.Status, archives.Opened), moves.Detail + stand.Detail);
            Assert.AreEqual(AreaBodyMoveArt.Load(visual, path).Detail, moves.Detail);
            Assert.AreEqual(3, moves.Walk!.FramesPerGroup);

            // The walk is written anew with another frame count; the standing record is unchanged. Windows lets no one write a held file.
            if (!OperatingSystem.IsWindows())
            {
                File.WriteAllBytes(path, AreaCombatTests.Dat([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxab.art", Art(5, 10, 4, 1))]));
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
                var changed = AreaBodyMoveArt.Load(Visual(identity(0)), path, archives);
                Assert.AreEqual((AreaBodyMoveStatus.Ready, 2, 5), (changed.Status, archives.Opened, changed.Walk!.FramesPerGroup), changed.Detail);
            }

            archives.Dispose();
            Assert.ThrowsExactly<ObjectDisposedException>(() => AreaBodyMoveArt.Load(visual, path, archives));
        });
    }

    // ARC-RENDER-3414: through held archives too, a name held twice (case apart) is never chosen and a record number outside the
    // directory is not the standing entry.
    [TestMethod]
    public void AHeldArchiveChoosesNoDoubledNameAndNoRecordOutsideItsDirectory()
    {
        WithArchive([("art/critter/hmm/hmmuwxaa.art", Art(1, 10, 4, 1)), ("art/critter/hmm/hmmuwxab.art", Art(3, 10, 4, 1)),
            ("art/critter/hmm/HMMUWXAB.art", Art(5, 10, 4, 1))], (path, identity) =>
        {
            var visual = Visual(identity(0));
            using var archives = new AreaArtArchives();
            Assert.AreEqual(AreaBodyMoveStatus.WalkMissing, AreaBodyMoveArt.Load(visual, path, archives).Status);
            foreach (var ordinal in new[] { -1, 3 })
                Assert.AreEqual(AreaBodyMoveStatus.EntryMismatch,
                    AreaBodyMoveArt.Load(visual with { Entry = visual.Entry with { Ordinal = ordinal } }, path, archives).Status, $"{ordinal}");
            Assert.AreEqual(1, archives.Opened);
        });
    }

    [TestMethod]
    public void AnArtOverOneMebibyteIsReadAndOneOverTheLimitIsRefused()
    {
        // 48 frames of 14000 x 2 are about 1.3 MB, 160 of them about 4.5 MB.
        byte[] large = Art(6, 10, 14000, 2), tooLarge = Art(20, 10, 14000, 2);
        Assert.IsTrue(large.Length > 1024 * 1024 && large.Length <= AreaArtArchives.MaxArtBytes && tooLarge.Length > AreaArtArchives.MaxArtBytes);
        const uint aid = (2u << 28) | (4u << 11);
        AreaCreatedCritterArtLoad Created(string path) => AreaCreatedCritterArt.Load(aid, new Dictionary<AreaInputKey, string> { [new(AreaSourceRole.Resource1)] = path }, (_, _) => null);
        WithArchive([("art/critter/hmf/hmfuwxaa.art", large), ("art/critter/hmf/hmfuwxab.art", large), ("art/critter/hmf/hmfuwxbu.art", large), ("art/critter/hmf/hmfuwxah.art", large)], (path, identity) =>
        {
            var visual = Visual(identity(0));
            var moves = AreaBodyMoveArt.Load(visual, path);
            Assert.AreEqual((AreaBodyMoveStatus.Ready, 6, 6), (moves.Status, moves.Walk?.FramesPerGroup, moves.Stand?.FramesPerGroup), moves.Detail);
            Assert.AreEqual(14000, moves.Walk!.Pose(4, 5).Frame.Width);
            Assert.AreEqual(AreaBodyMoveStatus.Ready, AreaBodyMoveArt.LoadArmed(visual, path, 20, 1, 0).Status);
            var fall = AreaFallenPoses.Load(visual, path, AreaFallenPoses.FallDown);
            Assert.AreEqual((AreaFallenStatus.Ready, 6), (fall.Status, fall.Frames.Count), fall.Detail);
            var created = Created(path);
            Assert.AreEqual(AreaCreatedCritterArtStatus.Ready, created.Status, created.Detail);
        });
        WithArchive([("art/critter/hmf/hmfuwxaa.art", tooLarge), ("art/critter/hmf/hmfuwxab.art", tooLarge), ("art/critter/hmf/hmfuwxbu.art", tooLarge), ("art/critter/hmf/hmfuwxah.art", tooLarge)], (path, identity) =>
        {
            var visual = Visual(identity(0));
            Assert.AreEqual(AreaBodyMoveStatus.Unreadable, AreaBodyMoveArt.Load(visual, path).Status);
            Assert.AreEqual(AreaBodyMoveStatus.Unreadable, AreaBodyMoveArt.LoadArmed(visual, path, 20, 1, 0).Status);
            Assert.AreEqual(AreaFallenStatus.PoseUnreadable, AreaFallenPoses.Load(visual, path, AreaFallenPoses.FallDown).Status);
            Assert.AreEqual(AreaCreatedCritterArtStatus.Unreadable, Created(path).Status);
        });
    }

    internal static void WithArchive(IReadOnlyList<(string Name, byte[] Payload)> entries, Action<string, Func<int, AreaEntryIdentity>> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"arc-world-111-{Guid.NewGuid():N}.dat");
        try
        {
            File.WriteAllBytes(path, AreaCombatTests.Dat(entries));
            AreaEntryIdentity Identity(int ordinal)
            {
                using var archive = DatArchive.Open(path);
                var entry = archive.Entries.Single(e => e.Ordinal == ordinal);
                return new(new(AreaSourceRole.Resource1), entry.Ordinal, entry.Flags, entry.StoredSize, entry.DeclaredOutputSize, entry.Offset,
                    Convert.ToHexString(SHA256.HashData(entry.RawNameBytes.ToArray())).ToLowerInvariant());
            }
            test(path, Identity);
        }
        finally { File.Delete(path); }
    }

    // A minimal 8-bit ART: `groups` (8, or 1 with the one-rotation flag) groups of `frames` width×height frames with hotspot
    // (hotX, height − 1), palette 0 white.
    internal static byte[] Art(int frames, int fps, int width, int hotX, int groups = 8, int action = 0, Func<int, (int X, int Y)>? offset = null)
    {
        const int headerBytes = 132, paletteBytes = 1024, frameHeaderBytes = 28, height = 2;
        var total = groups * frames; var size = width * height;
        var table = headerBytes + paletteBytes;
        var payload = table + total * frameHeaderBytes;
        var bytes = new byte[payload + total * size];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, groups == 1 ? 1u : 0u);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), fps);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), action);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), frames);
        bytes[headerBytes + 4] = 255; bytes[headerBytes + 5] = 255; bytes[headerBytes + 6] = 255; bytes[headerBytes + 7] = 255;
        for (var index = 0; index < total; index++)
        {
            var frame = table + index * frameHeaderBytes;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame), width);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 4), height);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 8), size);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 12), hotX);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 16), height - 1);
            var (offsetX, offsetY) = offset?.Invoke(index / frames) ?? (0, 0);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 20), offsetX);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 24), offsetY);
            bytes.AsSpan(payload + index * size, size).Fill(1);
        }
        return bytes;
    }
}
