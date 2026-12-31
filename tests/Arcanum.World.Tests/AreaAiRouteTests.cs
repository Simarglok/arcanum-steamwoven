using Arcanum.Simulation.Goals;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-117 (MIG9 S4b): the AI host's fold steps over invented rows, no original data: a human NPC (0) at world cell (10, 20) on a 32 × 32 open map
/// whose rows carry the route fields (waypoint list and index, day and night standpoints, NPC flags, teleport map). The host's waypoint and
/// standpoint steps (<see cref="AreaAiHost.RunWaypoints"/>, <see cref="AreaAiHost.RunStandpoints"/>) put the NPC on its waypoint or standpoint, store
/// the waypoint index for the host's life and record the place in the session, so a rebuilt host stands the NPC there again.
/// </summary>
[TestClass]
public sealed class AreaAiRouteTests
{
    internal const int Map = 1;
    internal static readonly CellCoord HeroCell = new(14, 20), NpcCell = new(10, 20);
    internal const uint Day = NpcRouteFlags.WaypointsDay, Night = NpcRouteFlags.WaypointsNight;

    internal static AreaObjectKey Key(int index) => new(new string('a', 64), Map, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    internal static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    internal static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);
    private static long At(int x, int y) => ((long)y << 32) | (uint)x;

    private static AreaFieldValue Waypoints(params (int X, int Y)[] points) =>
        new(76, points.Length == 0 ? AreaPresence.Empty : AreaPresence.Array, AreaValueOrigin.Instance, null,
            [.. points.Select((p, key) => new AreaSparseElement(key, [p.X, p.Y]))], null);

