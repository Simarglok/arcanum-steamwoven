using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>The death charge of a created creature (<see cref="SessionSpellCaster.DeathCharges"/>), over an executor that only notes what it is asked.</summary>
[TestClass]
public sealed class SessionDeathChargeTests
{
    private const int Loaded = 990_191, Spent = 990_192;
    private static readonly SessionItemKind Charge = new(SessionItemType.Generic, 15152, 5600, 15132);

    private sealed class Map(GameSessionOwner owner) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == SessionSpellCaster.Hero ? new(id, SpellTargetObject.Pc, new(5, 5), HitPoints: owner.QueryHeroLife()!.Status.HitPoints) : null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) => null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private sealed class Asked(Action<string> fired) : ISessionItemTriggers
    {
        public List<(string Item, string Holder, SpellLocation Tile)> Fired { get; } = [];
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null)
        {
            Fired.Add((item, holder, tile));
            fired(item);
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Remove(string item, string holder) => SessionItemTriggerResult.None;
    }

    private static (GameSessionOwner Owner, SessionSpellCaster Caster, Asked Asked) Setup(Action<GameSessionOwner, string>? fired = null)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        var asked = new Asked(item => fired?.Invoke(owner, item));
        return (owner, new(owner, _ => null, new Map(owner), new Events())
        {
            ItemTriggers = asked, DeathCharges = () => prototype => prototype == Loaded ? new(Charge, Spent) : null,
        }, asked);
    }

    private static string Make(GameSessionOwner owner, int prototype, int x) =>
        owner.CreateObject(owner.Version, SessionCreatedKind.Critter, prototype, SessionFixtures.Exterior, new CellCoord(x, 6)).Object!.Entity;

    private static void Kill(GameSessionOwner owner, string npc) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyDamage(owner.Version, SessionCritterCombat.From(npc, AttackStateTests.Npc(stats: AttackStateTests.Stats(willpower: 9), critterFlags: 0)).Combat!.Target,
            new LifeDamage { HitPoints = 10_000 }, new SessionDamageParties(null, null)).Disposition);

    [TestMethod]
    public void A_dead_creature_sets_off_its_charge_on_its_tile_once_and_leaves_no_item()
    {
        string? lay = null;
        var (owner, caster, asked) = Setup((session, item) => lay = session.QueryPlacedItems().Single(p => p.Entity == item) is { Cell: { X: 7, Y: 6 } } ? item : null);
        using var _ = owner;
        var creature = Make(owner, Loaded, 7);
        caster.FireItemEvents([]);
        Assert.AreEqual((0, Loaded), (asked.Fired.Count, owner.QueryCreatedObject(creature)!.Prototype), "alive");
        Kill(owner, creature);
        caster.FireItemEvents([]);
        caster.FireItemEvents([]);
        var (item, holder, tile) = asked.Fired.Single();
        Assert.AreEqual((SessionSpellCaster.Hero, new SpellLocation(7, 6), item), (holder, tile, lay), "the item lay on the creature's tile while its event ran, the hero's");
        Assert.AreEqual((Spent, 0, true), (owner.QueryCreatedObject(creature)!.Prototype, owner.QueryPlacedItems().Count, owner.IsItemDestroyed(item)));
    }

    [TestMethod]
    public void A_creature_a_blast_kills_goes_off_next_and_the_chain_ends()
    {
        var chain = new Queue<string>();
        var (owner, caster, asked) = Setup((session, _) => { if (chain.TryDequeue(out var next)) Kill(session, next); });
        using var _ = owner;
        var creatures = Enumerable.Range(7, 3).Select(x => Make(owner, Loaded, x)).ToArray();
        var plain = Make(owner, 27411, 12);
        foreach (var next in creatures.Skip(1).Append(plain)) chain.Enqueue(next);
        Kill(owner, creatures[0]);
        caster.FireItemEvents([]);
        CollectionAssert.AreEqual(new uint[] { 7, 8, 9 }, asked.Fired.Select(f => f.Tile.X).ToArray(), "each once, in turn; an ordinary creature not at all");
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    /// <summary>A push or a walk records the creature's place and leaves the cell it was made on.</summary>
    [TestMethod]
    public void A_moved_creature_goes_off_where_it_stands()
    {
        CellCoord? lay = null;
        var (owner, caster, asked) = Setup((session, item) => lay = session.QueryPlacedItems().Single(p => p.Entity == item).Cell);
        using var _ = owner;
        var creature = Make(owner, Loaded, 7);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordNpcPlace(owner.Version, SessionFixtures.Exterior, creature, new CellCoord(9, 8), NeighborDirection.XPlus).Disposition);
        Kill(owner, creature);
        caster.FireItemEvents([]);
        Assert.AreEqual((new SpellLocation(9, 8), new CellCoord(9, 8)), (asked.Fired.Single().Tile, lay));
    }

    /// <summary>A pass before the prototypes can be read leaves no answer behind: the next pass asks again, with no created object changed between the two.</summary>
    [TestMethod]
    public void A_pass_before_the_prototypes_are_open_remembers_nothing()
    {
        var (owner, caster, asked) = Setup();
        using var _ = owner;
        var charges = caster.DeathCharges!;
        var open = false;
        caster.DeathCharges = () => open ? charges() : null;
        Kill(owner, Make(owner, Loaded, 7));
        caster.FireItemEvents([]);
        Assert.AreEqual(0, asked.Fired.Count);
        open = true;
        caster.FireItemEvents([]);
        Assert.AreEqual(1, asked.Fired.Count);
    }

    /// <summary>The executor fails in the middle: the item is taken away all the same.</summary>
    [TestMethod]
    public void A_failing_executor_leaves_no_item_behind()
    {
        var (owner, caster, _) = Setup((_, _) => throw new InvalidOperationException("no run"));
        using var _ = owner;
        Kill(owner, Make(owner, Loaded, 7));
        Assert.ThrowsExactly<InvalidOperationException>(() => caster.FireItemEvents([]));
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    [TestMethod]
    public void A_dead_hero_owns_no_blast()
    {
        var (owner, caster, asked) = Setup();
        using var _ = owner;
        owner.ApplyDamage(owner.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 10_000 }, new SessionDamageParties(null, null));
        var creature = Make(owner, Loaded, 7);
        Kill(owner, creature);
        caster.FireItemEvents([]);
        Assert.AreEqual(creature, asked.Fired.Single().Holder);
    }

    /// <summary>What is due is read from the session, so a caster made later (a load, a new window) sets it off.</summary>
    [TestMethod]
    public void A_charge_that_did_not_go_off_waits_for_the_next_host()
    {
        var (owner, caster, asked) = Setup();
        using var _ = owner;
        caster.DeathCharges = null;
        var creature = Make(owner, Loaded, 7);
        Kill(owner, creature);
        caster.FireItemEvents([]);
        Assert.AreEqual((0, Loaded, 0), (asked.Fired.Count, owner.QueryCreatedObject(creature)!.Prototype, owner.QueryPlacedItems().Count));
        var next = new SessionSpellCaster(owner, _ => null, new Map(owner), new Events()) { ItemTriggers = asked, DeathCharges = () => prototype => prototype == Loaded ? new(Charge, Spent) : null };
        next.ProcessEvents();
        Assert.AreEqual((1, Spent), (asked.Fired.Count, owner.QueryCreatedObject(creature)!.Prototype));
    }
}
