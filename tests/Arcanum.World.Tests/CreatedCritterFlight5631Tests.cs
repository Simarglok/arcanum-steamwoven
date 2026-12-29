using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5631 (ledger PF1, PF2; 0x4B39B0, 0x4B24F0): the shot and the throw of a critter the session created, and those at one, fly as a map NPC's do, and the flight goes on after a load.
/// Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterFlight5631Tests
{
    private const int Map = 1;
    internal const uint Art = 0x10000;
    internal static readonly CellCoord From = new(10, 20), To = new(10, 26);

    // The host program as far as a flight asks it; every other ask answers the default (no AI host: a strike is recorded and hurts nobody).
    public class FlightLive : DispatchProxy
    {
        internal World World = null!;
        internal AreaUseScriptHost? UseScripts;
        /// <summary>The AI host a strike tells, the rows of the map beside the NPCs, and what the hero's items throw as (null: no throw of an item is asked).</summary>
        internal AreaAiHost? Ai;
        internal CellCoord Stands = To;
        internal AreaObjectRecord[] Things = [];
        internal IReadOnlyList<SessionGridMoveItem?>? KitMove;
        internal IReadOnlyList<SessionWearableItem?>? KitWear;
        internal readonly List<(string Item, int Point)> ThrownScripts = [];
        /// <summary>What a thrown item's script does (its point and its extra object), and the hit scripts the hero's other points run.</summary>
        internal Action<int, string?>? OnThrownScript;
        internal Action<SessionHitScriptEvent>? HeroHits;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Session" => World.Session,
            "get_Map" => Map,
            "get_MapRows" => World.MapRows,
            "get_Rows" => new[] { World.Fixture.RowA, World.Fixture.RowB }.Concat(Things).ToArray(),
            "get_Ai" or "get_AiBuilt" => Ai,
            "get_Inventory" when KitMove is not null => World.Fixture.Inventory,
            "get_KitGridMove" => KitMove,
            "get_KitWear" => KitWear,
            "CellLight" => AttackRules.MaxLightLevel,
            "get_Combat" => World.Fixture.Combat,
            "Host" => World.Host,
            "get_ProjectileHostOrNull" or "get_ShownHost" => World.Host,
            "LineOfFire" => World.Line,
            "get_HeroCell" => Stands,
            "LiveCell" => World.CellOf((AreaObjectRecord)args![1]!),
            "NpcCell" => World.CellOf((AreaObjectRecord)args![0]!) ?? new CellCoord((int)((AreaObjectRecord)args[0]!).WorldX!.Value, (int)((AreaObjectRecord)args[0]!).WorldY!.Value),
            "CompanionsAt" => Array.Empty<AreaObjectRecord>(),
            "IsCompanion" => World.Party.Contains("oid:" + ((AreaObjectKey)args![0]!).ObjectIdSha256),
            "get_UseScripts" => UseScripts,
            "TakingDamageGoesOn" => Note($"damage {args![0]} {args[1]}", true),
            "DestroyedHit" => Note($"sound {args![2]}", null),
            "EventRun" => args![1],
            "ScriptCodeOfCast" => args![0],
            "RunThrownItemScript" => Ran((string)args![1]!, (int)args[3]!, (string?)args[4]),
            "HeroHitScripts" => HeroHits,
            "ItemRow" => World.Fixture.Inventory.KnownRow((string)args![0]!),
            "ItemArt" => Drawn((AreaObjectRecord)args![0]!),
            "WeaponFlightSteps" => Paced((int?)args![0]),
            _ => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null,
        };
        /// <summary>ARC-WORLD-5810: the rows whose own art was asked for, and the weapon prototypes whose pace was.</summary>
        internal readonly List<AreaObjectRecord> ItemArts = [];
        internal readonly List<int?> Paces = [];
        /// <summary>ARC-MAGIC-5736: the taking-damage scripts asked and the hits on a destroyed critter that sounded, in order.</summary>
        internal readonly List<string> Asked = [];
        private object? Note(string what, object? answer) { Asked.Add(what); return answer; }
        private object? Drawn(AreaObjectRecord row) { ItemArts.Add(row); return null; }
        private object Paced(int? prototype) { Paces.Add(prototype); return ProjectileRules.DefaultStepsPerTick; }
        private object? Ran(string item, int point, string? target) { ThrownScripts.Add((item, point)); OnThrownScript?.Invoke(point, target); return null; }
    }

    // One session over the synthetic map with the critters it created, and the projectile rules with their host.
    internal sealed class World : IDisposable
    {
        public readonly AreaAiHostRebindTests.Fixture Fixture;
        public readonly AreaProjectileFlights Flights;
        public readonly FlightLive Live;
        public readonly Dictionary<string, CellCoord> Cells;
        /// <summary>Where an NPC <see cref="Cells"/> does not name stands, as the host program asks it; null answers no cell.</summary>
        public Func<AreaObjectRecord, CellCoord?>? Standing { get; set; }
        /// <summary>The companions the group of the shown map holds.</summary>
        public HashSet<string> Party { get; init; } = [];
        public readonly AreaLineOfFire Line;
        /// <summary>The shown map's rows. The session's seed lists a created thrower with its item too; the map's data does not.</summary>
        public readonly AreaInventoryMap MapRows;
        private readonly AreaCreatedCritters _created;
        private readonly FrameStep _step;
        private AreaProjectileHost? _host;

        public World(AreaAiHostRebindTests.Fixture? restored = null, Dictionary<string, CellCoord>? cells = null)
        {
            Fixture = restored ?? AreaAiHostRebindTests.Open();
            Cells = cells ?? [];
            var seed = Fixture.Contents.Seed;
            var shown = seed.Holders.Where(h => SessionCreatedObject.KindOf(h.Entity) is null).ToArray();
            MapRows = new(Map, new([.. shown], [.. seed.Items.Where(i => shown.Any(h => h.Items.Contains(i.Entity)))]),
                shown.SelectMany(h => h.Items.Append(h.Entity)).ToDictionary(entity => entity, Fixture.Contents.Row));
            _created = new(Session, made => new(CreatedRowFailure.None, CreatedRow(made.Entity, made.Cell)));
            Sync();
            var steps = AreaAiHostRebindTests.Sector(0, 0);
            var scene = Fixture.Scene(0, steps, []);
            var grid = new AreaGridSession(steps, SimulationTime.At(0), StepDuration.Of(1), chart: scene.Chart, start: To);
            Line = AreaLineOfFireNow.Build(grid, [], Session, null, null, null, null, Fixture.Combat, Map, null, new Dictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>())!;
            var live = DispatchProxy.Create<IProjectileLive, FlightLive>();
            Live = (FlightLive)(object)live;
            Live.World = this;
            Flights = new(live);
            _step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, () => Host) };
        }

        public static AreaObjectRecord CreatedRow(string entity, CellCoord cell) =>
            AreaAiHostRebindTests.NpcWith(new("created", Map, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(entity), 0), cell, (1, 1));

        public GameSessionOwner Session => Fixture.Session;
        public AreaProjectileHost Host => _host = Flights.HostFor(_host, Session);
        public string Make(CellCoord cell)
        {
            var made = Session.CreateObject(Session.Version, SessionCreatedKind.Critter, 28359, new(Map), cell).Object!.Entity;
            Sync();
            return made;
        }
        public void Sync() => Fixture.Inventory.Resolver.SetCreated(_created.Maps(new(Map)));
        public CellCoord? CellOf(AreaObjectRecord row) => row.Key == AreaProjectileFlights.HeroRow.Key ? To : Cells.TryGetValue(AreaUseScriptHost.EntityId(row), out var cell) ? cell : Standing?.Invoke(row);
        public World Reload() => new(Fixture.Reload(), Cells) { Party = Party };
        public void Fly() { for (var i = 0; i < 400 && Host.Count > 0; i++) _step.AdvanceHost(20); }
        public void Dispose() => Session.Dispose();
    }

    private const string Made = SessionCreatedObject.CritterPrefix + "1";
    internal static readonly SessionItemKind Dagger = new(SessionItemType.Weapon, 1000, 2, 30002);
    internal static readonly AreaObjectRecord MapThrower = AreaAiHostRebindTests.NpcWith(new(new('c', 64), Map, AreaSourceKind.Mobile, 1, 5, 500, new('c', 64), 100), From, (1, 1));
    private static readonly AreaObjectRecord DaggerRow = MapThrower with { Key = new(new('d', 64), Map, AreaSourceKind.Mobile, 1, 6, 600, new('d', 64), 100), Type = 5, PrototypeNumber = 1000 };

    // The map with a thrower that holds a dagger: an NPC of the map, or the first critter the session will create.
    private static AreaAiHostRebindTests.Fixture WithThrower(bool made)
    {
        var row = made ? World.CreatedRow(Made, From) : MapThrower;
        var item = AreaUseScriptHost.EntityId(DaggerRow);
        return AreaAiHostRebindTests.Open(extra: (new(AreaUseScriptHost.EntityId(row), SessionHolderKind.Npc, false, false, [], [item]),
            new(item, new SessionItemFacts(Dagger, 1, 0, (int)EquipmentSlot.Weapon, null, []), null), row, DaggerRow));
    }

    private static CombatFields Weapon(bool thrown) =>
        new(CombatFieldOrigin.AreaObject, new CombatObjectFields(5, 5000, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 1, 0, 0, 0, (int)EquipmentSlot.Weapon, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28, 0),
            new CombatWeaponFields(thrown ? CombatWeaponFlags.DefaultThrows : 0, thrown ? CombatWeaponSkill.Melee : CombatWeaponSkill.Bow, 0, 0,
                [new(2, 6), new(0, 0), new(0, 0), new(0, 0), new(0, 0)], [0, 0, 0, 0, 0], 10, 0, thrown ? 1 : 12, 0, 0, 0, 10000, 0, 0, 0, 0, 0, 0, 0) { MissileArt = unchecked((int)Art) },
            null, null, null, null, null);

    internal static SessionCritterCombat Armed(AreaObjectRecord row, string entity, bool thrown) =>
        SessionCritterCombat.From(entity, CombatFieldReader.Read(row).Fields!, [Weapon(thrown)]).Combat!;

    internal static AreaObjectRecord RowOf(World world, string entity) =>
        entity == AiSchedulerRules.Pc ? AreaProjectileFlights.HeroRow : world.Flights.CritterRow(world.Session, entity) ?? throw new AssertFailedException($"{entity} has a row");

    // One arrow of the attacker at the target, decided and not launched yet.
    internal static SessionShot Shoot(World world, string attacker, string bow, string target)
    {
        var result = world.Session.AttackByNpc(world.Session.Version, new SessionNpcAttack(Armed(RowOf(world, attacker), attacker, false))
        {
            Target = target == AiSchedulerRules.Pc ? null : Armed(RowOf(world, target), target, false), Distance = 6, LineOfFire = new(0, false), Flight = true,
            AttackerWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(bow, new(1000, 0, 0, false)) { MissileArt = Art } },
        });
        return result.Shot ?? throw new AssertFailedException($"no shot: {result.Failure} {result.Resolution?.Refusal}");
    }

    private static string Bow(World world, string holder)
    {
        var bow = world.Session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(world.Session.CreateMadeItem(new(bow, Dagger, SessionCreatePlace.NpcList, new SessionItemWeight(1, 0, 0), Holder: holder)));
        return bow;
    }

    internal static bool Launch(World world, string attacker, string target, SessionShot shot, bool thrown) =>
        thrown ? world.Flights.AiLaunchThrown(attacker, shot, From, To) : world.Flights.AiLaunchShot(attacker, target, shot, From, To);

    // An arrow or a thrown dagger decided a hit, not launched yet. Attacker and target: "map" an NPC of the map, "made" a created critter, "hero" the hero.
    internal static (World World, string Attacker, string Target, SessionShot Shot) Decided(string from, string to, bool thrown)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var world = new World(thrown ? WithThrower(from == "made") : null);
            var attacker = from == "made" ? world.Make(From) : thrown ? AreaUseScriptHost.EntityId(MapThrower) : world.Fixture.A;
            var target = to switch { "hero" => AiSchedulerRules.Pc, _ => world.Make(To) };
            world.Cells[attacker] = From;
            world.Cells[target] = To;
            var bow = Bow(world, world.Fixture.A);
            var shooter = world.Fixture.A;
            if (!thrown) { shooter = attacker; if (attacker != world.Fixture.A) bow = Bow(world, attacker); }
            // The throw has one dagger, so each attempt spends one more shot of the session's die before it.
            for (var spent = 0; spent < (thrown ? attempt : 0); spent++) world.Session.EndShot(Shoot(world, shooter, bow, AiSchedulerRules.Pc));
            SessionShot shot;
            if (thrown)
            {
                var item = AreaUseScriptHost.EntityId(DaggerRow);
                var result = world.Session.ThrowByNpc(world.Session.Version, new SessionNpcThrow(Armed(RowOf(world, attacker), attacker, true), item, 1, From, To)
                {
                    Struck = to == "hero" ? null : Armed(RowOf(world, target), target, false), StruckHero = to == "hero", StruckCell = To, Flight = true, LineOfFire = new(0, false),
                    ThrowerWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(item, new(1000, 0, 0, false)) { MissileArt = Art } },
                });
                Assert.AreEqual(GameSessionFailure.None, result.Failure);
                shot = result.Shots.Single();
            }
            else
            {
                shot = Shoot(world, attacker, bow, target);
                for (var tries = 0; tries < 300 && world.Session.QueryNpcShot(shot) is { Hit: false }; tries++) { world.Session.EndShot(shot); shot = Shoot(world, attacker, bow, target); }
            }
            if (world.Session.QueryNpcShot(shot) is { Hit: true }) return (world, attacker, target, shot);
            world.Dispose();
        }
        throw new AssertFailedException("no hit within the bounded run");
    }

    [TestMethod]
    [DataRow("map", "hero", false)]
    [DataRow("made", "hero", false)]
    [DataRow("map", "made", false)]
    [DataRow("made", "made", false)]
    [DataRow("map", "hero", true)]
    [DataRow("made", "hero", true)]
    [DataRow("map", "made", true)]
    [DataRow("made", "made", true)]
    public void It_flies_and_strikes_its_target_and_so_it_does_after_a_load(string from, string to, bool thrown)
    {
        var (world, attacker, target, shot) = Decided(from, to, thrown);
        using var _ = world;
        Assert.IsTrue(Launch(world, attacker, target, shot, thrown), "launched");
        var flying = world.Host.Projectiles.Single();
        Assert.AreEqual((RowOf(world, attacker).Key, RowOf(world, target).Key), (flying.Shooter!.Key, flying.Target.Key));
        Assert.AreEqual(thrown ? flying.Shooter : null, flying.Thrower);

        using var loaded = world.Reload();
        var restored = loaded.Host.Projectiles.SingleOrDefault();
        Assert.IsNotNull(restored, "adopted after the load");
        Assert.AreEqual((flying.Entity, shot, flying.Shooter.Key, flying.Target.Key, flying.Thrower?.Key), (restored.Entity, restored.Shot, restored.Shooter!.Key, restored.Target.Key, restored.Thrower?.Key));

        foreach (var run in new[] { world, loaded })
        {
            run.Fly();
            Assert.AreEqual((shot, ProjectileStrikeKind.Target), (run.Flights.Ends.Single().Shot, run.Flights.Ends.Single().Strike), ReferenceEquals(run, world) ? "in play" : "after the load");
        }
    }

    // ARC-WORLD-5810: the shown map lists the dagger of its own NPC only; a thrower the shown map does not list (a created one) throws an item with a row of its own too.
    [TestMethod]
    [DataRow("map")]
    [DataRow("made")]
    public void A_thrown_item_flies_with_its_own_row_whoever_threw_it(string from)
    {
        var (world, attacker, target, shot) = Decided(from, "hero", true);
        using var _ = world;
        Assert.AreEqual(from == "map", world.MapRows.TryGetRow(AreaUseScriptHost.EntityId(DaggerRow), out var _), "among the shown map's rows");
        Assert.IsTrue(Launch(world, attacker, target, shot, true), "launched");
        Assert.AreEqual(DaggerRow.Key, world.Live.ItemArts.Single().Key, "its own art");
        Assert.AreEqual(DaggerRow.PrototypeNumber, world.Live.Paces.Single(), "the pace of its own prototype");
    }

    internal static readonly SessionItemKind HeroBow = new(SessionItemType.Weapon, 10073, 7013, 10073);

    // The hero wields the bow of its kit (HeroBow, "kit:1") and shoots at the critter until an arrow is decided a hit; it is not launched yet.
    internal static (AreaCombatTarget Aimed, SessionShot Shot) HeroShot(World world, string target)
    {
        var session = world.Session;
        var weapon = new EquipmentItem
        {
            Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000,
            Weapon = new EquipmentWeapon { Skill = CombatSkill.Bow, Range = 10, Damage = DamageRanges.None with { Normal = new(1, 2) }, SpeedFactor = 15 },
        };
        Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, "kit:1", EquipmentSlot.Weapon, new SessionWearableItem(HeroBow, [], false, weapon), (_, _) => true, AreaInventoryHost.DiagnosticInsertCheck).Disposition);
        var aimed = world.Fixture.Combat.Target(session, target)!;
        for (var tries = 0; tries < 300; tries++)
        {
            var result = session.AttackCritter(session.Version, new(aimed.Build.Combat!) { Distance = 6, Flight = true, LineOfFire = new(0, false) });
            Assert.AreEqual(GameSessionFailure.None, result.Failure);
            if (result.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit) return (aimed, result.Shot!.Value);
            foreach (var missed in result.Shots) session.EndShot(missed);
        }
        throw new AssertFailedException("no hit within the bounded run");
    }

    // The hero's own arrow (0x4B39B0 is the hero's path too): the row of a created critter it was shot at is kept by the save.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_heros_arrow_at_it_flies_on_after_a_load(bool made)
    {
        using var world = new World(AreaAiHostRebindTests.Open(heroEdit: hero => hero with { Kit = [new SessionHeroKitItem(HeroBow)] }));
        var target = made ? world.Make(From) : world.Fixture.A;
        world.Cells[target] = From;
        var (aimed, shot) = HeroShot(world, target);
        world.Flights.FlyHeroShot(shot, From, Art, false, 10, true, aimed.Row, new HeroShotCritter(aimed, null), null, false);
        Assert.AreEqual(aimed.Row.Key, world.Host.Projectiles.Single().Target.Key);

        using var loaded = world.Reload();
        var restored = loaded.Host.Projectiles.SingleOrDefault();
        Assert.IsNotNull(restored, "adopted after the load");
        Assert.AreEqual((shot, aimed.Row.Key, target), (restored.Shot, restored.Target.Key, ((HeroShotCritter)restored.Critter!).Target.Entity));
        loaded.Fly();
        Assert.AreEqual(ProjectileStrikeKind.Target, loaded.Flights.Ends.Single().Strike);
    }

    [TestMethod]
    [DataRow("made", "hero", false)]
    [DataRow("map", "made", false)]
    [DataRow("made", "hero", true)]
    [DataRow("map", "made", true)]
    public void One_destroyed_before_the_launch_launches_nothing(string from, string to, bool thrown)
    {
        var (world, attacker, target, shot) = Decided(from, to, thrown);
        using var _ = world;
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.DestroyCreatedObject(world.Session.Version, from == "made" ? attacker : target).Disposition);
        Assert.IsFalse(Launch(world, attacker, target, shot, thrown), "before the host's sync");
        world.Sync();
        Assert.IsFalse(Launch(world, attacker, target, shot, thrown));
        Assert.AreEqual(0, world.Host.Count);
    }

    [TestMethod]
    public void A_restored_flight_whose_created_target_is_gone_ends()
    {
        var (world, attacker, target, shot) = Decided("map", "made", false);
        using var _ = world;
        Assert.IsTrue(Launch(world, attacker, target, shot, false));
        world.Session.DestroyCreatedObject(world.Session.Version, target);
        using var loaded = world.Reload();
        Assert.AreEqual((0, 0, 0), (loaded.Host.Count, loaded.Session.QueryProjectiles().Count, loaded.Session.QueryShotsInFlight().Count));
    }
}