    // The human NPC of the throw tests' fixture plus the route fields (slots 61, 69, 76..79).
    internal static AreaObjectRecord Npc(uint flags, (int X, int Y)[] waypoints, int index, (int X, int Y) day, (int X, int Y) night, int teleportMap = 0) =>
        new(Key(0), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, NpcCell.X, NpcCell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(61, teleportMap), Field(63, 0), Field(69, flags), Field(71, 0), Field(74, 10), Field(75, 10), Waypoints(waypoints), Field(77, index),
            Field(78, At(day.X, day.Y)), Field(79, At(night.X, night.Y)), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0), Array(92),
        ], true, true, true);

    internal sealed record Scene(GameSessionOwner Session, AreaAiHost Host, AreaEventWorld Events, Func<AreaAiHost> Rebuild, string Npc, Walks Walks)
    {
        /// <summary>ARC-INPUT-1946: the combat host the scene's NPC builds its life from (a test kills it through <see cref="GameSessionOwner.Kill"/>).</summary>
        public AreaCombatHost? Combat { get; init; }

        /// <summary>ARC-AI-4617: the scene's step snapshot (a test plans over it outside the host).</summary>
        public AreaStepSnapshot? Steps { get; init; }
    }

    /// <summary>ARC-DEV-116: the companion's own walk as the host sees it (a jump moves it at once).</summary>
    internal sealed class Walks(AreaAiNpc companion) : IAreaAiFollowers
    {
        public readonly Dictionary<string, CellCoord> Cells = new() { [companion.Entity] = companion.Origin };
        public IReadOnlyList<AreaAiNpc> Npcs { get; } = [companion];
        public bool LastPassed, Refuses;
        public bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false) { if (Refuses) return false; Cells[entity] = next; LastPassed = passesCritters; return true; }
        public void Face(string entity, CellCoord toward) { }
        public bool Jump(string entity, CellCoord cell) { Cells[entity] = cell; return true; }
        public ((int X, int Y) Offset, NeighborDirection Facing)? Stood;
        public ((int X, int Y) Offset, NeighborDirection Facing)? Stance(string entity) => Stood;
        public readonly List<(string Entity, (int X, int Y) Offset)> LeftOffCentre = [];
        public void LeaveOffCentre(string entity, (int X, int Y) offset) => LeftOffCentre.Add((entity, offset));
    }

    // ARC-DEV-116: with companion the NPC is a companion of the shown map (a free one unless led), run as the host runs followers.
    internal static Scene Open(AreaObjectRecord row, Func<CellCoord?>? hero = null, RuleMode rules = RuleMode.Steamwoven, bool companion = false, bool led = false,
        Func<int, bool>? mapListed = null, IAreaHeroPush? heroPush = null, AreaAiBeds? beds = null, Func<string, string?, bool>? takingDamage = null,
        Func<AreaTraps?>? traps = null, Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? sheet = null, bool corridor = false, int size = 32,
        Func<CellCoord, bool>? wall = null, Func<IReadOnlySet<AreaObjectKey>>? removed = null, Func<IReadOnlyList<(string Entity, AreaObjectKey Key, CellCoord Cell)>>? others = null,
        Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>? objects = null, Func<IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>?>? passages = null,
        Dictionary<AreaStepCell, AreaStepWallEdge[]>? walls = null, Func<GameSessionOwner, AreaAiScene, AreaAiScene>? adjust = null, AreaObjectRecord? second = null, SessionExperienceRules? experience = null, IReadOnlyList<SessionHeroKitItem>? heroKit = null, Func<string, SessionCombatantFacts?>? facts = null)
    {
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var heroDefinition = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, heroKit ?? []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(Map), HeroCell, NeighborDirection.XPlus), Hero: heroDefinition, Rules: rules, Experience: experience));
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        // ARC-SCRIPT-4281: a second NPC (a follower of the first) holds its inventory row and record too.
        var map = new AreaInventoryMap(Map, new([new(Entity(0), SessionHolderKind.Npc, false, false, [], []), .. second is null ? [] : new[] { new SessionSeedHolder(Entity(1), SessionHolderKind.Npc, false, false, [], []) }], []),
            new Dictionary<string, AreaObjectRecord>(second is null ? [] : [new(Entity(1), second)]) { [Entity(0)] = row });
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        if (companion)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Entity(0)).Disposition);
            if (!led) Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, Entity(0), new PartyLeave(Force: true)).Disposition);
        }
        var combat = new AreaCombatHost(inventory, session: () => session);
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        // A corridor: only the NPC's row is open, so no route leaves it.
        for (var x = 0; x < size; x++) for (var y = 0; y < size; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, corridor && y != NpcCell.Y || wall?.Invoke(new(x, y)) == true ? CardinalTraversalDisposition.Blocked : CardinalTraversalDisposition.Open,
                AreaStepTerrainSource.TileName, "TEST");
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            objects ?? new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), walls ?? new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
        var walks = new Walks(new(Entity(0), row, NpcCell));
        var empty = AreaAiEmptyScene.On(Map, new AreaChart(0, 0, new(0, 0), "TEST"), steps, companion ? [] : [new(Entity(0), row, NpcCell)], combat, hero ?? (() => HeroCell));
        var scene = empty with
        {
            MapListed = mapListed ?? empty.MapListed, HeroPush = heroPush, Beds = beds, TakingDamage = takingDamage ?? empty.TakingDamage,
            Traps = traps ?? empty.Traps,
            Shared = empty.Shared with
            {
                NpcSheet = sheet ?? empty.Shared.NpcSheet,
                Companions = companion ? () => [(Entity(0), Key(0), walks.Cells[Entity(0)])] : others ?? empty.Shared.Companions,
                Removed = removed ?? empty.Shared.Removed, IsRemoved = removed is null ? empty.Shared.IsRemoved : key => removed().Contains(key),
                PassagesOf = passages is null ? empty.Shared.PassagesOf : _ => passages(), Followers = companion ? walks : null,
            },
        };
        if (adjust is not null) scene = adjust(session, scene);
        AreaAiHost? host = null;
        var events = new AreaEventWorld(() => combat, () => null, ai: () => host);
        AreaAiHost Build() => new(session, scene, events, new AreaCombatWorld(Map, () => [], facts ?? (_ => null)));
        host = Build();
        return new(session, host, events, Build, Entity(0), walks) { Combat = combat, Steps = steps };
    }

    // ARC-INPUT-1946 (0x4445A0): the AI host stands the body of a dead NPC on the hero's own cell (a live one and a far cell are refused), records the place, and a host built again keeps the body there.
    [TestMethod]
    public void The_hero_pulls_a_dead_npcs_body_onto_its_own_cell_and_a_rebuilt_host_keeps_it_there()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)));
        Assert.IsFalse(scene.Host.PlaceBody(scene.Npc, HeroCell), "a living NPC is not pulled");
        var target = scene.Combat!.Build(scene.Session, scene.Npc).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Kill(scene.Session.Version, target).Disposition);
        Assert.IsFalse(scene.Host.PlaceBody(scene.Npc, new(99, 99)), "a cell the map does not hold is refused");
        Assert.IsFalse(scene.Host.PlaceBody(Entity(7), HeroCell), "an id the host does not hold");
        Assert.AreEqual(HeroImmediateResult.TooFar, AreaHeroPull.PullBody(scene.Host, scene.Npc, HeroCell), "four tiles away");
        Assert.AreEqual(NpcCell, Cell(scene));
        var near = new CellCoord(13, 21);
        Assert.IsTrue(scene.Host.PlaceBody(scene.Npc, near), "the body of the dead NPC may lie anywhere the map holds");
        scene.Host.DrainNotices();
        Assert.AreEqual(HeroImmediateResult.Moved, AreaHeroPull.PullBody(scene.Host, scene.Npc, HeroCell));
        Assert.AreEqual(HeroCell, Cell(scene), "the hero's own cell holds the body");
        Assert.AreEqual(HeroCell, scene.Session.QueryNpcPlace(scene.Npc)!.Value.World, "the place is the session's");
        Assert.IsTrue(scene.Host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Entered && n.Npc == scene.Npc && n.Cell == HeroCell && n.Body), "the move notification tells the hero tile's script for the dead body (0x444270, type 16, ARC-INPUT-2563)");
        Assert.AreEqual(HeroCell, scene.Rebuild().Tile(scene.Npc), "a host built again restores the body on the hero's cell");
        Assert.AreEqual(HeroImmediateResult.None, AreaHeroPull.PullBody(null, scene.Npc, HeroCell), "no AI host, no body");
    }

    // Ledger R5882-4: a stoned NPC's step is asked for the critter on it first in Original (which draws the wait), for the hold first in Steamwoven; an open step is refused by the hold in both.
    [TestMethod]
    [DataRow(RuleMode.Original, AiStepBlock.Occupied)]
    [DataRow(RuleMode.Steamwoven, AiStepBlock.Held)]
    public void A_held_walkers_step_meets_the_critter_before_the_hold_in_Original(RuleMode rules, AiStepBlock occupied)
    {
        var next = new CellCoord(NpcCell.X + 1, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => next, rules: rules);
        using var session = scene.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, scene.Npc, SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag, true).Disposition);
        Assert.AreEqual(occupied, scene.Host.StepBlocked(scene.Npc, next, false, lastOfPath: true));
        Assert.AreEqual(AiStepBlock.Held, scene.Host.StepBlocked(scene.Npc, new(NpcCell.X, NpcCell.Y + 1), false, lastOfPath: true), "an open step");
        var walled = Open(Npc(0, [], 0, (1, 1), (1, 1)), rules: rules, wall: cell => cell == next);
        using var other = walled.Session;
        Assert.AreEqual(AiStepBlock.CannotStart, walled.Host.StepBlocked(walled.Npc, next, false, lastOfPath: true), "a closed step of a free walker");
        Assert.AreEqual(GameSessionDisposition.Changed, other.WriteObjectFlag(other.Version, walled.Npc, SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag, true).Disposition);
        Assert.AreEqual(AiStepBlock.Held, walled.Host.StepBlocked(walled.Npc, next, false, lastOfPath: true), "the hold, not the terrain, refuses a held walker");
    }

    // ARC-AI-3908 (EX20, LR12): a living critter (the hero) on the next tile of an NPC's walk. Original refuses it only on the stored path's last step (or in a flight);
    // Steamwoven refuses it on any step.
    [TestMethod]
    [DataRow(RuleMode.Original, AiStepBlock.Clear, true)]
    [DataRow(RuleMode.Steamwoven, AiStepBlock.Occupied, false)]
    public void A_living_critter_on_a_middle_step_of_a_walk_follows_the_rule_mode(RuleMode rules, AiStepBlock middle, bool passes)
    {
        var next = new CellCoord(NpcCell.X + 1, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => next, rules: rules);
        Assert.AreEqual(middle, scene.Host.StepBlocked(scene.Npc, next, false, lastOfPath: false), "a middle step");
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, next, false, lastOfPath: true), "the last step");
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, next, true, lastOfPath: false), "a flight tests every step");
        var companion = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => next, rules: rules, companion: true);
        companion.Host.BeginStep(companion.Npc, next, false);
        Assert.IsFalse(companion.Walks.LastPassed, "an ordinary step of a companion's walk");
        companion.Host.BeginCritterUntestedStep(companion.Npc, next, false);
        Assert.AreEqual(passes, companion.Walks.LastPassed, "a middle step of a companion's walk");
    }

    // ARC-SCRIPT-4144 (Steamwoven): a living critter (the hero) in a corridor leaves an NPC's walk no way around, so the walk is planned and stepped past it, as the original's; the last step and a flight still refuse it,
    // and a walk with a way around goes around as before.
    [TestMethod]
    public void A_walk_with_no_way_around_the_hero_is_planned_and_stepped_past_it_in_Steamwoven()
    {
        CellCoord inTheWay = new(NpcCell.X + 1, NpcCell.Y), goal = new(NpcCell.X + 4, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay, corridor: true);
        var path = scene.Host.PlanPath(scene.Npc, new(AiPathKind.ToTile, null, goal, 0, false, false));
        Assert.IsNotNull(path, "no way around: the plan passes the hero");
        CollectionAssert.Contains(path.Steps.ToArray(), inTheWay);
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, inTheWay, false, lastOfPath: false), "no walk holds a path across the step");
        var started = scene.Session.StartGoal(new(scene.Npc, GoalStarters.NoInterrupt, new GoalFrame(GoalType.MoveToTile, tile: goal) { Path = path.Steps }), new OpenGate());
        Assert.IsTrue(started.Started, $"{started.Failure} {started.Outcome}");
        Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, inTheWay, false, lastOfPath: false), "a middle step of the stranded walk passes");
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, inTheWay, false, lastOfPath: true), "the walk does not end on the hero");
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, inTheWay, true, lastOfPath: false), "a flight tests every step");
        var open = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay);
        var around = open.Host.PlanPath(open.Npc, new(AiPathKind.ToTile, null, goal, 0, false, false));
        Assert.IsNotNull(around);
        CollectionAssert.DoesNotContain(around.Steps.ToArray(), inTheWay, "with a way around the plan goes around");
        var follower = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay, companion: true, corridor: true);
        Assert.IsNull(follower.Host.PlanPath(follower.Npc, new(AiPathKind.ToTile, null, goal, 0, false, false)), "a follower never falls back");
        var original = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay, rules: RuleMode.Original, corridor: true);
        CollectionAssert.Contains(original.Host.PlanPath(original.Npc, new(AiPathKind.ToTile, null, goal, 0, false, false))!.Steps.ToArray(), inTheWay, "Original plans past it with or without a way around");
    }

    // ARC-SCRIPT-4159 (owner decision 2026-12-05): a walk a script commands plans and steps as the original in both rule modes: past the living hero with or without a way around it.
    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_script_walk_passes_the_hero_in_both_rule_modes(RuleMode rules, bool corridor)
    {
        CellCoord inTheWay = new(NpcCell.X + 2, NpcCell.Y), goal = new(NpcCell.X + 5, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay, rules: rules, corridor: corridor);
        Assert.AreEqual("started", scene.Host.ScriptWalk(scene.Npc, goal, run: false));
        Walk(scene, () => scene.Host.RunOf(scene.Npc)?.Frames.Length > 1);
        var planned = scene.Host.RunOf(scene.Npc)!.Top.Path;
        CollectionAssert.Contains(planned.ToArray(), inTheWay, "the plan passes the hero, a way around or not");
        Walk(scene, () => scene.Host.RunOf(scene.Npc) is null);
        Assert.AreEqual(goal, Cell(scene), scene.Host.TraceOf(scene.Npc)?.Step);
    }

    // ARC-COMBAT-5395 (0x430FC0): 16 run steps are two full segments of 8, so a plain runner in its own combat mode loses 2 fatigue; the critter flags change the period (20 is never reached, 1 is every step).
    [TestMethod]
    [DataRow(false, true, 0, 0, 2)]
    [DataRow(true, true, 0, 0, 2)]
    [DataRow(false, false, 0, 0, 0)]
    [DataRow(false, true, int.MinValue, 0, 0)]
    [DataRow(false, true, 0, 8, 16)]
    [DataRow(false, true, int.MinValue, 8, 2)]
    public void A_runner_in_combat_mode_loses_fatigue_at_the_period_of_its_critter_flags(bool companion, bool combat, int flags, int flags2, int lost)
    {
        var goal = new CellCoord(NpcCell.X, NpcCell.Y - 16);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: companion, led: companion);
        if (flags != 0) scene.Session.WriteObjectFlag(scene.Session.Version, scene.Npc, SessionObjectFlagField.Critter, flags, true);
        if (flags2 != 0) scene.Session.WriteObjectFlag(scene.Session.Version, scene.Npc, SessionObjectFlagField.Critter2, flags2, true);
        if (combat) Assert.IsNotNull(scene.Host.EnterCombatMode(scene.Npc));
        StartRun(scene, goal);
        Walk(scene, () => !scene.Session.QueryGoals().RunsOf(scene.Npc).Any(run => run.Bottom.Goal == GoalType.RunToTile)); // combat mode holds a fidget run beside it
        Assert.AreEqual(goal, companion ? scene.Walks.Cells[scene.Npc] : Cell(scene), scene.Host.TraceOf(scene.Npc)?.Step);
        Assert.AreEqual(lost, scene.Session.QueryLifeRecord(scene.Npc)?.State.FatigueDamage ?? 0);
        Assert.AreEqual(lost > 0 ? 1 : 0, scene.Session.QueryEvents().Count(e => e.Kind == SessionEventKinds.NpcFatigue), "the recovery is scheduled");
    }

    // ARC-COMBAT-5395 (0x45D5A0): the charge that takes the last fatigue knocks the runner out where it stands: the walk ends, the fall starts.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_runner_whose_last_fatigue_goes_falls_and_walks_no_further(bool companion)
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: companion, led: companion);
        Assert.IsNotNull(scene.Host.EnterCombatMode(scene.Npc));
        var target = scene.Combat!.Build(scene.Session, scene.Npc).Combat!.Target;
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ApplyDamage(scene.Session.Version, target,
            new LifeDamage { Fatigue = scene.Session.QueryLife(target).View!.Status.Fatigue - 1 }).Disposition);
        StartRun(scene, new CellCoord(NpcCell.X, NpcCell.Y - 16));
        Walk(scene, () => scene.Session.QueryLife(target).View!.Status.IsUnconscious);
        Assert.IsTrue(scene.Host.RunOf(scene.Npc)?.Bottom.Goal == GoalType.KnockDown, scene.Host.RunOf(scene.Npc)?.Bottom.Goal.ToString());
        for (var i = 0; i < 40; i++) scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual(new CellCoord(NpcCell.X, NpcCell.Y - 5), companion ? scene.Walks.Cells[scene.Npc] : Cell(scene), "it lies on the tile of its fifth step");
    }

    private static void StartRun(Scene scene, CellCoord goal)
    {
        var started = scene.Session.StartGoal(new(scene.Npc, GoalStarters.NoInterrupt, new GoalFrame(GoalType.RunToTile, tile: goal)), new OpenGate());
        Assert.IsTrue(started.Started, $"{started.Failure} {started.Outcome}");
        scene.Session.TurnOnRunFlags(started.Handle!.Value, GoalRunFlags.Running);
    }

    // ARC-RENDER-5144 (ledger WO1 to WO4): the goal machine's own walk carries the map data's pixel offset over its straight steps, and its end drops it; a load gives the walked NPC back on the tile's centre.
    [TestMethod]
    public void A_walk_carries_the_map_offset_of_the_npc_to_its_end()
    {
        var npc = Npc(0, [], 0, (1, 1), (1, 1));
        npc = npc with { EffectiveFields = [.. npc.EffectiveFields, Field(2, 8), Field(3, -5)] };
        var goal = new CellCoord(NpcCell.X, NpcCell.Y + 4);
        var scene = Open(npc);
        Assert.AreEqual((8, -5), scene.Host.ShooterOffset(scene.Npc), "before any walk");
        Assert.AreEqual("started", scene.Host.ScriptWalk(scene.Npc, goal, run: false));
        var carried = new HashSet<CellCoord>();
        Walk(scene, () =>
        {
            if (scene.Host.Movers.Of(scene.Npc) is { Rest: (18, 0) } mover && mover.Cell != NpcCell) carried.Add(mover.Cell);
            return scene.Host.RunOf(scene.Npc) is null;
        });
        scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual(goal, Cell(scene), scene.Host.TraceOf(scene.Npc)?.Step);
        Assert.AreEqual(4, carried.Count, "every step of the straight walk kept what the first left: past the centre by both axes (WO8)");
        Assert.AreEqual((0, 0), scene.Host.Movers.Of(scene.Npc)!.Rest);
        Assert.AreEqual((0, 0), scene.Host.ShooterOffset(scene.Npc), "its lines start at the tile's centre");
        Assert.AreEqual((0, 0), scene.Rebuild().Movers.Of(scene.Npc)!.Rest, "a host built again");
    }

    private static AreaObjectRecord OffsetNpc(int x, int y, uint art = 0x60000000)
    {
        var npc = Npc(0, [], 0, (1, 1), (1, 1));
        return npc with { EffectiveFields = [.. npc.EffectiveFields.Where(f => f.Slot != 0), Field(0, art), Field(2, x), Field(3, y)] };
    }

    // ARC-RENDER-5384 (ledger WO7): an action's end with no walk puts the NPC on its tile's centre, facing as the map has it; the offset is saved, so the NPC does not get it back on its own map cell.
    [TestMethod]
    [DataRow(GoalType.Animate)]
    [DataRow(GoalType.GetUp)]
    [DataRow(GoalType.AnimateStunned)]
    public void An_actions_end_drops_the_map_offset_and_a_save_keeps_it_dropped(GoalType goal)
    {
        // Art rotation 3 (down-right).
        var scene = Open(OffsetNpc(8, -5, 0x20000000 | 3 << 11));
        void End(GoalType ended, GoalEndKind kind) => scene.Host.RunEndNodes(new GoalRunEnd(new GoalRun(scene.Npc, default, new GoalFrame(ended)), kind, [ended], 0));
        End(GoalType.Talk, GoalEndKind.Interrupted);
        Assert.AreEqual((8, -5), scene.Host.ShooterOffset(scene.Npc), "a goal whose end node writes no offset");
        End(goal, GoalEndKind.Killed);
        Assert.AreEqual((8, -5), scene.Host.ShooterOffset(scene.Npc), "a killed run's end node does nothing");
        Assert.IsNull(scene.Session.QueryNpcOffset(scene.Npc));
        End(goal, GoalEndKind.Interrupted);
        Assert.AreEqual((0, 0), scene.Host.ShooterOffset(scene.Npc));
        Assert.AreEqual((NpcCell, NeighborDirection.YPlus), (Cell(scene), scene.Host.Movers.Of(scene.Npc)!.Facing), "it stands and faces as before");
        Assert.AreEqual((0, 0), scene.Session.QueryNpcOffset(scene.Npc));
        Assert.AreEqual((0, 0), scene.Rebuild().ShooterOffset(scene.Npc), "a host built again (a load)");
    }

    // ARC-RENDER-5384 (schema 113): a place without the field is read as before it: the map data's offset on the map data's cell, none on another.
    [TestMethod]
    public void A_place_without_an_offset_is_read_as_before_the_field()
    {
        var scene = Open(OffsetNpc(8, -5));
        var at = new SessionMapId(Map);
        Assert.AreEqual(GameSessionFailure.None, scene.Session.RecordNpcPlace(scene.Session.Version, at, scene.Npc, NpcCell, NeighborDirection.YPlus).Failure);
        Assert.AreEqual((8, -5), scene.Rebuild().ShooterOffset(scene.Npc));
        Assert.AreEqual(GameSessionFailure.None, scene.Session.RecordNpcPlace(scene.Session.Version, at, scene.Npc, new(NpcCell.X + 1, NpcCell.Y), NeighborDirection.YPlus).Failure);
        Assert.AreEqual((0, 0), scene.Rebuild().ShooterOffset(scene.Npc));
        // A pushed NPC keeps its offset off its map cell, and with the field a load gives it back.
        Assert.AreEqual(GameSessionFailure.None, scene.Session.RecordNpcPlace(scene.Session.Version, at, scene.Npc, new(NpcCell.X + 1, NpcCell.Y), NeighborDirection.YPlus, (8, -5)).Failure);
        Assert.AreEqual((8, -5), scene.Rebuild().ShooterOffset(scene.Npc));
    }

    // ARC-RENDER-5384: a start the table refuses never ran, so no end node writes the offset.
    [TestMethod]
    public void A_refused_start_leaves_the_offset()
    {
        var scene = Open(OffsetNpc(8, -5));
        Assert.IsTrue(scene.Session.StartGoal(new(scene.Npc, GoalStarters.NoInterrupt, new GoalFrame(GoalType.Dying)), new OpenGate()).Started);
        Assert.IsFalse(scene.Host.StartPleaseMove(scene.Npc, AiSchedulerRules.Pc));
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Perform, "not in the table");
        Assert.AreEqual((8, -5), scene.Host.ShooterOffset(scene.Npc));
    }

    // ARC-RENDER-5384 (ledger WO3): a host built again in the middle of a straight walk goes on carrying the offset, and the walk's turn or end drops it.
    [TestMethod]
    public void A_walk_loaded_half_way_drops_the_offset_at_its_end()
    {
        var scene = Open(OffsetNpc(8, -5));
        Assert.AreEqual("started", scene.Host.ScriptWalk(scene.Npc, new(NpcCell.X, NpcCell.Y + 4), run: false));
        Walk(scene, () => Cell(scene).Y == NpcCell.Y + 2);
        var rebuilt = scene.Rebuild().Movers.Of(scene.Npc)!;
        Assert.AreEqual(((18, 0), true), (rebuilt.Rest, rebuilt.Carrying));
    }

    // ARC-RENDER-5384 (ledger WO9): a push keeps the offset, its collision drops it.
    [TestMethod]
    public void A_blocked_push_puts_the_npc_on_its_tiles_centre()
    {
        var scene = Open(OffsetNpc(8, -5));
        var next = new CellCoord(NpcCell.X + 1, NpcCell.Y);
        Assert.IsTrue(scene.Host.PushSlide(scene.Npc, next, 35, 0));
        scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual((8, -5), scene.Host.ShooterOffset(scene.Npc));
        Assert.AreEqual((8, -5), scene.Rebuild().ShooterOffset(scene.Npc), "and after a load");
        scene.Host.PushBump(scene.Npc, 1);
        Assert.AreEqual((next, (0, 0)), (Cell(scene), scene.Host.ShooterOffset(scene.Npc)));
    }

    // ARC-RENDER-5384 (0x426560, ledger WO6): goals 4 and 68 off the tile's centre step along the facing first; goal 7 does not; a blocked first tile refuses the plan once, and the run's end centres the NPC.
    [TestMethod]
    public void The_run_to_a_tile_steps_along_the_facing_first_from_off_the_centre()
    {
        CellCoord goal = new(NpcCell.X + 3, NpcCell.Y - 3), facing = new(NpcCell.X, NpcCell.Y + 1);
        AiPath? Plan(Scene scene, bool first, CellCoord to) => scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, to, 0, false, false) { FacingFirst = first });
        var art = 0x20000000u | 3 << 11; // rotation 3: the tile +Y
        var off = Open(OffsetNpc(8, -5, art));
        var direct = Plan(off, false, goal)!.Steps;
        Assert.AreNotEqual(facing, direct[0]);
        var forced = Plan(off, true, goal)!.Steps;
        Assert.AreEqual(facing, forced[0]);
        Assert.AreNotEqual(goal, forced[^1], "the last step falls off");
        Assert.AreEqual(1, Math.Max(Math.Abs(forced[^1].X - goal.X), Math.Abs(forced[^1].Y - goal.Y)));
        Assert.IsNull(Plan(off, true, facing), "the goal's tile straight ahead leaves no route");
        CollectionAssert.AreEqual(direct.ToArray(), Plan(Open(OffsetNpc(0, 0, art)), true, goal)!.Steps.ToArray(), "from the centre the plan is the plain one");
        var walled = Open(OffsetNpc(8, -5, art), wall: cell => cell == facing);
        Assert.IsNull(Plan(walled, true, goal), "a blocked tile ahead refuses it");
        foreach (var scene in new[] { off, walled })
        {
            StartRun(scene, goal);
            Walk(scene, () => scene.Host.RunOf(scene.Npc) is null);
            scene.Host.Frames().AdvanceHost(50);
            Assert.AreEqual((0, 0), scene.Host.ShooterOffset(scene.Npc));
            Assert.AreEqual(ReferenceEquals(scene, off) ? goal : NpcCell, Cell(scene));
        }
        Assert.IsNotNull(Plan(walled, true, goal), "the next plan is a plain one: the NPC is not stuck");
    }

    // ARC-RENDER-5552 (0x426A80, ledger WO11, WO12): the plan of the move away by the facing, the offset and the rule mode; the length is that of the plain path, at most one segment.
    [TestMethod]
    [DataRow(RuleMode.Original, 8, 0, false, 4, -1)]
    [DataRow(RuleMode.Original, 8, 5, false, 4, 0)]
    [DataRow(RuleMode.Original, 8, 1, false, 4, 0)]
    [DataRow(RuleMode.Original, 0, 0, false, 4, 0)]
    [DataRow(RuleMode.Original, 8, 0, false, 20, -1)]
    [DataRow(RuleMode.Original, 8, 0, false, 1, -1)]
    [DataRow(RuleMode.Original, 8, 0, true, 4, -1)]
    [DataRow(RuleMode.Steamwoven, 8, 0, false, 4, 0)]
    [DataRow(RuleMode.Steamwoven, 8, 0, true, 4, 0)]
    public void The_move_away_off_the_centre_starts_opposite_the_facing_under_Original(RuleMode rules, int offset, int rotation, bool companion, int length, int kind)
    {
        // The flight goes +X (direction 5). Rotation 0 (-X -Y) gives a first step +X +Y; rotation 1 (-X) faces the attacker, so the step opposite is the flight's own; rotation 5 is the flight's direction.
        var scene = Open(OffsetNpc(offset, 0, 0x20000000u | (uint)rotation << 11), hero: () => new(1, 1), rules: rules, companion: companion);
        if (companion) scene.Walks.Stood = ((offset, 0), (NeighborDirection)rotation);
        var steps = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.Escape, null, new(NpcCell.X + length, NpcCell.Y), 9, true, true))!.Steps;
        var back = kind < 0;
        var count = back ? Math.Min(length, AiExecutorRules.SegmentSteps) : length;
        CollectionAssert.AreEqual(Enumerable.Range(1, count).Select(i => new CellCoord(NpcCell.X + i, NpcCell.Y + (back ? 1 : 0))).ToArray(), steps.ToArray());
        var walk = scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.ToTile, null, new(NpcCell.X + length, NpcCell.Y), 0, false, true))!.Steps;
        Assert.AreEqual(new CellCoord(NpcCell.X + 1, NpcCell.Y), walk[0], "any other walk plans as before");
    }

    // ARC-SCRIPT-4159: any other walk keeps ARC-SCRIPT-4144's rule in Steamwoven: around the hero when a way around exists.
    [TestMethod]
    public void Another_walk_goes_around_the_hero_in_Steamwoven_until_a_script_commands_it()
    {
        CellCoord inTheWay = new(NpcCell.X + 2, NpcCell.Y), goal = new(NpcCell.X + 5, NpcCell.Y), other = new(NpcCell.X + 6, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay);
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, goal));
        Walk(scene, () => scene.Host.RunOf(scene.Npc)?.Frames.Length > 1);
        CollectionAssert.DoesNotContain(scene.Host.RunOf(scene.Npc)!.Top.Path.ToArray(), inTheWay, "the routine's walk goes around");
        Assert.IsFalse(Scripted(scene));
        Assert.AreEqual("already walking there", scene.Host.ScriptWalk(scene.Npc, goal, run: false));
        Assert.IsTrue(Scripted(scene), "a script's walk to the same tile commands the running walk");
        Assert.AreEqual("already walking there", scene.Host.OrderWalk(scene.Npc, goal));
        Assert.IsTrue(Scripted(scene), "another starter's same tile keeps the script's destination");
        Assert.AreEqual("retargeted", scene.Host.OrderWalk(scene.Npc, other));
        Assert.IsFalse(Scripted(scene), "another starter's new destination is its own");
        Assert.AreEqual("retargeted", scene.Host.ScriptWalk(scene.Npc, goal, run: false));
        Assert.IsTrue(Scripted(scene));
    }

    // ARC-SCRIPT-4159 (LR14): the mover's own combat mode still blocks the plan, as in the original.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_script_walk_of_an_npc_in_combat_mode_does_not_pass_the_hero(RuleMode rules)
    {
        CellCoord inTheWay = new(NpcCell.X + 2, NpcCell.Y), goal = new(NpcCell.X + 5, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => inTheWay, rules: rules, corridor: true);
        var request = new AiPathRequest(AiPathKind.ToTile, null, goal, 0, false, false) { Scripted = true };
        Assert.IsNotNull(scene.Host.PlanPath(scene.Npc, request));
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.SetCombatMode(scene.Session.Version, SessionCombatant.Critter(scene.Npc), true, new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new LifeFacts() } }).Disposition);
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, request));
        Assert.AreEqual(AiStepBlock.Clear, scene.Host.StepBlocked(scene.Npc, inTheWay with { X = NpcCell.X + 1 }, false, lastOfPath: false, scripted: true));
        Assert.AreEqual(AiStepBlock.Occupied, scene.Host.StepBlocked(scene.Npc, inTheWay, false, lastOfPath: true, scripted: true), "the last step tests the critter");
    }

    // ARC-SCRIPT-4159 (0x427730, ledger SW3): the tile a script walks to is held: the second request takes the NPC to the tile before it, where it waits a second and the walk ends.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_script_walk_to_the_heros_tile_ends_on_the_tile_before_it(RuleMode rules)
    {
        CellCoord held = new(NpcCell.X + 5, NpcCell.Y);
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => held, rules: rules, corridor: true);
        Assert.AreEqual("started", scene.Host.ScriptWalk(scene.Npc, held, run: false));
        Walk(scene, () => scene.Host.RunOf(scene.Npc) is null);
        Assert.IsNull(scene.Host.RunOf(scene.Npc));
        Assert.AreEqual(held with { X = held.X - 1 }, Cell(scene), scene.Host.TraceOf(scene.Npc)?.Step);
    }

    private static bool Scripted(Scene scene) => (scene.Host.RunOf(scene.Npc)!.Bottom.Flags & GoalFrameFlags.ScriptWalk) != 0;

    [TestMethod]
    public void ABodyThatIsPushedOrAHeroInAnotherShapeOpensNoWindowFromAfar()
    {
        var pushed = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new CellCoord(11, 20));
        Assert.IsTrue(AreaPickPocket.BodyLetsOpen(pushed.Session, pushed.Host, pushed.Npc));
        Assert.IsTrue(pushed.Session.StartGoal(new(pushed.Npc, GoalStarters.NoInterrupt, new GoalFrame(GoalType.Knockback)), new OpenGate()).Started);
        Assert.IsFalse(AreaPickPocket.BodyLetsOpen(pushed.Session, pushed.Host, pushed.Npc), "a running goal (0x423300)");
        var shaped = Open(Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new CellCoord(11, 20));
        Assert.AreEqual(GameSessionDisposition.Changed, shaped.Session.WriteObjectFlag(shaped.Session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Spell, 0x20000, on: true).Disposition);
        Assert.IsFalse(AreaPickPocket.BodyLetsOpen(shaped.Session, shaped.Host, shaped.Npc), "the hero's other shape");
    }

    private sealed class OpenGate : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    private static CellCoord Cell(Scene scene) => scene.Host.Tile(scene.Npc)!.Value;

    [TestMethod]
    public void A_script_walk_is_refused_to_a_led_companion_and_taken_by_a_disbanded_one()
    {
        var row = Npc(0, [], 0, (20, 20), (20, 20));
        var led = Open(row, companion: true, led: true);
        using (led.Session)
        {
            Assert.AreEqual("a follower walks by the party's drive", led.Host.ScriptWalk(led.Npc, new(20, 20), run: false));
            Assert.AreEqual(GameSessionDisposition.Changed, led.Session.LeaveParty(led.Session.Version, led.Npc, new PartyLeave(Force: true)).Disposition);
            // ARC-SCRIPT-4165: the same host, the NPC still its companion body: the walk a talk's return gives after the disband starts.
            Assert.AreEqual("started", led.Host.ScriptWalk(led.Npc, new(20, 20), run: false));
            Assert.AreEqual(new CellCoord(20, 20), led.Session.QueryGoals().RunsOf(led.Npc).Single().Bottom.Tile);
        }
    }

    // ARC-SCRIPT-4225: a companion the hero no longer leads is any NPC to every entry point that asks for an NPC; its body is the group's (the walks), not a map row of the host.
    [TestMethod]
    public void A_disbanded_companion_takes_a_scripts_animation_prone_and_steal()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true);
        using var session = scene.Session;
        Assert.AreEqual("started", scene.Host.ScriptAnimate(scene.Npc, 13));
        Assert.AreEqual(13, scene.Host.RunOf(scene.Npc)!.Bottom.Animation);
        Assert.AreEqual("lying", scene.Host.ScriptProne(scene.Npc));
        StringAssert.Contains(scene.Host.ScriptSteal(scene.Npc, scene.Npc), "fewer than 100", "a companion body is a victim the host holds");
        StringAssert.Contains(scene.Host.ScriptSteal(scene.Npc, "pc"), "fewer than 100", "and a thief");
        Assert.AreEqual(GameSessionDisposition.Changed, session.GiveGoldToHero(session.Version, 150).Disposition);
        Assert.AreEqual("started", scene.Host.ScriptSteal(scene.Npc, "pc"));
        Assert.AreEqual(Arcanum.Simulation.Goals.GoalType.UseSkill, scene.Host.RunOf(scene.Npc)!.Bottom.Goal);
        StringAssert.Contains(scene.Host.ScriptSteal(Entity(7), "pc"), "not an NPC");
        StringAssert.Contains(scene.Host.ScriptSteal(scene.Npc, Entity(7)), "victim is not an NPC");
    }

    [TestMethod]
    public void A_led_companion_animates_too_but_keeps_its_walks_to_the_party()
    {
        var scene = Open(Npc(Wanders, [], 0, (10, 20), (10, 20)), companion: true, led: true);
        using var session = scene.Session;
        Assert.AreEqual("started", scene.Host.ScriptAnimate(scene.Npc, 13), "the action has no leader test");
        Assert.AreEqual("a follower walks by the party's drive", scene.Host.OrderWalk(scene.Npc, new(12, 20)));
        Assert.AreEqual("a follower walks by the party's drive", scene.Host.OrderWander(scene.Npc, NpcCell));
        scene.Host.RunStandpoints(scene.Npc);
        Assert.IsFalse(scene.Host.TraceOf(scene.Npc)?.Route?.Contains("[wander:") == true, "a led NPC has no standpoint step of its own");
    }

    [TestMethod]
    [DataRow(NpcRouteFlags.Wanders, Arcanum.Simulation.Goals.GoalType.Wander)]
    [DataRow(NpcRouteFlags.WandersInDark, Arcanum.Simulation.Goals.GoalType.WanderSeekDarkness)]
    public void A_disbanded_companion_at_its_standpoint_starts_its_wander(uint flags, Arcanum.Simulation.Goals.GoalType goal)
    {
        var scene = Open(Npc(flags, [], 0, (10, 20), (10, 20)), companion: true);
        using var session = scene.Session;
        scene.Host.RunStandpoints(scene.Npc);
        Assert.AreEqual(goal, scene.Host.RunOf(scene.Npc)?.Bottom.Goal, scene.Host.TraceOf(scene.Npc)?.Route);
        Assert.AreEqual(NpcCell, scene.Host.RunOf(scene.Npc)!.Bottom.Tile, "the tether is the standpoint");
        Walk(scene, () => scene.Walks.Cells[scene.Npc] != NpcCell);
        Assert.AreNotEqual(NpcCell, scene.Walks.Cells[scene.Npc], "the wander steps the companion's own body: " + scene.Host.TraceOf(scene.Npc)?.Step);
    }

    [TestMethod]
    public void A_disbanded_companion_takes_the_smokes_walk_and_wander_orders()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true);
        using var session = scene.Session;
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, new(14, 22)));
        var other = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true);
        using var second = other.Session;
        Assert.AreEqual("started goal 65", other.Host.OrderWander(other.Npc, NpcCell));
    }

    [TestMethod]
    public void A_scripts_teleport_of_a_disbanded_companion_stands_its_body_on_the_cell()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true, mapListed: map => map is Map or 9);
        using var session = scene.Session;
        var target = new CellCoord(20, 20);
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, target));
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, 9, new(5, 5)), "another listed map too");
        Assert.IsNull(scene.Host.ScriptDepartureEdits(scene.Npc, new(9), new(5, 5)), "its departure is the companion group's, not the host's");
        Assert.AreEqual("queued", scene.Host.RequestScriptTeleport(scene.Npc, target, ChangeOfPlaceFlags.None, 0));
        Assert.IsTrue(scene.Host.FlushHomecomings());
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, session.ProcessChangeOfPlace(new SameMapPing()).Status);
        scene.Host.DrainNotices();
        StringAssert.Contains(scene.Host.PlaceTeleported(scene.Npc, target), "->");
        Assert.AreEqual(target, scene.Walks.Cells[scene.Npc]);
        Assert.IsTrue(scene.Host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Entered && n.Npc == scene.Npc && n.Cell == target), "the tile's script is told");
    }

    [TestMethod]
    public void A_disbanded_companion_that_fights_the_hero_is_a_threat_of_the_combat_exit_gate()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true);
        using var session = scene.Session;
        Assert.AreEqual(0, scene.Host.CombatThreats().Count);
        var fights = session.SetDangerState(session.Version, new SessionDangerRequest
        {
            Entity = scene.Npc, State = DangerState.CombatFocus, Target = SessionCombatant.Hero,
            CombatMode = new SessionCombatModeContext { Facts = new() { Speed = 7, Life = new Arcanum.Simulation.Combat.LifeFacts() } },
            Reaction = new(new Arcanum.Simulation.Reaction.ReactionNpcFacts(50, CharacterRace.Human, false, false), session.QueryHeroReactionFacts(0, 0)!, 30),
        });
        Assert.AreEqual(DangerState.CombatFocus, session.QueryDanger(scene.Npc).State, $"setup: {fights.Disposition} {fights.Failure}");
        Assert.IsTrue(scene.Host.CombatThreats().Any(t => t.Focus.IsHero && t.Fighting));
    }

    private static AiPathRequest To(CellCoord tile, bool scripted = true) => new(AiPathKind.ToTile, null, tile, 0, false, false) { Scripted = scripted };

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    public void A_scripts_walk_beyond_the_requests_reach_is_planned_in_steamwoven_only(RuleMode rules, bool companion)
    {
        var scene = Open(Npc(0, [], 0, (50, 20), (50, 20)), rules: rules, companion: companion, size: 64);
        using var session = scene.Session;
        // ARC-SCRIPT-4165 (ledger DOC4, DOC6): 40 tiles, beyond the direct attempt's 32 and the search's reach.
        var path = scene.Host.PlanPath(scene.Npc, To(new(50, 20)));
        if (rules == RuleMode.Original) Assert.IsNull(path);
        else
        {
            Assert.IsNotNull(path);
            Assert.AreEqual(NpcCell.X + 1, path.Steps[0].X);
        }
        // The walk home to the NPC's own standpoint too (the retry of the standpoint step); any other unscripted walk keeps the original's reach, and within it every walk plans.
        Assert.AreEqual(rules == RuleMode.Original, scene.Host.PlanPath(scene.Npc, To(new(50, 20), scripted: false)) is null);
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, To(new(50, 24), scripted: false)));
        Assert.IsNotNull(scene.Host.PlanPath(scene.Npc, To(new(40, 20))));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_disbanded_companions_wake_up_tick_stands_it_on_its_standpoint_in_both_modes(RuleMode rules)
    {
        // ARC-SCRIPT-4165 (ledger DOC5): the reload of its sector brings it home, however far.
        var scene = Open(Npc(0, [], 0, (50, 20), (50, 20)), rules: rules, companion: true, size: 64);
        using var session = scene.Session;
        Assert.IsTrue(WakeUp(scene).HasFlag(AiTickSteps.Standpoints));
        Assert.AreEqual(new CellCoord(50, 20), scene.Walks.Cells[scene.Npc], scene.Host.TraceOf(scene.Npc)?.Route);
    }

    [TestMethod]
    public void A_far_tile_with_no_way_to_it_stays_unplanned()
    {
        var scene = Open(Npc(0, [], 0, (50, 40), (50, 40)), size: 64, corridor: true);
        using var session = scene.Session;
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, To(new(50, 40))));
        var searches = scene.Host.FarWalkSearches;
        Assert.IsTrue(searches > 0);
        // The same walk from the same cell is not searched again at once.
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, To(new(50, 40))));
        Assert.AreEqual(searches, scene.Host.FarWalkSearches);
    }

    [TestMethod]
    public void A_disbanded_companion_walks_a_scripts_far_walk_to_its_end_through_its_own_drive()
    {
        var scene = Open(Npc(0, [], 0, (50, 20), (50, 20)), companion: true, led: true, size: 64);
        using var session = scene.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, scene.Npc, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual("started", scene.Host.ScriptWalk(scene.Npc, new(50, 20), run: false));
        for (var frame = 0; frame < 2000 && scene.Walks.Cells[scene.Npc] != new CellCoord(50, 20); frame++) scene.Host.Frames().AdvanceHost(50);
        Assert.AreEqual(new CellCoord(50, 20), scene.Walks.Cells[scene.Npc]);
    }

    private static readonly SessionMapId Home = new(9);

    [TestMethod]
    public void The_standpoint_step_stands_a_far_npc_on_its_standpoint_and_the_session_keeps_the_place()
    {
        var scene = Open(Npc(0, [], 0, (20, 25), (20, 25)));
        Assert.IsFalse(scene.Host.RunWaypoints(scene.Npc), "no waypoint list: the step does nothing and answers 0");
        scene.Host.RunStandpoints(scene.Npc);
        Assert.AreEqual(new CellCoord(20, 25), Cell(scene), scene.Host.TraceOf(scene.Npc)?.Route);
        var place = scene.Session.QueryNpcPlaces(new SessionMapId(Map)).Single();
        Assert.AreEqual((scene.Npc, new CellCoord(20, 25)), (place.Entity, place.World));
        Assert.IsNull(scene.Host.RunOf(scene.Npc));
        Assert.AreEqual(new CellCoord(20, 25), scene.Rebuild().Tile(scene.Npc), "a host built again stands the NPC on the recorded place");
    }

    [TestMethod]
    public void A_standpoint_a_script_wrote_is_the_one_the_standpoint_step_uses()
    {
        // ARC-SCRIPT-1163 (NS3): the session's day and night standpoints (object fields 0x121, 0x122) win over the row's, whichever period the clock is in.
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)));
        var packed = SessionNpcStandpoint.Pack(20, 25);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.SetMapChange(scene.Session.Version, new SessionMapId(Map), SessionNpcStandpoint.Key(scene.Npc, day: true), packed).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.SetMapChange(scene.Session.Version, new SessionMapId(Map), SessionNpcStandpoint.Key(scene.Npc, day: false), packed).Disposition);
        scene.Host.RunStandpoints(scene.Npc);
        Assert.AreEqual(new CellCoord(20, 25), Cell(scene), scene.Host.TraceOf(scene.Npc)?.Route);
    }

    [TestMethod]
    public void An_npc_on_its_standpoint_is_not_moved_and_a_standpoint_beside_it_leaves_it_in_place()
    {
        var scene = Open(Npc(0, [], 0, (10, 20), (10, 20)));
        scene.Host.RunStandpoints(scene.Npc);
        Assert.AreEqual(NpcCell, Cell(scene));
        Assert.AreEqual(0, scene.Session.QueryNpcPlaces(new SessionMapId(Map)).Count, "nothing recorded: nothing moved");
        Assert.AreEqual("standpoint AtStandpoint [teleport map 1]", scene.Host.TraceOf(scene.Npc)!.Route, "the step wrote the open map as the teleport map (WS3)");
        var beside = Open(Npc(0, [], 0, (11, 21), (11, 21)));
        beside.Host.RunStandpoints(beside.Npc);
        Assert.AreEqual(NpcCell, Cell(beside), "one tile away is within the standpoint radius");
    }

    [TestMethod]
    public void The_waypoint_step_walks_the_list_one_waypoint_per_fold_and_the_host_keeps_the_index()
    {
        var scene = Open(Npc(Day | Night, [(20, 20), (25, 20), (30, 20)], 0, (1, 1), (1, 1)));
        Assert.AreEqual(0, scene.Host.RouteIndexOf(scene.Npc));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual((new CellCoord(20, 20), 0), (Cell(scene), scene.Host.RouteIndexOf(scene.Npc)), "far from waypoint 0: stands on it, the index stays");
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual((new CellCoord(25, 20), 1), (Cell(scene), scene.Host.RouteIndexOf(scene.Npc)), "on waypoint 0: reached, moves to waypoint 1");
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual((new CellCoord(20, 20), 0), (Cell(scene), scene.Host.RouteIndexOf(scene.Npc)), "after the last waypoint the list wraps to 0");
        Assert.IsTrue(scene.Host.TraceOf(scene.Npc)!.Route!.StartsWith("waypoint Relocate: ", StringComparison.Ordinal));
    }

    [TestMethod]
    public void A_rebuilt_host_goes_on_from_the_waypoint_the_saved_place_stands_on()
    {
        var scene = Open(Npc(Day | Night, [(20, 20), (25, 20), (30, 20)], 0, (1, 1), (1, 1)));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual((new CellCoord(25, 20), 1), (Cell(scene), scene.Host.RouteIndexOf(scene.Npc)));
        var rebuilt = scene.Rebuild();
        Assert.AreEqual(new CellCoord(25, 20), rebuilt.Tile(scene.Npc), "the saved place is restored");
        Assert.AreEqual(1, rebuilt.RouteIndexOf(scene.Npc), "the index is the session's (written by the step), not the row's 0");
        Assert.IsTrue(rebuilt.RunWaypoints(scene.Npc));
        Assert.AreEqual((new CellCoord(30, 20), 2), (rebuilt.Tile(scene.Npc)!.Value, rebuilt.RouteIndexOf(scene.Npc)), "the next fold moves on to waypoint 2");
        // An NPC that stands off every waypoint falls back to the row's index.
        var plain = Open(Npc(Day | Night, [(20, 20), (25, 20)], 1, (1, 1), (1, 1)));
        Assert.AreEqual(1, plain.Host.RouteIndexOf(plain.Npc));
    }

    [TestMethod]
    public void A_patrol_goes_on_to_the_same_next_waypoint_after_a_host_rebuild_wherever_the_npc_stands()
    {
        // ARC-AI-1314 (VA18, VAG3): the index is the NPC's session state (field 0x120), not a guess from the place: an NPC left off every waypoint keeps it.
        var scene = Open(Npc(Day | Night, [(20, 20), (25, 20), (30, 20)], 0, (1, 1), (1, 1)));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual(1, scene.Session.QueryRouteIndex(scene.Npc), "written by the step, over the row's 0");
        Assert.AreEqual(Arcanum.Session.GameSessionFailure.None, scene.Session.RecordNpcPlace(scene.Session.Version, new SessionMapId(Map), scene.Npc, new CellCoord(23, 24), Arcanum.Simulation.Movement.NeighborDirection.XPlus).Failure);
        var rebuilt = scene.Rebuild();
        Assert.AreEqual(1, rebuilt.RouteIndexOf(scene.Npc), "off every waypoint, the saved index stands (it was the row's 0 before)");
        Assert.IsTrue(rebuilt.RunWaypoints(scene.Npc));
        Assert.AreEqual(new CellCoord(25, 20), rebuilt.Tile(scene.Npc), "waypoint 1 is still the current one: far from it, the NPC is stood on it");
        Assert.IsTrue(rebuilt.RunWaypoints(scene.Npc));
        Assert.AreEqual((new CellCoord(30, 20), 2), (rebuilt.Tile(scene.Npc)!.Value, rebuilt.RouteIndexOf(scene.Npc)));
        // An NPC with no record (an older save) is at the row's index, even standing on another waypoint.
        var plain = Open(Npc(Day | Night, [(20, 20), (25, 20), (30, 20)], 0, (1, 1), (1, 1)));
        Assert.AreEqual(Arcanum.Session.GameSessionFailure.None, plain.Session.RecordNpcPlace(plain.Session.Version, new SessionMapId(Map), plain.Npc, new CellCoord(25, 20), Arcanum.Simulation.Movement.NeighborDirection.XPlus).Failure);
        Assert.AreEqual(0, plain.Rebuild().RouteIndexOf(plain.Npc));
    }

    [TestMethod]
    public void The_waypoint_index_and_the_teleport_map_are_written_in_one_revision()
    {
        // The NPC stands on waypoint 0 with no teleport map: the first step moves the index on and writes the open map (0x45F6D0), both in one revision; the relocation's place record is the second.
        var scene = Open(Npc(Day | Night, [(NpcCell.X, NpcCell.Y), (25, 20)], 0, (1, 1), (1, 1)));
        Assert.IsNull(scene.Session.QueryTeleportMap(scene.Npc));
        var before = scene.Session.Version;
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual((1, Map), (scene.Session.QueryRouteIndex(scene.Npc), scene.Session.QueryTeleportMap(scene.Npc)));
        Assert.AreEqual(before.Revision + 2, scene.Session.Version.Revision, "index and teleport map: one revision; the relocation's place: another");
    }

    [TestMethod]
    public void A_relocation_ends_the_npcs_run()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)));
        scene.Host.PerformAttack(scene.Npc, Arcanum.Simulation.Ai.AiSchedulerRules.Pc);
        Assert.IsNotNull(scene.Host.RunOf(scene.Npc), "the attack starter gave the NPC a run: " + scene.Host.TraceOf(scene.Npc)?.Perform);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.IsNull(scene.Host.RunOf(scene.Npc), "the relocation interrupts the run (priority 4)");
        Assert.AreEqual(new CellCoord(20, 20), Cell(scene));
    }

    [TestMethod]
    public void A_wake_up_tick_runs_the_waypoint_step_and_then_the_standpoint_step_only_when_it_did_nothing()
    {
        // The session's own tick (the fold's first tick of S4): the wake-up marker runs the steps through the host's world.
        var withList = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)));
        var steps = WakeUp(withList);
        Assert.IsTrue(steps.HasFlag(AiTickSteps.Waypoints));
        Assert.IsFalse(steps.HasFlag(AiTickSteps.Standpoints), "the waypoint step returned 1");
        Assert.AreEqual(new CellCoord(20, 20), Cell(withList), withList.Host.TraceOf(withList.Npc)?.Route);

        var none = Open(Npc(0, [], 0, (3, 3), (3, 3)));
        steps = WakeUp(none);
        Assert.IsTrue(steps.HasFlag(AiTickSteps.Standpoints), "no list: the standpoint step ran");
        Assert.AreEqual(new CellCoord(3, 3), Cell(none));
    }

    private static AiTickSteps WakeUp(Scene scene)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ScheduleAiTick(scene.Session.Version, new() { Entity = scene.Npc, Start = SessionAiTickStart.WakeUp }).Disposition);
        Assert.AreEqual(ClockMutationDisposition.Changed, scene.Session.JumpClocks(scene.Session.QueryClockSnapshot().Token, 1).Disposition);
        var pass = scene.Session.ProcessEvents(scene.Events);
        Assert.AreEqual(GameSessionFailure.None, pass.Failure);
        return pass.AiTicks.Single().Tick!.Steps;
    }

    // ARC-WORLD-1837 (ledger TT20, VA18, FM1): a script's teleport of an NPC alone is a request in the session's one slot; the object moves at the ping, where the host stands it on the cell.
    // ARC-WORLD-4812 (exe 0x4D3380, 0x4D3460, 0x4D39A0, 0x43E770): the original tests no off flag on the way (the move tests only the destroyed bit 0x1), so a switched-off NPC is moved and stays off on its new cell; a destroyed one is not.
    // The removal state is the real one (AreaObjectTargets over the row's flags), not a hardcoded set.
    [TestMethod]
    [DataRow(1u, false)]
    [DataRow(2u, true)]
    [DataRow(3u, false)]
    public void A_scripts_teleport_of_an_npc_the_map_data_stores_off_places_it_unless_it_is_also_destroyed(uint flags, bool placed)
    {
        var row = Npc(0, [], 0, (1, 1), (1, 1)) with { EffectiveFields = [.. Npc(0, [], 0, (1, 1), (1, 1)).EffectiveFields.Select(f => f.Slot == 18 ? Field(18, flags) : f)] };
        var scene = Open(row, adjust: (session, s) =>
        {
            var targets = new AreaObjectTargets(Map, [row], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            return s with { Shared = s.Shared with { IsRemoved = key => targets.IsGone(session, key) } };
        });
        var target = new CellCoord(20, 20);
        if (flags != 1) Assert.IsTrue(scene.Host.Gone(scene.Npc), "off in its map data");
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, target));
        Assert.AreEqual("queued", scene.Host.RequestScriptTeleport(scene.Npc, target, ChangeOfPlaceFlags.None, 0));
        Assert.IsTrue(scene.Host.FlushHomecomings());
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, scene.Session.ProcessChangeOfPlace(new SameMapPing()).Status);
        var result = scene.Host.PlaceTeleported(scene.Npc, target);
        if (placed) { StringAssert.Contains(result, "->"); Assert.AreEqual(target, Cell(scene)); }
        else { StringAssert.Contains(result, "gone or dead"); Assert.AreEqual(NpcCell, Cell(scene)); }
    }

    [TestMethod]
    public void A_scripts_teleport_of_a_free_npc_is_a_request_the_ping_carries_out_and_the_host_then_stands_it_on_the_cell()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)));
        var target = new CellCoord(20, 20);
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, target));
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(scene.Npc, new(99, 99))!, "not held");
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(Entity(7), target)!, "not an NPC the AI host runs");
        Assert.AreEqual("queued", scene.Host.RequestScriptTeleport(scene.Npc, target, ChangeOfPlaceFlags.None, 0));
        CollectionAssert.AreEqual(new[] { scene.Npc }, scene.Host.PendingScriptTeleports.ToArray());
        Assert.AreEqual(NpcCell, Cell(scene), "the request moves nothing at once");
        Assert.IsNull(scene.Session.QueryChangeOfPlace(), "Steamwoven makes the request with the next frame's flush");
        Assert.IsTrue(scene.Host.FlushHomecomings());
        var request = scene.Session.QueryChangeOfPlace()!;
        Assert.AreEqual((scene.Npc, ChangeOfPlaceCaller.Script, Map, target, ChangeOfPlaceFlags.None, false),
            (request.Entity, request.Caller, request.DestinationMap, request.Destination, request.Flags, request.IsPlayerCharacter));
        Assert.AreEqual(0, scene.Host.PendingScriptTeleports.Count);
        Assert.AreEqual(NpcCell, Cell(scene), "still standing until the ping");
        var run = scene.Session.ProcessChangeOfPlace(new SameMapPing());
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, run.Status, run.Failure.ToString());
        Assert.IsNull(scene.Session.QueryChangeOfPlace(), "the ping emptied the slot");
        StringAssert.Contains(scene.Host.PlaceTeleported(scene.Npc, target), "->");
        Assert.AreEqual(target, Cell(scene));
        Assert.AreEqual(target, scene.Session.QueryNpcPlace(scene.Npc)!.Value.World, "the place is the session's");
        Assert.IsTrue(scene.Host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Entered && n.Npc == scene.Npc && n.Cell == target), "the tile's script is told");
        StringAssert.Contains(scene.Host.PlaceTeleported(scene.Npc, target), "already on");
    }

    // ARC-WORLD-2039 (ledger TT20, FM1, FM3): a script's teleport of a free NPC to another map moves its record alone; the shown map no longer lists it.
    [TestMethod]
    public void A_scripts_teleport_of_a_free_npc_to_another_map_records_it_there_and_names_that_map_as_its_away_change()
    {
        var scene = Open(OffsetNpc(0, 0, 0x20000000 | 3 << 11), mapListed: map => map is Map or 9);
        var far = new CellCoord(500, 600);
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, 9, far));
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(scene.Npc, 8, far)!, "not one the viewer lists");
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(scene.Npc, 9, new((int)SessionNpcPlacement.Axis, 0))!, "placement range");
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, -1, new(20, 20)), "-1 is the shown map");
        Assert.AreEqual("queued", scene.Host.RequestScriptTeleport(scene.Npc, 9, far, ChangeOfPlaceFlags.None, 0));
        Assert.IsTrue(scene.Host.FlushHomecomings());
        var request = scene.Session.QueryChangeOfPlace()!;
        Assert.AreEqual((scene.Npc, ChangeOfPlaceCaller.Script, 9, far), (request.Entity, request.Caller, request.DestinationMap, request.Destination));
        var run = scene.Session.ProcessChangeOfPlace(new OtherMapPing(scene.Host));
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, run.Status, run.Failure.ToString());
        var there = new SessionMapId(9);
        Assert.AreEqual(AreaCompanionPlacement.Encode(far, NeighborDirection.YPlus), scene.Session.QueryMapChange(there, AreaCompanionPlacement.Key(scene.Npc)), "its map facing (art rotation 3) goes with it");
        Assert.AreEqual(9L, scene.Session.QueryMapChange(new SessionMapId(Map), AreaCompanionPlacement.MapKey(scene.Npc)), "the home map names where it stands");
        Assert.AreEqual((int?)Map, EntityHomes.HomeOf(scene.Session, scene.Npc));
        Assert.IsNotNull(scene.Session.QueryMapChange(there, SessionTeleportedMark.Key(scene.Npc)), "the open of that map notifies it");
        // A second script teleport of the NPC that already stands on another map is refused (its departure would clear the wrong map's placement).
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(scene.Npc, 9, new(5, 5))!, "already stands on map 9");
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(scene.Npc, Map, new(5, 5))!, "already stands on map 9");
    }

    [TestMethod]
    public void A_scripts_teleport_of_an_unknown_npc_to_another_map_is_refused_and_the_original_setting_requests_it_at_once()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), mapListed: map => map is Map or 9);
        StringAssert.Contains(scene.Host.ScriptTeleportRefusal(Entity(7), 9, new(5, 5))!, "not an NPC the AI host runs");
        Assert.IsNull(scene.Host.ScriptDepartureEdits(Entity(7), new(9), new(5, 5)));
        Assert.IsNotNull(scene.Host.ScriptDepartureEdits(scene.Npc, new(9), new(5, 5)));
        var original = Open(Npc(0, [], 0, (1, 1), (1, 1)), rules: RuleMode.Original, mapListed: map => map is Map or 9);
        Assert.AreEqual("Stored", original.Host.RequestScriptTeleport(original.Npc, 9, new(5, 5), ChangeOfPlaceFlags.None, 0));
        Assert.AreEqual(9, original.Session.QueryChangeOfPlace()!.DestinationMap);
    }

    // The viewer's host for the ping of a free NPC a script sends to another map: the AI host's departure edits (FM3), nothing to ready.
    private sealed class OtherMapPing(AreaAiHost host) : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => true;
        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => new();
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => ChangeOfPlaceReadiness.Ready;
        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) =>
            new(request.Destination, NeighborDirection.XPlus, host.ScriptDepartureEdits(request.Entity, destination, request.Destination)?.ToArray()!);
        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => true;
    }

    [TestMethod]
    public void A_scripts_teleport_requests_at_once_in_the_Original_setting()
    {
        var original = Open(Npc(0, [], 0, (1, 1), (1, 1)), rules: RuleMode.Original);
        Assert.AreEqual("Stored", original.Host.RequestScriptTeleport(original.Npc, new(20, 20), ChangeOfPlaceFlags.FadeOut | ChangeOfPlaceFlags.FadeIn, 0));
        Assert.AreEqual(0, original.Host.PendingScriptTeleports.Count);
        Assert.AreEqual(ChangeOfPlaceCaller.Script, original.Session.QueryChangeOfPlace()!.Caller);
    }

    // ARC-SCRIPT-4278 (ledger STF1, STF2): a follower of the hero is moved alone by the same request; the host stands it on the cell at the ping and it stays a follower.
    [TestMethod]
    public void A_scripts_teleport_of_a_hero_follower_moves_it_alone_and_it_stays_a_follower()
    {
        var led = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true, led: true);
        var target = new CellCoord(20, 20);
        Assert.IsNull(led.Host.ScriptTeleportRefusal(led.Npc, target));
        Assert.AreEqual("queued", led.Host.RequestScriptTeleport(led.Npc, target, ChangeOfPlaceFlags.None, 0));
        Assert.IsTrue(led.Host.FlushHomecomings());
        var run = led.Session.ProcessChangeOfPlace(new SameMapPing());
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, run.Status, run.Failure.ToString());
        StringAssert.Contains(led.Host.PlaceTeleported(led.Npc, target), "->");
        Assert.AreEqual(target, led.Walks.Cells[led.Npc]);
        Assert.AreEqual(SessionEventKinds.PlayerEntity, led.Session.QueryPcLeader(led.Npc));
    }

    // ARC-SCRIPT-4278 (ledger STF5): the departure the viewer writes for a companion body says it stands elsewhere, its own home map included (which keeps no away change, only the teleported mark).
    [TestMethod]
    public void A_follower_sent_to_another_map_stands_elsewhere_until_the_hero_is_there()
    {
        var shown = new SessionMapId(Map);
        foreach (var home in new[] { shown, new SessionMapId(9) })
        {
            var led = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true, led: true);
            Assert.IsFalse(AreaCompanionPlacement.StandsElsewhere(led.Session, shown, led.Npc));
            var there = new SessionMapId(9);
            var edits = AreaCompanionGroup.Arrive(led.Npc, home, new((int)NpcCell.X, (int)NpcCell.Y), shown, there, new(5, 5), NeighborDirection.XPlus);
            Assert.AreNotEqual(GameSessionDisposition.Rejected, led.Session.ApplyChanges(led.Session.Version, null, edits).Disposition);
            Assert.IsTrue(AreaCompanionPlacement.StandsElsewhere(led.Session, shown, led.Npc), $"home {home.RuntimeMap}");
            Assert.IsFalse(AreaCompanionPlacement.StandsElsewhere(led.Session, there, led.Npc), $"seen from where it stands, home {home.RuntimeMap}");
            // Carried on while no open took the mark off (a map with unread transitions): the move takes the old map's mark with it.
            var third = new SessionMapId(11);
            var on = AreaCompanionGroup.Arrive(led.Npc, home, new((int)NpcCell.X, (int)NpcCell.Y), there, third, new(6, 6), NeighborDirection.XPlus);
            Assert.AreNotEqual(GameSessionDisposition.Rejected, led.Session.ApplyChanges(led.Session.Version, null, on).Disposition);
            Assert.IsNull(led.Session.QueryMapChange(there, SessionTeleportedMark.Key(led.Npc)));
            Assert.IsFalse(AreaCompanionPlacement.StandsElsewhere(led.Session, third, led.Npc), $"home {home.RuntimeMap}");
        }
    }

    // ARC-SCRIPT-4281 (ledger STF1, FM1, TQ8): a follower that leads followers of its own is no longer refused: the follower tree is the move list's and the host stands each on the cell.
    [TestMethod]
    public void A_scripts_teleport_of_a_follower_with_followers_of_its_own_takes_them_along()
    {
        var follower = Npc(0, [], 1, (1, 1), (1, 1)) with { Key = Key(1) };
        var led = Open(Npc(0, [], 0, (1, 1), (1, 1)), second: follower, adjust: (_, scene) => scene with { Npcs = [.. scene.Npcs, new(Entity(1), follower, new(11, 21))] });
        Assert.AreEqual(GameSessionDisposition.Changed, led.Session.ForceJoinLeader(led.Session.Version, Entity(1), led.Npc).Disposition);
        var target = new CellCoord(20, 20);
        CollectionAssert.AreEqual(new[] { Entity(1) }, led.Host.ScriptFollowerTree(led.Npc).ToArray());
        Assert.IsNull(led.Host.ScriptTeleportRefusal(led.Npc, target));
        Assert.AreEqual("queued", led.Host.RequestScriptTeleport(led.Npc, target, ChangeOfPlaceFlags.None, 0));
        Assert.IsTrue(led.Host.FlushHomecomings());
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, led.Session.ProcessChangeOfPlace(new SameMapPing()).Status);
        StringAssert.Contains(led.Host.PlaceTeleported(led.Npc, target), "->");
        StringAssert.Contains(led.Host.PlaceTeleported(Entity(1), target), "->");
        Assert.AreEqual(target, led.Host.Tile(Entity(1)));
        Assert.AreEqual(led.Npc, led.Session.QueryNpcLink(Entity(1))!.Value.Leader, "the link stays");
    }

    internal sealed class Live(GameSessionOwner session, AreaAiHost? ai, AreaInventoryHost? inventory = null) : IMapChangeLive
    {
        public GameSessionOwner? Session => session;
        public AreaCombatHost? Combat => null;
        public AreaInventoryHost? Inventory => inventory;
        public AreaCompanionGroup? Group => null;
        public AreaAiHost? Ai => ai;
        public int CurrentMap => Map;
        public void RecordCompanions(string reason) { }
        public bool RunStep(ChangeOfPlaceStep step, Arcanum.Scripting.Scr.ScrTeleportFade? fade) => true;
        public void CarrySpellRuns(SessionMoveList moveList) { }
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => ChangeOfPlaceReadiness.Ready;
        public void Log(string line) { }
    }

    // ARC-SCRIPT-4281 (STF1, FM1, STF3): to another map the mover and the follower it leads both leave, each with its placement edits there and its away change; the links stay.
    [TestMethod]
    public void A_scripts_teleport_to_another_map_takes_the_followers_of_the_mover_to_it()
    {
        var follower = Npc(0, [], 1, (1, 1), (1, 1)) with { Key = Key(1) };
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), second: follower, mapListed: map => map is Map or 9,
            adjust: (_, shown) => shown with { Npcs = [.. shown.Npcs, new(Entity(1), follower, new(11, 21))] });
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.ForceJoinLeader(scene.Session.Version, Entity(1), scene.Npc).Disposition);
        Assert.IsNull(scene.Host.ScriptTeleportRefusal(scene.Npc, 9, new(5, 5)));
        Assert.AreEqual("queued", scene.Host.RequestScriptTeleport(scene.Npc, 9, new(5, 5), ChangeOfPlaceFlags.None, 0));
        var change = AreaMapChange.ProcessNpc(new Live(scene.Session, scene.Host), scene.Host, map => map is Map or 9, _ => { });
        Assert.AreEqual(AreaMapChange.NpcChangeKind.DepartedByScript, change.Kind, change.Run?.Failure.ToString());
        foreach (var npc in new[] { scene.Npc, Entity(1) })
            Assert.AreEqual(9, scene.Session.QueryMapChange(new(Map), AreaCompanionPlacement.MapKey(npc)), $"{npc} stands on map 9 now");
        Assert.AreEqual(scene.Npc, scene.Session.QueryNpcLink(Entity(1))!.Value.Leader, "the link stays");
    }

    // ARC-SCRIPT-2959 (ledger TQ8, TG9): the hero's change of place records the followers its move list took along (a waiting one is left out of the list by the session), so the viewer can run
    // each one's arrival tile on a same-map move; the host keeps the list the last arrival saw.
    [TestMethod]
    public void The_change_host_keeps_the_followers_the_move_list_took_along()
    {
        var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)));
        var host = new AreaMapChange.ChangeHost(new Live(scene.Session, scene.Host), _ => true, NeighborDirection.XPlus, null);
        Assert.AreEqual(0, host.Travelled.Count);
        var request = new ChangeOfPlaceRequest(scene.Npc, ChangeOfPlaceCaller.Script, Map, new(5, 5), ChangeOfPlaceFlags.None, 0, false, false);
        host.Arrive(request, new SessionMapId(Map), new SessionMoveList([], [Entity(1), Entity(2)]));
        CollectionAssert.AreEqual(new[] { Entity(1), Entity(2) }, host.Travelled.ToArray());
    }

    // ARC-SCRIPT-4281: a follower the host does not run here is named by the refusal (the other refusals of the mover stay).
    [TestMethod]
    public void A_scripts_teleport_is_refused_when_a_follower_of_the_mover_is_not_run_by_the_host()
    {
        var led = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true, led: true);
        Assert.AreEqual(GameSessionDisposition.Changed, led.Session.ForceJoinLeader(led.Session.Version, Entity(5), led.Npc).Disposition);
        StringAssert.Contains(led.Host.ScriptTeleportRefusal(led.Npc, new(20, 20))!, Entity(5));
    }

    [TestMethod]
    public void A_script_teleport_and_a_homecoming_take_the_slot_in_turn_and_the_queue_survives_a_rebuilt_host()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1), teleportMap: 9), mapListed: map => map is Map or 9);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual("queued", scene.Host.RequestScriptTeleport(Entity(0), new(21, 21), ChangeOfPlaceFlags.None, 0));
        // The queues are the scene's: a rebuilt host goes on with the script request too.
        var rebuilt = scene.Rebuild();
        CollectionAssert.AreEqual(new[] { Entity(0) }, rebuilt.PendingScriptTeleports.ToArray());
        Assert.AreEqual(1, rebuilt.PendingHomecomings.Count);
        Assert.IsTrue(rebuilt.FlushHomecomings());
        var first = scene.Session.QueryChangeOfPlace()!.Caller;
        Assert.AreEqual(ChangeOfPlaceCaller.NpcWaypoint, first, "the homecoming was first in line");
        Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, scene.Session.ProcessChangeOfPlace(new SameMapPing()).Status);
        Assert.IsTrue(rebuilt.FlushHomecomings());
        Assert.AreEqual(ChangeOfPlaceCaller.Script, scene.Session.QueryChangeOfPlace()!.Caller, "then the script's, in turn");
    }

    // The viewer's host for the ping of a mover alone on the shown map: no body edits (the AI host places it), nothing to ready.
    // ARC-SCRIPT-3613: neither the host's queue (Steamwoven) nor the session's slot (Original) is in a save: a save first makes the teleport.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_save_taken_right_after_a_scripts_npc_teleport_keeps_the_teleport(RuleMode rules)
    {
        var directory = Directory.CreateTempSubdirectory("arc-script-3613-").FullName;
        try
        {
            var scene = Open(Npc(0, [], 0, (1, 1), (1, 1)), rules: rules);
            var target = new CellCoord(20, 20);
            scene.Host.RequestScriptTeleport(scene.Npc, target, ChangeOfPlaceFlags.None, 0);
            Assert.IsTrue(scene.Host.NpcChangeOfPlaceWaits);
            var slot = GameSessionSaveSlot.QuickSave(directory);
            var placement = scene.Session.QueryActor();
            string? HostWaiting() => scene.Host.PendingScriptTeleports.Count > 0 ? AreaQuickSave.NpcTeleportWaiting
                : scene.Host.HasEnteredNotices ? AreaQuickSave.TileScriptWaiting : null;
            if (rules == RuleMode.Original)
            {
                var refused = AreaQuickSave.Save(scene.Session, placement, slot);
                Assert.IsFalse(refused.Saved, "the writer refuses a request waiting in the slot");
                StringAssert.Contains(refused.Status, AreaQuickSave.NpcTeleportWaiting);
            }
            var told = new List<AreaAiNotice>();
            Assert.IsNull(AreaQuickSave.SettleHeldWork(scene.Session, () =>
            {
                if (scene.Host.NpcChangeOfPlaceWaits)
                {
                    scene.Host.FlushHomecomings();
                    Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, scene.Session.ProcessChangeOfPlace(new SameMapPing()).Status);
                    scene.Host.PlaceTeleported(scene.Npc, target);
                }
                told.AddRange(scene.Host.TakeEnteredNotices());
            }, HostWaiting));
            Assert.IsTrue(told.Any(n => n.Npc == scene.Npc && n.Cell == target), "the tile's script is told before the save");
            Assert.IsFalse(scene.Host.HasEnteredNotices);
            Assert.IsTrue(AreaQuickSave.Save(scene.Session, placement, slot).Saved);
            using var loaded = AreaQuickSave.Load(slot, scene.Session, _ => null).Owner!;
            Assert.AreEqual(target, loaded.QueryNpcPlace(scene.Npc)!.Value.World);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class SameMapPing : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => true;
        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => new();
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => ChangeOfPlaceReadiness.Ready;
        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => new(request.Destination, NeighborDirection.XPlus, []);
        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => true;
    }

    [TestMethod]
    public void A_target_the_shown_map_cannot_hold_leaves_the_npc_where_it_stands_but_the_index_still_moves()
    {
        // Outside the 32 × 32 chart; on the hero's own cell.
        var outside = Open(Npc(Day | Night, [(10, 28), (99, 99)], 0, (1, 1), (1, 1)));
        Assert.IsTrue(outside.Host.RunWaypoints(outside.Npc));
        Assert.AreEqual((new CellCoord(10, 28), 0), (Cell(outside), outside.Host.RouteIndexOf(outside.Npc)));
        Assert.IsTrue(outside.Host.RunWaypoints(outside.Npc));
        Assert.AreEqual((new CellCoord(10, 28), 1), (Cell(outside), outside.Host.RouteIndexOf(outside.Npc)), "waypoint 1 lies off the chart: not held");
        StringAssert.Contains(outside.Host.TraceOf(outside.Npc)!.Route, "not held");

        var hero = Open(Npc(Day | Night, [(14, 20)], 0, (1, 1), (1, 1)));
        Assert.IsTrue(hero.Host.RunWaypoints(hero.Npc));
        Assert.AreEqual(NpcCell, Cell(hero), "the hero's cell is not taken");
    }

    // ARC-SCRIPT-3721: the homecoming waiting in the host's queue is in no save either; the settle makes it first.
    [TestMethod]
    public void A_homecoming_waiting_for_the_next_frame_counts_as_held_work_and_is_made_before_a_save()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1), teleportMap: 9), mapListed: map => map is Map or 9);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.IsTrue(scene.Host.NpcChangeOfPlaceWaits, "the queued request is held work");
        Assert.IsNull(AreaQuickSave.SettleHeldWork(scene.Session, () =>
        {
            if (scene.Host.NpcChangeOfPlaceWaits)
            {
                scene.Host.FlushHomecomings();
                Assert.AreEqual(ChangeOfPlaceRunStatus.Completed, scene.Session.ProcessChangeOfPlace(new SameMapPing()).Status);
            }
        }, () => scene.Host.NpcChangeOfPlaceWaits ? AreaQuickSave.NpcTeleportWaiting : null));
        Assert.AreEqual(0, scene.Host.PendingHomecomings.Count);
        Assert.IsFalse(scene.Host.NpcChangeOfPlaceWaits);
    }

    [TestMethod]
    public void A_teleport_map_of_another_map_asks_for_the_npcs_change_of_place_and_leaves_it_standing_until_the_ping()
    {
        // The row's own teleport map (the stored object's field 243) is the baseline.
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1), teleportMap: 9), mapListed: map => map is Map or 9);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc), "the original's step answers 1");
        Assert.AreEqual(NpcCell, Cell(scene), "the request moves nothing at once");
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "RequestTeleport to map 9 (20,20): queued");
        CollectionAssert.AreEqual(new[] { scene.Npc }, scene.Host.PendingHomecomings.ToArray());
        Assert.IsNull(scene.Session.QueryChangeOfPlace(), "Steamwoven makes the request with the next frame's flush");
        Assert.IsTrue(scene.Host.FlushHomecomings());
        var request = scene.Session.QueryChangeOfPlace()!;
        Assert.AreEqual((scene.Npc, ChangeOfPlaceCaller.NpcWaypoint, 9, new CellCoord(20, 20), ChangeOfPlaceFlags.None, false),
            (request.Entity, request.Caller, request.DestinationMap, request.Destination, request.Flags, request.IsPlayerCharacter), "WS6: the NPC alone, flags 0");
        Assert.AreEqual(0, scene.Host.PendingHomecomings.Count);
        Assert.AreEqual(0, scene.Session.QueryNpcPlaces(new SessionMapId(Map)).Count);
        Assert.IsFalse(scene.Host.FlushHomecomings(), "nothing left to ask for");
    }

    [TestMethod]
    public void The_sessions_teleport_map_wins_over_the_rows_and_a_map_the_viewer_does_not_list_drops_the_request()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), mapListed: map => map == Map);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.WriteRouteStep(scene.Session.Version, scene.Npc, Home, ensureTeleportMap: true).Disposition);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "RequestTeleport to map 9");
        Assert.IsFalse(scene.Host.FlushHomecomings(), "map 9 is not in the viewer's list: the project refuses the request (CD1)");
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "DestinationNotListed");
        Assert.IsNull(scene.Session.QueryChangeOfPlace());
        Assert.AreEqual(Home.RuntimeMap, scene.Session.QueryTeleportMap(scene.Npc), "a refused request leaves the tie as it is");
    }

    [TestMethod]
    public void The_first_step_of_a_leaderless_npc_writes_the_open_map_as_its_teleport_map_once()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)));
        Assert.IsNull(scene.Session.QueryTeleportMap(scene.Npc));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual(Map, scene.Session.QueryTeleportMap(scene.Npc), "WS3: the getter writes the open map while the field is 0");
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "[teleport map 1]");
        // The step that ends on the day or night flag writes it too (WS3, WS1); a later step never rewrites it.
        var flagless = Open(Npc(0, [(20, 20)], 0, (1, 1), (1, 1)));
        Assert.IsFalse(flagless.Host.RunWaypoints(flagless.Npc));
        Assert.AreEqual(Map, flagless.Session.QueryTeleportMap(flagless.Npc));
        var version = flagless.Session.Version;
        flagless.Host.RunWaypoints(flagless.Npc);
        Assert.AreEqual(version, flagless.Session.Version, "written once");
        // An NPC with no waypoint list still gets the tie from the standpoint step (the getter's second caller).
        var none = Open(Npc(0, [], 0, (10, 20), (10, 20)));
        none.Host.RunStandpoints(none.Npc);
        Assert.AreEqual(Map, none.Session.QueryTeleportMap(none.Npc), "the standpoint step is a getter caller too");
    }

    // ARC-DEV-206 (B25, GR12): every relocation of an NPC the host moves tells the viewer the cell it stands on, for the tile's script.
    [TestMethod]
    public void A_relocation_and_a_step_of_an_npc_the_host_moves_tell_the_viewer_the_cell_entered()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)));
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        var relocated = scene.Host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        Assert.AreEqual((scene.Npc, new CellCoord(20, 20)), (relocated.Single().Npc, relocated.Single().Cell!.Value), "the route's relocation");
        Assert.IsTrue(scene.Host.BeginStep(scene.Npc, new CellCoord(21, 20), running: false) > 0);
        var stepped = scene.Host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        Assert.AreEqual((scene.Npc, new CellCoord(21, 20)), (stepped.Single().Npc, stepped.Single().Cell!.Value), "the step into the next cell");
        scene.Host.PushSlide(scene.Npc, new CellCoord(22, 20), 100, 1000);
        var slid = scene.Host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        Assert.AreEqual((scene.Npc, new CellCoord(22, 20)), (slid.Single().Npc, slid.Single().Cell!.Value), "a knockback's slide");
        // ARC-SCRIPT-6942 (0x42FA50, 0x43E770, 0x444270): the notification of a push has no life test, a step's critter lives.
        Assert.AreEqual((true, false), (slid.Single().Body, stepped.Single().Body), "the tile's script runs for a pushed body too");
    }

    [TestMethod]
    public void A_companions_waypoint_relocation_tells_the_cell_it_landed_on_for_the_tile_script()
    {
        // ARC-DEV-328: the relocation is a move of the original (0x4ACBB0 ends in 0x43E770), which notifies the tile's script; the drive's own steps are told by its evidence.
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), companion: true);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual(new CellCoord(20, 20), scene.Walks.Cells[scene.Npc]);
        var landed = scene.Host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        Assert.AreEqual((scene.Npc, new CellCoord(20, 20)), (landed.Single().Npc, landed.Single().Cell!.Value));
    }

    // ARC-DEV-298 (B25, GR12): a companion the host pushes lands on a cell like an NPC does, so the viewer is told the cell for the tile's script.
    [TestMethod]
    public void A_pushed_companion_tells_the_cell_it_landed_on()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), companion: true);
        Assert.IsTrue(scene.Host.PushSlide(scene.Npc, new CellCoord(22, 20), 100, 1000));
        Assert.AreEqual(new CellCoord(22, 20), scene.Walks.Cells[scene.Npc]);
        var landed = scene.Host.DrainNotices().Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        Assert.AreEqual((scene.Npc, new CellCoord(22, 20)), (landed.Single().Npc, landed.Single().Cell!.Value));
        Assert.IsTrue(landed.Single().Body, "for a dead one too");
    }

    [TestMethod]
    public void A_former_follower_on_the_map_it_is_tied_to_is_put_on_its_waypoint_through_its_walk()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), companion: true);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual(new CellCoord(20, 20), scene.Walks.Cells[scene.Npc], scene.Host.TraceOf(scene.Npc)?.Route);
        Assert.AreEqual(0, scene.Host.PendingHomecomings.Count);
        Assert.AreEqual(Map, scene.Session.QueryTeleportMap(scene.Npc));
    }

    [TestMethod]
    public void A_former_follower_tied_to_another_map_is_sent_home_by_a_request_and_a_following_one_takes_no_step()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), companion: true, mapListed: map => map is Map or 9);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.WriteRouteStep(scene.Session.Version, scene.Npc, Home, ensureTeleportMap: true).Disposition);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.AreEqual(NpcCell, scene.Walks.Cells[scene.Npc], "it stands where it was until the ping");
        Assert.IsTrue(scene.Host.FlushHomecomings());
        Assert.AreEqual((scene.Npc, 9), (scene.Session.QueryChangeOfPlace()!.Entity, scene.Session.QueryChangeOfPlace()!.DestinationMap));

        // The hero's follower has a leader: the standpoint step is not its own and nothing is asked.
        var led = Open(Npc(0, [], 0, (1, 1), (1, 1)), companion: true, led: true, mapListed: map => map is Map or 9);
        Assert.AreEqual(GameSessionDisposition.Changed, led.Session.WriteRouteStep(led.Session.Version, led.Npc, Home, ensureTeleportMap: true).Disposition);
        led.Host.RunStandpoints(led.Npc);
        Assert.AreEqual(0, led.Host.PendingHomecomings.Count);
        Assert.AreEqual(NpcCell, led.Walks.Cells[led.Npc]);
    }

    [TestMethod]
    public void A_former_follower_waits_for_the_slot_and_a_rebuilt_host_keeps_it_in_Steamwoven_but_overwrites_in_the_Original_setting()
    {
        var steamwoven = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), mapListed: map => map is Map or 9);
        Assert.AreEqual(GameSessionDisposition.Changed, steamwoven.Session.WriteRouteStep(steamwoven.Session.Version, steamwoven.Npc, Home, ensureTeleportMap: true).Disposition);
        Assert.IsTrue(steamwoven.Host.RunWaypoints(steamwoven.Npc));
        Assert.IsTrue(steamwoven.Host.RunWaypoints(steamwoven.Npc), "the same NPC asking again keeps one request");
        Assert.AreEqual(1, steamwoven.Host.PendingHomecomings.Count);
        // The slot holds a request already (a hero's, or another NPC's): the NPC's waits for the next frame.
        Assert.IsTrue(steamwoven.Session.RequestChangeOfPlace(Entity(5), ChangeOfPlaceCaller.NpcWaypoint, 9, new(1, 1), ChangeOfPlaceFlags.None, 0, _ => true).Accepted);
        Assert.IsFalse(steamwoven.Host.FlushHomecomings(), "the slot is not free");
        Assert.AreEqual(Entity(5), steamwoven.Session.QueryChangeOfPlace()!.Entity, "nothing was lost");
        Assert.AreEqual(1, steamwoven.Host.PendingHomecomings.Count);
        // The queue is the scene's: a host built again goes on with it (a companion that went home rebuilds the host).
        var rebuilt = steamwoven.Rebuild();
        Assert.AreEqual(1, rebuilt.PendingHomecomings.Count);
        Assert.IsFalse(rebuilt.FlushHomecomings(), "the rebuilt host sees the same slot and the same waiting request");
        Assert.AreEqual(1, rebuilt.PendingHomecomings.Count);

        // The Original setting makes the request at once, over a pending one (RL21: the first is lost).
        var original = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), rules: RuleMode.Original, mapListed: map => map is Map or 9);
        Assert.AreEqual(GameSessionDisposition.Changed, original.Session.WriteRouteStep(original.Session.Version, original.Npc, Home, ensureTeleportMap: true).Disposition);
        Assert.IsTrue(original.Session.RequestChangeOfPlace(Entity(5), ChangeOfPlaceCaller.NpcWaypoint, 9, new(1, 1), ChangeOfPlaceFlags.None, 0, _ => true).Accepted);
        Assert.IsTrue(original.Host.RunWaypoints(original.Npc));
        StringAssert.Contains(original.Host.TraceOf(original.Npc)!.Route, $"Overwrote (lost {Entity(5)})");
        Assert.AreEqual(original.Npc, original.Session.QueryChangeOfPlace()!.Entity);
        Assert.AreEqual(0, original.Host.PendingHomecomings.Count);
    }

    // ARC-AI-1316 (VAG5, owner decision 2026-11-12, option B): a pending hero request is never replaced by an NPC's homecoming: Original refuses it, Steamwoven holds it back for a free slot.
    // (The two-NPC rule, Original replaces and Steamwoven waits, is covered by A_former_follower_waits_for_the_slot... above.)
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_pending_hero_request_is_never_replaced_by_an_npcs_homecoming_in_either_setting(RuleMode rules)
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)), rules: rules, mapListed: map => map is Map or 9);
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.WriteRouteStep(scene.Session.Version, scene.Npc, Home, ensureTeleportMap: true).Disposition);
        Assert.IsTrue(scene.Session.RequestHeroChangeOfPlace(ChangeOfPlaceCaller.TeleportSpell, 9, new(1, 1), ChangeOfPlaceFlags.None, 0, _ => true).Accepted);
        Assert.IsTrue(scene.Host.RunWaypoints(scene.Npc));
        Assert.IsFalse(scene.Host.FlushHomecomings(), "the hero's pending request refuses the NPC's (or holds it back)");
        Assert.IsTrue(scene.Session.QueryChangeOfPlace()!.IsPlayerCharacter, "the hero's request stays in the slot");
        if (rules == RuleMode.Original) StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "RefusedLocalPlayerPending");
        else Assert.AreEqual(1, scene.Host.PendingHomecomings.Count, "Steamwoven keeps the NPC's request for a free slot");
    }

    [TestMethod]
    public void A_hidden_or_unreadable_npc_has_no_route_step()
    {
        var hidden = Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)) with { EffectiveFields = [.. Npc(Day | Night, [(20, 20)], 0, (1, 1), (1, 1)).EffectiveFields.Where(f => f.Slot != 18), Field(18, 0x2)] };
        var scene = Open(hidden);
        Assert.IsFalse(scene.Host.RunWaypoints(scene.Npc));
        scene.Host.RunStandpoints(scene.Npc);
        Assert.AreEqual(NpcCell, Cell(scene), "switched off: the original's step answers 0 and moves nothing");

        // A waypoint stored as three words is a route the reader refuses: no step, no exception.
        var bad = Npc(Day | Night, [], 0, (1, 1), (1, 1));
        bad = bad with { EffectiveFields = [.. bad.EffectiveFields.Where(f => f.Slot != 76), new(76, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(0, [1, 2, 3])], null)] };
        var unreadable = Open(bad);
        Assert.IsFalse(unreadable.Host.RunWaypoints(unreadable.Npc));
        unreadable.Host.RunStandpoints(unreadable.Npc);
        Assert.AreEqual(NpcCell, Cell(unreadable));
        Assert.IsNull(unreadable.Host.RouteIndexOf(unreadable.Npc));
    }

    // ---- ARC-DEV-170 (B06): the unforced pass, the routine of a leaderless NPC ----

    internal static int Walk(Scene scene, Func<bool> done, int limit = 2000)
    {
        var frames = new Arcanum.World.FrameStep(scene.Session, AreaAiTestSteps.NoAi).WithAi(scene.Host);
        var n = 0;
        for (; n < limit && !done(); n++) frames.AdvanceHost(50);
        return n;
    }

    [TestMethod]
    public void The_routine_starts_a_walk_to_the_waypoint_and_the_npc_arrives_on_its_tile()
    {
        var scene = Open(Npc(Day | Night, [(20, 20), (30, 20)], 0, (1, 1), (1, 1)));
        scene.Host.RunRoutine(scene.Npc);
        var run = scene.Host.RunOf(scene.Npc);
        Assert.AreEqual(Arcanum.Simulation.Goals.GoalType.MoveNearTile, run?.Bottom.Goal, scene.Host.TraceOf(scene.Npc)?.Route);
        Assert.AreEqual(new CellCoord(20, 20), run!.Bottom.Tile);
        Assert.AreEqual(NpcCell, Cell(scene), "starting the walk moves nothing at once");
        var frames = Walk(scene, () => scene.Host.RunOf(scene.Npc) is null && Cell(scene) != NpcCell);
        Assert.AreEqual(new CellCoord(20, 20), Cell(scene), $"the walk ended on the exact tile after {frames} frames: {scene.Host.TraceOf(scene.Npc)?.Step}");
        Assert.IsNull(scene.Host.RunOf(scene.Npc));
        // The next pass: the NPC stands on the waypoint (within 3), so the index moves on and the walk goes to the next waypoint.
        scene.Host.RunRoutine(scene.Npc);
        Assert.AreEqual(new CellCoord(30, 20), scene.Host.RunOf(scene.Npc)?.Bottom.Tile, scene.Host.TraceOf(scene.Npc)?.Route);
        Assert.AreEqual(1, scene.Host.RouteIndexOf(scene.Npc));
    }

    [TestMethod]
    public void A_second_routine_pass_while_the_npc_walks_to_the_same_tile_changes_nothing_and_a_new_tile_retargets_the_run()
    {
        var scene = Open(Npc(Day | Night, [(20, 20), (30, 20)], 0, (1, 1), (1, 1)));
        scene.Host.RunRoutine(scene.Npc);
        var handle = scene.Host.RunOf(scene.Npc)!.Handle;
        scene.Host.RunRoutine(scene.Npc);
        Assert.AreEqual(handle, scene.Host.RunOf(scene.Npc)!.Handle, "the same run");
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "already walking there");
    }

    [TestMethod]
    public void A_routine_pass_that_names_another_tile_retargets_the_walk_already_running()
    {
        // Waypoints by day only: at noon the walk goes to the waypoint; at night the waypoint step answers 0, the standpoint step names another tile and the same run is retargeted.
        var scene = Open(Npc(Day, [(20, 20)], 0, (12, 28), (12, 28)));
        void JumpToHour(int hour)
        {
            var now = scene.Session.QueryClockSnapshot();
            var delta = ((hour - now.Hour + 24) % 24) * 3_600_000L;
            Assert.AreEqual(ClockMutationDisposition.Changed, scene.Session.JumpClocks(now.Token, Math.Max(delta, 1)).Disposition);
            Assert.AreEqual(hour, scene.Session.QueryClockSnapshot().Hour);
        }
        JumpToHour(12);
        scene.Host.RunRoutine(scene.Npc);
        var handle = scene.Host.RunOf(scene.Npc)!.Handle;
        Assert.AreEqual(new CellCoord(20, 20), scene.Host.RunOf(scene.Npc)!.Bottom.Tile);
        JumpToHour(3);
        scene.Host.RunRoutine(scene.Npc);
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "retargeted");
        Assert.AreEqual(handle, scene.Host.RunOf(scene.Npc)!.Handle, "the same run");
        Assert.AreEqual(new CellCoord(12, 28), scene.Host.RunOf(scene.Npc)!.Bottom.Tile, "its destination is the standpoint now");
    }

    [TestMethod]
    public void The_routine_walks_to_the_standpoint_when_there_is_no_waypoint_list_and_stands_still_at_it()
    {
        var scene = Open(Npc(0, [], 0, (16, 20), (16, 20)));
        scene.Host.RunRoutine(scene.Npc);
        Assert.AreEqual(new CellCoord(16, 20), scene.Host.RunOf(scene.Npc)?.Bottom.Tile, scene.Host.TraceOf(scene.Npc)?.Route);
        Walk(scene, () => scene.Host.RunOf(scene.Npc) is null && Cell(scene) != NpcCell);
        Assert.AreEqual(new CellCoord(16, 20), Cell(scene));
        scene.Host.RunRoutine(scene.Npc);
        Assert.IsNull(scene.Host.RunOf(scene.Npc), "at its standpoint nothing starts");
    }

    [TestMethod]
    public void The_routine_of_an_npc_with_another_teleport_map_starts_nothing()
    {
        var scene = Open(Npc(Day | Night, [(20, 20)], 0, (16, 20), (16, 20), teleportMap: 7));
        scene.Host.RunRoutine(scene.Npc);
        Assert.IsNull(scene.Host.RunOf(scene.Npc));
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "NoStep", "the unforced step ran and answered 0 for the other map");
    }

    // ---- ARC-AI-1313 (VAG2, VA19): the wander start of the standpoint step ----

    private const uint Wanders = NpcRouteFlags.Wanders, WandersInDark = NpcRouteFlags.WandersInDark;

    [TestMethod]
    public void A_wanderer_at_its_standpoint_starts_the_wander_goal_tethered_to_it_in_both_passes_and_a_plain_npc_starts_none()
    {
        foreach (var (flags, goal) in new[] { (Wanders, Arcanum.Simulation.Goals.GoalType.Wander), (WandersInDark, Arcanum.Simulation.Goals.GoalType.WanderSeekDarkness) })
        {
            var forced = Open(Npc(flags, [], 0, (10, 20), (10, 20)));
            forced.Host.RunStandpoints(forced.Npc);
            var run = forced.Host.RunOf(forced.Npc);
            Assert.AreEqual(goal, run?.Bottom.Goal, forced.Host.TraceOf(forced.Npc)?.Route);
            Assert.AreEqual(new CellCoord(10, 20), run!.Bottom.Tile, "the tether is the standpoint");
            Assert.AreEqual(NpcRouteRules.WanderRadius, run.Bottom.Range);
            StringAssert.Contains(forced.Host.TraceOf(forced.Npc)!.Route, $"[wander: started goal {(int)goal}]");

            var unforced = Open(Npc(flags, [], 0, (10, 20), (10, 20)));
            unforced.Host.RunRoutine(unforced.Npc);
            Assert.AreEqual(goal, unforced.Host.RunOf(unforced.Npc)?.Bottom.Goal, unforced.Host.TraceOf(unforced.Npc)?.Route);
        }
        var plain = Open(Npc(0, [], 0, (10, 20), (10, 20)));
        plain.Host.RunStandpoints(plain.Npc);
        plain.Host.RunRoutine(plain.Npc);
        Assert.IsNull(plain.Host.RunOf(plain.Npc), "no wander flag: no wander");
    }

    [TestMethod]
    public void A_wanderer_that_already_runs_a_goal_is_given_no_second_one_and_a_far_wanderer_walks_to_its_standpoint_first()
    {
        var busy = Open(Npc(Wanders, [], 0, (10, 20), (10, 20)));
        busy.Host.RunStandpoints(busy.Npc);
        var first = busy.Host.RunOf(busy.Npc)!.Handle;
        busy.Host.RunStandpoints(busy.Npc);
        Assert.AreEqual(first, busy.Host.RunOf(busy.Npc)!.Handle, "the starter finds a main run (0x423300) and starts nothing");
        StringAssert.Contains(busy.Host.TraceOf(busy.Npc)!.Route, "already runs a goal");
        var far = Open(Npc(Wanders, [], 0, (20, 25), (20, 25)));
        far.Host.RunRoutine(far.Npc);
        Assert.AreEqual(Arcanum.Simulation.Goals.GoalType.MoveNearTile, far.Host.RunOf(far.Npc)?.Bottom.Goal, "outside its radius it walks to the standpoint (VA19)");
    }

    [TestMethod]
    public void A_wanderer_moves_about_within_four_tiles_of_its_standpoint_over_many_passes()
    {
        var scene = Open(Npc(Wanders, [], 0, (10, 20), (10, 20)));
        var seen = new HashSet<CellCoord>();
        for (var pass = 0; pass < 12; pass++)
        {
            scene.Host.RunRoutine(scene.Npc);
            Walk(scene, () => scene.Host.RunOf(scene.Npc) is null, limit: 400);
            var at = Cell(scene);
            seen.Add(at);
            Assert.IsTrue(Math.Max(Math.Abs(at.X - 10), Math.Abs(at.Y - 20)) <= NpcRouteRules.WanderRadius, $"pass {pass}: {at} is within the radius: {scene.Host.TraceOf(scene.Npc)?.Route}");
        }
        Assert.IsTrue(seen.Count > 1 || seen.Single() != NpcCell, "the wanderer moved off its first tile at least once");
        Assert.IsTrue(scene.Session.QueryNpcPlaces(new SessionMapId(Map)).Count > 0, "the session keeps the place the wanderer walked to");
    }

    [TestMethod]
    public void A_wanderer_that_shares_its_tile_with_the_hero_alone_still_wanders_because_the_finder_looks_for_another_npc()
    {
        // 0x435E60 → 0x436720 (ARC-AI-1315's finder): a blocker must be another NPC (object type 16) that is living and not busy, so a hero on the tile does not stop the start.
        // (The asked-to-move branch with two NPCs is the finder's and the please-move goal's own tests, ARC-AI-1315.)
        var scene = Open(Npc(Wanders, [], 0, (10, 20), (10, 20)), hero: () => NpcCell);
        scene.Host.RunStandpoints(scene.Npc);
        StringAssert.Contains(scene.Host.TraceOf(scene.Npc)!.Route, "[wander: started goal 65]");
        Assert.AreEqual(Arcanum.Simulation.Goals.GoalType.Wander, scene.Host.RunOf(scene.Npc)?.Bottom.Goal);
    }
}
