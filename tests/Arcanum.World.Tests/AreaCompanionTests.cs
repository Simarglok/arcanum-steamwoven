using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-016 over the strict owner fixture (core sectors 1452..1453 x 1290..1291, blocking scenery at (5,1), an
/// OF_NO_BLOCK canopy at (6,1), spawn (6,1)). The fixture has no critter, so the scenery body at (5,1) stands in for
/// the companion: re-labelled with Virgil's prototype and script, it is the moving T0 record.
/// </summary>
[TestClass]
public sealed class AreaCompanionTests
{
    private static readonly StepDuration Step = StepDuration.Of(1);

    private sealed record Fixture(AreaSnapshot Area, AreaStepSnapshot Steps, AreaSpeaker Speaker, AreaObjectKey Scenery);

    private static Fixture Load()
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var area = source.Owner.LoadStrict();
        var steps = AreaOwnerFixture.Steps(area, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        var scenery = area.Objects.Single(o => o.WorldX == AreaGridSession.ChartOriginX + 5 && o.WorldY == AreaGridSession.ChartOriginY + 1);
        var speaker = new AreaSpeaker(0, scenery with { PrototypeNumber = AreaCompanionRoster.Virgil.Prototype }, AreaCompanionRoster.Virgil.ScriptId,
            scenery.WorldX!.Value, scenery.WorldY!.Value);
        return new(area, steps, speaker, scenery.Key);
    }

    private static IReadOnlyList<AreaCompanionTemplate> Templates(Fixture f, AreaSpeaker? speaker = null) =>
        AreaCompanionTemplate.From([speaker ?? f.Speaker], AreaScenePlan.Create(f.Area), f.Area.Visuals, AreaChart.Exterior, new(1));

    internal static AreaCompanionTemplate SyntheticTemplate() => Templates(Load()).Single();

    internal static (AreaStepSnapshot Steps, AreaCompanionTemplate Template) SyntheticGround() => Load() is var f ? (f.Steps, Templates(f).Single()) : default;

    private static AreaStepAssessment Assess(AreaStepSnapshot steps, CellCoord from, NeighborDirection direction) =>
        steps.Assess(steps.Request(AreaGridSession.Cell(from), AreaGridSession.Cell(RoutePlanner.Neighbor(from, direction)), GridReplayDirection(direction)));

    private static CardinalTraversalDirection GridReplayDirection(NeighborDirection direction) => (CardinalTraversalDirection)Enum.Parse(typeof(CardinalTraversalDirection), direction.ToString());

    [TestMethod]
    public void TheLiveOverlayMovesT0RecordsAndBlocksActorsLikeCritters()
    {
        var f = Load();
        var into = Assess(f.Steps, new(6, 1), NeighborDirection.XMinus);
        Assert.AreEqual("DESTINATION_OBJECT_BLOCKER", into.ReasonCode);
        var raw = AreaOccupancyRules.Apply(into, new(6, 1), NeighborDirection.XMinus, AreaOccupancy.None);
        Assert.AreEqual((CardinalTraversalDisposition.Blocked, "DESTINATION_OBJECT_BLOCKER", false), (raw.Disposition!.Value, raw.ReasonCode, raw.Overlaid));

        // The moved record no longer blocks its T0 cell.
        var moved = new AreaOccupancy([f.Scenery], []);
        var open = AreaOccupancyRules.Apply(into, new(6, 1), NeighborDirection.XMinus, moved);
        Assert.AreEqual((CardinalTraversalCoverage.Supported, (CardinalTraversalDisposition?)CardinalTraversalDisposition.Open, "COMPLETE_NONBLOCKING_EVIDENCE", true),
            (open.Coverage, open.Disposition, open.ReasonCode, open.Overlaid));

        // A live actor blocks the destination, and a diagonal step's shoulders.
        var east = Assess(f.Steps, new(6, 1), NeighborDirection.XPlus);
        Assert.AreEqual(AreaOccupancyRules.DestinationActor, AreaOccupancyRules.Apply(east, new(6, 1), NeighborDirection.XPlus, new([], [new(7, 1)])).ReasonCode);
        var diagonal = Assess(f.Steps, new(8, 3), NeighborDirection.XPlusYPlus);
        Assert.AreEqual(CardinalTraversalDisposition.Open, diagonal.Disposition);
        Assert.AreEqual(AreaOccupancyRules.ShoulderActor, AreaOccupancyRules.Apply(diagonal, new(8, 3), NeighborDirection.XPlusYPlus, new([], [new(9, 3)])).ReasonCode);
        Assert.AreEqual(AreaOccupancyRules.ShoulderActor, AreaOccupancyRules.Apply(diagonal, new(8, 3), NeighborDirection.XPlusYPlus, new([], [new(8, 4)])).ReasonCode);
        Assert.AreEqual("COMPLETE_NONBLOCKING_EVIDENCE", AreaOccupancyRules.Apply(diagonal, new(8, 3), NeighborDirection.XPlusYPlus, new([], [new(7, 3)])).ReasonCode);
        // A T0 blocker still wins over a live actor, and the core edge is never changed.
        Assert.AreEqual("DESTINATION_OBJECT_BLOCKER", AreaOccupancyRules.Apply(into, new(6, 1), NeighborDirection.XMinus, new([], [new(5, 1)])).ReasonCode);
        var edge = Assess(f.Steps, new(6, 0), NeighborDirection.YMinus);
        Assert.AreEqual(CardinalTraversalCoverage.Unsupported, AreaOccupancyRules.Apply(edge, new(6, 0), NeighborDirection.YMinus, new([f.Scenery], [new(6, -1)])).Coverage);

        // The route source and the session admit with the same overlay.
        var routes = new AreaRouteSource(f.Steps, occupancy: () => moved);
        Assert.AreEqual(RouteStepVerdict.Open, routes.Assess(new(6, 1), NeighborDirection.XMinus));
        var session = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = () => moved };
        var advance = session.Advance(SimulationTime.At(1), [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XMinus))])]);
        Assert.AreEqual(new CellCoord(5, 1), session.State.CommittedCell);
        var evidence = advance.AreaEvidence.First();
        Assert.AreEqual("DESTINATION_OBJECT_BLOCKER", evidence.Assessment.ReasonCode, "the T0 assessment is kept as evidence");
        Assert.AreEqual("COMPLETE_NONBLOCKING_EVIDENCE", evidence.Live!.Value.ReasonCode, "with the verdict it was admitted with");
    }

    [TestMethod]
    public void PlacementPacksOneCellAndFacingPerChange()
    {
        var value = AreaCompanionPlacement.Encode(new(92933, 82561), NeighborDirection.YMinus);
        Assert.AreEqual((new CellCoord(92933, 82561), NeighborDirection.YMinus), AreaCompanionPlacement.Decode(value));
        Assert.AreEqual((new CellCoord(0, 0), NeighborDirection.XMinusYMinus), AreaCompanionPlacement.Decode(0));
        Assert.IsNull(AreaCompanionPlacement.Decode(-1));
        Assert.IsNull(AreaCompanionPlacement.Decode(1L << 61));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaCompanionPlacement.Encode(new(-1, 0), NeighborDirection.XPlus));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaCompanionPlacement.Encode(new(0, 1 << 28), NeighborDirection.XPlus));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaCompanionPlacement.Encode(new(0, 0), (NeighborDirection)8));
        Assert.AreEqual(MapChangeKey.ForEntity("oid:x", "npc.cell"), AreaCompanionPlacement.Key("oid:x"));
    }

    // R5777-1: a follower's plan and steps meet a window as its body does.
    [TestMethod]
    [DataRow(0x20000000u, false)]
    [DataRow(0xD0000000u, true)]
    public void AFollowersBodyDecidesWhetherAWindowIsAWall(uint art, bool wall)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var row = f.Speaker.Row with { EffectiveFields = [.. f.Speaker.Row.EffectiveFields.Where(field => field.Slot != 0), new AreaFieldValue(0, AreaPresence.Value, AreaValueOrigin.Instance, art, [], null)] };
        var group = AreaCompanionGroup.Create(Templates(f, f.Speaker with { Row = row }), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(wall, group.Companions.Single().Grid.Occupancy!.Invoke()!.WindowsBlock);
    }

    [TestMethod]
    public void RemovedObjectsAreMovedInEveryOverlay()
    {
        // ARC-WORLD-065: the objects the session destroyed or switched off are moved for the PC and for each companion.
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var removedKey = f.Area.Objects.First(o => o.Key != f.Scenery).Key;
        IReadOnlySet<AreaObjectKey> removed = new HashSet<AreaObjectKey> { removedKey };
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.IsFalse(group.OccupancyForPc().Moved.Contains(removedKey));
        group.Removed = () => removed;
        Assert.IsTrue(group.OccupancyForPc().Moved.IsSupersetOf([removedKey, f.Scenery]));
        Assert.IsTrue(group.Companions.Single().Grid.Occupancy!.Invoke()!.Moved.Contains(removedKey));
        var empty = AreaCompanionGroup.Create([], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreSame(AreaOccupancy.None, empty.OccupancyForPc());
        empty.Removed = () => removed;
        CollectionAssert.AreEquivalent(new[] { removedKey }, empty.OccupancyForPc().Moved.ToArray());
    }

    [TestMethod]
    public void ADestroyedCompanionLeavesTheGroupAndNoPlacementOfItIsRecorded()
    {
        // ARC-SCRIPT-4119: the group built before the destroy says so and records nothing of it; the next one does not hold it, and its T0 body does not stand in on its home map.
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var entity = group.Companions.Single().Entity;
        Assert.IsFalse(group.HoldsDestroyed(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            [new(new SessionMapId(1), MapChangeKey.ForEntity(entity, AreaUseScriptHost.DestroyedProperty), 1)]).Disposition);
        Assert.IsTrue(group.HoldsDestroyed(session));
        var before = session.Version;
        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        Assert.AreEqual(before, session.Version, "nothing to record");
        var next = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(0, next.Companions.Count);
        CollectionAssert.AreEqual(new[] { f.Scenery }, next.Absent.ToArray());
    }

    // ARC-AI-3908 (LR12): the AI host's middle step of a companion in combat mode, onto the PC's tile: given as it is it is walked, an ordinary one is refused.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheAiHostsStepPassesTheCritterOnTheTileOnlyWhenGivenSo(bool passes)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetCombatMode(session.Version, SessionCombatant.Critter(companion.Entity), true,
            new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } }).Disposition);
        group.HeldByAi = _ => true;
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        Assert.AreEqual(new CellCoord(6, 1), pc.State.CommittedCell);
        group.Drive(session, pc.State, SimulationTime.At(1, 4));
        Assert.IsFalse(companion.PassesCritters, "in combat mode");
        Assert.AreEqual(passes, group.StepTo(companion.Entity, new(6, 1), false, passesCritters: passes), "the refusal is told at once");
        for (var t = 2; t <= 12; t++) group.Drive(session, pc.State, SimulationTime.At(t, 4));
        Assert.AreEqual(new CellCoord(passes ? 6 : 5, 1), companion.Grid.State.CommittedCell);
    }

    // ARC-SCRIPT-4298: the drive the viewer and the headless quest kit share names the tiles a companion's steps entered (for its tile scripts); without a chart it names none.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheFrameDriveNamesTheTilesAHeldCompanionsStepEntered(bool withChart)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetCombatMode(session.Version, SessionCombatant.Critter(companion.Entity), true,
            new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } }).Disposition);
        group.HeldByAi = _ => true;
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        group.Drive(session, pc.State, SimulationTime.At(1, 4));
        Assert.IsTrue(group.StepTo(companion.Entity, new(6, 1), false, passesCritters: true));
        var entered = new List<AreaStepCell>();
        var stepped = 0;
        for (var t = 2; t <= 12; t++)
        {
            var driven = AreaCompanionFrame.Drive(group, session, pc.State, SimulationTime.At(t, 4), false, withChart ? AreaChart.Exterior : null);
            entered.AddRange(driven.Entered.Select(e => e.Cell));
            stepped += driven.Stepped.Count;
        }
        if (withChart) CollectionAssert.Contains(entered, AreaChart.Exterior.ToWorld(new(6, 1)), "the step onto the hero's tile");
        else Assert.AreEqual(0, entered.Count);
        Assert.AreEqual(0, stepped, "the AI host held the companion: its own steps were met when it began them");
    }

    // ARC-DEV-105 (MIG9 S5): the AI host's catch-up move of a companion.
    [TestMethod]
    public void TheAiHostsJumpStandsTheCompanionOnTheCellAndEndsItsOrderedGoal()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        Assert.IsTrue(group.StepTo(companion.Entity, new(6, 1), false), "an ordered step is under way");
        Assert.IsTrue(companion.Follow.Ordered);
        var facing = companion.Grid.State.Facing;
        Assert.IsTrue(group.JumpTo(companion.Entity, new(10, 1)));
        Assert.AreEqual((new CellCoord(10, 1), facing, 1), (companion.Grid.State.CommittedCell, companion.Grid.State.Facing, companion.Jumps));
        Assert.IsFalse(companion.Follow.Ordered, "the interrupt ended the ordered goal");
        Assert.AreEqual(RouteFollowStatus.Stopped, companion.Follow.Route.Status);
        Assert.IsFalse(group.JumpTo(companion.Entity, new(9999, 9999)), "a cell outside the step evidence is refused");
        Assert.IsFalse(group.JumpTo("oid:nobody", new(10, 1)));
        Assert.AreEqual(1, companion.Jumps);
    }

    // ARC-RENDER-5384 (ledger WO3, WO4, WO7): a companion whose map data stands it off its tile's centre (a dominated NPC) carries the offset over a straight walk and loses it at the walk's end, at an action's
    // end and when it is moved at once; the offset is saved with its place and gone on another map.
    [TestMethod]
    public void ACompanionLosesItsMapOffsetAsEveryCritterDoes()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var plain = Templates(f).Single();
        var row = plain.Speaker.Row;
        row = row with { EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot is not (2 or 3)), AreaAiRouteTests.Field(2, -6), AreaAiRouteTests.Field(3, -4)] };
        var template = plain with { Speaker = plain.Speaker with { Row = row } };
        AreaCompanionGroup Build(int at) => AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(at));
        var body = AreaScenePlan.Create(f.Area).Commands.Single(c => c.Identity == f.Scenery);
        static (int, int) Shift(AreaDrawCommand now, AreaDrawCommand from) => (now.Destination.X - from.Destination.X, now.Destination.Y - from.Destination.Y);
        var group = Build(0); var companion = group.Companions.Single();
        Assert.AreEqual((-6, -4), companion.Rest);
        Assert.AreEqual((0, 0), Shift(group.Commands().Single(), body), "at first where the map has it");

        // A straight walk of one step: carried, then dropped at its end.
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        group.HeldByAi = _ => true;
        Assert.IsTrue(group.StepTo(companion.Entity, new(6, 1), false));
        var carried = false;
        for (var i = 1; i <= 16; i++)
        {
            group.Drive(session, pc.State, SimulationTime.At(i, 4));
            carried |= companion.Grid.State.Phase != MovementPhase.Settled && companion.Rest == (-6, -4);
        }
        Assert.IsTrue(carried);
        Assert.AreEqual((new CellCoord(6, 1), (0, 0)), (companion.Grid.State.CommittedCell, companion.Rest));
        Assert.AreEqual((-40 + 6, 20 + 4), Shift(group.Commands().Single(), body));
        Assert.AreEqual((0, 0), AreaCompanionGroup.OffsetOf(companion));
        Assert.AreEqual((AreaGridSession.ChartOriginX + 6L, AreaGridSession.ChartOriginY + 1L, 0, 0), group.StandOf(companion.Key, companion.MapOffset));

        // Steps the AI host gives one by one: the body rests between them, but the walk goes on; a turn or its end drops the offset.
        var goesOn = true; group.WalkGoesOn = _ => goesOn;
        var time = 16;
        void Give(CellCoord to) { Assert.IsTrue(group.StepTo(companion.Entity, to, false)); for (var i = 0; i < 8; i++) group.Drive(session, pc.State, SimulationTime.At(++time, 4)); Assert.AreEqual(to, companion.Grid.State.CommittedCell); }
        companion.Rest = companion.MapOffset;
        Give(new(7, 1)); Give(new(8, 1));
        Assert.AreEqual((-6, -4), companion.Rest, "two straight steps");
        goesOn = false; group.Drive(session, pc.State, SimulationTime.At(++time, 4));
        Assert.AreEqual((0, 0), companion.Rest, "the walk is over");
        companion.Rest = companion.MapOffset; goesOn = true;
        Give(new(7, 1)); Assert.AreEqual((-6, -4), companion.Rest); Give(new(8, 1));
        Assert.AreEqual((0, 0), companion.Rest, "a turn");

        // A push keeps it (WO9).
        companion.Rest = companion.MapOffset;
        Assert.IsTrue(new AreaAiFollowers(group, () => group, AreaChart.Exterior).Push(companion.Entity, new((int)AreaGridSession.ChartOriginX + 6, (int)AreaGridSession.ChartOriginY + 1)));
        Assert.AreEqual((new CellCoord(6, 1), (-6, -4)), (companion.Grid.State.CommittedCell, companion.Rest));
        companion.Rest = (0, 0);

        // Saved with its place.
        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        Assert.AreEqual((0, 0), session.QueryNpcOffset(companion.Entity));
        Assert.AreEqual((0, 0), Build(5).Companions.Single().Rest, "a group built again (a load)");

        // An action's end, and a jump.
        companion.Rest = companion.MapOffset;
        new AreaAiFollowers(group, () => group, AreaChart.Exterior).Centre(companion.Entity);
        Assert.AreEqual((0, 0), companion.Rest);
        companion.Rest = companion.MapOffset;
        Assert.IsTrue(group.JumpTo(companion.Entity, new(10, 1)));
        Assert.AreEqual((0, 0), companion.Rest);

        // Another map: the relocation writes 0, 0.
        var offset = AreaCompanionGroup.Arrive(template, new(1), new(2), new(3, 3), NeighborDirection.XPlus).Single(e => e.Key.Property == SessionNpcOffset.Property);
        Assert.AreEqual((0, 0), SessionNpcOffset.Decode(offset.Value!.Value));
        Assert.IsNull(AreaCompanionGroup.Arrive(plain, new(1), new(2), new(3, 3), NeighborDirection.XPlus).Single(e => e.Key.Property == SessionNpcOffset.Property).Value, "an NPC without a map offset keeps no field");
    }

    // ARC-RENDER-5735: an NPC that never moved has no recorded place; the group stands it in the facing its map data draws it in, and records no placement for that stance.
    [TestMethod]
    public void AnNpcThatNeverMovedKeepsItsMapFacingWhenItJoins()
    {
        var f = Load();
        var plain = Templates(f).Single();
        for (var rotation = 0; rotation < 8; rotation++)
        {
            using var session = ConversationSessionFixture.Create();
            var row = plain.Speaker.Row;
            row = row with { EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot != 0), AreaAiRouteTests.Field(0, 0x20000000u | (uint)rotation << 11)] };
            var template = plain with { Speaker = plain.Speaker with { Row = row } };
            var facing = (NeighborDirection)rotation;
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            AreaCompanionGroup Build() => AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
            var group = Build();
            Assert.AreEqual(facing, group.Companions.Single().Grid.State.Facing);
            Assert.AreEqual(GameSessionFailure.None, group.Record(session));
            Assert.IsNull(AreaCompanionPlacement.Where(session, new(1), template.Entity).Placement, "its map data says as much");
            Assert.AreEqual(facing, Build().Companions.Single().Grid.State.Facing);

            // Turned on its stored cell: recorded, x plus among them.
            var turned = (NeighborDirection)((rotation + 4) % 8);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, AreaCompanionPlacement.Edits(template, new(1), template.HomeWorld, turned)).Disposition);
            Assert.AreEqual(turned, Build().Companions.Single().Grid.State.Facing);
        }
    }

    // An NPC with a dialog joins where the AI host walked it to, or as the greeting turned it, not as its map data stands it (0x45DE90 writes neither the location nor the rotation; ARC-WORLD-5873).
    [TestMethod]
    public void AnNpcThatWalkedOrTurnedBeforeItJoinsStandsWhereItWas()
    {
        var f = Load();
        var template = Templates(f).Single();
        SessionMapId home = new(1);
        var turned = (NeighborDirection)(((int)template.MapFacing + 4) % 8);
        foreach (var at in new[] { template.HomeWorld with { X = template.HomeWorld.X + 1 }, template.HomeWorld })
        {
            using var session = ConversationSessionFixture.Create();
            AreaCompanion Built() => AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0)).Companions.Single();
            Assert.AreEqual(GameSessionDisposition.Changed, session.RecordNpcPlace(session.Version, home, template.Entity, at, turned).Disposition);
            Assert.AreEqual((template.HomeWorld, template.MapFacing), Stands(Built()), "a free NPC is the AI host's: the group takes nothing over");
            Assert.IsNotNull(session.QueryNpcPlace(template.Entity));

            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            Assert.AreEqual((at, turned), Stands(Built()));
            Assert.AreEqual((at, turned), AreaCompanionPlacement.Where(session, home, template.Entity).Placement, "the companion's own record from the join on");
            Assert.IsNull(session.QueryNpcPlace(template.Entity), "the walked place is used up");
            Assert.AreEqual((at, turned), Stands(Built()), "the group built again");
        }

        // A place the shown map does not admit is not taken: its map data's cell stands in, as for the AI host.
        using var far = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, far.RecordNpcPlace(far.Version, home, template.Entity, new(1, 1), turned).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, far.ForceJoinParty(far.Version, template.Entity).Disposition);
        Assert.AreEqual((template.HomeWorld, template.MapFacing), Stands(AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, far, home, SimulationTime.At(0)).Companions.Single()));
    }

    // The place is taken at the join only: a companion that joined, travelled and was dismissed elsewhere, or came to stand as its map data has it, does not go back to the place it first joined from (ARC-WORLD-5873).
    [TestMethod]
    public void AFormerCompanionThatJoinsAgainDoesNotGoBackToAnOlderPlace()
    {
        var f = Load();
        var template = Templates(f).Single(); var entity = template.Entity;
        SessionMapId home = new(1), away = new(2);
        CellCoord At(int x) => template.HomeWorld with { X = template.HomeWorld.X + x };
        var turned = (NeighborDirection)(((int)template.MapFacing + 4) % 8);
        using var session = ConversationSessionFixture.Create();
        AreaCompanionGroup Build(SessionMapId map) => AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, map, SimulationTime.At(0));
        void Join() => Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        void Dismiss() => Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition);
        void Travel(SessionMapId from, SessionMapId to, CellCoord cell, NeighborDirection facing) => Assert.AreEqual(GameSessionDisposition.Changed,
            session.ApplyChanges(session.Version, null, AreaCompanionGroup.Arrive(template, from, to, cell, facing)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.RecordNpcPlace(session.Version, home, entity, At(1), turned).Disposition);
        Join();
        Assert.AreEqual((At(1), turned), Stands(Build(home).Companions.Single()));

        // It travels, is dismissed on the other map and joins again there.
        Travel(home, away, At(3), NeighborDirection.YPlus);
        Dismiss(); Join();
        Assert.AreEqual((At(3), NeighborDirection.YPlus), Stands(Build(away).Companions.Single()));
        Assert.AreEqual(0, Build(home).Companions.Count, "nobody stands on the place it once joined from");

        // Back home it is dismissed exactly as its map data stands it, which keeps no record: neither the next join nor the AI host has an older place to go back to.
        Travel(away, home, template.HomeWorld, template.MapFacing);
        Assert.AreEqual(GameSessionFailure.None, Build(home).Record(session));
        Assert.IsNull(AreaCompanionPlacement.Where(session, home, entity).Placement);
        Dismiss();
        Assert.AreEqual(0, session.QueryNpcPlaces(home).Count);
        Join();
        Assert.AreEqual((template.HomeWorld, template.MapFacing), Stands(Build(home).Companions.Single()));

        // The AI host walks it while it is free: the newer place is the one the next join takes.
        Dismiss();
        Assert.AreEqual(GameSessionDisposition.Changed, session.RecordNpcPlace(session.Version, home, entity, At(2), NeighborDirection.XPlus).Disposition);
        Join();
        Assert.AreEqual((At(2), NeighborDirection.XPlus), Stands(Build(home).Companions.Single()));
    }

    // The world cell and the facing a companion of the group stands on.
    private static (CellCoord, NeighborDirection) Stands(AreaCompanion companion)
    {
        var at = AreaChart.Exterior.ToWorld(companion.Grid.State.CommittedCell);
        return (new(checked((int)at.X), checked((int)at.Y)), companion.Facing);
    }

    // A turn in place counts for the drawing as a step does, and the group built again from the record (another map, a load) answers the same facing on a new gait clock (ARC-RENDER-5871).
    [TestMethod]
    public void ACompanionTurnedInPlaceKeepsItsFacingInTheGroupBuiltAgain()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var template = Templates(f).Single();
        AreaCompanionGroup Build(int map) => AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(map), SimulationTime.At(0));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
        var group = Build(1); var companion = group.Companions.Single();
        Assert.AreEqual((template.MapFacing, false), (companion.Facing, companion.Cycle.Moved));
        var away = (NeighborDirection)(((int)template.MapFacing + 4) % 8);
        group.FaceTo(companion.Entity, RoutePlanner.Neighbor(companion.Grid.State.CommittedCell, template.MapFacing));
        Assert.IsFalse(companion.Cycle.Moved, "a turn to where it faces is none");
        group.FaceTo(companion.Entity, RoutePlanner.Neighbor(companion.Grid.State.CommittedCell, away));
        Assert.AreEqual((away, true), (companion.Facing, companion.Cycle.Moved));
        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        var again = Build(1).Companions.Single();
        Assert.AreEqual((away, false), (again.Facing, again.Cycle.Moved));

        // Carried to another map it arrives in the facing it left with.
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, AreaCompanionGroup.Arrive(template, new(1), new(2), new(3, 3), again.Facing)).Disposition);
        var there = AreaCompanionPlacement.Where(session, new(1), template.Entity);
        Assert.AreEqual((new SessionMapId(2), away), (there.Map, there.Placement!.Value.Facing));
    }

    // ARC-RENDER-5551 (ledger WO9): the viewer's own follower host puts the offset of an interrupted push on the companion; it is drawn there, saved with its place, and gone with an action's end or on another map.
    [TestMethod]
    public void ACompanionKeepsTheOffsetOfAnInterruptedPush()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var template = Templates(f).Single();
        AreaCompanionGroup Build(int at) => AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(at));
        var group = Build(0); var companion = group.Companions.Single();
        IAreaAiFollowers followers = new AreaAiFollowers(group, () => group, AreaChart.Exterior);
        Assert.IsTrue(followers.Push(companion.Entity, new((int)AreaGridSession.ChartOriginX + 6, (int)AreaGridSession.ChartOriginY + 1)));
        var before = group.Commands()[0].Destination;
        followers.LeaveOffCentre(companion.Entity, (20, -10));
        Assert.AreEqual((new CellCoord(6, 1), (20, -10)), (companion.Grid.State.CommittedCell, companion.Rest));
        var after = group.Commands()[0].Destination;
        Assert.AreEqual((20, -10), (after.X - before.X, after.Y - before.Y));
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        group.HeldByAi = _ => true;
        for (var i = 1; i <= 4; i++) group.Drive(session, pc.State, SimulationTime.At(i, 4));
        Assert.AreEqual((20, -10), companion.Rest, "standing keeps it");

        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        Assert.AreEqual((20, -10), session.QueryNpcOffset(companion.Entity));
        Assert.AreEqual((20, -10), Build(5).Companions.Single().Rest, "a group built again (a load)");
        // One that died there is drawn by the fallen body, at the same place as the group drew it.
        var stands = new CellCoord((int)AreaGridSession.ChartOriginX + 6, (int)AreaGridSession.ChartOriginY + 1);
        var fallen = AreaCompanionBodies.PlacedBody(template, AreaChart.Exterior, stands, session.QueryNpcOffset(companion.Entity))!.Value.Command;
        var moving = group.Commands().Single(c => c.Identity == template.Key);
        Assert.AreEqual((moving.Destination, moving.FirstRank, moving.SecondRank, moving.StepOffsetX, moving.StepOffsetY), (fallen.Destination, fallen.FirstRank, fallen.SecondRank, fallen.StepOffsetX, fallen.StepOffsetY));
        Assert.AreEqual(before, AreaCompanionBodies.PlacedBody(template, AreaChart.Exterior, stands)!.Value.Command.Destination, "without an offset on the centre");
        followers.Centre(companion.Entity);
        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        Assert.IsNull(session.QueryNpcOffset(companion.Entity));
        Assert.AreEqual((0, 0), Build(6).Companions.Single().Rest);

        followers.LeaveOffCentre(companion.Entity, (20, -10));
        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, AreaCompanionGroup.Arrive(template, new(1), new(2), new(3, 3), NeighborDirection.XPlus)).Disposition);
        Assert.IsNull(session.QueryNpcOffset(companion.Entity), "another map: the relocation");
    }

    [TestMethod]
    public void AFollowingCompanionWalksAfterThePcStopsWithinTwoAndIsDrawnWhereItStands()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        Assert.AreEqual((new CellCoord(5, 1), CompanionStanding.Free), (companion.Grid.State.CommittedCell, companion.Standing));
        Assert.AreEqual("oid:" + f.Scenery.ObjectIdSha256, companion.Entity);

        // The PC walks 9 cells east; a free NPC does not follow.
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        var time = 0;
        void Frames(int count, NeighborDirection? walk = null)
        {
            for (var i = 0; i < count; i++)
            {
                var frontier = SimulationTime.At(++time, 4);
                var input = walk is { } d && i == 0 ? new[] { new InputBatch(SimulationTime.At(time, 4), [MovementInput.Set(time, ActorIntent.Toward(d))]) } : [];
                pc.Advance(frontier, input);
                group.Drive(session, pc.State, frontier);
            }
        }
        Frames(4 * 9 - 1, NeighborDirection.XPlus);
        Frames(1); pc.Advance(SimulationTime.At(++time, 4), [new(SimulationTime.At(time, 4), [MovementInput.Set(time, ActorIntent.Neutral)])]);
        Frames(8);
        Assert.AreEqual(MovementPhase.Settled, pc.State.Phase);
        var pcCell = pc.State.CommittedCell;
        Assert.IsTrue(pcCell.X >= 14, $"the PC walked east: {pcCell}");
        Assert.AreEqual(new CellCoord(5, 1), companion.Grid.State.CommittedCell, "a free NPC stays");

        // Joined: it follows and stops within 2 of the PC.
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity,
            AreaCompanionRoster.Facts(AreaCompanionRoster.Virgil, 0, 50), false).Disposition);
        // ARC-RENDER-5382 (ledger WO5): in every sixteenth of its steps (11/16 is a rounding tie) what is drawn on it stands at its body's anchor.
        var body = AreaScenePlan.Create(f.Area).Commands.Single(c => c.Identity == f.Scenery); var home = Arcanum.Data.Terrain.TerrainGeometry.Project(5, 1); var sliding = 0;
        for (var i = 1; i <= 16 * 14; i++)
        {
            var frontier = SimulationTime.At(time * 4 + i, 16);
            pc.Advance(frontier, []); group.Drive(session, pc.State, frontier);
            var now = group.Commands().Single(); var stand = group.StandOf(companion.Key, (3, -2))!.Value; var at = companion.Grid.State.CommittedCell;
            Assert.AreEqual(group.StandOf(companion.Key, companion.MapOffset) is { } own ? (own.CellX, own.CellY, own.OffsetX, own.OffsetY, companion.Rest) : default, AreaBodyStand.Moved(companion.Entity, group, null, 0), "ARC-UI-5699: the text asks the same place");
            var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(at.X, at.Y);
            Assert.AreEqual((now.MapX, now.MapY), ((int)stand.CellX, (int)stand.CellY));
            Assert.AreEqual((home.X + 3 + now.Destination.X - body.Destination.X, home.Y - 2 + now.Destination.Y - body.Destination.Y), (tile.X + stand.OffsetX, tile.Y + stand.OffsetY), $"frame {i}");
            if ((stand.OffsetX, stand.OffsetY) != (3, -2)) sliding++;
        }
        time += 4 * 14;
        Assert.IsTrue(sliding > 16, $"it was seen inside its steps ({sliding})");
        Assert.AreEqual(CompanionStanding.Following, companion.Standing);
        var cell = companion.Grid.State.CommittedCell;
        Assert.AreEqual(MovementPhase.Settled, companion.Grid.State.Phase);
        Assert.AreEqual(2, FollowDistanceRules.Distance(cell, pcCell), $"stops at range 2: {cell} vs PC {pcCell}");
        Assert.AreEqual(RouteFollowStatus.Arrived, companion.Follow.Route.Status);
        Assert.AreEqual((pcCell.X - 2, 1), (cell.X, cell.Y));

        // Its body is drawn on its cell: the T0 command moved by the projected offset and ordered at the new cell.
        var plan = AreaScenePlan.Create(f.Area);
        var t0 = plan.Commands.Single(c => c.Identity == f.Scenery);
        var drawn = group.Commands().Single();
        Assert.AreEqual((t0.Destination.X + 40 * -(cell.X - 5), t0.Destination.Y + 20 * (cell.X - 5)), (drawn.Destination.X, drawn.Destination.Y));
        Assert.AreEqual(((int)AreaGridSession.ChartOriginX + cell.X, (int)AreaGridSession.ChartOriginY + 1), (drawn.MapX, drawn.MapY));
        Assert.AreEqual((t0.Frame, t0.Visual, t0.Destination.Width), (drawn.Frame, drawn.Visual, drawn.Destination.Width));
        Assert.AreEqual((f.Speaker.WorldX + cell.X - 5, f.Speaker.WorldY), group.WorldCell(f.Speaker));
        // The hover/click pick sees it where it is drawn, not on its T0 cell.
        var hover = new AreaHoverIndex(f.Area.Objects, plan.Commands, null);
        bool Under(AreaDrawCommand c, AreaDrawCommand at) => c.Destination == at.Destination;
        Assert.AreEqual(f.Scenery, hover.Pick(c => Under(c, drawn), group.Commands()));
        Assert.IsNull(hover.Pick(c => Under(c, t0), group.Commands()), "nothing is picked on the empty T0 cell");
        Assert.AreEqual(f.Scenery, hover.Pick(c => Under(c, t0)), "without the moved bodies the T0 pick is unchanged");

        // The PC cannot walk into it; its T0 cell no longer blocks the PC.
        Assert.AreEqual(RouteStepVerdict.Blocked, new AreaRouteSource(f.Steps, occupancy: group.OccupancyForPc).Assess(new(cell.X + 1, 1), NeighborDirection.XMinus));
        Assert.AreEqual(RouteStepVerdict.Open, new AreaRouteSource(f.Steps, occupancy: group.OccupancyForPc).Assess(new(6, 1), NeighborDirection.XMinus));

        // Waiting: the PC walks away and the companion stays.
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, companion.Entity).Disposition);
        Frames(4 * 6, NeighborDirection.XPlus);
        Assert.AreEqual(cell, companion.Grid.State.CommittedCell, "a waiting companion does not follow");
    }

    // The start of a round catches a follower between two cells: the step ends on its cell, no other follows and the body stands (it ran on the spot through the foe's turn); after the round it follows again.
    // By the drive alone, and by the AI host's end of the walk (EndWalk) for a follower the fight already holds.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFollowerCaughtInAStepByARoundEndsItAndStandsUntilTheRoundIsOver(bool held)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        pc.Advance(SimulationTime.At(10), [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))]), new(SimulationTime.At(8), [MovementInput.Set(1, ActorIntent.Neutral)])]);
        group.Drive(session, pc.State, SimulationTime.At(10));
        Assert.AreEqual(MovementPhase.Settled, pc.State.Phase);
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, AreaCompanionRoster.Facts(AreaCompanionRoster.Virgil, 0, 50), false).Disposition);
        var tick = 16 * 10;
        void Frame(bool round) { tick++; pc.Advance(SimulationTime.At(tick, 16), []); group.Drive(session, pc.State, SimulationTime.At(tick, 16), heldOnly: round); }
        while (companion.Grid.State.Phase == MovementPhase.Settled && tick < 16 * 20) Frame(false);
        Frame(false);
        Assert.AreNotEqual(MovementPhase.Settled, companion.Grid.State.Phase, "between two cells");
        var to = companion.Grid.State.Segment!.To;
        if (held) { group.HeldByAi = _ => true; group.EndWalk(companion.Entity); }
        for (var i = 0; i < 16 * 4; i++) Frame(true);
        Assert.AreEqual((MovementPhase.Settled, to), (companion.Grid.State.Phase, companion.Grid.State.CommittedCell), "the step ended on its cell");
        Assert.AreEqual(MovementAction.Idle, companion.Grid.State.Action, "it stands");
        Assert.IsFalse(companion.FollowGoal, "nothing of the walk is left");
        Assert.IsTrue(FollowDistanceRules.Distance(to, pc.State.CommittedCell) > FollowDistanceRules.StartDistance, "it is still behind");
        group.HeldByAi = null;
        Frame(false);
        Assert.IsTrue(FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, to) <= 1, "it does not make up the round's time at once");
        for (var i = 0; i < 16 * 14; i++) Frame(false);
        Assert.AreEqual(FollowDistanceRules.Range, FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pc.State.CommittedCell), "after the round it follows again");
    }

    [TestMethod]
    public void AFarCompanionRunsToTheEndOfItsWayWithGaitTiming()
    {
        // ARC-WORLD-020: with gait timing the steps of a run take the run duration, up to the last one (ARC-AI-5879: the gait of a run is chosen once).
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0), GaitTiming.HumanFixed);
        var companion = group.Companions.Single();
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        pc.Advance(SimulationTime.At(9), [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])]);
        pc.Advance(SimulationTime.At(11), [new(SimulationTime.At(19, 2), [MovementInput.Set(1, ActorIntent.Neutral)])]);
        Assert.AreEqual(MovementPhase.Settled, pc.State.Phase);
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity,
            AreaCompanionRoster.Facts(AreaCompanionRoster.Virgil, 0, 50), false).Disposition);
        var permits = new List<StepAssessmentTiming>();
        // Frames of 1/10 s: the follow decision is re-made while the route runs.
        for (var i = 1; i <= 100; i++)
            foreach (var (_, advance) in group.Drive(session, pc.State, SimulationTime.At(110 + i, 10)))
                permits.AddRange(advance.Movement.Events.Where(e => e.Kind == MovementEventKind.StepStarted).Select(e => e.Assessment!));
        Assert.AreEqual(FollowAction.Run, FollowDistanceRules.Decide(new(5, 1), pc.State.CommittedCell, false));
        var first = permits.First();
        CollectionAssert.Contains(first.Provenance.ToArray(), GaitTiming.RunProvenance);
        Assert.AreEqual(GaitTiming.HumanFixed.For(MovementGait.Run, first.Key.Direction), first.Duration);
        // The last steps, near the PC, run too; it stops within 2.
        var last = permits.Last();
        CollectionAssert.Contains(last.Provenance.ToArray(), GaitTiming.RunProvenance);
        Assert.AreEqual(GaitTiming.HumanFixed.For(MovementGait.Run, last.Key.Direction), last.Duration);
        Assert.AreEqual(2, FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, pc.State.CommittedCell));
    }

    // The group of one follower and a PC of its own timing on the open steps of AreaCritterPassTests: Virgil on (10,40), the PC on (20,40).
    private static (GameSessionOwner Session, AreaCompanionGroup Group, AreaGridSession Pc) OpenGroundFollow(RuleMode rules, MovementGait pcGait = MovementGait.Walk, int pcX = 20)
    {
        var f = Load(); var steps = AreaCritterPassTests.Steps(); var chart = AreaCritterPassTests.Chart;
        var session = ConversationSessionFixture.Create();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.SelectRules(rules));
        var templates = AreaCompanionTemplate.From([f.Speaker with { WorldX = 10, WorldY = 40 }], AreaScenePlan.Create(f.Area), f.Area.Visuals, chart, new(1));
        var group = AreaCompanionGroup.Create(templates, steps, chart, session, new(1), SimulationTime.At(0), GaitTiming.HumanFixed);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, group.Companions.Single().Entity).Disposition);
        return (session, group, new(steps, SimulationTime.At(0), chart: chart, start: new(pcX, 40)) { Occupancy = group.OccupancyForPc, Timing = GaitTiming.HumanFixed, Gait = () => pcGait });
    }

    [TestMethod]
    [DataRow(RuleMode.Original), DataRow(RuleMode.Steamwoven)]
    public void AFollowerStartsAtItsAiPassInOriginalAndAtOnceInSteamwoven(RuleMode rules)
    {
        var (session, group, pc) = OpenGroundFollow(rules);
        using var _ = session;
        var companion = group.Companions.Single();
        companion.NextAiTick = SimulationTime.At(1);
        for (var i = 1; i <= 19; i++) group.Drive(session, pc.State, SimulationTime.At(i, 20));
        Assert.AreEqual(rules == RuleMode.Original, companion.Grid.State.CommittedCell == new CellCoord(10, 40), "before the pass");
        for (var i = 20; i <= 80; i++) group.Drive(session, pc.State, SimulationTime.At(i, 20));
        Assert.IsTrue(FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, new(20, 40)) <= 2, "after it");
    }

    [TestMethod]
    [DataRow(1, true, 0u), DataRow(1, false, AreaOverlayPartRules.Wading), DataRow(2, true, 0u)]
    public void AFollowerThatComesIntoTheWaterWadesAndOneTheDataPutThereComesOutDry(int shownMap, bool waterAhead, uint stored)
    {
        // Water from x = 14 on, or up to it; the group's home map is 1, so on map 2 the follower was brought along and its first tile is asked at once.
        var (session, group, pc) = OpenGroundFollow(RuleMode.Steamwoven);
        using var _ = session;
        var companion = group.Companions.Single(); var wading = new AreaWading(); var start = companion.Grid.Chart.ToWorld(new(14, 40)).X;
        bool Wet(CellCoord cell) => cell.X >= start == waterAhead;
        bool Wades() => AreaOverlayPartRules.Wades(AreaObjectFlags.Of(session, companion.Entity, stored));
        var turns = new List<bool>();
        for (var i = 1; i <= 100; i++)
        {
            group.Drive(session, pc.State, SimulationTime.At(i, 20));
            if (wading.Follow(session, shownMap, AreaWading.Of(session, shownMap, null, group, null, 0), _ => stored, cell => Wet(cell))) turns.Add(Wades());
            var world = companion.Grid.Chart.ToWorld(companion.Grid.State.CommittedCell);
            Assert.AreEqual(Wet(new((int)world.X, (int)world.Y)), Wades(), $"at {companion.Grid.State.CommittedCell}");
        }
        CollectionAssert.AreEqual(new[] { waterAhead }, turns, "one change on the whole way");
    }

    [TestMethod]
    [DataRow(RuleMode.Original), DataRow(RuleMode.Steamwoven)]
    public void AHeldFollowerStandsWhileTheHeroGoesOnAndComesAfterTheHold(RuleMode rules)
    {
        var (session, group, pc) = OpenGroundFollow(rules);
        using var _ = session;
        var companion = group.Companions.Single();
        var hold = FollowHold.None;
        group.HoldOf = entity => entity == companion.Entity ? hold : FollowHold.None;
        for (var i = 1; i <= 6; i++) group.Drive(session, pc.State, SimulationTime.At(i, 20));
        hold = FollowHold.Held;
        for (var i = 7; i <= 60; i++) group.Drive(session, pc.State, SimulationTime.At(i, 20));
        var held = companion.Grid.State.CommittedCell;
        Assert.IsTrue(held.X is > 10 and <= 12, $"the step under way is its last: {held}");
        Assert.AreEqual(MovementPhase.Settled, companion.Grid.State.Phase);
        hold = FollowHold.None;
        for (var i = 61; i <= 140; i++) group.Drive(session, pc.State, SimulationTime.At(i, 20));
        Assert.IsTrue(FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, new(20, 40)) <= 2, "it comes after the hold");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, MovementGait.Walk, true), DataRow(RuleMode.Steamwoven, MovementGait.Walk, false), DataRow(RuleMode.Steamwoven, MovementGait.Run, true)]
    public void AFollowerKeepsTheGaitOfItsRunBehindAWalkingAndARunningHero(RuleMode rules, MovementGait hero, bool runs)
    {
        var (session, group, pc) = OpenGroundFollow(rules, hero, pcX: 14);
        using var _ = session;
        var taken = new List<bool>();
        for (var i = 1; i <= 100; i++)
        {
            pc.Advance(SimulationTime.At(i, 20), i == 1 ? [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])] : []);
            foreach (var (_, advance) in group.Drive(session, pc.State, SimulationTime.At(i, 20)))
                taken.AddRange(advance.Movement.Events.Where(e => e.Kind == MovementEventKind.StepStarted).Select(e => e.Assessment!.Provenance.Contains(GaitTiming.RunProvenance)));
        }
        Assert.IsTrue(taken.Count > 2, "it followed");
        CollectionAssert.AreEqual(new[] { runs }, taken.Distinct().ToArray(), "one gait on the whole way");
    }

    // ARC-RENDER-2564 (0x42EDC0): the gait of a concealed follower the AI host does not hold. The companion is far from the PC (its follow decision is a run).
    private static IReadOnlyList<StepAssessmentTiming> FarFollowSteps(bool concealed, SkillTraining? training, bool clearAfterFirstFrames = false,
        RuleMode rules = RuleMode.Steamwoven, int load = 0, int loadAfterFirstFrames = 0, bool unloadAfterFirstFrames = false)
    {
        var f = Load();
        using var session = ConversationSessionFixture.CreateWithHero();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0), GaitTiming.HumanFixed);
        var companion = group.Companions.Single();
        if (training is { } trained) group.ProwlingTraining = _ => trained;
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        pc.Advance(SimulationTime.At(9), [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])]);
        pc.Advance(SimulationTime.At(11), [new(SimulationTime.At(19, 2), [MovementInput.Set(1, ActorIntent.Neutral)])]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, AreaCompanionRoster.Facts(AreaCompanionRoster.Virgil, 0, 50), false).Disposition);
        // ARC-COMBAT-5726: the companion has strength 8 and carries 4000.
        session.SelectRules(rules);
        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1;
        session.NpcLoadFacts = _ => new(SessionLifeTarget.Critter(companion.Entity, new LifeFacts(), LifeState.Unharmed), stats);
        session.AttachItemWeights(prototype => new(prototype));
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new([new(companion.Entity, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        void Give(int weight)
        {
            if (weight > 0) Assert.AreEqual(GameSessionDisposition.Changed, session.AddItemToNpc(session.Version, companion.Entity, new(SessionItemType.Generic, weight, 5, 6), _ => SessionInsertVerdict.Accepted).Disposition);
        }
        Give(load);
        Assert.AreEqual(load switch { 0 => 0, < 2400 => 3, _ => 4 }, session.QueryNpcEncumbranceLevel(companion.Entity));
        if (concealed) session.ToggleHeroConcealment(session.Version);
        Assert.AreEqual(concealed, session.IsConcealed(SessionCombatant.Critter(companion.Entity)), "the hero's concealment flags the follower");
        var permits = new List<StepAssessmentTiming>();
        for (var i = 1; i <= 100; i++)
        {
            if (clearAfterFirstFrames && i == 20) session.ToggleHeroConcealment(session.Version);
            if (i == 5) Give(loadAfterFirstFrames);
            if (i == 5 && unloadAfterFirstFrames)
            {
                Assert.AreEqual(GameSessionDisposition.Changed, session.RemoveItemFromNpc(session.Version, companion.Entity, session.QueryNpcHolder(companion.Entity)!.Value.Holder.Items.Single().Entity).Disposition);
                Assert.AreEqual(0, session.QueryNpcEncumbranceLevel(companion.Entity));
            }
            foreach (var (_, advance) in group.Drive(session, pc.State, SimulationTime.At(110 + i, 10)))
                permits.AddRange(advance.Movement.Events.Where(e => e.Kind == MovementEventKind.StepStarted).Select(e => e.Assessment!));
        }
        Assert.IsTrue(permits.Count > 3, "the follower walked");
        return permits;
    }

    // ARC-COMBAT-5726 (0x42B940): a follower far behind the hero walks after it from 60 % of its carry weight on and still comes up to it; one loaded on the way runs on in the Original setting only.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void AFollowerLoadedToSixtyPercentWalksAfterTheHero(RuleMode rules)
    {
        static int Runs(IReadOnlyList<StepAssessmentTiming> steps) => steps.Count(s => s.Provenance.Contains(GaitTiming.RunProvenance));
        var free = FarFollowSteps(false, null, rules: rules, load: 2399);
        Assert.IsTrue(Runs(free) > 1, "2399 of 4000 is level 3");
        var loaded = FarFollowSteps(false, null, rules: rules, load: 2400);
        Assert.AreEqual((0, free.Count), (Runs(loaded), loaded.Count), "it walks the same way to the hero");
        var unloaded = Runs(FarFollowSteps(false, null, rules: rules, load: 2400, unloadAfterFirstFrames: true));
        Assert.IsTrue(unloaded > 0 && unloaded < Runs(free), $"unloaded on the way it runs again: {unloaded} of {Runs(free)}");
        var onTheWay = Runs(FarFollowSteps(false, null, rules: rules, loadAfterFirstFrames: 2400));
        if (rules == RuleMode.Original) Assert.AreEqual(Runs(free), onTheWay, "the run under way goes on");
        else Assert.IsTrue(onTheWay > 0 && onTheWay < Runs(free), $"it walks from its next step: {onTheWay} of {Runs(free)} run");
    }

    [TestMethod]
    public void AConcealedFollowerTheHostDoesNotHoldSneaksBelowExpertWalksAtExpertAndRunsAsMaster()
    {
        string[] Provenance(IReadOnlyList<StepAssessmentTiming> steps) => steps.SelectMany(s => s.Provenance).Distinct().ToArray();
        // Not concealed: the run of the far follower (the existing rule).
        CollectionAssert.Contains(Provenance(FarFollowSteps(false, null)), GaitTiming.RunProvenance);
        // Concealed and untrained or apprentice: the stealth walk only, a run wanted ignored.
        foreach (var training in new SkillTraining?[] { null, SkillTraining.Apprentice })
        {
            var steps = FarFollowSteps(true, training);
            CollectionAssert.Contains(Provenance(steps), GaitTiming.SneakProvenance);
            CollectionAssert.DoesNotContain(Provenance(steps), GaitTiming.RunProvenance);
            CollectionAssert.DoesNotContain(Provenance(steps), GaitTiming.WalkProvenance);
            Assert.AreEqual(GaitTiming.HumanFixed.For(MovementGait.Sneak, steps[0].Key.Direction), steps[0].Duration);
        }
        // Concealed expert: the ordinary walk, no run below master.
        var expert = Provenance(FarFollowSteps(true, SkillTraining.Expert));
        CollectionAssert.Contains(expert, GaitTiming.WalkProvenance);
        CollectionAssert.DoesNotContain(expert, GaitTiming.RunProvenance);
        CollectionAssert.DoesNotContain(expert, GaitTiming.SneakProvenance);
        // Concealed master: runs.
        CollectionAssert.Contains(Provenance(FarFollowSteps(true, SkillTraining.Master)), GaitTiming.RunProvenance);
        // Concealment cleared mid-walk: the far follower runs again (the flags are recomputed at each drive).
        var cleared = Provenance(FarFollowSteps(true, SkillTraining.Apprentice, clearAfterFirstFrames: true));
        CollectionAssert.Contains(cleared, GaitTiming.SneakProvenance);
        CollectionAssert.Contains(cleared, GaitTiming.RunProvenance);
    }

    // ARC-AI-4169: a follower plans and steps over the doors as it asks them, and the door on a step's way is opened by it, or refuses the step; in both rule modes.
    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven)]
    [DataRow(Arcanum.Session.RuleMode.Original)]
    public void AFollowersWalkAsksItsOwnDoorsAndAsksForTheDoorOfEachStepItStarts(Arcanum.Session.RuleMode mode)
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        session.SelectRules(mode);
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions[0];
        var asked = new List<string>(); var steps = new List<string>(); var refuse = true;
        group.Passages = entity => { asked.Add(entity); return null; };
        group.StepDoors = (entity, step) => { steps.Add(entity); return !refuse; };
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion.Entity).Disposition);
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step, start: new(14, 1)) { Occupancy = group.OccupancyForPc };
        var time = 0;
        void Frames(int count)
        {
            for (var i = 0; i < count; i++) { var frontier = SimulationTime.At(++time, 4); pc.Advance(frontier, []); group.Drive(session, pc.State, frontier); }
        }
        var origin = companion.Grid.State.CommittedCell;
        Frames(8);
        Assert.AreEqual(origin, companion.Grid.State.CommittedCell, "a refused door holds the step");
        Assert.IsTrue(steps.Count > 0 && steps.All(e => e == companion.Entity));
        Assert.IsTrue(asked.Count > 0 && asked.All(e => e == companion.Entity), "the plan and the steps ask the follower's own passages");
        // The refusal ended that walk (as the original's walk run ends, GT39); a new order of the follow, after the PC moved, passes the open door.
        refuse = false;
        pc = new AreaGridSession(f.Steps, SimulationTime.At(time, 4), Step, start: new(20, 1)) { Occupancy = group.OccupancyForPc };
        Frames(40);
        Assert.AreNotEqual(origin, companion.Grid.State.CommittedCell, group.Status());

        // A follower stood anew (the host's catch-up jump, the follow's own jump) goes on asking its own doors.
        void AsksItsOwnDoors()
        {
            asked.Clear();
            _ = companion.Grid.Portals!();
            CollectionAssert.AreEqual(new[] { companion.Entity }, asked);
        }
        Assert.IsTrue(group.JumpTo(companion.Entity, origin));
        AsksItsOwnDoors();
        var jumps = companion.Jumps;
        pc = new AreaGridSession(f.Steps, SimulationTime.At(time, 4), Step, start: new(50, 20)) { Occupancy = group.OccupancyForPc };
        Frames(4);
        Assert.AreEqual(jumps + 1, companion.Jumps, group.Status());
        AsksItsOwnDoors();
    }

    [TestMethod]
    public void ADeadCompanionsCellIsRecordedWhereItStoodBeforeTheGroupDropsIt()
    {
        // ARC-SCRIPT-4924 (CW11): the body lies where the companion died, not on the cell recorded before it walked there; only the fallen ones are written.
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, group.Companions[0].Entity).Disposition);
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step, start: new(40, 20)) { Occupancy = group.OccupancyForPc };
        for (var i = 1; i <= 8; i++) { pc.Advance(SimulationTime.At(i, 4), []); group.Drive(session, pc.State, SimulationTime.At(i, 4)); }
        var companion = group.Companions[0];
        var key = AreaCompanionPlacement.Key(companion.Entity);
        Assert.IsNull(session.QueryMapChange(new(1), key), "nothing recorded yet: the companion walked after the last record");
        var before = session.Version;
        Assert.AreEqual(GameSessionFailure.None, group.RecordFallen(session, _ => false));
        Assert.AreEqual(before, session.Version, "a living companion is not written");
        Assert.AreEqual(GameSessionFailure.None, group.RecordFallen(session, c => c == companion));
        var world = AreaChart.Exterior.ToWorld(companion.Grid.State.CommittedCell);
        Assert.AreEqual(AreaCompanionPlacement.Encode(new((int)world.X, (int)world.Y), companion.Grid.State.Facing), session.QueryMapChange(new(1), key));
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Assert.AreEqual(session.QueryMapChange(new(1), key), loaded.QueryMapChange(new(1), key), "the death cell survives a load");
    }

    [TestMethod]
    public void ThePlacementIsSessionStateThatSurvivesASaveAndRestoresTheCompanion()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        Assert.IsNull(session.QueryMapChange(new(1), AreaCompanionPlacement.Key(group.Companions[0].Entity)), "on its T0 cell: no change");

        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, group.Companions[0].Entity).Disposition);
        // The PC far away: beyond 30 cells the companion is stood on the PC's cell, then steps off it.
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step, start: new(40, 20)) { Occupancy = group.OccupancyForPc };
        for (var i = 1; i <= 8; i++) { pc.Advance(SimulationTime.At(i, 4), []); group.Drive(session, pc.State, SimulationTime.At(i, 4)); }
        var companion = group.Companions[0];
        Assert.AreEqual(1, companion.Jumps);
        Assert.AreEqual(1, FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, new(40, 20)), "it left the PC's cell for a neighbour");
        Assert.AreEqual(MovementPhase.Settled, companion.Grid.State.Phase);

        Assert.AreEqual(GameSessionFailure.None, group.Record(session));
        var world = AreaChart.Exterior.ToWorld(companion.Grid.State.CommittedCell);
        Assert.AreEqual(AreaCompanionPlacement.Encode(new((int)world.X, (int)world.Y), companion.Grid.State.Facing),
            session.QueryMapChange(new(1), AreaCompanionPlacement.Key(companion.Entity)));
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var again = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, loaded, new(1), SimulationTime.At(9));
        Assert.AreEqual((companion.Grid.State.CommittedCell, companion.Grid.State.Facing, CompanionStanding.Following),
            (again.Companions[0].Grid.State.CommittedCell, again.Companions[0].Grid.State.Facing, again.Companions[0].Standing));

        // A placement the chart cannot stand is skipped, not guessed.
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.SetMapChange(loaded.Version, new(1), AreaCompanionPlacement.Key(companion.Entity),
            AreaCompanionPlacement.Encode(new(10, 10), NeighborDirection.XPlus)).Disposition);
        var skipped = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, loaded, new(1), SimulationTime.At(9));
        Assert.AreEqual(0, skipped.Companions.Count);
        Assert.AreEqual(1, skipped.Skipped.Count);
        // Other speakers are not companions.
        var other = f.Speaker with { ScriptId = 1325 };
        Assert.AreEqual(0, AreaCompanionGroup.Create(Templates(f, other), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0)).Companions.Count);
    }
    [TestMethod]
    public void A_companion_passes_critters_while_the_session_has_it_out_of_combat_mode()
    {
        // ARC-WORLD-075: each drive reads the companion's combat mode; its grid (after a jump too) and its plan follow it.
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create(Templates(f), f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions[0];
        Assert.IsFalse(companion.PassesCritters, "not read before the first drive");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion.Entity).Disposition);
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step, start: new(40, 20)) { Occupancy = group.OccupancyForPc };
        var time = 0;
        void Frames(int count) { for (var i = 0; i < count; i++) { pc.Advance(SimulationTime.At(++time, 4), []); group.Drive(session, pc.State, SimulationTime.At(time, 4)); } }
        Frames(8);
        Assert.AreEqual(1, companion.Jumps);
        Assert.IsTrue(companion.PassesCritters && companion.Grid.CrittersPass?.Invoke() == true, "the jump's new grid keeps the switch");

        var entered = session.SetCombatMode(session.Version, SessionCombatant.Critter(companion.Entity), true,
            new() { Facts = new() { Speed = 7, Life = new Arcanum.Simulation.Combat.LifeFacts() } });
        Assert.IsTrue(entered.InCombatMode, entered.Failure.ToString());
        Frames(1);
        Assert.IsFalse(companion.PassesCritters || companion.Grid.CrittersPass?.Invoke() == true, "in combat mode critters block it");
    }

    [TestMethod]
    public void A_following_companion_walks_through_an_NPC_record_and_Original_stops_before_it_once()
    {
        // ARC-WORLD-075 through the group: Virgil stands on (11,30) of the open steps of AreaCritterPassTests, an NPC record on (18,30),
        // the seventh cell and so the last of his first segment toward a PC on (30,30) in Original (ARC-AI-5879).
        var f = Load();
        var steps = AreaCritterPassTests.Steps();
        var chart = AreaCritterPassTests.Chart;
        var speaker = f.Speaker with { WorldX = 11, WorldY = 30 };
        var templates = AreaCompanionTemplate.From([speaker], AreaScenePlan.Create(f.Area), f.Area.Visuals, chart, new(1));
        (HashSet<CellCoord> Visited, List<string?> Stops) Walk(RuleMode mode, bool npcDead)
        {
            using var session = ConversationSessionFixture.Create();
            Assert.AreNotEqual(GameSessionDisposition.Rejected, session.SelectRules(mode));
            var group = AreaCompanionGroup.Create(templates, steps, chart, session, new(1), SimulationTime.At(0));
            if (npcDead) group.Dead = key => key == AreaCritterPassTests.FarNpc;
            var companion = group.Companions.Single();
            Assert.AreEqual(new CellCoord(11, 30), companion.Grid.State.CommittedCell);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion.Entity).Disposition);
            var pc = new AreaGridSession(steps, SimulationTime.At(0), Step, chart: chart, start: new(30, 30)) { Occupancy = group.OccupancyForPc };
            var visited = new HashSet<CellCoord>(); var stops = new List<string?>();
            for (var i = 1; i <= 120; i++)
            {
                pc.Advance(SimulationTime.At(i, 4), []);
                group.Drive(session, pc.State, SimulationTime.At(i, 4));
                visited.Add(companion.Grid.State.CommittedCell);
                if (companion.Follow.Route.Status == RouteFollowStatus.Stopped && stops.LastOrDefault() != companion.Follow.Route.StopReason)
                    stops.Add(companion.Follow.Route.StopReason);
            }
            Assert.AreEqual(new CellCoord(mode == RuleMode.Original ? 29 : 28, 30), companion.Grid.State.CommittedCell, string.Join(",", stops));
            return (visited, stops);
        }
        var steamwoven = Walk(RuleMode.Steamwoven, npcDead: false);
        Assert.IsTrue(steamwoven.Visited.Contains(new(18, 30)) && steamwoven.Stops.Count == 0, "Steamwoven walks through the NPC");
        var original = Walk(RuleMode.Original, npcDead: false);
        Assert.IsTrue(original.Visited.Contains(new(18, 30)));
        CollectionAssert.AreEqual(new[] { CompanionFollower.SegmentEndCritterReason }, original.Stops, "Original stops before it once, then plans again");
        Assert.AreEqual(0, Walk(RuleMode.Original, npcDead: true).Stops.Count, "a dead NPC is not a living critter at the segment end");
    }

    // ARC-WORLD-017: the fixture stands for both maps of a transfer, home map 1 and a second map 2 on the same chart.
    [TestMethod]
    public void AFollowingCompanionGoesWithThePcToTheArrivalCellAndBackAndAWaitingOneStays()
    {
        var f = Load();
        var templates = Templates(f);
        using var session = ConversationSessionFixture.Create();
        SessionMapId home = new(1), away = new(2);
        var entity = templates[0].Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var group = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0));
        Assert.AreEqual(0, group.Absent.Count);
        Assert.IsTrue(group.Companions.Single().Template.Home == home);
        Assert.ThrowsExactly<ArgumentException>(() => group.Carry(session, home, new(0, 0)));

        // The PC leaves map 1 for map 2 at (12,3): the follower goes onto the same arrival cell, at any distance, in one revision.
        var arrival = new CellCoord(12, 3);
        var arrivalWorld = AreaChart.Exterior.ToWorld(arrival);
        var world = new CellCoord((int)arrivalWorld.X, (int)arrivalWorld.Y);
        var carry = group.Carry(session, away, world);
        Assert.AreEqual(1, carry.Carried.Count);
        var revision = session.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(away, world, NeighborDirection.XPlus), carry.Changes).Disposition);
        Assert.AreEqual(revision + 1, session.Version.Revision, "the PC and its followers move in one session step");
        Assert.AreEqual(2L, session.QueryMapChange(home, AreaCompanionPlacement.MapKey(entity)));
        Assert.AreEqual(AreaCompanionPlacement.Encode(world, templates[0].MapFacing), session.QueryMapChange(away, AreaCompanionPlacement.Key(entity)));
        Assert.IsNull(session.QueryMapChange(home, AreaCompanionPlacement.Key(entity)));
        Assert.AreEqual(new AreaCompanionWhere(away, (world, templates[0].MapFacing), null), AreaCompanionPlacement.Where(session, home, entity));

        // On map 1 it is absent: not a companion there, and its T0 record no longer blocks the PC.
        var left = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0));
        Assert.AreEqual((0, true), (left.Companions.Count, left.Absent.Contains(f.Scenery)));
        Assert.AreEqual(RouteStepVerdict.Open, new AreaRouteSource(f.Steps, occupancy: left.OccupancyForPc).Assess(new(6, 1), NeighborDirection.XMinus));
        Assert.AreEqual(RouteStepVerdict.Blocked, new AreaRouteSource(f.Steps).Assess(new(6, 1), NeighborDirection.XMinus), "without the group the T0 record blocks");
        Assert.AreEqual(0, left.Commands().Count);

        // On map 2 it is a visitor on the arrival cell; with the PC on the same cell it steps off to a neighbour.
        var visit = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, away, SimulationTime.At(0));
        var visitor = visit.Companions.Single();
        Assert.AreEqual((arrival, CompanionStanding.Following, 0), (visitor.Grid.State.CommittedCell, visitor.Standing, visit.Absent.Count));
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step, start: arrival) { Occupancy = visit.OccupancyForPc };
        for (var i = 1; i <= 12; i++) { pc.Advance(SimulationTime.At(i, 4), []); visit.Drive(session, pc.State, SimulationTime.At(i, 4)); }
        var cell = visitor.Grid.State.CommittedCell;
        Assert.AreEqual((1, MovementPhase.Settled), (FollowDistanceRules.Distance(cell, arrival), visitor.Grid.State.Phase), visit.Status());
        // Drawn there with its T0 body (moved by the projected offset from its home T0 cell) and lit where it stands.
        var t0 = AreaScenePlan.Create(f.Area).Commands.Single(c => c.Identity == f.Scenery);
        var drawn = visit.Commands().Single();
        int du = cell.X - 5, dv = cell.Y - 1;
        Assert.AreEqual((t0.Destination.X + 40 * (dv - du), t0.Destination.Y + 20 * (du + dv), t0.Frame), (drawn.Destination.X, drawn.Destination.Y, drawn.Frame));
        var pair = new AmbientPair(new(200, 100, 50), new(10, 20, 30));
        var channel = AreaAmbientPolicy.Channel(templates[0].Visuals[drawn.Visual].RawArt);
        var ambient = AreaLocalLighting.Ambient(channel, pair);
        Assert.AreEqual(new AreaLitColors(ambient, ambient), visit.Light(drawn, pair, null));
        // ARC-RENDER-5619: made translucent it keeps that light; an additive (elemental) body is unlit.
        Assert.AreEqual(new AreaLitColors(ambient, ambient), visit.Light(AreaBodyStyleRules.Apply(drawn, new(true, false, AreaBodyStyleRules.TranslucentAlpha)), pair, null));
        Assert.AreEqual(AreaLitColors.Neutral, visit.Light(AreaBodyStyleRules.Apply(drawn, new(true, false, 255, Additive: true)), pair, null));
        Assert.IsNull(visit.Light(t0 with { Identity = null }, pair, null), "only the group's companion bodies");

        // Its cell on map 2 survives a save and load.
        Assert.AreEqual(GameSessionFailure.None, visit.Record(session));
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var restored = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, loaded, away, SimulationTime.At(0));
        Assert.AreEqual(cell, restored.Companions.Single().Grid.State.CommittedCell);
        Assert.IsTrue(AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, loaded, home, SimulationTime.At(0)).Absent.Contains(f.Scenery));

        // Waiting on map 2: the PC goes home alone; it stays where it stands.
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.WaitParty(loaded.Version, entity).Disposition);
        var back = restored.Carry(loaded, home, new(checked((int)f.Speaker.WorldX + 3), checked((int)f.Speaker.WorldY)));
        Assert.AreEqual(0, back.Carried.Count);
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.ApplyChanges(loaded.Version, new ActorPlacement(home, world, NeighborDirection.XPlus), back.Changes).Disposition);
        Assert.AreEqual(away, AreaCompanionPlacement.Where(loaded, home, entity).Map);
        Assert.IsTrue(AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, loaded, home, SimulationTime.At(0)).Absent.Contains(f.Scenery));

        // Following again, it comes home with the PC: the away map is forgotten and its map 2 cell cleared.
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.UnwaitParty(loaded.Version, entity,
            AreaCompanionRoster.Facts(AreaCompanionRoster.Virgil, 0, 50), true).Disposition);
        var homeArrival = new CellCoord(checked((int)f.Speaker.WorldX + 3), checked((int)f.Speaker.WorldY));
        var returning = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, loaded, away, SimulationTime.At(0)).Carry(loaded, home, homeArrival);
        Assert.AreEqual(1, returning.Carried.Count);
        var before = loaded.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.ApplyChanges(loaded.Version, new ActorPlacement(home, homeArrival, NeighborDirection.XPlus), returning.Changes).Disposition);
        Assert.AreEqual(before + 1, loaded.Version.Revision, "the way back is one session step too");
        Assert.IsNull(loaded.QueryMapChange(home, AreaCompanionPlacement.MapKey(entity)));
        Assert.IsNull(loaded.QueryMapChange(away, AreaCompanionPlacement.Key(entity)));
        Assert.AreEqual(0, loaded.QueryMapChanges(away).Count);
        var home2 = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, loaded, home, SimulationTime.At(0));
        Assert.AreEqual((AreaChart.Exterior.ToChart(new(homeArrival.X, homeArrival.Y)), 0), (home2.Companions.Single().Grid.State.CommittedCell, home2.Absent.Count));
        Assert.AreEqual(0, AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, loaded, away, SimulationTime.At(0)).Companions.Count);
    }

    // ARC-DEV-073 (MIG10, research FM2): an unconscious follower is ordered to wait by the change of place and stays on the map the PC
    // leaves; the request's "no wait orders" flag takes it along; the session applies the order with the placement in one revision.
    [TestMethod]
    public void AnUnconsciousFollowerIsOrderedToWaitByTheMapChangeAndStaysWhereItStands()
    {
        var f = Load();
        var templates = Templates(f);
        SessionMapId home = new(1), away = new(2);
        var entity = templates[0].Entity;
        var arrival = AreaChart.Exterior.ToWorld(new CellCoord(12, 3));
        var world = new CellCoord((int)arrival.X, (int)arrival.Y);

        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var group = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0));
        var facts = new SessionTransferFacts { NoFatigue = who => who == entity, WaitFacts = _ => AreaCompanionRoster.WaitFacts(AreaCompanionRoster.Virgil) };
        var leaving = group.Leaving(session, facts);
        Assert.AreEqual(0, leaving.Companions.Count, "it does not leave with the PC");
        Assert.AreEqual(entity, leaving.MoveList.Waiting.Single().Entity);
        var carry = group.Carry(session, away, world, facts);
        Assert.AreEqual(0, carry.Carried.Count);
        var revision = session.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed,
            session.ApplyChanges(session.Version, new ActorPlacement(away, world, NeighborDirection.XPlus), carry.Changes, carry.MoveList).Disposition);
        Assert.AreEqual(revision + 1, session.Version.Revision);
        Assert.AreEqual(CompanionStanding.Waiting, session.QueryCompanion(entity).Standing);
        Assert.AreEqual(home, AreaCompanionPlacement.Where(session, home, entity).Map, "it never left its map");
        Assert.AreEqual(1, AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0)).Companions.Count);

        using var flagged = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, flagged.ForceJoinParty(flagged.Version, entity).Disposition);
        var along = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, flagged, home, SimulationTime.At(0))
            .Carry(flagged, away, world, new SessionTransferFacts { NoFatigue = _ => true, NoWaitOrders = true });
        Assert.AreEqual(1, along.Carried.Count, "no wait orders: the unconscious follower travels");
        Assert.AreEqual(0, along.MoveList.Waiting.Count);
    }

    // ARC-WORLD-2969 (ledger TQ30): a follower that carries the WAIT bit while it follows is left behind by the change of place, standing where it is, and keeps its place in the hero's array.
    [TestMethod]
    public void AFollowingFollowerWithTheWaitBitStaysOnTheMapTheHeroLeaves()
    {
        var f = Load();
        var templates = Templates(f);
        SessionMapId home = new(1), away = new(2);
        var entity = templates[0].Entity;
        var arrival = AreaChart.Exterior.ToWorld(new CellCoord(12, 3));
        var world = new CellCoord((int)arrival.X, (int)arrival.Y);

        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var group = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0));
        var carry = group.Carry(session, away, world, new SessionTransferFacts());
        Assert.AreEqual(0, carry.Carried.Count, "the walk skips it");
        CollectionAssert.AreEqual(new[] { entity }, carry.MoveList.Left.ToArray());
        Assert.AreEqual(GameSessionDisposition.Changed,
            session.ApplyChanges(session.Version, new ActorPlacement(away, world, NeighborDirection.XPlus), carry.Changes, carry.MoveList).Disposition);
        Assert.AreEqual(home, AreaCompanionPlacement.Where(session, home, entity).Map, "it never left its map");
        Assert.AreEqual(1, session.QueryParty().Followers.Count, "still in the array, counted");
        Assert.AreEqual((CompanionStanding.Following, true), (session.QueryCompanion(entity).Standing, session.QueryCompanion(entity).WaitFlag));
        Assert.AreEqual(0, AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, away, SimulationTime.At(0)).Companions.Count, "no body on the destination");
        Assert.AreEqual(1, AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0)).Companions.Count, "its body stands on its own map");
    }

    [TestMethod]
    public void AnUnreadableAwayMapOrAMissingAwayPlacementIsReportedNotGuessed()
    {
        var f = Load();
        var templates = Templates(f);
        var entity = templates[0].Entity;
        using var session = ConversationSessionFixture.Create();
        // The away map names the home map itself: unreadable, skipped on the home map.
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.MapKey(entity), 1).Disposition);
        Assert.AreEqual("map unreadable", AreaCompanionPlacement.Where(session, new(1), entity).Error);
        var home = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual((0, 1, 1), (home.Companions.Count, home.Skipped.Count, home.Absent.Count), "reported, and its T0 body does not stand in");
        Assert.IsTrue(new AreaRouteSource(f.Steps, occupancy: home.OccupancyForPc).Assess(new(6, 1), NeighborDirection.XMinus) == RouteStepVerdict.Open);
        // Away on map 2 without a cell there: absent at home, skipped on map 2.
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.MapKey(entity), 2).Disposition);
        Assert.AreEqual(1, AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0)).Absent.Count);
        var away = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, new(2), SimulationTime.At(0));
        Assert.AreEqual((0, "placement missing on map 2"), (away.Companions.Count, AreaCompanionPlacement.Where(session, new(1), entity).Error));
        Assert.AreEqual(1, away.Skipped.Count);
    }

    [TestMethod]
    public void TemplatesCarryTheT0BodyAndAddItsFramesToAnotherMap()
    {
        var f = Load();
        var plan = AreaScenePlan.Create(f.Area);
        var template = Templates(f).Single();
        Assert.AreEqual((new CellCoord(5, 1), new SessionMapId(1)), (template.HomeOrigin, template.Home));
        Assert.IsTrue(template.Commands.Count > 0 && template.Commands.All(c => c.Identity == f.Scenery && template.Visuals.ContainsKey(c.Visual)));
        var frames = template.Commands.Select(c => c.Frame).Distinct().ToDictionary(k => k, _ => new DecodedAreaFrame(1, 1, [1, 2, 3, 4]));
        var merged = AreaCompanionTemplate.Frames(new Dictionary<AreaFrameKey, DecodedAreaFrame>(), [template], frames);
        Assert.AreEqual(frames.Count, merged.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => AreaCompanionTemplate.Frames(new Dictionary<AreaFrameKey, DecodedAreaFrame>(), [template], new Dictionary<AreaFrameKey, DecodedAreaFrame>()));
        var other = frames.ToDictionary(p => p.Key, _ => new DecodedAreaFrame(1, 1, [9, 9, 9, 9]));
        Assert.ThrowsExactly<InvalidOperationException>(() => AreaCompanionTemplate.Frames(other, [template], frames), "a conflicting frame is refused");
        Assert.AreEqual(0, AreaCompanionTemplate.From([f.Speaker with { ScriptId = 1325 }], plan, f.Area.Visuals, AreaChart.Exterior, new(1)).Count);
    }
    // A visitor on a map with another chart origin is drawn where that map's plan would draw a body on its cell.
    [TestMethod]
    public void AVisitorOnAShiftedChartIsDrawnByThatChartsProjection()
    {
        var f = Load();
        var templates = Templates(f);
        var entity = templates[0].Entity;
        var shifted = new AreaChart(AreaChart.Exterior.OriginX + 3, AreaChart.Exterior.OriginY - 2, new(6, 3), "TEST_SHIFTED_CHART");
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var world = AreaChart.Exterior.ToWorld(new(14, 4));
        var arrival = new CellCoord((int)world.X, (int)world.Y);
        var carry = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0)).Carry(session, new(2), arrival);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(new(2), arrival, NeighborDirection.XPlus), carry.Changes).Disposition);
        var visit = AreaCompanionGroup.Create(templates, f.Steps, shifted, session, new(2), SimulationTime.At(0));
        Assert.AreEqual(shifted.ToChart(new(world.X, world.Y)), visit.Companions.Single().Grid.State.CommittedCell);
        var t0 = templates[0].Commands.Single();
        var drawn = visit.Commands().Single();
        var home = TerrainGeometry.Project(checked((int)(f.Speaker.WorldX - AreaChart.Exterior.OriginX)), checked((int)(f.Speaker.WorldY - AreaChart.Exterior.OriginY)));
        var here = TerrainGeometry.Project(checked((int)(world.X - shifted.OriginX)), checked((int)(world.Y - shifted.OriginY)));
        Assert.AreEqual((t0.Destination.X - home.X + here.X, t0.Destination.Y - home.Y + here.Y), (drawn.Destination.X, drawn.Destination.Y));
        Assert.AreEqual(((int)world.X, (int)world.Y), (drawn.MapX, drawn.MapY));
    }

    [TestMethod]
    public void A_companion_that_arrives_on_another_map_carries_the_teleported_mark_until_that_map_opens()
    {
        // ARC-DEV-351 (RL22, RL27, TG9): every object a change of place carries to another map gets OF_TELEPORTED (the PC's followers, a former follower sent home alone); the open
        // of that map takes it off and notifies the object on the cell it was written on. The same map writes none (the relocation notifies at once).
        var f = Load();
        var template = Templates(f).Single();
        using var session = ConversationSessionFixture.Create();
        SessionMapId home = new(1), second = new(2);
        var entity = template.Entity;
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        void Go(SessionMapId from, SessionMapId to, CellCoord cell, NeighborDirection facing) => Assert.AreNotEqual(GameSessionDisposition.Rejected,
            session.ApplyChanges(session.Version, null, AreaCompanionGroup.Arrive(template, from, to, cell, facing)).Disposition);
        Go(home, home, At(1), NeighborDirection.XPlus);
        Assert.AreEqual(0, session.QueryTeleportedMarks(home).Count, "same map: no mark");
        Go(home, second, At(2), NeighborDirection.YPlus);
        Assert.AreEqual(new SessionTeleportedObject(entity, At(2), NeighborDirection.YPlus), session.QueryTeleportedMarks(second).Single());
        Assert.AreEqual(0, session.QueryTeleportedMarks(home).Count);
        // Sent home alone while the home map is closed: the mark waits there, on the cell it was written on, and the open takes it.
        Go(second, home, template.HomeWorld, NeighborDirection.XPlus);
        Assert.AreEqual(0, session.QueryTeleportedMarks(second).Count, "the record moved with the object");
        var (result, objects) = session.TakeTeleportedMarks(session.Version, home);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        Assert.AreEqual(new SessionTeleportedObject(entity, template.HomeWorld, NeighborDirection.XPlus), objects.Single());
        Assert.AreEqual(0, session.QueryTeleportedMarks(home).Count, "taken once");
    }

    [TestMethod]
    public void A_following_companion_arrives_with_the_pc_from_any_map_and_comes_home()
    {
        // ARC-WORLD-037: map 1 (home) → 2 → 3 → 1, each arrival written in the PC's session step; on the same map only the cell.
        var f = Load();
        var template = Templates(f).Single();
        using var session = ConversationSessionFixture.Create();
        SessionMapId home = new(1), second = new(2), third = new(3);
        var entity = template.Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        void Go(SessionMapId from, SessionMapId to, CellCoord cell) => Assert.AreNotEqual(GameSessionDisposition.Rejected,
            session.ApplyChanges(session.Version, new ActorPlacement(to, cell, NeighborDirection.XPlus),
                AreaCompanionGroup.Arrive(template, from, to, cell, NeighborDirection.YPlus)).Disposition);
        Go(home, second, At(2));
        Go(second, third, At(3));
        Assert.AreEqual(new AreaCompanionWhere(third, (At(3), NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, entity));
        Assert.IsNull(session.QueryMapChange(second, AreaCompanionPlacement.Key(entity)), "the map it left forgets it");
        Assert.AreEqual(1, AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, third, SimulationTime.At(0)).Companions.Count);
        Assert.AreEqual(0, AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, second, SimulationTime.At(0)).Companions.Count);
        Assert.AreEqual(2, AreaCompanionGroup.Arrive(template, third, third, At(4), NeighborDirection.XPlus).Count(e => e.Key.Property is not (SessionNpcOffset.Property or SessionNpcPlacement.Property)),
            "on the same map only the cell (and its home map's stored cell, ARC-DEV-079; the place it joined from is cleared, ARC-WORLD-5873)");
        // ARC-DEV-079 (MIG4): the home map keeps the cell its stored object lies on for as long as the companion is not on it.
        Assert.AreEqual(template.HomeWorld, AreaCompanionPlacement.HomeCell(session, home, entity));
        Go(third, home, At(1));
        Assert.IsNull(session.QueryMapChange(home, AreaCompanionPlacement.MapKey(entity)), "home again: no away map");
        Assert.AreEqual(template.HomeWorld, AreaCompanionPlacement.HomeCell(session, home, entity), "off its stored cell: still recorded");
        Assert.AreEqual(new AreaCompanionWhere(home, (At(1), NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, entity));
    }

    // ARC-DEV-116 (MIG11 S5): the host of a former follower's change of place: the companion's own edits, as the viewer's homecoming host writes them.
    private sealed class HomecomingHost(AreaCompanionTemplate template, SessionMapId from, NeighborDirection facing) : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => true;
        public SessionTransferFacts TransferFacts(Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceRequest request) => new();
        public ChangeOfPlaceReadiness ReadyDestination(Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => ChangeOfPlaceReadiness.Ready;
        public ChangeOfPlaceArrival Arrive(Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) =>
            new(request.Destination, facing, AreaCompanionGroup.Arrive(template, from, destination, request.Destination, facing).ToArray());
        public bool Run(Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceStep step, Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceRequest request) => true;
    }

    [TestMethod]
    public void A_former_follower_left_on_another_map_goes_home_through_its_teleport_map_and_the_hero_stays()
    {
        // ARC-DEV-116: the companion is carried 1 → 2 (FM6 gives it map 1 as its teleport map), released there, and its home request puts it on map 1.
        var f = Load();
        var template = Templates(f).Single();
        using var session = ConversationSessionFixture.Create();
        SessionMapId home = new(1), cave = new(2);
        var entity = template.Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        Assert.IsNull(session.QueryTeleportMap(entity));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(cave, At(2), NeighborDirection.XPlus),
            AreaCompanionGroup.Arrive(template, home, cave, At(2), NeighborDirection.YPlus), session.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(home.RuntimeMap, session.QueryTeleportMap(entity), "the hero's change prepared the follower with the map it left");
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(new AreaCompanionWhere(cave, (At(2), NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, entity));

        // The forced pass on the cave: its teleport map is another map, so the request goes to it (the cell is the home map's standpoint).
        var request = session.RequestChangeOfPlace(entity, Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceCaller.NpcWaypoint, home.RuntimeMap, At(1),
            Arcanum.Simulation.ChangeOfPlace.ChangeOfPlaceFlags.None, 0, map => map == home.RuntimeMap);
        Assert.IsTrue(request.Accepted, request.Status.ToString());
        var run = session.ProcessChangeOfPlace(new HomecomingHost(template, cave, NeighborDirection.XMinus));
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, run.Status, run.Failure.ToString());
        Assert.AreEqual(new AreaCompanionWhere(home, (At(1), NeighborDirection.XMinus), null), AreaCompanionPlacement.Where(session, home, entity), "home again, on the cell asked for");
        Assert.IsNull(session.QueryMapChange(cave, AreaCompanionPlacement.Key(entity)), "the cave forgets it");
        Assert.IsNull(session.QueryMapChange(home, AreaCompanionPlacement.MapKey(entity)), "no away map: it stands at home");
        Assert.AreEqual(new ActorPlacement(cave, At(2), NeighborDirection.XPlus), session.QueryActor(), "the hero stays where it is (CP11)");
        Assert.AreEqual(home.RuntimeMap, session.QueryTeleportMap(entity), "the tie stays");
        Assert.AreEqual(0, AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, cave, SimulationTime.At(0)).Companions.Count, "the cave's group no longer holds it");
        Assert.AreEqual(1, AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0)).Companions.Count);
    }

    // ARC-AI-1622: the original's follower array holds any critter, so an NPC without a dialog that the hero leads (a Dominate Will target) is a companion of the shown map: its body template
    // is built from its map row with script 0 (as a created critter's), only for the entities asked for, and the group follows it like any other.
    [TestMethod]
    public void A_led_map_npc_without_a_dialog_gets_a_body_template_of_its_map_row_and_follows_in_the_group()
    {
        var f = Load();
        var plan = AreaScenePlan.Create(f.Area);
        var row = f.Speaker.Row with { Type = 16, Scope = AreaScope.Core };
        var entity = AreaConversationState.EntityId(row);
        var facts = new Func<AreaSpeaker, AreaCompanionFacts?>(_ => AreaCompanionRoster.Virgil with { ScriptId = 0 });
        var templates = AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, new HashSet<string> { entity }, plan, AreaChart.Exterior, new(1), facts);
        var template = templates.Single();
        Assert.AreEqual(entity, template.Entity);
        Assert.AreEqual(0, template.Speaker.ScriptId, "no dialog script");
        Assert.AreEqual(AreaCompanionTemplate.LedMapNpcIndexBase, template.Speaker.Index, "its index is the base plus its position among the objects");
        Assert.IsFalse(template.Created, "it keeps its home map (its away change and stored cell) as a map NPC does");
        Assert.AreEqual((new CellCoord(5, 1), new SessionMapId(1)), (template.HomeOrigin, template.Home));
        Assert.IsTrue(template.Commands.Count > 0 && template.Commands.All(c => c.Identity == row.Key));
        Assert.AreEqual(0, AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, new HashSet<string>(), plan, AreaChart.Exterior, new(1), facts).Count, "an NPC nobody leads is not built");
        Assert.AreEqual(0, AreaCompanionTemplate.ForLedMapNpcs([row with { Type = 14 }], f.Area.Visuals, new HashSet<string> { entity }, plan, AreaChart.Exterior, new(1), facts).Count, "only an NPC row");
        Assert.AreEqual(0, AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, new HashSet<string> { entity }, plan, AreaChart.Exterior, new(1), _ => null).Count, "no follow facts, no template");
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition, "Dominate Will's force join");
        var group = AreaCompanionGroup.Create(templates, f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(1, group.Companions.Count, "the led NPC is a companion of the group");
        Assert.AreEqual(CompanionStanding.Following, group.Companions[0].Standing);
        // Where the AI host last stood the NPC before the hero took it is where the group starts it, not the T0 cell of its row.
        var walked = new CellCoord(checked((int)f.Speaker.WorldX + 1), checked((int)f.Speaker.WorldY));
        Assert.AreEqual(GameSessionFailure.None, AreaCompanionPlacement.SeedFromNpcPlace(session, template, new(1)), "no place recorded: nothing to seed");
        Assert.IsNull(AreaCompanionPlacement.Where(session, template.Home, entity).Placement);
        Assert.AreEqual(GameSessionDisposition.Changed, session.RecordNpcPlace(session.Version, new(1), entity, walked, NeighborDirection.YPlus).Disposition);
        Assert.AreEqual(GameSessionFailure.None, AreaCompanionPlacement.SeedFromNpcPlace(session, template, new(1)));
        Assert.AreEqual((walked, NeighborDirection.YPlus), AreaCompanionPlacement.Where(session, template.Home, entity).Placement!.Value, "the companion's cell is the walked place");
        Assert.AreEqual(GameSessionFailure.None, AreaCompanionPlacement.SeedFromNpcPlace(session, template, new(2)), "another map: nothing seeded");
    }

    // ARC-WORLD-2132 (GR14 tail of ARC-WORLD-2118; 0x4D3760 walks the whole follower tree): a map NPC that a companion of the hero leads is in the hero's follower tree, so the group holds a body for it,
    // the move list names it and it arrives on the destination with a placement edit, as a map NPC the hero leads does.
    [TestMethod]
    public void A_map_npc_led_by_a_companion_travels_with_the_hero_through_its_placement_edit()
    {
        var f = Load();
        var plan = AreaScenePlan.Create(f.Area);
        var row = f.Speaker.Row with { Type = 16, Scope = AreaScope.Core };
        var entity = AreaConversationState.EntityId(row);
        const string Companion = "oid:companion-leader";
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(0, AreaLedMapNpcs.HeroTree(session).Count);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Companion).Disposition);
        CollectionAssert.AreEqual(new[] { Companion }, AreaLedMapNpcs.HeroTree(session).ToArray());
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, entity, Companion).Disposition);
        CollectionAssert.AreEqual(new[] { Companion, entity }, AreaLedMapNpcs.HeroTree(session).ToArray(), "the follower of the companion is in the tree, after its leader");
        Assert.IsFalse(session.QueryCompanion(entity).LedByPc, "the hero does not lead it directly");

        var facts = new Func<AreaSpeaker, AreaCompanionFacts?>(_ => AreaCompanionRoster.Virgil with { ScriptId = 0 });
        var template = AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, AreaLedMapNpcs.HeroTree(session).ToHashSet(StringComparer.Ordinal), plan, AreaChart.Exterior, new(1), facts).Single();
        Assert.AreEqual(entity, template.Entity);
        var group = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(1, group.Companions.Count, "the group holds a body for the led NPC");
        Assert.AreNotEqual(CompanionStanding.Following, group.Companions[0].Standing, "it follows its own leader, not the hero");
        CollectionAssert.AreEqual(new[] { group.WorldCell(group.Companions[0].Speaker) }, AreaTownFollowers.Cells(session, 1, group, null).ToArray(), "its body is marked on the town map; its leader has none here and is left out");
        Assert.AreEqual(0, AreaTownFollowers.Cells(session, 2, group, null).Count, "a group of another map");

        // The viewer names it (it is a companion of the group) as a follower of the follower; the move list carries it before its leader.
        var list = session.QueryTransferMoveList(new() { FollowersOf = leader => session.QueryFollowers(leader).Where(follower => group.Companions.Any(c => c.Entity == follower)).ToArray() });
        CollectionAssert.AreEqual(new[] { entity, Companion }, list.Travelling.ToArray());
        SessionMapId home = new(1), cave = new(2);
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        var arrive = AreaCompanionGroup.Arrive(template, home, cave, At(2), NeighborDirection.YPlus);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(cave, At(2), NeighborDirection.XPlus), arrive, list).Disposition);
        Assert.AreEqual(new AreaCompanionWhere(cave, (At(2), NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, entity), "the led NPC stands on the destination");
        Assert.AreEqual(Companion, session.QueryLeader(entity), "its leader is kept");
        Assert.AreEqual(home.RuntimeMap, session.QueryTeleportMap(entity), "the move prepared it as any traveller (FM6)");
    }

    // ARC-WORLD-2177 (tail of #2161): a led map NPC the scene draws nothing for still gets a template (no body command), so it is a companion of the group, follows and arrives like a drawn one and shows nothing;
    // a dialog speaker the plan does not draw keeps being skipped, and an NPC whose follow facts do not read has no template (the project policy of an AI row outside the table).
    [TestMethod]
    public void A_led_map_npc_the_scene_draws_nothing_for_follows_in_the_group_without_a_body_command()
    {
        var f = Load();
        var plan = AreaScenePlan.Create(f.Area);
        var row = f.Speaker.Row with { Type = 16, Scope = AreaScope.Core };
        var entity = AreaConversationState.EntityId(row);
        var facts = new Func<AreaSpeaker, AreaCompanionFacts?>(_ => AreaCompanionRoster.Virgil with { ScriptId = 0 });
        var undrawn = AreaScenePlan.Create(f.Area.Terrain, f.Area.Objects.Where(o => o.Key != row.Key), f.Area.Visuals, null, f.Area.Roofs);
        Assert.IsTrue(plan.Commands.Any(c => c.Identity == row.Key), "the full plan draws the row");
        Assert.IsFalse(undrawn.Commands.Any(c => c.Identity == row.Key), "the plan draws nothing for the row");
        var template = AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, new HashSet<string> { entity }, undrawn, AreaChart.Exterior, new(1), facts).Single();
        Assert.AreEqual(entity, template.Entity);
        Assert.AreEqual(0, template.Commands.Count, "no body command");
        Assert.AreEqual(0, template.Visuals.Count);
        Assert.AreEqual(0, AreaCompanionTemplate.From([f.Speaker], undrawn, f.Area.Visuals, AreaChart.Exterior, new(1), facts).Count, "a dialog speaker the plan does not draw has no template");
        Assert.AreEqual(0, AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, new HashSet<string> { entity }, undrawn, AreaChart.Exterior, new(1), _ => null).Count, "no follow facts, no template");
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var group = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        Assert.AreEqual(1, group.Companions.Count, "the group holds the undrawn NPC");
        Assert.AreEqual(CompanionStanding.Following, group.Companions[0].Standing);
        Assert.AreEqual(0, group.Commands().Count, "it draws nothing");
        Assert.AreEqual(1, group.Poses().Count, "it has a place all the same");
        // It arrives on another map like a drawn companion.
        SessionMapId home = new(1), cave = new(2);
        var cell = new CellCoord(checked((int)f.Speaker.WorldX + 2), checked((int)f.Speaker.WorldY));
        var arrive = AreaCompanionGroup.Arrive(template, home, cave, cell, NeighborDirection.YPlus);
        var list = session.QueryTransferMoveList(new() { FollowersOf = _ => [] });
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(cave, cell, NeighborDirection.XPlus), arrive, list).Disposition);
        Assert.AreEqual(new AreaCompanionWhere(cave, (cell, NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, entity));
    }

    // ARC-WORLD-2522 (tail of #2039, ledger TT20, FM1): a FREE NPC (no party record, no leader) that a script's teleport sent to another map by the record edits alone is a visitor of the
    // destination: the destination's visitor list names it with its home and stored cell, its body is the home map's template (the led-NPC build), the group stands it on the arrival cell as a free
    // companion with a place and a drawn body, and the take of the open's teleported mark finds it. Nothing of this is a mode of the NPC: the same group serves it. What the AI host then does with it
    // (its first forced pass sends a leaderless NPC whose teleport map is another map back there, FM10) is the host's rule, shown by the follower-home smoke.
    [TestMethod]
    public void A_free_npc_a_script_teleported_to_another_map_stands_on_the_destination_as_a_visitor_the_group_runs()
    {
        var f = Load();
        var row = f.Speaker.Row with { Type = 16, Scope = AreaScope.Core };
        var entity = AreaConversationState.EntityId(row);
        var facts = new Func<AreaSpeaker, AreaCompanionFacts?>(_ => AreaCompanionRoster.Virgil with { ScriptId = 0 });
        var template = AreaCompanionTemplate.ForLedMapNpcs([row], f.Area.Visuals, new HashSet<string> { entity }, AreaScenePlan.Create(f.Area), AreaChart.Exterior, new(1), facts).Single();
        SessionMapId home = new(1), dest = new(2);
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        var stored = At(0); var arrival = At(2);
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(CompanionStanding.Free, session.QueryCompanion(entity).Standing, "no party record: a free NPC");
        Assert.IsNull(session.QueryLeader(entity));

        // Before the script runs it stands on its home map and is not a visitor anywhere.
        Assert.AreEqual(0, AreaVisitors.Here(session, dest, [], null).Count);

        // The script's teleport (PR #2530): the record edits of a free NPC, no move list, no hero placement.
        var arrive = AreaCompanionGroup.Arrive(entity, home, stored, home, dest, arrival, NeighborDirection.YPlus);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, arrive).Disposition);
        Assert.AreEqual(new AreaCompanionWhere(dest, (arrival, NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, entity));
        Assert.AreEqual(home.RuntimeMap, EntityHomes.HomeOf(session, entity), "its away change names its home");
        Assert.AreEqual(stored, AreaCompanionPlacement.HomeCell(session, home, entity), "its home map keeps the stored cell");
        Assert.AreEqual(1, session.QueryTeleportedMarks(dest).Count(m => m.Entity == entity), "the arrival left the original's teleported mark for the open to notify");

        // The destination names it as a visitor, with the cell it stands on inside the loaded chart.
        var visitor = AreaVisitors.Here(session, dest, [], null).Single();
        Assert.AreEqual(new AreaVisitor(entity, home.RuntimeMap, stored), visitor);
        Assert.AreEqual(1, AreaVisitors.Here(session, dest, [], world => world == arrival).Count);
        Assert.AreEqual(0, AreaVisitors.Here(session, dest, [], world => world == stored).Count, "a cell outside the shown window is not here");
        Assert.AreEqual(0, AreaVisitors.Here(session, home, [], null).Count, "its home map no longer has it standing there");

        // The destination's group stands it on the arrival cell, drawn and free; the home map's group holds it away.
        var group = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, dest, SimulationTime.At(0));
        Assert.AreEqual(1, group.Companions.Count, "the destination's group holds the visitor");
        Assert.AreEqual(CompanionStanding.Free, group.Companions[0].Standing, "free, run by the AI host as any leaderless NPC");
        Assert.AreEqual(1, group.Poses().Count);
        Assert.IsTrue(group.Commands().Count > 0, "it draws its body");
        Assert.AreEqual(0, group.Skipped.Count, "its arrival cell is admitted: " + string.Join(";", group.Skipped));
        var homeGroup = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, home, SimulationTime.At(0));
        Assert.AreEqual(0, homeGroup.Companions.Count);
        Assert.IsTrue(homeGroup.Absent.Contains(template.Key), "a body template of the home map would not stand in the world (a dialog-less NPC's row is hidden by AreaObjectTargets.Gone, AreaObjectTargetsTests)");
        Assert.IsNull(session.QueryTeleportMap(entity), "the record edits write no teleport map: FM6 writes the open map at the ping's own payload (GameSessionOwner.WithTeleportMaps), so the destination's AI pass sees a teleport map elsewhere (FM10)");

        // The open's take of the mark (the route to the arrival cell's tile script) finds it on the arrival cell and removes it.
        var (taken, objects) = session.TakeTeleportedMarks(session.Version, dest);
        Assert.AreEqual(GameSessionDisposition.Changed, taken.Disposition);
        Assert.AreEqual(new SessionTeleportedObject(entity, arrival, NeighborDirection.YPlus), objects.Single());
        Assert.AreEqual(0, session.QueryTeleportedMarks(dest).Count);
        Assert.AreEqual(dest, AreaCompanionPlacement.Where(session, home, entity).Map, "the take leaves the placement");
    }

    // ARC-WORLD-2161 (tail of #2132; 0x4D3760 carries the whole follower tree as objects): a follower of a companion that the shown group holds no body for (its body is not drawn, its follow facts do not
    // read) is still in the move list and arrives on the destination by the session's placement edits alone, with its leader link kept and its home recorded, so it is a visitor there.
    [TestMethod]
    public void A_follower_the_group_holds_no_body_for_travels_by_its_placement_edits()
    {
        var f = Load();
        const string Leader = "oid:companion-leader", Led = "oid:led-without-body", Ghost = "oid:led-ghost";
        SessionMapId home = new(1), cave = new(2);
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        var stored = At(7);
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Leader).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, Led, Leader).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, Ghost, Leader).Disposition);
        var unresolved = new List<string>();
        var bodyless = AreaLedMapNpcs.Bodyless(session, home, AreaLedMapNpcs.HeroTree(session), e => e == Leader, e => e == Led ? stored : null, _ => NeighborDirection.YPlus, unresolved);
        Assert.AreEqual(new AreaBodylessFollower(Led, home, stored, NeighborDirection.YPlus), bodyless.Single(), "the one with a stored cell on the shown map");
        CollectionAssert.AreEqual(new[] { Ghost }, unresolved, "one the map lists no row for stays behind and is named");
        Assert.AreEqual(0, AreaLedMapNpcs.Bodyless(session, home, [Leader, Led], e => true, _ => stored, _ => null).Count, "a follower the group holds is carried by its own edits");

        // ARC-RENDER-5735: a placement recorded for it here (the group held it before) comes before what the AI host or an older place says.
        using (var recorded = ConversationSessionFixture.Create())
        {
            Assert.AreEqual(GameSessionDisposition.Changed, recorded.ApplyChanges(recorded.Version, null, AreaCompanionPlacement.Edits(Led, home, stored, home, At(8), NeighborDirection.YMinus)).Disposition);
            Assert.AreEqual(NeighborDirection.YMinus, AreaLedMapNpcs.Bodyless(recorded, home, [Led], _ => false, _ => stored, _ => NeighborDirection.XMinus).Single().Facing);
        }

        // The move list names it before its leader, as the original's walk does.
        var list = session.QueryTransferMoveList(new() { FollowersOf = leader => session.QueryFollowers(leader).Where(follower => follower != Ghost).ToArray() });
        CollectionAssert.AreEqual(new[] { Led, Leader }, list.Travelling.ToArray());
        var arrive = AreaCompanionGroup.Arrive(bodyless[0], home, cave, At(2));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(cave, At(2), NeighborDirection.XPlus), arrive, list).Disposition);
        Assert.AreEqual(new AreaCompanionWhere(cave, (At(2), NeighborDirection.YPlus), null), AreaCompanionPlacement.Where(session, home, Led), "it stands on the destination");
        Assert.AreEqual(stored, AreaCompanionPlacement.HomeCell(session, home, Led), "its home map keeps the stored cell");
        Assert.AreEqual(home.RuntimeMap, EntityHomes.HomeOf(session, Led), "its away change names its home");
        Assert.AreEqual(Leader, session.QueryLeader(Led), "its leader link is kept");
        Assert.AreEqual(home.RuntimeMap, session.QueryTeleportMap(Led), "the move prepared it as any traveller (FM6)");
        CollectionAssert.AreEqual(new[] { Led }, AreaVisitors.Here(session, cave, [], null).Select(v => v.Entity).ToArray(), "it is a visitor of the destination");

        // On the destination it resolves by its away change, and a return goes home and clears the record.
        var back = AreaLedMapNpcs.Bodyless(session, cave, [Led], _ => false, _ => null, _ => null).Single();
        Assert.AreEqual(new AreaBodylessFollower(Led, home, stored, NeighborDirection.YPlus), back, "a visitor keeps its recorded facing");
        Assert.AreEqual(0, AreaLedMapNpcs.Bodyless(session, home, [Led], _ => false, _ => stored, _ => null).Count, "seen from its home map while away it has no placement to carry from there");
        Assert.AreEqual(0, AreaLedMapNpcs.Bodyless(session, new(3), [Led], _ => false, _ => null, _ => null).Count, "a visitor standing on another map is not carried from a third one");
        var returning = AreaCompanionGroup.Arrive(back, cave, home, stored);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, returning).Disposition);
        Assert.IsNull(EntityHomes.HomeOf(session, Led), "home again");
        Assert.IsNull(session.QueryMapChange(cave, AreaCompanionPlacement.Key(Led)), "the cave forgets it");
        Assert.AreEqual((stored, NeighborDirection.YPlus), AreaCompanionPlacement.Where(session, home, Led).Placement!.Value, "home again it still faces as it did");
    }

    // ARC-WORLD-2132: the group drives a map NPC that a companion leads toward that leader's cell (the follow goal walks to any leader), not toward the hero, and holds one that waits under its leader.
    [TestMethod]
    public void A_map_npc_led_by_a_companion_follows_its_leader_in_the_group()
    {
        var f = Load();
        var leaderTemplate = Templates(f).Single();
        // A second body: the leader's own command and visual under a row of another key standing six cells east (a created critter's template, which the group drives like any other).
        var key2 = f.Scenery with { ObjectIdSha256 = "second" };
        var ledRow = f.Speaker.Row with { Key = key2, WorldX = f.Speaker.WorldX + 6 };
        var command = leaderTemplate.Commands[0] with { Identity = key2 };
        var ledTemplate = AreaCompanionTemplate.ForCreated(8, ledRow, _ => AreaCompanionRoster.Virgil with { ScriptId = 0 }, new(1), AreaChart.Exterior, command, leaderTemplate.Visuals.Values.Single())!;
        var led = ledTemplate.Entity;
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, leaderTemplate.Entity).Disposition);
        var joined = session.ForceJoinLeader(session.Version, led, leaderTemplate.Entity);
        Assert.AreEqual(GameSessionDisposition.Changed, joined.Disposition, joined.Failure.ToString());
        var group = AreaCompanionGroup.Create([leaderTemplate, ledTemplate], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var follower = group.Companions.Single(c => c.Entity == led);
        var leader = group.Companions.Single(c => c.Entity == leaderTemplate.Entity);
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), Step) { Occupancy = group.OccupancyForPc };
        var frontier = SimulationTime.At(1, 4);
        pc.Advance(frontier, []);
        var apart = FollowDistanceRules.Distance(follower.Grid.State.CommittedCell, leader.Grid.State.CommittedCell);
        group.Drive(session, pc.State, frontier);
        Assert.IsTrue(apart > 2, $"the fixture rows stand apart ({apart})");
        Assert.AreNotEqual(FollowAction.Hold, follower.LastUpdate.Action, "the led NPC goes after its NPC leader");
        Assert.AreEqual(0, group.Loyalty(session, pc.State, frontier, c => c == follower ? throw new AssertFailedException("a led NPC has no loyalty step") : null).Count);
        Assert.IsTrue(follower.NextAiTick is { } next && next.Value.CompareTo(frontier.Value) > 0, "it has AI passes, at which it starts under Original");
    }

    [TestMethod]
    public void A_created_critters_template_moves_whole_with_the_pc_and_writes_no_away_map()
    {
        // ARC-MAGIC-050 (FM1, FM3, FM12): a critter the session created has no home map data; the session moves the object itself, so the placement is on the destination and nothing names a home.
        var f = Load();
        var plain = Templates(f).Single();
        SessionMapId first = new(1), second = new(2);
        var number = 7;
        var row = f.Speaker.Row;
        var template = AreaCompanionTemplate.ForCreated(number, row, speaker => AreaCompanionRoster.Virgil with { ScriptId = 0 }, first, AreaChart.Exterior, plain.Commands[0], plain.Visuals.Values.Single());
        Assert.IsNotNull(template);
        Assert.IsTrue(template.Created);
        Assert.AreEqual(AreaCompanionTemplate.CreatedIndexBase + number, template.Speaker.Index);
        Assert.AreEqual(0, template.Speaker.ScriptId, "a created critter has no dialog script");
        Assert.IsNull(AreaCompanionTemplate.ForCreated(number, row, _ => null, first, AreaChart.Exterior, plain.Commands[0], plain.Visuals.Values.Single()), "no follow facts, no template");
        Assert.Throws<ArgumentException>(() => AreaCompanionTemplate.ForCreated(number, row with { Key = row.Key with { ObjectIdSha256 = "other" } }, _ => AreaCompanionRoster.Virgil, first,
            AreaChart.Exterior, plain.Commands[0], plain.Visuals.Values.Single()), "the body must be the row's own");
        using var session = ConversationSessionFixture.Create();
        var entity = template.Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        CellCoord At(int x) => new(checked((int)f.Speaker.WorldX + x), checked((int)f.Speaker.WorldY));
        CollectionAssert.AreEquivalent(new[] { AreaCompanionPlacement.Key(entity), SessionNpcPlacement.Key(entity) },
            AreaCompanionPlacement.Edits(template, first, At(1), NeighborDirection.YPlus).Select(edit => edit.Key).ToArray(), "its place, and no stored home cell either");
        var arrive = AreaCompanionGroup.Arrive(template, first, second, At(2), NeighborDirection.YPlus);
        Assert.IsTrue(arrive.All(edit => edit.Key != AreaCompanionPlacement.MapKey(entity)), "no away change names a home map");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, new ActorPlacement(second, At(2), NeighborDirection.XPlus), arrive, session.QueryTransferMoveList(new())).Disposition);
        // (The session's own move of the created record is held by CreatedCritterCarryTests; this entity is an ordinary speaker id.)
        // The destination's template (the session holds the critter on that map now) stands it on the recorded cell.
        var there = AreaCompanionTemplate.ForCreated(number, row, speaker => AreaCompanionRoster.Virgil with { ScriptId = 0 }, second, AreaChart.Exterior, plain.Commands[0], plain.Visuals.Values.Single())!;
        var group = AreaCompanionGroup.Create([there], f.Steps, AreaChart.Exterior, session, second, SimulationTime.At(0));
        var companion = group.Companions.Single();
        Assert.AreEqual(At(2), new CellCoord(checked((int)AreaChart.Exterior.ToWorld(companion.Grid.State.CommittedCell).X), checked((int)AreaChart.Exterior.ToWorld(companion.Grid.State.CommittedCell).Y)));
        Assert.AreEqual(0, group.Absent.Count);
        // (The map it left builds no template of it: the viewer lists the created critters of the shown map, and the session holds this one on the destination.)
    }

    // A created follower's row cell is where the session put it (its arrival), not a place of map data: the tile is asked there at once.
    [TestMethod]
    public void A_created_companion_wades_at_once_on_its_row_cell_and_a_map_one_from_its_first_step()
    {
        var f = Load();
        var plain = Templates(f).Single();
        var made = AreaCompanionTemplate.ForCreated(7, f.Speaker.Row, _ => AreaCompanionRoster.Virgil with { ScriptId = 0 }, new(1), AreaChart.Exterior, plain.Commands[0], plain.Visuals.Values.Single())!;
        foreach (var template in new[] { made, plain })
        {
            using var session = ConversationSessionFixture.Create();
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            var group = AreaCompanionGroup.Create([template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
            var it = AreaWading.Of(session, 1, null, group, null, 0).Single();
            Assert.AreEqual(new CellCoord(checked((int)f.Speaker.WorldX), checked((int)f.Speaker.WorldY)), it.Cell);
            Assert.AreEqual(template.Created, new AreaWading().Follow(session, 1, [it], _ => 0, cell => cell == it.Cell), $"created={template.Created}");
            Assert.AreEqual(template.Created, AreaOverlayPartRules.Wades(AreaObjectFlags.Of(session, template.Entity, 0)));
        }
    }
}
