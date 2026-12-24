using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5490 (ledger CPB4, CPB6; 0x43FE00, 0x4ADE00): a scenery the session created costs the line of fire what a map scenery with the same flags costs, on straight and corner steps, and stops costing when it is gone.
/// Invented prototypes and cells.
/// </summary>
[TestClass]
public sealed class CreatedPieceCover5490Tests
{
    private const int Stone = 4052, Force = 4050, Fire = 4051, Crate = 4100, Off = 4101, Trap = 4102;
    private static readonly SessionMapId Map = new(AreaAiRouteTests.Map);

    private static SessionSummonPrototype? Prototype(int file) => file switch
    {
        Stone => new(3, 0x4830), Force => new(3, 0x404830), Fire => new(3, 0x404C30), Crate => new(3, 0), Off => new(3, 0x4832), Trap => new(17, 0x4830), _ => null,
    };

    private static AreaAiRouteTests.Scene Open(RuleMode rules) => AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => new(30, 30), rules: rules);

    private static SessionCreatedObject Put(GameSessionOwner session, int prototype, int x, int y) =>
        session.CreateObject(session.Version, SessionCreatedKind.Scenery, prototype, Map, new(x, y), 0, 0, SessionCreatedObject.SummonedFlag).Object ?? throw new AssertFailedException("the piece is made");

    private static AreaLineOfFire Line(AreaStepSnapshot steps, IEnumerable<AreaObjectRecord> rows, IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>? created) =>
        new(steps, rows, new HashSet<AreaObjectKey>(), new Dictionary<CellCoord, AreaObjectRecord>(), _ => false, _ => false, _ => null, created);

    private static AreaObjectRecord MapRow(int index, uint flags, CellCoord at) => new(new(new('a', 64), AreaAiRouteTests.Map, AreaSourceKind.Mobile, null, 0, index, "id" + index, 0), 1, 3, 0, "", "", "", "", AreaScope.Core, null, at.X, at.Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [new(18, AreaPresence.Value, AreaValueOrigin.Instance, flags, [], null)], true, true, true);

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_created_piece_costs_what_a_map_scenery_with_its_flags_costs(RuleMode rules)
    {
        var scene = Open(rules);
        using var session = scene.Session;
        var profile = session.Rules.Combat;
        var pieces = new AreaCreatedPieces();
        CellCoord from = new(4, 4);
        // Straight (y), and the corner line (x and y together) whose tile the Original counts on both routes round it.
        foreach (var (to, step, one) in new[] { (new CellCoord(4, 12), new CellCoord(0, 1), 20), (new CellCoord(12, 12), new CellCoord(1, 1), profile.CornerStepCountsBothRoutes ? 40 : 20) })
            foreach (var file in new[] { Stone, Force, Fire })
                foreach (var count in new[] { 1, 3 })
                {
                    var cells = Enumerable.Range(2, count).Select(n => new CellCoord(from.X + step.X * n, from.Y + step.Y * n)).ToArray();
                    var made = cells.Select(c => Put(session, file, c.X, c.Y)).ToArray();
                    LineOfFireTrace<AreaObjectRecord> Trace(AreaLineOfFire line) => LineOfFireRules.Trace(from, 0, 0, to, line, profile);
                    var created = Trace(Line(scene.Steps!, [], pieces.Sceneries(session, AreaAiRouteTests.Map, Prototype)));
                    var map = Trace(Line(scene.Steps!, cells.Select((c, i) => MapRow(i, (uint)Prototype(file)!.ObjectFlags, c)), null));
                    Assert.AreEqual((one * count, null), (created.Cost, created.Blocker));
                    Assert.AreEqual(map.Cost, created.Cost);
                    Assert.AreEqual(created.Cost < 26, LineOfFireRules.ClearShot(created, MapRow(99, 0, to)));
                    foreach (var piece in made) session.DestroyCreatedObject(session.Version, piece.Entity);
                    Assert.AreEqual(0, Trace(Line(scene.Steps!, [], pieces.Sceneries(session, AreaAiRouteTests.Map, Prototype))).Cost, "the spell's end takes the cover away");
                }
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_broken_piece_covers_on_in_Original_only(RuleMode rules)
    {
        var scene = Open(rules);
        using var session = scene.Session;
        var pieces = new AreaCreatedPieces();
        var stone = Put(session, Stone, 4, 6);
        Put(session, Stone, 4, 8);
        int Cost() => LineOfFireRules.Trace(new(4, 4), 0, 0, new(4, 12), Line(scene.Steps!, [], pieces.Sceneries(session, AreaAiRouteTests.Map, Prototype)), session.Rules.Combat).Cost;
        Assert.AreEqual(40, Cost());
        var target = new SessionObjectTarget(Map, stone.Entity, new SessionObjectBaseline { Kind = DamageableObjectKind.Scenery, Points = 1, Cell = stone.Cell });
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.DamageObject(session.Version, target, 50).Disposition);
        Assert.AreEqual(SessionObjectCondition.Busted, session.QueryObject(target).Condition);
        Assert.AreEqual(rules == RuleMode.Original ? 40 : 20, Cost());
    }

    [TestMethod]
    public void Only_standing_sceneries_are_listed_and_the_session_is_read_again_only_after_a_change()
    {
        var scene = Open(RuleMode.Steamwoven);
        using var session = scene.Session;
        var pieces = new AreaCreatedPieces();
        IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> Now() => pieces.Sceneries(session, AreaAiRouteTests.Map, Prototype);
        Assert.AreEqual(0, Now().Count);
        Assert.AreEqual(0, pieces.Sceneries(null, AreaAiRouteTests.Map, Prototype).Count);
        Assert.AreEqual(0, pieces.Sceneries(session, AreaAiRouteTests.Map, null).Count);
        Put(session, Off, 4, 5); Put(session, Trap, 4, 5); Put(session, 9999, 4, 5);
        Assert.AreEqual(0, Now().Count, "switched off, a trap marker and an unreadable prototype");
        var fire = Put(session, Fire, 4, 6);
        var second = Put(session, Stone, 4, 6);
        CollectionAssert.AreEqual(new[] { fire.Entity, second.Entity }, Now()[new(4, 6)].Select(AreaUseScriptHost.EntityId).ToArray());
        Assert.AreEqual(2, pieces.Cells(session, AreaAiRouteTests.Map, Prototype).Count, "against a walk the stone and the trap prototype hold their cells");
        var reads = pieces.Reads;
        var line = Line(scene.Steps!, [], Now());
        for (var i = 0; i < 100; i++) { Assert.AreEqual(40, LineOfFireRules.Trace(new(4, 4), 0, 0, new(4, 12), line, session.Rules.Combat).Cost); Now(); }
        Assert.AreEqual(reads, pieces.Reads, "a line reads its tiles, never all created objects");
        Assert.AreEqual(0, pieces.Sceneries(session, AreaAiRouteTests.Map + 1, Prototype).Count);

        // A created scenery that lets no shot through stops it, as one of the map does.
        var crate = Put(session, Crate, 4, 7);
        var stopped = LineOfFireRules.Trace(new(4, 4), 0, 0, new(4, 12), Line(scene.Steps!, [], Now()), session.Rules.Combat);
        Assert.AreEqual(crate.Entity, AreaUseScriptHost.EntityId(stopped.Blocker!));
    }

    [TestMethod]
    public void A_cast_past_a_piece_is_let_through_and_a_timed_bombs_marker_costs_20_and_one_of_an_old_save_is_on_no_line()
    {
        var scene = Open(RuleMode.Steamwoven);
        using var session = scene.Session;
        var pieces = new AreaCreatedPieces();
        SessionSummonPrototype? Files(int file) => file switch { TrapDeviceRules.MarkerOf176 or TrapDeviceRules.MarkerOf220 => new(3, 0x404C30), 4047 or 4049 => new(3, 0x400800), _ => Prototype(file) };
        var map = new AreaSpellCastMap(session, AreaAiRouteTests.Map, scene.Steps!, [], new AreaCombatHost(new AreaInventoryHost([])), () => new CellCoord(4, 4),
            () => Line(scene.Steps!, [], pieces.Sceneries(session, AreaAiRouteTests.Map, Files)));
        SpellLineOfFire Cast() => map.LineOfFire(new SpellObjectFacts("caster", 15, new(4, 4), 0, 0), new(4, 12));
        Assert.AreEqual(new SpellLineOfFire(0, null), Cast());
        Put(session, Force, 4, 6);
        Assert.AreEqual(new SpellLineOfFire(20, null), Cast());
        // ARC-TECHNOLOGY-5494: a save made before holds the basic numbers, whose file 4047 stops every shot; a marker of the right file lets it through for 20.
        foreach (var (marker, cost) in new[] { (4047, 20), (4049, 20), (TrapDeviceRules.MarkerOf176, 40), (TrapDeviceRules.MarkerOf220, 60) })
        {
            Assert.IsNotNull(session.CreateObject(session.Version, SessionCreatedKind.Scenery, marker, Map, new(4, 8), 0, 0).Object);
            Assert.AreEqual(new SpellLineOfFire(cost, null), Cast(), $"marker file {marker}");
        }
    }
}
