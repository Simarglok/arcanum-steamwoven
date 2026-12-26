using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.StaticObjects;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5489 (ledger CPB3, CPB5): a summoned wall's piece takes damage as a scenery of the map, one that is invulnerable takes none, a piece at 0 hit points stands on in Original and is gone in Steamwoven (the hero's
/// and an NPC's way is free at once), and the damage survives a save and a load. Invented prototypes and cells.
/// </summary>
[TestClass]
public sealed class CreatedPieceBreaks5489Tests
{
    private const int Stone = 4052, Force = 4050, Points = 100, StoneFlags = 0x4830, ForceFlags = 0x404830;
    private static readonly SessionMapId Map = new(AreaAiRouteTests.Map);
    private static readonly AreaChart Chart = new(0, 0, new(0, 0), "TEST");
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static CellCoord East(int steps) => new(Start.X + steps, Start.Y);

    // A v119 prototype file of a scenery: object flags (18), no destroyed art (24), hit points (26); every other field is 0 or absent.
    private static PrototypeFile File(int number)
    {
        if (number is not (Stone or Force)) return new(PrototypeFileStatus.Missing, null);
        var bytes = new List<byte>();
        void I32(int value) => bytes.AddRange(BitConverter.GetBytes(value));
        void Id(short kind, int id)
        {
            var raw = new byte[24];
            BinaryPrimitives.WriteInt16LittleEndian(raw, kind);
            BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(8), id);
            bytes.AddRange(raw);
        }
        I32(119); Id(-1, 0); Id(1, number); I32(3);
        for (var word = 0; word < StaticObjectLoader.MaskWords(3); word++) I32(0);
        foreach (var (kind, slot) in StaticObjectLoader.FieldsFor(3).Select((kind, slot) => (kind, slot)))
            if (kind == StaticObjectLoader.WireKind.I32) I32(slot switch { 18 => number == Stone ? StoneFlags : ForceFlags, 24 => -1, 26 => Points, _ => 0 });
            else bytes.Add(0);
        return new(PrototypeFileStatus.Found, [.. bytes]);
    }

    private static SessionSummonPrototype? Prototype(int file) => file switch { Stone => new(3, StoneFlags), Force => new(3, ForceFlags), _ => null };

    private sealed class Live(GameSessionOwner session, AreaGridSession grid) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => session;
        public AreaGridSession? Grid => grid;
        public int Map => AreaAiRouteTests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => null;
        public Func<int, SessionSummonPrototype?>? CreatedPrototypes => Prototype;
    }

    private sealed class NoLife : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static AreaAiRouteTests.Scene Open(RuleMode rules, bool corridor = false)
    {
        var pieces = new AreaCreatedPieces();
        return AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new(30, 30), rules: rules, corridor: corridor,
            adjust: (session, scene) => scene with { Shared = scene.Shared with { Pieces = () => pieces.Cells(session, AreaAiRouteTests.Map, Prototype) } });
    }

    private static SessionCreatedObject Put(GameSessionOwner session, int prototype, CellCoord cell) =>
        session.CreateObject(session.Version, SessionCreatedKind.Scenery, prototype, Map, cell, 0, 0, SessionCreatedObject.SummonedFlag).Object ?? throw new AssertFailedException("the piece is made");

    private static (AreaSpellCastMap Map, SessionSpellCaster Caster) Cast(GameSessionOwner session, AreaStepSnapshot steps)
    {
        var targets = new AreaCreatedSceneryTargets(session, AreaAiRouteTests.Map, () => File);
        var map = new AreaSpellCastMap(session, AreaAiRouteTests.Map, steps, [], new AreaCombatHost(new AreaInventoryHost([])), () => new CellCoord(30, 30), () => null) { CreatedTarget = targets.Target };
        return (map, new(session, _ => new(null!, new(), default, [new SpellTargetArea(0)], []), map, new NoLife(), _ => null) { SummonMap = Map, SummonPrototypes = Prototype });
    }

    private static GameSessionOwner Reload(GameSessionOwner session, RuleMode rules)
    {
        var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture())).Snapshot ?? throw new AssertFailedException("the save decodes");
        return GameSessionOwner.Restore(decoded, new(decoded.Identity, decoded.Clock.Profile, new OwnerEpoch(Guid.NewGuid())) { Rules = rules }).Owner ?? throw new AssertFailedException("the save restores");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_piece_takes_damage_up_to_its_break_and_the_rule_mode_says_whether_it_stands_on(RuleMode rules)
    {
        var scene = Open(rules);
        using var session = scene.Session;
        var (map, caster) = Cast(session, scene.Steps!);
        var pieces = new AreaCreatedPieces();
        IReadOnlySet<CellCoord> Cells() => pieces.Cells(session, AreaAiRouteTests.Map, Prototype);
        var stone = Put(session, Stone, East(2));
        var force = Put(session, Force, East(3));

        Assert.AreEqual(0, caster.ApplyScriptDamage(force.Entity, 500, 0, unresistable: false).HitPointDamage, "invulnerable");
        Assert.AreEqual(0, session.QueryObject(new AreaCreatedSceneryTargets(session, AreaAiRouteTests.Map, () => File).Target(force.Entity)!.Object!).Damage);
        map.TakeObjectHits();
        Assert.AreEqual(AttackTargetKind.OtherObject, map.ObjectCombat(stone.Entity)!.Value.Kind);
        Assert.AreEqual((true, Points - 1), (caster.ApplyScriptDamage(stone.Entity, Points - 1, 0, unresistable: false) is var first && first.Applied, first.HitPointDamage));
        Assert.IsFalse(map.TakeObjectHits().Single().Hit.Broken);
        Assert.AreEqual(2, Cells().Count, "damaged, it stands");

        Assert.IsTrue(caster.ApplyScriptDamage(stone.Entity, 1, 0, unresistable: false).Applied);
        var broken = map.TakeObjectHits().Single();
        Assert.AreEqual(ObjectBreak.SceneryBusted, broken.Hit.Break);
        Assert.AreEqual((stone.Entity, 3), (AreaUseScriptHost.EntityId(map.Row(broken.Id)!), map.Row(broken.Id)!.Type), "the host's steps still read its row");
        var stands = rules == RuleMode.Original;
        Assert.AreEqual(stands, Cells().Contains(East(2)));
        Assert.AreEqual(!stands, session.QueryCreatedPieceGone(stone));
        Assert.IsFalse(caster.ApplyScriptDamage(stone.Entity, 500, 0, unresistable: false) is { Applied: true, HitPointDamage: > 0 }, "it takes nothing more");
        Assert.AreEqual(0, map.TakeObjectHits().Count(hit => hit.Hit.Broken));
        Assert.IsNotNull(session.QueryCreatedObject(stone.Entity), "the spell still holds it and its end destroys it");

        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, stone.Entity).Disposition);
        foreach (var property in new[] { GameSessionOwner.ObjectDamageProperty, GameSessionOwner.ObjectConditionProperty })
            Assert.IsNull(session.QueryMapChange(Map, MapChangeKey.ForEntity(stone.Entity, property)), "nothing of it stays in the save");
    }

    [TestMethod]
    public void A_piece_is_a_damage_target_with_its_prototypes_values()
    {
        var scene = Open(RuleMode.Original);
        using var session = scene.Session;
        var target = new AreaCreatedSceneryTargets(session, AreaAiRouteTests.Map, () => File);
        var stone = Put(session, Stone, East(2));
        Assert.AreEqual((DamageableObjectKind.Scenery, Points, false, false), (target.Target(stone.Entity)!.Kind, target.Target(stone.Entity)!.Object!.Baseline.Points,
            target.Target(stone.Entity)!.Object!.Baseline.Invulnerable, target.Target(stone.Entity)!.Object!.Baseline.HasDestroyedArt));
        Assert.IsNull(target.Target("scenery:999"));
        Assert.IsNull(new AreaCreatedSceneryTargets(session, AreaAiRouteTests.Map + 1, () => File).Target(stone.Entity), "another map");
        Assert.IsNull(new AreaCreatedSceneryTargets(session, AreaAiRouteTests.Map, () => null).Target(stone.Entity), "no prototypes: its hit points are not known");
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_hero_and_an_NPC_walk_through_the_gap_at_once_in_Steamwoven_only(RuleMode rules)
    {
        var scene = Open(rules, corridor: true);
        using var session = scene.Session;
        var (_, caster) = Cast(session, scene.Steps!);
        var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: Start);
        var overlay = new AreaPcOverlay(new Live(session, grid));
        var source = new AreaRouteSource(scene.Steps!, Chart, overlay.Pc);
        var stone = Put(session, Stone, East(3));
        var goal = East(6);
        AiPathRequest request = new(AiPathKind.ToTile, null, goal, 0, false, false);
        Assert.AreNotEqual(RouteOutcome.Found, RoutePlanner.Plan(source, Start, goal).Outcome);
        Assert.IsNull(scene.Host.PlanPath(scene.Npc, request));

        Assert.IsTrue(caster.ApplyScriptDamage(stone.Entity, Points, 0, unresistable: false).Applied);
        var free = rules == RuleMode.Steamwoven;
        Assert.AreEqual(free, RoutePlanner.Plan(source, Start, goal).Outcome == RouteOutcome.Found, "the hero");
        Assert.AreEqual(free, scene.Host.PlanPath(scene.Npc, request) is not null, "the NPC");
        Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, goal));
        AreaAiRouteTests.Walk(scene, () => scene.Host.RunOf(scene.Npc) is null, limit: 400);
        Assert.AreEqual(free ? goal : Start, scene.Host.Tile(scene.Npc));
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_damage_and_the_break_survive_a_save_and_a_load_and_a_save_without_them_has_whole_pieces(RuleMode rules)
    {
        var scene = Open(rules);
        using var session = scene.Session;
        var (_, caster) = Cast(session, scene.Steps!);
        var hurt = Put(session, Stone, East(2));
        var broken = Put(session, Stone, East(3));
        SessionObjectState State(GameSessionOwner owner, SessionCreatedObject piece) => owner.QueryObject(new SessionObjectTarget(Map, piece.Entity,
            new SessionObjectBaseline { Kind = DamageableObjectKind.Scenery, Points = Points, Cell = piece.Cell }));

        // A save as one before the change: pieces with no record of damage.
        using (var old = Reload(session, rules))
        {
            Assert.AreEqual((0, Points, SessionObjectCondition.Whole), (State(old, hurt).Damage, State(old, hurt).HitPoints, State(old, hurt).Condition));
            Assert.AreEqual(2, new AreaCreatedPieces().Cells(old, AreaAiRouteTests.Map, Prototype).Count);
        }
        caster.ApplyScriptDamage(hurt.Entity, 40, 0, unresistable: false);
        caster.ApplyScriptDamage(broken.Entity, Points, 0, unresistable: false);
        using var back = Reload(session, rules);
        Assert.AreEqual((40, SessionObjectCondition.Whole), (State(back, hurt).Damage, State(back, hurt).Condition));
        Assert.AreEqual(SessionObjectCondition.Busted, State(back, broken).Condition);
        Assert.AreEqual(rules == RuleMode.Original ? 2 : 1, new AreaCreatedPieces().Cells(back, AreaAiRouteTests.Map, Prototype).Count);
        // The rule mode is read when the pieces are asked: the same save follows the other one.
        var other = rules == RuleMode.Original ? RuleMode.Steamwoven : RuleMode.Original;
        using var switched = Reload(session, other);
        Assert.AreEqual(other == RuleMode.Original ? 2 : 1, new AreaCreatedPieces().Cells(switched, AreaAiRouteTests.Map, Prototype).Count);
    }
}
