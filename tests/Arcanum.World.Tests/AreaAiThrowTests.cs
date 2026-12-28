using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World;
using Arcanum.Simulation.Goals;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-113 (NPC AI slice I10, the throw goal 37): the AI host's throw over invented rows, no original data: a human NPC (0) at
/// world cell (10, 20) with every primary stat 20 and 5 points of throwing, wielding a throwing dagger (1: weapon flag 0x200
/// "default throws", weight 15, damage 2..6) in its weapon slot; the hero stands at (14, 20). The attack starter takes the dagger for
/// a throw goal at the hero's tile, the stand-in throw animation plays and at its action frame the session decides the throw, lands the
/// dagger and the goal ends.
/// </summary>
[TestClass]
public sealed partial class AreaAiThrowTests
{
    private const int DaggerPrototype = 6072;
    private static readonly SessionItemKind Dagger = new(SessionItemType.Weapon, DaggerPrototype, 4100, 4101);
    private static readonly CellCoord HeroCell = new(14, 20), NpcCell = new(10, 20), VictimCell = new(12, 20);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    // A weapon (type 5) wielded (location 1004): weapon flags 0x200 (default throws), weight 15, normal damage 2..6, range 1, no
    // ammunition, no projectile art.
    private static AreaObjectRecord Item(int index, uint weaponFlags = 0x200, long weight = 15) => new(Key(index), 0, 5, DaggerPrototype, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(38, weight), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 1004), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, weaponFlags), Field(61, 0), Field(62, 0), Array(63, 2, 0, 0, 0, 0), Array(64, 6, 0, 0, 0, 0), Array(65, 0, 0, 0, 0, 0),
            Field(66, 10), Field(67, 0), Field(68, 1), Field(69, 0), Field(70, 0), Field(71, 0), Field(72, 10000), Field(73, 0), Field(74, -1),
            Field(76, 0), Field(77, 0), Field(78, 0), Field(79, 0), Field(80, 0), Field(81, 0),
        ], true, true, true);

    // A human NPC (type 16, no monster flags) with every primary stat 20, level 1, throwing 5 points, 20 hit points, at world cell (10, 20).
    private static AreaObjectRecord Npc(int index, CellCoord? at = null, (int X, int Y)? offset = null) => new(Key(index), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, (at ?? NpcCell).X, (at ?? NpcCell).Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), .. (offset is { } o ? new[] { Field(2, o.X), Field(3, o.Y) } : []), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0),
            Array(92),
        ], true, true, true);

    // ARC-DEV-258 (MIG13 S14n): a grenade, a generic item (type 14) the NPC carries in its list (no inventory location).
    private static readonly SessionItemKind GrenadeKind = new(SessionItemType.Generic, 5640, 4102, 4103);
    private static AreaObjectRecord Grenade(int index, long genericFlags = 0x1, long weight = 3) => new(Key(index), 0, 14, 5640, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(38, weight), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, genericFlags), Field(60, 0), Field(61, 1),
        ], true, true, true);

    private sealed record Scene(GameSessionOwner Session, AreaAiHost Host, string Npc, string Item) { public AreaCombatHost? Combat { get; init; } public AreaInventoryHost? Inventory { get; init; } }

    // ARC-COMBAT-2425: a line-of-fire map whose only object is the victim NPC standing on the line from the thrower to the hero's tile: the original names the critter a throw is launched at only as the line's
    // blocker on an earlier tile (TW10), never the critter on the target tile.
    private sealed class Line(AreaObjectRecord victim) : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Contains(CellCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < 32 && tile.Y < 32;
        public CellCoord? Step(CellCoord from, int rotation) => new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y) is var next && Contains(next) ? next : null;
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => tile == VictimCell ? [new(victim, false, 0)] : [];
    }

    private static Scene Open(uint weaponFlags = 0x200, bool grenade = false, long grenadeFlags = 0x1, Func<string, SessionShot, CellCoord, CellCoord, bool>? launch = null, ulong seed = 0, long weight = 15,
        ISessionItemScriptHost? itemScripts = null, int[]? daggerScripts = null, bool victim = false, long grenadeWeight = 3, (int X, int Y)? shooterOffset = null, Func<ILineOfFireMap<AreaObjectRecord>>? lineOf = null, GameSessionLimits? limits = null,
        Func<AreaObjectRecord, AreaObjectAttackTarget?>? objectTarget = null, Func<string, SessionShot, CellCoord, CellCoord, AreaObjectRecord?, bool>? launchAt = null)
    {
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(1), HeroCell, NeighborDirection.XPlus), Hero: hero, Limits: limits) { RandomSeed = seed });
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        var victimRow = Npc(3, VictimCell);
        var shooterRow = Npc(0, null, shooterOffset);
        var rows = (grenade ? new[] { shooterRow, Item(1, weaponFlags, weight), Grenade(2, grenadeFlags, grenadeWeight) } : new[] { shooterRow, Item(1, weaponFlags, weight) }).Concat(victim ? [victimRow] : []).ToArray();
        var map = new AreaInventoryMap(1,
            new([new SessionSeedHolder(Entity(0), SessionHolderKind.Npc, false, false, [], grenade ? [Entity(1), Entity(2)] : [Entity(1)]), .. victim ? [new SessionSeedHolder(Entity(3), SessionHolderKind.Npc, false, false, [], [])] : new SessionSeedHolder[0]],
                grenade ? [new SessionSeedItem(Entity(1), new(Dagger, 15, 0, 1004, null, daggerScripts ?? []), null), new SessionSeedItem(Entity(2), new(GrenadeKind, (int)grenadeWeight, 0, 0, null, []), null)]
                    : [new SessionSeedItem(Entity(1), new(Dagger, 15, 0, 1004, null, daggerScripts ?? []), null)]),
            rows.ToDictionary(row => Entity(row.Key.SourceIndex)));
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 32; x++) for (var y = 0; y < 32; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
        var empty = AreaAiEmptyScene.On(1, new AreaChart(0, 0, new(0, 0), "TEST"), steps, victim ? [new(Entity(0), shooterRow, NpcCell), new(Entity(3), victimRow, VictimCell)] : [new(Entity(0), shooterRow, NpcCell)], combat, () => HeroCell);
        var scene = empty with
        {
            ObjectTarget = objectTarget, LaunchThrown = launchAt ?? (launch is null ? null : (who, shot, from, to, _) => launch(who, shot, from, to)), LineOfFire = lineOf ?? (victim ? () => new Line(victimRow) : empty.LineOfFire),
            Shared = empty.Shared with { NpcSheet = entity => combat.Fields(entity) is { } fields ? AreaAdvancement.Npc(entity, fields, _ => null) : null },
        };
        var host = new AreaAiHost(session, scene, new AreaEventWorld(() => combat, () => null, itemScripts: () => itemScripts), new AreaCombatWorld(1, () => [], _ => null));
        return new(session, host, Entity(0), Entity(1)) { Combat = combat, Inventory = inventory };
    }

    // Steps the host frame by frame (50 ms) until the NPC's run ends; the notices it gave.
    private static List<AreaAiNotice> Run(AreaAiHost host, string npc)
    {
        var notices = new List<AreaAiNotice>();
        var now = 0L;
        for (var frame = 0; frame < 200 && (frame == 0 || host.RunOf(npc) is not null); frame++)
        {
            host.Frames().AdvanceHost(50); now += 50;
            notices.AddRange(host.DrainNotices());
        }
        Assert.IsNull(host.RunOf(npc), "the throw run ended");
        return notices;
    }

    [TestMethod]
    public void The_attack_starter_throws_the_default_throws_dagger_at_the_heros_tile_and_it_lands()
    {
        var (session, host, npc, dagger) = Open();
        Assert.AreEqual(dagger, host.ThrowableWeapon(npc), "the wielded dagger default-throws");
        var started = session.Version;
        host.PerformAttack(npc, AiSchedulerRules.Pc);
        var run = host.RunOf(npc) ?? throw new AssertFailedException($"no run: {host.TraceOf(npc)?.Perform}");
        Assert.AreEqual(GoalType.ThrowItem, run.Bottom.Goal, "the attack starter starts the throw goal 37 (TW1)");
        Assert.AreEqual((dagger, (CellCoord?)HeroCell), (run.Bottom.Item, run.Bottom.Tile), "with the item and the target's location");
        Assert.AreEqual(3, host.AnimationPriority(npc), "goal 37's priority");
        Assert.AreEqual(started, session.Version, "the unwield changes nothing until the throw (TA1: a lost object otherwise)");
        Assert.AreEqual(dagger, host.ThrowableWeapon(npc), "the dagger stays wielded until the throw");

        var thrown = Run(host, npc).Single(n => n.Kind == AreaAiNoticeKind.Throw);
        var result = thrown.Throw ?? throw new AssertFailedException(host.TraceOf(npc)?.Throw ?? "no throw");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), host.TraceOf(npc)?.Throw);
        // ARC-COMBAT-2425 (TW10, TW11): the throw goal holds the hero's location and no object, and the line of fire never names the critter on the target tile: nothing is struck, the dagger lands there.
        Assert.AreEqual((dagger, (string?)null), (thrown.Item, thrown.Target), "the hero on the target tile is not named as the struck object");
        // ARC-COMBAT-2523 (TW11): the throw at a location still rolls a hit (distance, line-of-fire cost, tile light, thrower flags); a hit strikes nothing and lands on the tile.
        Assert.AreEqual(AttackOutcome.Hit, result.Attack?.Resolution?.Outcome, "the location roll decided a hit");
        Assert.IsNull(result.Attack!.Life, "a hit at a location strikes no critter");
        Assert.AreEqual(HeroCell, result.Landed ?? throw new AssertFailedException("the dagger did not land"), "the dagger lands on the target tile");
        Assert.IsNull(host.ThrowableWeapon(npc), "the dagger left the NPC");
        Assert.IsTrue(host.DrainNotices().Count == 0 && host.TraceOf(npc)!.Throw!.StartsWith("throw ", StringComparison.Ordinal));
        Assert.AreEqual(AiExecutorReason.Thrown, host.TraceOf(npc)!.Reason, "the goal ends through the end step after the throw");
    }

    private sealed class Offscreen : IAreaRestockScreen
    {
        public int? ShownMap => 1;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (0, 0);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    // ARC-MAGIC-5723 (TW1, TW3, TW6): the NPC throws what it holds now: its own thrown dagger and grenade it took up again, which the session lists as added items.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_thrown_item_the_npc_picked_up_again_is_thrown_again(bool generic)
    {
        var scene = Open(grenade: true);
        var (session, host, npc, dagger) = scene;
        var item = generic ? Entity(2) : dagger;
        var restock = new AreaRestockHost(session, scene.Inventory!, null, new Offscreen());
        var world = new AreaEventWorld(() => scene.Combat, () => null, restock: () => restock);
        for (var throws = 1; throws <= 3; throws++)
        {
            if (!generic) Assert.AreEqual(dagger, host.ThrowableWeapon(npc), $"throw {throws}: the wielded dagger default-throws");
            Assert.IsTrue(host.ThrowItem(npc, item, HeroCell), $"throw {throws}: {host.TraceOf(npc)?.Throw}");
            Assert.IsFalse(session.QueryHolderItems(npc)!.Any(held => held.Entity == item), $"throw {throws}: it left the list");
            Assert.IsNotNull(session.QueryMapInventory(new(1))!.Ground.SingleOrDefault(ground => ground.Item.Entity == item), $"throw {throws}: one item on the ground");
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItemByNpc(session.Version, npc, item, _ => SessionInsertVerdict.Accepted).Disposition);
            Assert.AreEqual(GameSessionFailure.None, session.RewieldNpc(session.Version, npc, true, world).Failure);
        }
    }

    // ARC-MAGIC-5723: a throw the ground store has no room for would fail every time, so the NPC attacks with the dagger instead.
    [TestMethod]
    public void A_dagger_the_ground_store_has_no_room_for_is_an_attack()
    {
        var scene = Open(grenade: true, limits: new GameSessionLimits(maxPcItems: 1));
        var (session, host, npc, dagger) = scene;
        var restock = new AreaRestockHost(session, scene.Inventory!, null, new Offscreen());
        var world = new AreaEventWorld(() => scene.Combat, () => null, restock: () => restock);
        void Take(string item) => Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItemByNpc(session.Version, npc, item, _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell));
        Take(dagger);
        Assert.AreEqual(GameSessionFailure.None, session.RewieldNpc(session.Version, npc, true, world).Failure);
        Assert.AreEqual(dagger, host.ThrowableWeapon(npc), "there is room for one item");
        // The grenade taken up again and thrown again is the one ground record the bound allows.
        Assert.IsTrue(host.ThrowItem(npc, Entity(2), HeroCell));
        Take(Entity(2));
        Assert.IsTrue(host.ThrowItem(npc, Entity(2), HeroCell), host.TraceOf(npc)?.Throw);
        Assert.IsNull(host.ThrowableWeapon(npc));
        host.PerformAttack(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(GoalType.Attack, (host.RunOf(npc) ?? throw new AssertFailedException($"no run: {host.TraceOf(npc)?.Perform}")).Bottom.Goal, "an attack, not a throw");
    }

    // ARC-SCRIPT-2397 (IV21, IV22): a switched-off default-throws weapon is refused by the throw node, so the starter attacks with it instead of repeating a throw that always fails.
    [TestMethod]
    public void A_switched_off_default_throws_dagger_is_not_a_throw_but_an_attack()
    {
        var (session, host, npc, dagger) = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [new(session.QueryActor().Map, SessionItemOff.Key(dagger), 1)]).Disposition);
        Assert.IsNull(host.ThrowableWeapon(npc));
        host.PerformAttack(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(GoalType.Attack, (host.RunOf(npc) ?? throw new AssertFailedException($"no run: {host.TraceOf(npc)?.Perform}")).Bottom.Goal, "an attack, not a throw");
    }

    [TestMethod]
    public void A_weapon_without_the_default_throws_flag_is_not_thrown()
    {
        var (_, host, npc, _) = Open(weaponFlags: 0);
        Assert.IsNull(host.ThrowableWeapon(npc));
        host.PerformAttack(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(GoalType.Attack, (host.RunOf(npc) ?? throw new AssertFailedException($"no run: {host.TraceOf(npc)?.Perform}")).Bottom.Goal,
            "an attack, not a throw");
    }

    [TestMethod]
    public void A_throw_of_an_item_the_npc_does_not_hold_fails()
    {
        var (session, host, npc, _) = Open();
        var before = session.Version;
        Assert.IsFalse(host.ThrowItem(npc, Entity(9), HeroCell), "an item the NPC does not hold (AG10)");
        Assert.IsFalse(host.ThrowItem(Entity(9), Entity(1), HeroCell), "a thrower the host does not walk");
        Assert.AreEqual(before, session.Version);
    }

    [TestMethod]
    public void A_throw_at_an_empty_tile_rolls_a_location_hit_and_lands_the_dagger_there()
    {
        var (session, host, npc, dagger) = Open();
        var draws = session.QueryRandom().Draws;
        var tile = new CellCoord(12, 22);
        Assert.IsTrue(host.ThrowItem(npc, dagger, tile));
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        Assert.AreEqual(((string?)null, (AttackOutcome?)AttackOutcome.Hit, (CellCoord?)tile), (thrown.Target, thrown.Throw!.Attack?.Resolution?.Outcome, thrown.Throw.Landed));
        Assert.IsNull(thrown.Throw.Attack!.Life, "a hit at a location strikes no critter");
        // ARC-COMBAT-5012: the notice carries the thrown item's prototype read before the throw (a made item that left the list is no longer found by its holder).
        Assert.AreEqual((int?)DaggerPrototype, thrown.ThrownPrototype, "the thrown item's prototype is read before the throw");
        Assert.IsTrue(session.QueryRandom().Draws > draws, "the location roll draws from the stream (ARC-COMBAT-2523, TW11)");
        Assert.IsNull(host.ThrowableWeapon(npc));
    }

    [TestMethod]
    public void A_thrown_grenade_flies_as_a_shot_the_viewer_launches_and_lands()
    {
        var launched = new List<(string Thrower, SessionShot Shot, CellCoord From, CellCoord To)>();
        var (session, host, npc, _) = Open(grenade: true, launch: (who, shot, from, to) => { launched.Add((who, shot, from, to)); return true; });
        var grenade = Entity(2);
        var draws = session.QueryRandom().Draws;
        var tile = new CellCoord(14, 20);
        Assert.IsTrue(host.ThrowItem(npc, grenade, tile), host.TraceOf(npc)?.Throw);
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        var shot = thrown.Throw!.Shots.Single();
        Assert.AreEqual((npc, shot, NpcCell, tile), launched.Single(), "the viewer is asked to fly the shot from the thrower's tile to the location");
        Assert.AreEqual((AttackOutcome?)AttackOutcome.Hit, thrown.Throw.Attack?.Resolution?.Outcome, "the location roll decided a hit; the grenade's flight carries the check for a stray strike (ARC-COMBAT-2523, TW11; ARC-COMBAT-2693)");
        Assert.IsTrue(session.QueryRandom().Draws > draws, "the location roll draws from the stream");
        Assert.IsTrue(session.QueryItemInFlight(grenade), "the grenade flies, hidden");
        // ARC-SCRIPT-2386 (IV15, 0x4B3C00 sets the off flag, 0x4B2690 clears it): the flight is the flag, with no record written.
        Assert.IsTrue(session.QueryItemOff(session.QueryActor().Map, grenade, dataOff: false), "a thrown item in flight is switched off");
        Assert.IsNull(session.QueryObjectChange(session.QueryActor().Map, SessionItemOff.Key(grenade)));
        Assert.IsTrue(host.TraceOf(npc)!.Throw!.Contains("flies shot=", StringComparison.Ordinal), host.TraceOf(npc)!.Throw);
        // The viewer lands it where its flight ends.
        var landing = new CellCoord(13, 20);
        Assert.AreEqual(GameSessionDisposition.Changed, session.LandThrownItem(session.Version, shot, landing).Disposition);
        Assert.IsFalse(session.QueryItemInFlight(grenade));
        Assert.IsFalse(session.QueryItemOff(session.QueryActor().Map, grenade, dataOff: false), "the landing clears it");
    }

    // ARC-COMBAT-1761: the scene's item script host reaches the session's throw. The dagger's throw script (point 6) prints a line and answers skip default, so nothing is thrown, the dagger stays with the NPC and the line is in the notice.
    private sealed class ThrowScriptHost : ISessionItemScriptHost
    {
        private const int ScriptNumber = 710;
        private readonly Arcanum.Data.Scripts.ScrProgram _refuse = Build(
            (Arcanum.Data.Scripts.ScrCatalogue.Action.PrintLine, [(3, 1), (3, 6)]), (Arcanum.Data.Scripts.ScrCatalogue.Action.ReturnSkipDefault, []));

        // Lines of (action type, operands (kind, value)): value kind 3 is a number.
        private static Arcanum.Data.Scripts.ScrProgram Build(params (int Type, (byte Kind, int Value)[] Operands)[] lines)
        {
            var bytes = new byte[64 + lines.Length * 132];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
            for (var line = 0; line < lines.Length; line++)
            {
                var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slot, lines[line].Type);
                for (var i = 0; i < lines[line].Operands.Length; i++)
                {
                    slot[4 + i] = lines[line].Operands[i].Kind;
                    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], lines[line].Operands[i].Value);
                }
            }
            var read = Arcanum.Data.Scripts.ScrProgram.Read(bytes);
            Assert.AreEqual(Arcanum.Data.Scripts.ScrReadStatus.Read, read.Status);
            return read.Program!;
        }

        public Arcanum.Scripting.Scr.ScrSlot? Slot(Arcanum.Scripting.Scr.ScrObjectRef attachee, int point) => point == SessionScriptPoint.Throw ? new(ScriptNumber, 0, 0) : null;
        public Arcanum.Scripting.Scr.ScrScriptLookup Script(int number) => number == ScriptNumber ? Arcanum.Scripting.Scr.ScrScriptLookup.Of(_refuse) : Arcanum.Scripting.Scr.ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => false;
        public int StoryState() => 0;
        public bool IsMonsterGenerator(Arcanum.Scripting.Scr.ScrObjectRef attachee) => false;
        public Arcanum.Scripting.Scr.ScrDialogState DialogState(Arcanum.Scripting.Scr.ScrObjectRef attachee) => Arcanum.Scripting.Scr.ScrDialogState.Normal;
        public Arcanum.Scripting.Scr.ScrTrapCheck CheckTrapBeforeUse(Arcanum.Scripting.Scr.ScrObjectRef triggerer, Arcanum.Scripting.Scr.ScrObjectRef attachee) => Arcanum.Scripting.Scr.ScrTrapCheck.NoTrap;
        public bool IsTrapObject(Arcanum.Scripting.Scr.ScrObjectRef attachee) => false;
        public Arcanum.Scripting.Scr.ScrObjectRef? Player() => null;
        public Arcanum.Scripting.Scr.ScrObjectRef? Leader(Arcanum.Scripting.Scr.ScrObjectRef critter) => null;
        public bool IsJilted(Arcanum.Scripting.Scr.ScrObjectRef critter) => false;
        public bool IsPc(Arcanum.Scripting.Scr.ScrObjectRef critter) => false;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, "hero text", "line 1");
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => new(SessionPrintedLineStatus.Shown, "It hums.", "line 1");
    }

    [TestMethod]
    public void A_throw_script_that_refuses_keeps_the_dagger_with_the_npc_and_its_line_is_in_the_notice()
    {
        // Without the scene's script host the scripted dagger is refused, as before.
        var bare = Open(daggerScripts: [SessionScriptPoint.Throw]);
        bare.Host.ThrowItem(bare.Npc, bare.Item, HeroCell);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, bare.Host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Failure, "no host: refused");
        Assert.AreEqual(bare.Npc, bare.Host.ItemHolder(bare.Item));

        var scene = Open(itemScripts: new ThrowScriptHost(), daggerScripts: [SessionScriptPoint.Throw]);
        var draws = scene.Session.QueryRandom().Draws;
        Assert.IsTrue(scene.Host.ThrowItem(scene.Npc, scene.Item, HeroCell), scene.Host.TraceOf(scene.Npc)?.Throw);
        var notice = scene.Host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        Assert.AreEqual((GameSessionFailure.None, true, (SessionAttackResult?)null), (notice.Throw!.Failure, notice.Throw.ScriptDeclined, notice.Result));
        CollectionAssert.AreEqual(new[] { "It hums." }, notice.Messages.Select(message => message.Text).ToArray(), "the line the throw script printed");
        Assert.AreEqual(draws, scene.Session.QueryRandom().Draws, "nothing was rolled");
        Assert.AreEqual(scene.Npc, scene.Host.ItemHolder(scene.Item), "the dagger is back with the thrower");
        Assert.IsTrue(scene.Host.TraceOf(scene.Npc)!.Throw!.Contains("script-declined", StringComparison.Ordinal));
    }

    // ARC-COMBAT-2425 (TW10, TW11): the line of fire skips every non-wall object of the target's own tile, so a throw at the victim's tile names nobody (the original's throw goal holds a location only, 0x434F80).
    [TestMethod]
    public void A_throw_at_the_tile_of_a_critter_names_no_struck_critter_and_lands_there_on_a_location_hit()
    {
        var (session, host, npc, dagger) = Open(victim: true);
        var draws = session.QueryRandom().Draws;
        Assert.IsTrue(host.ThrowItem(npc, dagger, VictimCell), host.TraceOf(npc)?.Throw);
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        Assert.AreEqual(((string?)null, (AttackOutcome?)AttackOutcome.Hit, (CellCoord?)VictimCell), (thrown.Target, thrown.Throw!.Attack?.Resolution?.Outcome, thrown.Throw.Landed));
        Assert.IsNull(thrown.Throw.Attack!.Life, "the critter on the tile is not struck");
        Assert.IsTrue(session.QueryRandom().Draws > draws, "the location roll draws from the stream (ARC-COMBAT-2523, TW11)");
    }

    // ARC-COMBAT-2743 (ARC-COMBAT-1934 review, 0x4ADE00, ledger RA7, AW18, VC56): the thrower's own pixel offset starts the line of fire its throw reads. One tile to the +y side (the projection of +y is
    // (40, 20) on the screen) the line from the thrower's cell (10, 20) to the hero's (14, 20) runs beside the victim on (12, 20).
    private static readonly (int X, int Y) SideStep = (40, 20);

    [TestMethod]
    public void A_throwers_offset_moves_the_line_off_the_critter_the_throw_would_strike()
    {
        foreach (var offset in new (int X, int Y)?[] { null, SideStep })
        {
            var (_, host, npc, dagger) = Open(victim: true, shooterOffset: offset, launch: (_, _, _, _) => true);
            Assert.AreEqual(offset ?? (0, 0), host.ShooterOffset(npc));
            Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
            var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
            Assert.AreEqual(offset is null ? Entity(3) : null, thrown.Target, offset is null ? "from the tile centre the victim stands on the line (StruckAt)" : "a line that starts one tile to the side names nobody");
        }
    }

    // ARC-MAGIC-5490 (ledger CPB6): a throw asks no clear shot, so the pieces of a summoned wall add up on its check: 60 for three.
    [TestMethod]
    public void A_throw_past_three_summoned_pieces_pays_for_each()
    {
        GameSessionOwner? owner = null;
        var pieces = new AreaCreatedPieces();
        AreaLineOfFire Line() => new(AreaAiHostRebindTests.Sector(0, 0), [], new HashSet<AreaObjectKey>(), new Dictionary<CellCoord, AreaObjectRecord>(), _ => false, _ => false, _ => null,
            pieces.Sceneries(owner, 1, _ => new(3, 0x4830)));
        var (session, host, npc, _) = Open(lineOf: Line);
        owner = session;
        for (var x = NpcCell.X + 1; x < HeroCell.X; x++)
            Assert.IsNotNull(session.CreateObject(session.Version, SessionCreatedKind.Scenery, 4052, new(1), new(x, NpcCell.Y), 0, 0, SessionCreatedObject.SummonedFlag).Object);
        Assert.AreEqual(new SessionLineOfFire(60, false), Private<SessionLineOfFire>(host, "LocationLine", npc, NpcCell, HeroCell));
        host.PerformAttack(npc, AiSchedulerRules.Pc);
        Assert.AreEqual(60, Run(host, npc).Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Attack!.Resolution!.Difficulty!.Cover);
    }

    // A line-of-fire map with one object on the victim's tile whose object flags say what it costs: 0 stops the line, ShootThrough|SeeThrough|ProvidesCover costs the provided cover and stops nothing.
    private sealed class FlagLine(AreaObjectRecord thing, uint flags) : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Contains(CellCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < 32 && tile.Y < 32;
        public CellCoord? Step(CellCoord from, int rotation) => new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y) is var next && Contains(next) ? next : null;
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => tile == VictimCell ? [new(thing, false, flags)] : [];
    }

    private static T Private<T>(AreaAiHost host, string name, params object?[] args) =>
        (T)typeof(AreaAiHost).GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(host, args)!;

    [TestMethod]
    public void A_throwers_offset_changes_the_cost_and_the_block_of_the_lines_a_throw_rolls_with()
    {
        var thing = Npc(3, VictimCell);
        const uint Bush = LineOfFireRules.ShootThrough | LineOfFireRules.SeeThrough | LineOfFireRules.ProvidesCover;
        foreach (var offset in new (int X, int Y)?[] { null, SideStep })
        {
            var covered = new FlagLine(thing, Bush);
            var (_, host, npc, _) = Open(shooterOffset: offset, lineOf: () => covered);
            var walled = new FlagLine(thing, 0);
            var centre = offset is null;
            Assert.AreEqual(new SessionLineOfFire(centre ? LineOfFireRules.ProvidedCover : 0, false), Private<SessionLineOfFire>(host, "LineTo", npc, NpcCell, HeroCell, null, covered),
                centre ? "the cover on the line is paid (LineTo)" : "the shifted line passes beside it");
            Assert.AreEqual(centre, Private<SessionLineOfFire>(host, "LineTo", npc, NpcCell, HeroCell, null, walled).Blocked, "an object that stops the line blocks only the line from the tile centre (LineTo)");
            Assert.AreEqual(new SessionLineOfFire(centre ? LineOfFireRules.ProvidedCover : 0, false), Private<SessionLineOfFire>(host, "LocationLine", npc, NpcCell, HeroCell), "a throw at a location pays the cover of the line it starts (LocationLine)");
        }
    }

    // ARC-COMBAT-1717: the seed whose throw at the hero decides a hit (or a miss), found by a bounded search; the scene it opened.
    private static Scene OpenThrowing(bool hit, Func<string, SessionShot, CellCoord, CellCoord, bool> launch)
    {
        // A weight that makes the thrown range 1 (RH4) makes the throw at four tiles a sure miss.
        var weight = hit ? 15 : ThrowRules.MaxWeight;
        for (ulong seed = 1; seed <= 300; seed++)
        {
            var scene = Open(launch: launch, seed: seed, weight: weight, victim: true);
            var probe = Open(launch: (_, _, _, _) => true, seed: seed, weight: weight, victim: true);
            Assert.IsTrue(probe.Host.ThrowItem(probe.Npc, probe.Item, HeroCell));
            if (probe.Host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Attack is { Resolution.Outcome: var outcome }
                && (outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit) == hit) return scene;
        }
        throw new AssertFailedException($"no seed gave a {(hit ? "hit" : "miss")}");
    }

    [TestMethod]
    public void A_thrown_dagger_that_hits_flies_to_the_blocking_critter_and_its_strike_and_landing_are_the_flights()
    {
        var launched = new List<(SessionShot Shot, CellCoord From, CellCoord To)>();
        var (session, host, npc, dagger) = OpenThrowing(hit: true, (_, shot, from, to) => { launched.Add((shot, from, to)); return true; });
        // ARC-COMBAT-2425 (TW10): the critter the throw is launched at is the line's blocker on an earlier tile, here the victim between the thrower and the hero's tile.
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        var shot = thrown.Throw!.Shots.Single();
        Assert.AreEqual(Entity(3), thrown.Target, "the blocking victim is the struck critter, not the hero on the target tile");
        Assert.AreEqual((shot, NpcCell, VictimCell), launched.Single(), "the flight goes from the thrower's tile to the struck critter's");
        Assert.IsNull(thrown.Throw.Attack!.Life, "the damage waits for the strike");
        Assert.IsTrue(session.QueryItemInFlight(dagger), "the dagger flies, hidden");
        Assert.IsTrue(host.TraceOf(npc)!.Throw!.Contains("flies shot=", StringComparison.Ordinal), host.TraceOf(npc)!.Throw);
        // The viewer strikes where the flight meets the victim (the AI host's LandShot), then lands the item on the tile left.
        var landed = host.LandShot(npc, shot, Entity(3));
        Assert.AreEqual((GameSessionDisposition.Changed, true), (landed?.Disposition, landed?.Life is not null), "the hit lands");
        Assert.IsTrue(session.QueryItemInFlight(dagger), "the struck throw waits for the landing (LandShot does not end it)");
        Assert.AreEqual(GameSessionDisposition.Changed, session.LandThrownItem(session.Version, shot, VictimCell).Disposition);
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
    }

    // ARC-RENDER-2013 (ledger RH8, exe 0x4B2210): the weapon the strike asks for its own hit effect is the one the shot was made with, not what the thrower wields at the strike.
    [TestMethod]
    public void A_flying_throws_strike_asks_the_thrown_weapon_and_a_non_weapon_asks_none()
    {
        var (_, host, npc, dagger) = OpenThrowing(hit: true, (_, _, _, _) => true);
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
        var shot = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Shots.Single();
        Assert.AreEqual(DaggerPrototype, host.ShotWeapon(npc, shot), "the thrown dagger, though the thrower wields nothing at the strike");
        var (_, grenadeHost, grenadier, _) = OpenGrenadeThrow(outcome => outcome == AttackOutcome.Miss, (_, _, _, _) => true);
        Assert.IsTrue(grenadeHost.ThrowItem(grenadier, Entity(2), HeroCell), grenadeHost.TraceOf(grenadier)?.Throw);
        var generic = grenadeHost.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Shots.Single();
        Assert.IsNull(grenadeHost.ShotWeapon(grenadier, generic), "a thrown item that is no weapon object (type 5) asks no weapon");
        // ARC-UI-5858 (SN41): the strike's sound names the thrown item itself, a weapon or not.
        Assert.AreEqual(new AreaStrikeWeapon(dagger, DaggerPrototype), host.StrikeWeaponOfShot(npc, shot));
        Assert.AreEqual(new AreaStrikeWeapon(Entity(2), null), grenadeHost.StrikeWeaponOfShot(grenadier, generic));
    }

    // ARC-COMBAT-2725 (ledger PF15, exe 0x4B2870, 0x4B2210, 0x4B4390, 0x45DA20): the original's stray strike never asks whether the thrower lives, and a death does not end its flights.
    [TestMethod]
    public void A_flight_whose_thrower_died_in_the_air_still_strikes_the_critter_it_meets()
    {
        var scene = OpenThrowing(hit: true, (_, _, _, _) => true);
        var (session, host, npc) = (scene.Session, scene.Host, scene.Npc);
        Assert.IsTrue(host.ThrowItem(npc, scene.Item, HeroCell), host.TraceOf(npc)?.Throw);
        var shot = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Shots.Single();
        var thrower = scene.Combat!.Build(session, npc).Combat?.Target ?? throw new AssertFailedException("the thrower has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, thrower, new LifeDamage { HitPoints = 1000 }).Disposition);
        Assert.IsTrue(session.QueryLife(thrower).View!.Status.IsDead, "the thrower died while its dagger flies");
        var landed = host.LandShot(npc, shot, Entity(3));
        Assert.AreEqual((GameSessionDisposition.Changed, true), (landed?.Disposition, landed?.Life is not null), "the dead thrower's flight still strikes (PF15: no life test in the original)");
    }

    // ARC-COMBAT-2693: the throw of a grenade at the hero's tile for the first seed whose location roll gives the wanted outcome; the scene it opened.
    private static Scene OpenGrenadeThrow(Func<AttackOutcome, bool> wanted, Func<string, SessionShot, CellCoord, CellCoord, bool> launch)
    {
        for (ulong seed = 1; seed <= 600; seed++)
        {
            // A weight that makes the thrown range 1 makes the throw at four tiles a sure miss (RH4).
            var probe = Open(grenade: true, launch: (_, _, _, _) => true, seed: seed, victim: true, grenadeWeight: ThrowRules.MaxWeight);
            Assert.IsTrue(probe.Host.ThrowItem(probe.Npc, Entity(2), HeroCell));
            if (probe.Host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Attack is { Resolution.Outcome: var outcome } && wanted(outcome))
                return Open(grenade: true, launch: launch, seed: seed, victim: true, grenadeWeight: ThrowRules.MaxWeight);
        }
        throw new AssertFailedException("no seed gave the wanted outcome");
    }

    [TestMethod]
    public void A_missed_grenade_carries_its_check_and_the_critter_it_meets_takes_a_forced_hit_of_the_item()
    {
        var (session, host, npc, _) = OpenGrenadeThrow(outcome => outcome == AttackOutcome.Miss, (_, _, _, _) => true);
        var grenade = Entity(2);
        Assert.IsTrue(host.ThrowItem(npc, grenade, HeroCell), host.TraceOf(npc)?.Throw);
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        var shot = thrown.Throw!.Shots.Single();
        Assert.AreEqual((false, true), (session.QueryNpcShot(shot)!.Value.Hit, session.QueryNpcShot(shot)!.Value.Generic), "the grenade's flight carries the decided miss (ARC-COMBAT-2693)");
        // The viewer's flight meets the victim on the way: the AI host's strike is a forced hit of the missed shot; the grenade lands where the flight ends.
        var struck = host.LandShot(npc, shot, Entity(3));
        Assert.AreEqual((GameSessionDisposition.Changed, AttackOutcome.Hit), (struck?.Disposition, struck?.Resolution?.Outcome), "a stray strike of a missed grenade is a hit");
        Assert.IsNull(session.QueryNpcShot(shot), "the shot's check ended with the strike");
        Assert.IsTrue(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Target == Entity(3)), "the strike is noticed as a hit on the victim");
        Assert.AreEqual(GameSessionDisposition.Changed, session.LandThrownItem(session.Version, shot, VictimCell).Disposition);
    }

    [TestMethod]
    public void A_critical_miss_of_a_grenade_lob_is_a_throw_notice_that_hurts_nobody()
    {
        var (session, host, npc, _) = OpenGrenadeThrow(outcome => outcome == AttackOutcome.CriticalMiss, (_, _, _, _) => true);
        Assert.IsTrue(host.ThrowItem(npc, Entity(2), HeroCell), host.TraceOf(npc)?.Throw);
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        Assert.AreEqual(((DamageRecipient?)null, false), (thrown.Throw!.Attack!.Recipient, thrown.Throw.Attack.Life is not null), "ARC-COMBAT-2979: the grenade turns on the thrower's own tile and hurts nobody");
        Assert.IsTrue(session.QueryShotTurnedBack(thrown.Throw.Shots.Single()));
        Assert.AreEqual(1, session.QueryShotsInFlight().Count, "the grenade still flies");
    }

    // ARC-COMBAT-4970 (ledger BP3): a critical miss strikes the thrower, so the critter the throw was aimed at (the line's blocker) gets no immediate pass, as an ordinary miss's victim does.
    [TestMethod]
    public void A_critical_miss_of_a_thrown_dagger_gives_the_blocking_victim_no_pass_and_an_ordinary_miss_does()
    {
        var withPass = 0;
        var critical = 0;
        for (ulong seed = 1; seed <= 600 && critical < 3; seed++)
        {
            var scene = Open(launch: (_, _, _, _) => false, seed: seed, weight: ThrowRules.MaxWeight, victim: true);
            Assert.IsTrue(scene.Host.ThrowItem(scene.Npc, scene.Item, HeroCell), scene.Host.TraceOf(scene.Npc)?.Throw);
            var outcome = scene.Host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Attack?.Resolution?.Outcome;
            var passed = scene.Host.TraceOf(Entity(3))?.Struck is not null;
            if (outcome == AttackOutcome.CriticalMiss) { critical++; Assert.IsFalse(passed, $"seed {seed}: a critical miss strikes the thrower, not the blocking victim"); }
            else if (outcome == AttackOutcome.Miss && passed) withPass++;
        }
        Assert.IsTrue(critical > 0, "some seed gave a critical miss");
        Assert.IsTrue(withPass > 0, "an ordinary miss still gives the victim its pass");
    }

    [TestMethod]
    public void A_thrown_dagger_that_misses_flies_free_to_the_scatter_tile()
    {
        var launched = new List<CellCoord>();
        var (session, host, npc, dagger) = OpenThrowing(hit: false, (_, _, _, to) => { launched.Add(to); return true; });
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        Assert.AreEqual(thrown.Throw!.Destination, launched.Single(), "the flight goes to the scatter tile");
        Assert.AreNotEqual(VictimCell, launched[0]);
        Assert.IsTrue(session.QueryItemInFlight(dagger));
        Assert.AreEqual(false, session.QueryNpcShot(thrown.Throw.Shots.Single())!.Value.Hit);
    }

    [TestMethod]
    public void A_thrown_dagger_the_viewer_cannot_fly_resolves_at_once_a_hit_striking_first()
    {
        var (session, host, npc, dagger) = OpenThrowing(hit: true, (_, _, _, _) => false);
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
        Assert.IsTrue(host.TraceOf(npc)!.Throw!.Contains("lands at once", StringComparison.Ordinal), host.TraceOf(npc)!.Throw);
        Assert.AreEqual((false, 0), (session.QueryItemInFlight(dagger), session.QueryShotsInFlight().Count), "the shot is over");
        Assert.IsNull(host.ThrowableWeapon(npc));
        Assert.IsTrue(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Hit && n.Result?.Life is not null), "the hit struck at once (no art, PF1)");
    }

    [TestMethod]
    public void A_thrown_dagger_at_an_empty_tile_flies_to_it_on_a_location_hit()
    {
        var launched = new List<CellCoord>();
        var (session, host, npc, dagger) = Open(launch: (_, _, _, to) => { launched.Add(to); return true; });
        var tile = new CellCoord(12, 22);
        Assert.IsTrue(host.ThrowItem(npc, dagger, tile));
        var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
        Assert.AreEqual((tile, (AttackOutcome?)AttackOutcome.Hit), (launched.Single(), thrown.Throw!.Attack?.Resolution?.Outcome));
        Assert.IsTrue(session.QueryItemInFlight(dagger));
    }

    [TestMethod]
    public void A_thrown_grenade_without_a_viewer_to_fly_it_lands_on_the_location_at_once()
    {
        var (session, host, npc, _) = Open(grenade: true);
        var tile = new CellCoord(12, 22);
        Assert.IsTrue(host.ThrowItem(npc, Entity(2), tile));
        var shot = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Shots.Single();
        Assert.IsFalse(session.QueryItemInFlight(Entity(2)), "the flight ended with the landing");
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
        Assert.IsFalse(session.EndShot(shot));
        Assert.IsTrue(host.TraceOf(npc)!.Throw!.Contains("lands at once", StringComparison.Ordinal));
    }

    // ---- ARC-DEV-364 (T-h): the grenade step over the host ----

    // The danger setter sets CHECK_GRENADE when a fight starts (SP14, the enter bits): a fight on another critter keeps the setup free of the hero's reaction.
    private static void SetCheckGrenade(GameSessionOwner session, string npc)
    {
        var focus = session.SetDangerState(session.Version, new SessionDangerRequest { Entity = npc, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(Entity(9)) });
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (focus.Disposition, focus.Failure));
        Assert.IsTrue(session.QueryDanger(npc).Flags.HasFlag(DangerFlags.CheckGrenade), "the fight start set CHECK_GRENADE");
    }

    [TestMethod]
    public void The_grenade_step_takes_the_first_generic_item_with_the_grenade_flag_and_starts_the_throw_goal_at_the_target()
    {
        var (session, host, npc, _) = Open(grenade: true, grenadeFlags: 0x10 | 0x1);
        Assert.AreEqual(Entity(2), host.Grenade(npc), "the first generic item holding generic flag 0x10 (TI3)");
        Assert.IsNull(host.Grenade(AiSchedulerRules.Pc), "the hero's items are not the AI's");
        Assert.IsTrue(host.HasThrowingPoints(npc), "5 points of throwing");
        Assert.AreEqual(0, host.BlastRadius(Entity(2)), "no cast host, no spell radius");
        Assert.IsNull(host.LineOfFireBlocker(npc, AiSchedulerRules.Pc), "no map, no blocker");
        Assert.AreEqual(0, host.DangerBits(npc).HasFlag(DangerFlags.CheckGrenade) ? 1 : 0);

        // Without CHECK_GRENADE the step does nothing; with it, the step clears the bit and chooses the throw.
        Assert.AreEqual(AiGrenadeStop.NoCheck, host.Grenade(npc, AiSchedulerRules.Pc).Stop);
        SetCheckGrenade(session, npc);
        var result = host.Grenade(npc, AiSchedulerRules.Pc);
        Assert.AreEqual((AiGrenadeStop.Throw, Entity(2)), (result.Stop, result.Grenade), host.TraceOf(npc)?.Grenade);
        Assert.IsFalse(host.DangerBits(npc).HasFlag(DangerFlags.CheckGrenade), "one consideration per fight start (SP14)");
    }

    [TestMethod]
    public void A_grenade_without_the_flag_or_an_npc_without_throwing_points_is_not_thrown()
    {
        var (session, host, npc, _) = Open(grenade: true, grenadeFlags: 0x1);
        Assert.IsNull(host.Grenade(npc), "a generic item without flag 0x10 is no grenade");
        SetCheckGrenade(session, npc);
        Assert.AreEqual(AiGrenadeStop.NoGrenade, host.Grenade(npc, AiSchedulerRules.Pc).Stop);
        var (_, plain, other, _) = Open();
        Assert.IsNull(plain.Grenade(other), "a dagger is not a generic item");
    }
}
