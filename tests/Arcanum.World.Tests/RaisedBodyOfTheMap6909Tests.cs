using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// An NPC its map's data holds dead stores the art of the fall. The raise writes the standing art at frame 0 (0x4B58C0, ledger R6321-1) and the living critter holds its tile (0x43FE00, LR12). Synthetic rows.
/// </summary>
[TestClass]
public sealed class RaisedBodyOfTheMap6909Tests
{
    // A human's art that lies: weapon part 1, palette 2, animation 7, facing 1, frame 9, armour part 3.
    private const uint Standing = (2u << 28) | (3u << 20) | (1u << 11) | (2u << 4) | 1u, Lying = Standing | (7u << 6) | (9u << 14);
    private static readonly LifeState Death = LifeState.Unharmed with { HitPointDamage = LifeLimits.DeathHitPointDamage };

    private static AreaObjectRecord Row(AreaObjectRecord row, uint art, int damage) =>
        row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot switch { 0 => f with { Number = art }, 28 => f with { Number = damage }, _ => f })] };

    private static SessionLifeTarget Life(string entity) => SessionLifeTarget.Critter(entity, new LifeFacts(), Death);
    private static void Raise(GameSessionOwner session, string entity) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, Life(entity), new LifeHeal { Full = true, Resurrect = true }).Disposition);
    private static void Kill(GameSessionOwner session, string entity) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition);

    [TestMethod]
    public void Its_art_stands_from_the_raise_on_also_after_a_load_and_a_new_death()
    {
        using var f = AreaAiHostRebindTests.Open();
        var body = Row(f.RowA, Lying, LifeLimits.DeathHitPointDamage);
        Art(null, f.Session, "nobody raised it");
        Raise(f.Session, f.A);
        Art(Standing, f.Session, "raised");
        using (var loaded = Loaded(f.Session)) Art(Standing, loaded, "raised and loaded");
        Kill(f.Session, f.A);
        Art(Standing, f.Session, "dead again: its fall is drawn from the body that stood");
        using (var loaded = Loaded(f.Session)) Art(Standing, loaded, "dead again and loaded");

        void Art(uint? changed, GameSessionOwner session, string when)
        {
            Assert.AreEqual(changed, AreaNpcWornArt.Changed(body, f.A, session, _ => null), when);
            Assert.AreEqual(changed ?? Lying, AreaNpcWornArt.Now(body, f.A, session, _ => null), when);
            Assert.AreEqual(changed is not null, AreaNpcWornArt.Raised(body, f.A, session), when);
        }
    }

    [TestMethod]
    public void A_record_without_a_raise_leaves_the_body_as_the_map_has_it()
    {
        using var f = AreaAiHostRebindTests.Open();
        var body = Row(f.RowA, Lying, LifeLimits.DeathHitPointDamage);
        // Healing that does not raise makes no living one, whether or not it leaves a record.
        f.Session.Heal(f.Session.Version, Life(f.A), new LifeHeal { Full = true });
        Assert.IsFalse(AreaNpcWornArt.Raised(body, f.A, f.Session));
        Assert.IsNull(AreaNpcWornArt.Changed(body, f.A, f.Session, _ => null));
    }

    [TestMethod]
    public void An_npc_the_map_has_alive_keeps_its_art_through_a_death_and_a_raise()
    {
        using var f = AreaAiHostRebindTests.Open();
        var sleeper = Row(f.RowA, Lying, 0);
        Kill(f.Session, f.A);
        Raise(f.Session, f.A);
        Assert.IsFalse(AreaNpcWornArt.Raised(sleeper, f.A, f.Session));
        Assert.IsNull(AreaNpcWornArt.Changed(sleeper, f.A, f.Session, _ => null));
    }

    [TestMethod]
    public void Its_monster_body_stands_too()
    {
        var art = new SessionTraitArt(5, 1);
        using var f = AreaAiHostRebindTests.Open();
        var body = Row(f.RowA, Lying, LifeLimits.DeathHitPointDamage);
        Raise(f.Session, f.A);
        Assert.AreEqual(0, Arcanum.Simulation.Equipment.WeaponArtRules.AnimationOf(AreaNpcWornArt.TraitArt(AreaNpcWornArt.Own(Lying, body, f.A, f.Session), art)));
    }

    [TestMethod]
    public void It_lies_flat_only_until_the_raise()
    {
        var flat = new AreaDrawCommand[] { AreaFlatBodies.LieFlat(Command()) };
        Assert.AreEqual(3, flat[0].Phase);
        Assert.AreEqual(4, AreaFlatBodies.StandUp(flat[0]).Phase);

        static AreaDrawCommand Command() => (AreaDrawCommand)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(AreaDrawCommand));
    }

    [TestMethod]
    public void It_holds_its_cell_while_it_lives_moved_or_not()
    {
        using var f = AreaAiHostRebindTests.Open();
        var cell = AreaAiHostRebindTests.NpcA(f).Origin;
        var body = AreaAiHostRebindTests.NpcA(f, Row(f.RowA, Lying, LifeLimits.DeathHitPointDamage));
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        var scene = f.Scene(0, steps, [body]);
        var host = f.Build(scene);
        var grid = new AreaGridSession(steps, SimulationTime.At(0), StepDuration.Of(1), chart: scene.Chart, start: scene.Chart.ToChart(new AreaStepCell(20, 20)));
        var overlay = new AreaPcOverlay(new Live(f, grid, host));

        Kill(f.Session, f.A);
        Holds("dead");
        Raise(f.Session, f.A);
        Holds("raised", cell);
        CellCoord next = new(cell.X, cell.Y + 1);
        host.Movers.Step(f.A, body.Row.Key, body.Origin, next, 0, 100);
        host.Movers.Settle(1000);
        Holds("walked", next);
        host.Movers.Step(f.A, body.Row.Key, body.Origin, cell, 1000, 100);
        host.Movers.Settle(2000);
        Holds("back", cell);
        Kill(f.Session, f.A);
        Holds("dead again");
        host.Movers.Remove(f.A);
        Holds("dead again, without a mover");
        Raise(f.Session, f.A);
        Holds("raised once more", cell);

        void Holds(string when, params CellCoord[] cells)
        {
            CellCoord[] World(AreaOccupancy? occupancy) => [.. (occupancy?.Occupied ?? new HashSet<CellCoord>()).Select(c => grid.Chart.ToWorld(c)).Select(c => new CellCoord((int)c.X, (int)c.Y))];
            CollectionAssert.AreEquivalent(cells, World(overlay.Pc()), $"the hero, {when}");
            CollectionAssert.AreEquivalent(cells, World(overlay.ForCompanion(AreaOccupancy.None)), $"a companion, {when}");
        }
    }

    internal static GameSessionOwner Loaded(GameSessionOwner session)
    {
        var snapshot = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture())).Snapshot!;
        return GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new Arcanum.Scripting.GlobalFlags.OwnerEpoch(Guid.NewGuid()))).Owner!;
    }

    private sealed class Live(AreaAiHostRebindTests.Fixture f, AreaGridSession grid, AreaAiHost host) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => f.Session;
        public AreaGridSession? Grid => grid;
        public int Map => 1;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => host;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => f.Combat;
    }
}
