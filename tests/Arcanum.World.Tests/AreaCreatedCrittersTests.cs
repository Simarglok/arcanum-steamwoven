using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Objects;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-359 (E1-c, TM4): a critter the session created has a row the world reads by identity: the record resolver and the combat host answer it as they answer a map NPC, and the AI host runs it
/// (stands it where it was made, gives it its first tick, keeps it through a window move and drops it when the session destroys it). Synthetic rows on invented sectors, no original data.
/// </summary>
[TestClass]
public sealed class AreaCreatedCrittersTests
{
    private const int Map = 1, Prototype = 28359;
    private static readonly CellCoord Spot = new(66, 12);

    // A created critter's row: the test NPC under the key a created entity gets (the real builder reads the prototype; the host tests need no file).
    private static CreatedObjectRowResult Row(SessionCreatedObject made) => new(CreatedRowFailure.None,
        AreaAiHostRebindTests.NpcWith(new("created", made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0), made.Cell, (1, 1)));

    private static SessionCreatedObject Make(AreaAiHostRebindTests.Fixture f, CellCoord cell)
    {
        var made = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, Prototype, new(Map), cell);
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        return made.Object!;
    }

    [TestMethod]
    public void A_created_critters_row_resolves_by_identity_and_builds_combat_facts()
    {
        using var f = AreaAiHostRebindTests.Open();
        var critter = Make(f, Spot);
        var created = new AreaCreatedCritters(f.Session, Row);
        Assert.IsNull(f.Combat.Record(critter.Entity), "before the resolver is given the critters nothing knows it");
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        var record = f.Combat.Record(critter.Entity);
        Assert.IsNotNull(record, "the resolver answers the created entity without any home map");
        Assert.AreEqual((Map, (long)Spot.X, (long)Spot.Y), (record.HomeMap, record.Row.WorldX!.Value, record.Row.WorldY!.Value));
        Assert.AreEqual(Map, f.Combat.HomeMap(critter.Entity));
        Assert.IsNotNull(f.Combat.Critter(critter.Entity), "the NPC's combat facts build from the row (a holder of the one-row map)");
        // The hero can target it: by identity and by the key its row carries, through the session's holder view of its map (the one-row map has no session seed).
        var target = f.Combat.Target(f.Session, critter.Entity);
        Assert.IsNotNull(target, "a created critter is an NPC holder of its map for the combat host");
        Assert.AreEqual((critter.Entity, false), (target.Entity, target.Dead));
        Assert.AreEqual(critter.Entity, f.Combat.Target(f.Session, record.Row.Key)?.Entity);
        Assert.AreEqual(critter.Entity, f.Combat.Target(f.Session, Map, record.Row.Key)?.Entity);
        Assert.IsNotNull(f.Combat.Holder(f.Session, critter.Entity));
        // The map's own NPCs are unchanged, and the one-row maps are not held maps.
        Assert.IsNotNull(f.Combat.Record(f.A));
        Assert.IsFalse(f.Inventory.Resolver.Maps.Any(map => map.TryGetRow(critter.Entity, out _)));
        // A critter the session destroyed leaves the resolver at the next set.
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter.Entity).Disposition);
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        Assert.IsNull(f.Combat.Record(critter.Entity));
    }

    /// <summary>A script asks for the combat values of an NPC of the shown map by the map: a critter the session created there answers as a placed one does, on no other map, and no more once it is destroyed.</summary>
    [TestMethod]
    public void A_script_reads_the_combat_values_of_a_created_critter_of_the_shown_map()
    {
        using var f = AreaAiHostRebindTests.Open();
        var critter = Make(f, Spot);
        var created = new AreaCreatedCritters(f.Session, Row);
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        var asked = WorldAssembly.ScriptNpcBuild(f.Combat, f.Session, Map, critter.Entity, companion: false);
        Assert.IsNotNull(asked.Combat, asked.Failure.ToString());
        Assert.IsTrue(f.Session.QueryLife(asked.Combat.Target).View is { Status: { IsDead: false, MaxHitPoints: > 0 } }, "its hit points read");
        Assert.AreSame(f.Combat.Build(f.Session, critter.Entity).Combat, asked.Combat, "the same values as by its identity");
        Assert.IsNotNull(f.Combat.Critter(Map, critter.Entity), "also by the overload without a session");
        Assert.IsNull(WorldAssembly.ScriptNpcBuild(f.Combat, f.Session, Map + 1, critter.Entity, companion: false).Combat, "it stands on no other map");
        Assert.IsNotNull(WorldAssembly.ScriptNpcBuild(f.Combat, f.Session, Map, f.A, companion: false).Combat, "a placed NPC as before");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter.Entity).Disposition);
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        Assert.IsNull(WorldAssembly.ScriptNpcBuild(f.Combat, f.Session, Map, critter.Entity, companion: false).Combat);
    }

    /// <summary>A loaded game gives a created critter's number again: the same host answers the values of the critter that has the number now, with and without the session, and an entry goes with its row in one session too.</summary>
    [TestMethod]
    public void A_number_given_again_after_a_load_answers_the_new_critters_values()
    {
        using var f = AreaAiHostRebindTests.Open();
        // The prototype decides the hit points, as an installed prototype's do.
        static CreatedObjectRowResult Of(SessionCreatedObject made) => WithHitPointBonus(Row(made), made.Prototype == Prototype ? 5 : 900);
        using var loaded = Load(f.Session);
        var first = Make(f, Spot);
        f.Inventory.Resolver.SetCreated(new AreaCreatedCritters(f.Session, Of).Maps(new(Map)));
        var before = Asked(f.Session, first.Entity);

        // The game saved before the first critter was made: the next one made in it takes the same number, from another prototype.
        var second = loaded.CreateObject(loaded.Version, SessionCreatedKind.Critter, Prototype + 1, new(Map), Spot).Object!;
        Assert.AreEqual(first.Entity, second.Entity, "the number is given again");
        Assert.AreEqual(GameSessionFailure.None, f.Inventory.Attach(loaded));
        f.Inventory.Resolver.SetCreated(new AreaCreatedCritters(loaded, Of).Maps(new(Map)));
        var after = Asked(loaded, second.Entity);
        Assert.AreEqual((before.Session + 895, before.Map + 895), after, "the new critter's hit points");

        // A row built again in the same session (a critter that changed the map) is read again as well.
        f.Inventory.Resolver.SetCreated(new AreaCreatedCritters(loaded, made => WithHitPointBonus(Row(made), 5)).Maps(new(Map)));
        Assert.AreEqual(before, Asked(loaded, second.Entity));

        (int Session, int Map) Asked(GameSessionOwner session, string entity) =>
            (session.QueryLife(WorldAssembly.ScriptNpcBuild(f.Combat, session, Map, entity, companion: false).Combat!.Target).View!.Status.MaxHitPoints,
                session.QueryLife(f.Combat.Critter(Map, entity)!.Target).View!.Status.MaxHitPoints);
    }

    // The row with its hit point adjustment (field 27).
    private static CreatedObjectRowResult WithHitPointBonus(CreatedObjectRowResult made, int bonus) => made with
    {
        Row = made.Row! with { EffectiveFields = [.. made.Row.EffectiveFields.Where(field => field.Slot != 27), new(27, AreaPresence.Value, AreaValueOrigin.Instance, bonus, [], null)] },
    };

    // The placement's map for a generator of cap 1: the copy stands on the generator's own tile, nothing is asked of the map.
    private sealed class NoStepMap : Arcanum.Simulation.Items.IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => null;
        public Arcanum.Simulation.Items.DropPath Path(CellCoord from, CellCoord to, Arcanum.Simulation.Items.DropOwner owner) => Arcanum.Simulation.Items.DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }

    // ARC-WORLD-1526 (GS5): a monster generator's copy is built from the generator's row (its instance fields, unmarked), not from its prototype; without a known generator row it falls back to the prototype.
    [TestMethod]
    public void A_generators_copy_is_built_from_the_generators_row_and_falls_back_to_the_prototype()
    {
        using var f = AreaAiHostRebindTests.Open();
        // The generator: the fixture's NPC with the generator's marks on both flag words and an instance faction.
        AreaFieldValue Own(int slot, long number) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, number, [], null);
        var generator = f.RowA with
        {
            DirectFields = [Own(18, 0x400002), Own(69, 0x80000), Own(81, 31)],
            EffectiveFields = [.. f.RowA.EffectiveFields.Where(field => field.Slot is not (18 or 69 or 81)), Own(18, 0x400002), Own(69, 0x80000), Own(81, 31)],
        };
        var run = new SessionGeneratorRun
        {
            Entity = f.A, Map = new(Map), Cell = Spot, Prototype = Prototype, Rate = 3, DropMap = new NoStepMap(),
            Packed = new Arcanum.Simulation.Ai.GeneratorSettings(Arcanum.Simulation.Ai.GeneratorSettings.ByDay, 9, 1, 5, 0).Pack(),
        };
        var copy = f.Session.RunGenerator(f.Session.Version, run).Made.Single();
        Assert.AreEqual(f.A, copy.Summoner);
        var scripted = Make(f, Spot);   // a critter no generator made: always the prototype's row.
        var asked = new List<(string, int)>();
        var missing = new Func<int, Arcanum.Data.Characters.PrototypeFile>(_ => new(Arcanum.Data.Characters.PrototypeFileStatus.Missing, null));
        var built = new AreaCreatedCritters(f.Session, missing, (entity, map) => { asked.Add((entity, map)); return entity == f.A ? generator : null; });
        built.Maps(new(Map));
        CollectionAssert.AreEqual(new[] { (f.A, Map) }, asked, "only the generator's copy asks for a template");
        var row = built.Row(new(Map), copy.Entity)!;
        long Field(string _, int slot) => row.EffectiveFields.Single(field => field.Slot == slot).Number!.Value;
        Assert.AreEqual((31L, 0L, 0x2000L), (Field("faction", 81), Field("npc flags", 69), Field("object flags", 18)), "the generator's faction, its marks cleared, dynamic set");
        Assert.AreEqual((long)Spot.X | ((long)Spot.Y << 32), Field("location", 1));
        Assert.IsNull(built.Row(new(Map), scripted.Entity), "a critter that is no generator's copy has no row without its prototype (the test's lookup has none)");
        CollectionAssert.AreEqual(new[] { scripted.Entity }, built.Refused.Keys.ToArray());
        // No template known (the generator's row unresolved): the copy falls back to its prototype's row, which this lookup does not have.
        var fallback = new AreaCreatedCritters(f.Session, missing, (_, _) => null);
        fallback.Maps(new(Map));
        Assert.AreEqual(CreatedRowFailure.PrototypeMissing, fallback.Refused[copy.Entity]);
        // A copy that is no generator's (no template given at all) behaves as before.
        var plain = new AreaCreatedCritters(f.Session, missing);
        plain.Maps(new(Map));
        Assert.AreEqual(CreatedRowFailure.PrototypeMissing, plain.Refused[copy.Entity]);
    }

    // ARC-MAGIC-1169 (E1-f, SUM5): a critter an NPC summoned takes that NPC's faction (field 292) and alignment (stat 19) from its row; a hero summoner gives its alignment and no faction; no known row gives nothing.
    [TestMethod]
    public void A_summoned_critter_takes_an_npc_summoners_faction_and_alignment_and_a_critter_no_spell_made_takes_nothing()
    {
        using var f = AreaAiHostRebindTests.Open();
        AreaFieldValue Own(int slot, long number) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, number, [], null);
        var summoner = f.RowA with { EffectiveFields = [.. f.RowA.EffectiveFields.Where(field => field.Slot != 81), Own(81, 31)] };
        var asked = new List<(string, int)>();
        Func<string, int, AreaObjectRecord?> template = (entity, map) => { asked.Add((entity, map)); return entity == f.A ? summoner : null; };
        var expectedAlignment = Arcanum.Data.Combat.CombatFieldReader.Read(summoner).Fields!.Critter!.BaseStats[CreatedObjectRows.AlignmentStat];

        var npcMade = f.Session.CreateSummonedCritter(f.Session.Version, Prototype, new(Map), Spot, f.A, null).Object!;
        Assert.AreEqual(new CreatedCritterSummon(expectedAlignment, 31), AreaCreatedCritters.SummonOf(f.Session, template, npcMade));
        CollectionAssert.AreEqual(new[] { (f.A, Map) }, asked, "the summoner's row is asked of the shown map");

        var unknownMade = f.Session.CreateSummonedCritter(f.Session.Version, Prototype, new(Map), new(Spot.X + 1, Spot.Y), "oid:nobody", null).Object!;
        Assert.AreEqual(new CreatedCritterSummon(null), AreaCreatedCritters.SummonOf(f.Session, template, unknownMade), "a summoner whose row is not known: the experience is cleared, nothing is copied");
        Assert.AreEqual(new CreatedCritterSummon(null), AreaCreatedCritters.SummonOf(f.Session, null, npcMade), "no row lookup: nothing copied");

        var heroMade = f.Session.CreateSummonedCritter(f.Session.Version, Prototype, new(Map), new(Spot.X + 2, Spot.Y), SessionSpellCaster.Hero, null).Object!;
        var fromHero = AreaCreatedCritters.SummonOf(f.Session, template, heroMade)!;
        Assert.AreEqual((f.Session.QueryHero()?.Alignment, (int?)null), (fromHero.Alignment, fromHero.Faction), "a PC summoner leaves the prototype's faction");

        var plain = Make(f, new(Spot.X + 3, Spot.Y));
        Assert.IsNull(AreaCreatedCritters.SummonOf(f.Session, template, plain), "a critter no spell made (not summoned) copies nothing");
    }

    [TestMethod]
    public void The_ai_host_runs_a_created_critter_keeps_it_through_a_window_move_and_drops_it_when_destroyed()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        Assert.AreEqual(0, host.SyncCreated(created.Npcs(new(Map))), "nothing is created yet");
        var critter = Make(f, new(10, 12));
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        Assert.AreEqual(1, host.SyncCreated(created.Npcs(new(Map))));
        Assert.AreEqual(0, host.SyncCreated(created.Npcs(new(Map))), "a second sync adds nothing");
        Assert.AreEqual(new CellCoord(10, 12), host.Tile(critter.Entity), "it stands on the cell it was made on");
        CollectionAssert.Contains(host.Scene.Npcs.Select(n => n.Entity).ToArray(), critter.Entity);
        Assert.IsNotNull(f.Session.QueryAiTick(critter.Entity), "a created critter's heartbeat chain starts (a delayed first tick)");
        CollectionAssert.Contains(host.CrittersOn(new(10, 12)).ToArray(), critter.Entity);

        // A window move does not forget it, though no window holds its row and it stands idle.
        host.Rebind(f.Scene(64, AreaAiHostRebindTests.Sector(1, 0), []));
        Assert.AreEqual(new CellCoord(10, 12), host.Tile(critter.Entity), "the host's created critters are the map's, not a window's");
        CollectionAssert.Contains(host.Scene.Npcs.Select(n => n.Entity).ToArray(), critter.Entity);

        // The session destroys it: the next sync drops it from the host.
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter.Entity).Disposition);
        Assert.AreEqual(0, host.SyncCreated(created.Npcs(new(Map))));
        Assert.IsNull(host.Tile(critter.Entity), "a destroyed critter is no NPC of the host");
        CollectionAssert.DoesNotContain(host.Scene.Npcs.Select(n => n.Entity).ToArray(), critter.Entity);
    }

    // The original builds the light in the create (0x442260, ledger R5857-1): the light of the row the critter is built from stands where it stands, dead or alive, until it is destroyed or switched off.
    [TestMethod]
    public void The_saved_light_of_a_created_critter_stands_on_its_body_dead_or_alive()
    {
        const long SmallLight = 0x90080000, SmallColor = 0xA7583A;
        static AreaFieldValue Number(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Prototype, value, [], null);
        static CreatedObjectRowResult Lit(SessionCreatedObject made) => Row(made) is { Row: { } row } built
            ? built with { Row = row with { EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot is not (12 or 13 or 14)), Number(12, 0), Number(13, SmallLight), Number(14, SmallColor)] } } : throw new AssertFailedException();
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Lit);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        void Sync() { f.Inventory.Resolver.SetCreated(created.Maps(new(Map))); host.SyncCreated(created.Npcs(new(Map))); }
        (long X, long Y)[] Lights(params string[] recalculated) => [.. AreaCritterLights.Visitors(host.Scene.Npcs, host.Scene.Npcs, [], host.CreatedLit(), recalculated)
            .Select(one => AreaCritterLights.Place(one.Light, !one.Lies && host.Movers.Poses(host.NowMs).Where(p => p.Key == one.Light.Object).Select(p => (AreaCritterPose?)p).FirstOrDefault() is { } pose ? pose : null))
            .Select(light => (light.X, light.Y))];
        Assert.AreEqual(0, Lights().Length, "nothing is created yet");
        var (critter, other) = (Make(f, new(10, 12)), Make(f, new(20, 12)));
        Sync();
        CollectionAssert.AreEquivalent(new[] { (10L, 12L), (20L, 12L) }, Lights(), "each is lit on the cell it was made on; the map's own NPC is the plan's");
        CollectionAssert.AreEqual(new[] { (20L, 12L) }, Lights(critter.Entity), "one whose worn items the session recalculated keeps the recalculated light");

        var npc = host.Scene.Npcs.Single(n => n.Entity == critter.Entity);
        host.Movers.Restore(critter.Entity, npc.Row.Key, npc.Origin, new(13, 12), NeighborDirection.XPlus);
        CollectionAssert.AreEquivalent(new[] { (13L, 12L), (20L, 12L) }, Lights(), "the light goes with it");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(critter.Entity, new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);
        Sync();
        CollectionAssert.AreEquivalent(new[] { (13L, 12L), (20L, 12L) }, Lights(), "a death leaves it where the body lies");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, other.Entity, SessionObjectFlagField.Object, 0x2, true, dataHas: false).Disposition);
        CollectionAssert.AreEqual(new[] { (13L, 12L) }, Lights(), "a critter switched off has its light off (LT13)");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter.Entity).Disposition);
        Assert.AreEqual(0, Lights().Length, "destroyed, its light is gone before the next sync");
    }

    // ARC-INPUT-2563 (0x4445A0 tests the type only): the body of a dead created critter is pulled onto the hero's cell as a map NPC's is, and its move tells the cell's tile script.
    [TestMethod]
    public void The_alt_pull_moves_the_body_of_a_dead_created_critter_and_tells_its_tile_script()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        var critter = Make(f, new(10, 12));
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        host.SyncCreated(created.Npcs(new(Map)));
        var hero = new CellCoord(11, 12);
        Assert.AreEqual(HeroImmediateResult.None, AreaHeroPull.PullBody(host, critter.Entity, hero), "a living critter is not pulled");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(critter.Entity, new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);
        host.DrainNotices();
        Assert.AreEqual(HeroImmediateResult.Moved, AreaHeroPull.PullBody(host, critter.Entity, hero));
        Assert.AreEqual(hero, host.Tile(critter.Entity));
        Assert.IsTrue(host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.Entered && n.Npc == critter.Entity && n.Cell == hero && n.Body));
    }

    // ARC-DEV-4755: a critter that joined the party, left it and was destroyed is in no standing host's NPCs. The viewer builds a new host at each party change (false; its
    // stamp holds the companions); true holds the same for a standing host that is rebound over the changed party. A retired host keeps what it held.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_created_critter_that_joined_left_and_was_destroyed_is_dropped_by_the_standing_host(bool rebound)
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        AreaAiScene Scene(params AreaAiNpc[] followers) => f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)])
            with { Shared = AreaAiEmptyScene.Shared with { Followers = followers.Length == 0 ? null : new AreaAiRouteTests.Walks(followers[0]) } };
        var host = f.Build(Scene());
        void Sync() { f.Inventory.Resolver.SetCreated(created.Maps(new(Map))); host.SyncCreated(created.Npcs(new(Map))); }
        void Party(params AreaAiNpc[] followers)
        {
            if (rebound) host.Rebind(Scene(followers));
            else host = f.Build(Scene(followers));
            Sync();
        }
        var critter = Make(f, Spot).Entity;
        Sync();
        var npc = host.Scene.Npcs.Single(n => n.Entity == critter);

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, critter).Disposition);
        Party(npc);
        CollectionAssert.Contains(host.RunCompanions.ToArray(), critter, "the party's critter is run as a follower");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.LeaveParty(f.Session.Version, critter, new PartyLeave(true)).Disposition);
        Party();
        CollectionAssert.Contains(host.Scene.Npcs.Select(n => n.Entity).ToArray(), critter, "released, it is an NPC of the host again");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter).Disposition);
        Sync();
        CollectionAssert.DoesNotContain(host.Scene.Npcs.Select(n => n.Entity).ToArray(), critter);
        CollectionAssert.DoesNotContain(host.RunCompanions.ToArray(), critter);
        Assert.IsFalse(host.Knows(critter));
    }

    // Ledger ATB37, ES11: the original ends no run at a join but by its concealment call (level 5), which a no-interrupt goal outlives. The host stays over the join (a list change, or a moved window).
    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void A_created_critter_that_joins_under_a_kept_host_keeps_its_effects_until_it_is_destroyed(bool rebound)
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var alone = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]);
        var host = f.Build(alone);
        void Sync() { f.Inventory.Resolver.SetCreated(created.Maps(new(Map))); host.SyncCreated(created.Npcs(new(Map))); }
        var critter = Make(f, Spot).Entity;
        Sync();
        var npc = host.Scene.Npcs.Single(n => n.Entity == critter);
        var effects = Effects(f.Session, critter);

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, critter).Disposition);
        var joined = alone with { Shared = alone.Shared with { Followers = new AreaAiRouteTests.Walks(npc) } };
        if (rebound) host.Rebind(joined); else host.Regroup(joined);
        Sync();
        CollectionAssert.DoesNotContain(host.Scene.Npcs.Select(n => n.Entity).ToArray(), critter, "it is the party's");
        CollectionAssert.AreEqual(effects, f.Session.QueryGoals().RunsOf(critter).Select(r => r.Handle).ToArray(), "its effects go on");
        Assert.AreEqual(effects.Length, StepsOf(f.Session, effects), "each still has its next step");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter).Disposition);
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(critter).Count(), "a destroyed follower leaves none");
    }

    [TestMethod]
    public void A_destroyed_created_follower_does_not_come_back_as_an_npc_of_a_kept_host()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var alone = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]);
        var host = f.Build(alone);
        void Sync() { f.Inventory.Resolver.SetCreated(created.Maps(new(Map))); host.SyncCreated(created.Npcs(new(Map))); }
        var critter = Make(f, Spot).Entity;
        Sync();
        var npc = host.Scene.Npcs.Single(n => n.Entity == critter);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, critter).Disposition);
        host.Regroup(alone with { Shared = alone.Shared with { Followers = new AreaAiRouteTests.Walks(npc) } });
        Sync();

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter).Disposition);
        host.Regroup(alone);
        Sync();
        CollectionAssert.DoesNotContain(host.RunCompanions.ToArray(), critter);
        Assert.IsNull(host.NpcCell(critter), "the session holds it no more, so it is no NPC of the host");
    }

    // 0x43CCA0 calls 0x423FF0: the destroy itself ends the runs, with no AI host to do it (AI off).
    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void A_destroyed_created_critter_no_host_lists_leaves_no_run(bool several)
    {
        using var f = AreaAiHostRebindTests.Open();
        var (critter, other) = (Make(f, Spot).Entity, Make(f, new(10, 12)).Entity);
        var effects = Effects(f.Session, critter);
        var kept = Effects(f.Session, other);
        if (several) Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObjects(f.Session.Version, [critter]).Disposition);
        else Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter).Disposition);
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(critter).Count());
        Assert.AreEqual(0, StepsOf(f.Session, effects), "nor a step of one");
        CollectionAssert.AreEqual(effects, f.Session.DrainGoalEnds().Select(e => e.Run.Handle).ToArray(), "their end nodes are left to a host");
        CollectionAssert.AreEqual(kept, f.Session.QueryGoals().RunsOf(other).Select(r => r.Handle).ToArray(), "another critter's runs go on");
    }

    // A lasting eye candy, as a maintained spell's, and the hover, both begun.
    private static GoalHandle[] Effects(GameSessionOwner session, string owner)
    {
        GoalHandle Start(GoalFrame frame) => session.StartGoal(new GoalStartRequest(owner, GoalStarters.NoInterrupt, frame), new NoGate()).Handle ?? throw new AssertFailedException("setup: the overlay runs");
        return [Start(new(GoalType.EyeCandy) { Flags = GoalFrameFlags.Begun | GoalFrameFlags.NotCounted, EyeCandy = new(1u, 11, 7, null, 3, 0) }), Start(AiExecutorRules.HoverFrame() with { Flags = GoalFrameFlags.Raised, Count = 3 })];
    }

    private static int StepsOf(GameSessionOwner session, GoalHandle[] runs) => session.QueryEvents().Count(e => e.Kind == SessionEventKinds.GoalStep && runs.Any(h => SessionEventKinds.NamesRun(e, h)));

    private sealed class NoGate : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void A_critter_stands_where_the_session_recorded_it_and_a_prototype_that_does_not_read_is_reported_once()
    {
        using var f = AreaAiHostRebindTests.Open();
        var critter = Make(f, new(10, 12));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.RecordNpcPlace(f.Session.Version, new(Map), critter.Entity, new(11, 13), NeighborDirection.XPlus).Disposition);
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        host.SyncCreated(created.Npcs(new(Map)));
        Assert.AreEqual(new CellCoord(11, 13), host.Tile(critter.Entity), "a host standing a critter again (a load) puts it on its recorded place");

        // A second critter whose prototype is no critter's: it stays in the session, is left out of the world's rows and is reported once.
        var bad = Make(f, new(20, 12));
        var picky = new AreaCreatedCritters(f.Session, made => made.Entity == bad.Entity ? new(CreatedRowFailure.NotACritter, null) : Row(made));
        CollectionAssert.AreEqual(new[] { critter.Entity }, picky.Npcs(new(Map)).Select(n => n.Entity).ToArray());
        CollectionAssert.AreEqual(new[] { (bad.Entity, CreatedRowFailure.NotACritter) }, picky.TakeNewRefusals().ToArray());
        Assert.AreEqual(0, picky.TakeNewRefusals().Count, "each refusal is taken once");
        Assert.IsNotNull(f.Session.QueryCreatedObject(bad.Entity), "the session still holds it");
    }

    // ARC-DEV-371 (PG1): the critter flag 0x20000 the create action writes makes a created critter an encounter creature, which the tick destroys when it is left without a next tick; the host
    // queues the session's destroy (the tick holds the session) and a map NPC or a created critter without the flag is none.
    [TestMethod]
    public void A_critter_a_script_made_is_an_encounter_creature_and_its_destroy_is_queued_for_the_session()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        var plain = Make(f, new(10, 12));
        var encounter = f.Session.CreateCritterNear(f.Session.Version, Prototype, new(Map), new(12, 12), new OpenDropMap()).Object!;
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        Assert.AreEqual(2, host.SyncCreated(created.Npcs(new(Map))));
        Assert.IsTrue(host.IsEncounterCreature(encounter.Entity), "the flag 0x20000 the action wrote");
        Assert.IsFalse(host.IsEncounterCreature(plain.Entity), "a created critter without the flag (the Summon's, the test's) is none");
        Assert.IsFalse(host.IsEncounterCreature(f.A), "a map NPC is none");
        Assert.AreEqual(0, host.TakeDestroyedCreated().Count);
        host.Destroy(encounter.Entity);
        host.Destroy(encounter.Entity);
        host.Destroy(f.A);
        CollectionAssert.AreEqual(new[] { encounter.Entity }, host.TakeDestroyedCreated().ToArray(), "queued once, a map NPC's destroy is not the session's to do");
        Assert.AreEqual(0, host.TakeDestroyedCreated().Count);
        // The viewer destroys it in the session; the next sync drops it.
        Assert.IsNotNull(f.Session.QueryAiTick(encounter.Entity));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, encounter.Entity).Disposition);
        Assert.IsNull(f.Session.QueryAiTick(encounter.Entity), "ARC-SCRIPT-4146: the destroy takes the AI tick with it");
        host.SyncCreated(created.Npcs(new(Map)));
        Assert.IsNull(host.Tile(encounter.Entity));
        Assert.IsFalse(host.IsEncounterCreature(encounter.Entity));
    }

    // ARC-SCRIPT-3941: a created critter's own heartbeat script may destroy it and make another inside the session's event pass (the installed 2796's transform): the pass goes on and the host forgets the old one.
    [TestMethod]
    public void A_heartbeat_that_replaces_its_created_critter_inside_the_event_pass_leaves_a_working_session()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        AreaAiHost? host = null;
        string? old = null, made = null;
        void Sync() { f.Inventory.Resolver.SetCreated(created.Maps(new(Map))); host!.SyncCreated(created.Npcs(new(Map))); }
        host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with
        {
            Shared = AreaAiEmptyScene.Shared with
            {
                Heartbeat = (_, npc) =>
                {
                    if (npc != old || made is not null) return true;
                    made = Make(f, new(56, 14)).Entity;
                    Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, npc).Disposition);
                    Sync();
                    return true;
                },
            },
        });
        old = Make(f, new(60, 14)).Entity;
        Sync();
        for (var frame = 0; frame < 40; frame++)
        {
            Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, f.Session.JumpClocks(f.Session.QueryClockSnapshot().Token, 1000).Disposition);
            var pass = f.Session.ProcessEvents(f.Events!);
            Assert.AreEqual(GameSessionFailure.None, pass.Failure);
            Sync();
        }
        Assert.IsNotNull(made, "the heartbeat ran");
        Assert.IsFalse(host.Knows(old));
        Assert.IsNull(f.Session.QueryAiTick(old), "the old critter's tick chain ends");
        Assert.IsNotNull(f.Session.QueryAiTick(made), "the made critter's chain runs");
        using var restored = ConversationSessionFixture.SaveAndLoad(f.Session);
        Assert.IsNull(restored.QueryCreatedObject(old));
    }

    // ARC-SCRIPT-3941: the enter-combat script an attack raises may destroy the created critter inside the session's danger setter (the installed 2908's transform), which then goes on with the old handle: the session stays whole and saves.
    [TestMethod]
    public void A_created_critter_its_enter_combat_script_removes_inside_the_danger_setter_leaves_a_session_that_saves()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        var old = Make(f, new(60, 14)).Entity;
        void Sync() { f.Inventory.Resolver.SetCreated(created.Maps(new(Map))); host.SyncCreated(created.Npcs(new(Map))); }
        Sync();
        var removed = 0;
        f.Session.DangerHookScript = hook =>
        {
            if (hook.Attachee != old || removed++ > 0) return;
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, old).Disposition);
            Sync();
        };
        f.Session.SetDangerState(f.Session.Version, new() { Entity = old, State = Arcanum.Simulation.Ai.DangerState.CombatFocus, Target = SessionCombatant.Critter(f.A) });
        Assert.AreNotEqual(0, removed, "the attack raised the enter-combat hook");
        host.Perform(old);
        Assert.IsFalse(host.Knows(old));
        for (var frame = 0; frame < 20; frame++)
        {
            Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, f.Session.JumpClocks(f.Session.QueryClockSnapshot().Token, 1000).Disposition);
            Assert.AreEqual(GameSessionFailure.None, f.Session.ProcessEvents(f.Events!).Failure);
        }
        using var restored = ConversationSessionFixture.SaveAndLoad(f.Session);
        Assert.IsNull(restored.QueryCreatedObject(old));
    }

    // ARC-SCRIPT-3941: a created critter its dying script removes (the installed 2909's transform) gets no death processing and starts no goal under its old name.
    [TestMethod]
    public void A_created_critter_its_dying_script_removes_starts_no_goal()
    {
        using var f = AreaAiHostRebindTests.Open();
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        var old = Make(f, new(60, 14)).Entity;
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        host.SyncCreated(created.Npcs(new(Map)));
        var target = host.AiLifeTarget(old);
        Assert.IsNotNull(target);
        f.Session.DyingScript = request =>
        {
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, old).Disposition);
            return false;
        };
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { HitPoints = 100_000 }).Disposition);
        Assert.IsNull(f.Session.QueryCreatedObject(old), "the dying script ran");
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(old).Count());
    }

    private sealed class OpenDropMap : Arcanum.Simulation.Items.IDropMap
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        public Arcanum.Simulation.Items.DropPath Path(CellCoord from, CellCoord to, Arcanum.Simulation.Items.DropOwner who)
        {
            var steps = new List<int>();
            for (var at = from; at != to; at = Step(at, steps[^1])!.Value) steps.Add(Array.IndexOf(Offsets, (Math.Sign(to.X - at.X), Math.Sign(to.Y - at.Y))));
            return new(steps.Count, 0, steps);
        }
        public bool HasCritter(CellCoord cell) => false;
    }

    [TestMethod]
    public void A_critter_that_followed_the_pc_to_another_map_is_built_again_there()
    {
        // ARC-MAGIC-050: the session moves the object whole; its row, its holder map and its AI NPC are the destination's, and the map it left lists none.
        using var f = AreaAiHostRebindTests.Open();
        var critter = Make(f, Spot);
        var created = new AreaCreatedCritters(f.Session, Row);
        Assert.AreEqual(Map, created.Npcs(new(Map)).Single().Row.Key.RuntimeMap);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, critter.Entity).Disposition);
        var arrival = new CellCoord(70, 14);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyChanges(f.Session.Version, new ActorPlacement(new(Map + 1), arrival, NeighborDirection.XPlus), [], f.Session.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(0, created.Npcs(new(Map)).Count, "the map it left lists none");
        var there = created.Npcs(new(Map + 1)).Single();
        Assert.AreEqual((critter.Entity, Map + 1, (long)arrival.X, (long)arrival.Y), (there.Entity, there.Row.Key.RuntimeMap, there.Row.WorldX!.Value, there.Row.WorldY!.Value));
        Assert.AreEqual(Map + 1, created.Maps(new(Map + 1)).Single().RuntimeMap);
        Assert.IsNotNull(created.Row(new(Map + 1), critter.Entity));
        Assert.IsNull(created.Row(new(Map), critter.Entity));
    }

    // ARC-RENDER-5700: the save keeps the object, not its body: a loaded critter's row is built again, and its stand is placed from the same scale and flags before any animation.
    [TestMethod]
    public void A_loaded_critter_stands_at_the_size_it_had()
    {
        static CreatedObjectRowResult Small(SessionCreatedObject made)
        {
            var row = Row(made).Row!;
            AreaFieldValue Own(int slot, long number) => new(slot, AreaPresence.Value, AreaValueOrigin.Prototype, number, [], null);
            return new(CreatedRowFailure.None, row with { EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot is not (11 or 18)), Own(11, 60), Own(18, AreaBodyStyleRules.Shrunk)] });
        }
        using var f = AreaAiHostRebindTests.Open();
        var critter = Make(f, Spot);
        var visual = new AreaVisualRecord(default!, 0xC0000000, 0, new(new(AreaSourceRole.Resource2), 1, 0, 100, 100, 0, new('a', 64)), new('a', 64), 100, 0, 0, 0, 0, 0, 0, false, 100, 200, 50, 180, 0, 0, 0, 0, 100, 1, 80_000,
            new('a', 64), "synthetic");
        AreaDrawCommand Stand(GameSessionOwner session) => AreaScenePlan.PlaceRow(AreaChart.Exterior, new AreaCreatedCritters(session, Small).Npcs(new(Map)).Single(n => n.Entity == critter.Entity).Row, visual);
        var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(f.Session.Capture())).Snapshot ?? throw new AssertFailedException("the save decodes");
        using var back = GameSessionOwner.Restore(decoded, new(decoded.Identity, decoded.Clock.Profile, new OwnerEpoch(Guid.NewGuid()))).Owner ?? throw new AssertFailedException("the session loads");
        Assert.AreEqual((30, 60), (Stand(f.Session).Destination.Width, Stand(f.Session).Destination.Height));
        Assert.AreEqual(Stand(f.Session).Destination, Stand(back).Destination);
    }

    // ARC-MAGIC-5751 (0x450C40 reads the parent's stat 19 through 0x4B0490, SUM23, SO13): the hero's alignment under its effects is copied once, at the cast, into the summoned critter's base stat; neither the
    // helmet taken off nor a load moves it, and a script's write and an effect on the critter work over it.
    [TestMethod]
    public void A_critter_the_hero_summons_keeps_the_effective_alignment_of_the_cast_through_a_load()
    {
        using var f = AreaAiHostRebindTests.Open(heroEdit: hero => hero with { Alignment = 255 });
        var helmet = new SessionEffectDefinition(216, [AlignmentChange(-50)]);
        Assert.AreEqual(GameSessionFailure.None, f.Session.AddHeroEffect(f.Session.Version, helmet, EffectCause.Item, 4).Failure);
        var before = f.Session.Version.Revision;
        var critter = Summon(f, Spot);
        Assert.AreEqual(before + 1, f.Session.Version.Revision, "the creation and the copy are one step");
        Assert.AreEqual((55, 55), Alignments(f.Session, critter), "255 with four entries of -50: the getter's value, not the stored one");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.RemoveHeroEffectsCausedBy(f.Session.Version, EffectCause.Item, all: true).Disposition);
        Assert.AreEqual(255, f.Session.QueryHeroScriptStat(GameSessionOwner.ScriptStatAlignment), "the helmet is off");
        Assert.AreEqual((55, 55), Alignments(f.Session, critter), "no live link to the hero");
        using (var back = Load(f.Session))
        {
            Assert.AreEqual(255, back.QueryHeroScriptStat(GameSessionOwner.ScriptStatAlignment));
            Assert.AreEqual((55, 55), Alignments(back, critter), "the row built again by the load has the value of the cast");
        }

        // A later write (a script's adjust stat, a TraitIdx spell) replaces the value, and an effect on the critter lies over it.
        var created = new AreaCreatedCritters(f.Session, Row);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        host.SyncCreated(created.Npcs(new(Map)));
        Assert.AreEqual(55, host.AlignmentOf(critter.Entity));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteCritterStat(f.Session.Version, new(Map), critter.Entity, CreatedObjectRows.AlignmentStat, 25).Disposition);
        Assert.AreEqual(25, host.AlignmentOf(critter.Entity), "the write replaces the copied base");
        Assert.AreEqual(GameSessionFailure.None, f.Session.AddNpcEffect(f.Session.Version, f.Combat.Critter(critter.Entity)!.Target, new(217, [AlignmentChange(-40)]), EffectCause.Spell).Failure);
        Assert.AreEqual(-15, host.AlignmentOf(critter.Entity), "the effect lies over the written base");
        using (var back = Load(f.Session)) Assert.AreEqual((25, 25), Alignments(back, critter), "the later write is what the load keeps");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, critter.Entity).Disposition);
        Assert.IsTrue(f.Session.QueryCritterIndexedWrites(critter.Entity).IsEmpty, "the record goes with the critter");
    }

    // ARC-MAGIC-5751: a save made before the copy was written holds a summoned critter with no written stat: it loads, and its row takes the hero's alignment of the load, as it did.
    [TestMethod]
    public void A_summoned_critter_of_an_older_save_takes_the_heros_alignment_at_the_load()
    {
        using var f = AreaAiHostRebindTests.Open(heroEdit: hero => hero with { Alignment = 255 });
        var critter = Summon(f, Spot);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyChanges(f.Session.Version, null,
            [new(new(Map), MapChangeKey.ForEntity(critter.Entity, SessionCritterIndexedWrites.StatProperty(CreatedObjectRows.AlignmentStat)), null)]).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ChangeHeroAlignment(f.Session.Version, 100).Disposition);
        using var back = Load(f.Session);
        Assert.IsTrue(back.QueryCritterIndexedWrites(critter.Entity).IsEmpty, "nothing is written by the load");
        Assert.AreEqual(100, AreaCreatedCritters.SummonOf(back, null, back.QueryCreatedObject(critter.Entity)!)!.Alignment);
    }

    private static EffectChange AlignmentChange(int value) => new(EffectAttributeKind.Stat, GameSessionOwner.ScriptStatAlignment, EffectChangeOperator.Add, value);

    private static SessionCreatedObject Summon(AreaAiHostRebindTests.Fixture f, CellCoord cell)
    {
        var made = f.Session.CreateSummonedCritter(f.Session.Version, Prototype, new(Map), cell, SessionSpellCaster.Hero, null);
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        return made.Object!;
    }

    // The alignment the row is built with, and the stored one the readers see (the written stats over the row's fields).
    private static (int? Row, int? Stored) Alignments(GameSessionOwner session, SessionCreatedObject critter) =>
        (AreaCreatedCritters.SummonOf(session, null, session.QueryCreatedObject(critter.Entity)!)!.Alignment,
            AreaWrittenCritterFields.Read(session, Row(critter).Row!)!.Critter!.BaseStats[CreatedObjectRows.AlignmentStat]);

    private static GameSessionOwner Load(GameSessionOwner session)
    {
        var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture())).Snapshot ?? throw new AssertFailedException("the save decodes");
        return GameSessionOwner.Restore(decoded, new(decoded.Identity, decoded.Clock.Profile, new OwnerEpoch(Guid.NewGuid()))).Owner ?? throw new AssertFailedException("the session loads");
    }
}
