using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-4751: the shared script writes on a critter (<see cref="AreaScriptCritterWrites"/>, the viewer's and the quest kit's) over an invented two-NPC session: the kill, the heals, the vitals, the damage step of the cast
/// host, what the damage does beyond the hit points and the transform percentages. No original data.
/// </summary>
[TestClass]
public sealed class AreaScriptCritterWritesTests
{
    private const int Normal = 0, Fire = 3;
    private const int Map = AreaAiHostRebindTests.Map;

    // The cast map of the fixture's two NPCs: only what a script's damage step reads.
    private sealed class CastMap(AreaAiHostRebindTests.Fixture f) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == f.A || id == f.B ? new(id, SpellTargetObject.Npc, new(5, 5), HitPoints: 1) : null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public SpellCastCritter? Critter(string entity) =>
            f.Combat.Build(f.Session, AreaAiHostRebindTests.Map, entity).Combat is { } combat ? new(combat, 0, 0, 0, 0, 0) : null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Events : ISessionScriptWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public bool ObjectExists(SessionMapId map, string entity) => true;
        public bool RunScriptCall(SessionScriptCall call) => true;
    }

    private sealed class Live : IScriptWritesLive
    {
        private readonly AreaAiHostRebindTests.Fixture _f;
        public Live(AreaAiHostRebindTests.Fixture f)
        {
            _f = f;
            Cast = new SessionSpellCaster(f.Session, _ => null, new CastMap(f), new Events());
        }
        public SessionSpellCaster Cast { get; }
        public bool NoCaster { get; set; }
        public List<string> Traces { get; } = [];
        public List<(string Id, DeathAnimation Death)> Deaths { get; } = [];
        public List<string> Calls { get; } = [];
        public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? WornNow { get; set; }
        public GameSessionOwner? Session => _f.Session;
        public int Map => AreaScriptCritterWritesTests.Map;
        public SessionCritterCombat? NpcCombat(string npc) => _f.Combat.Build(_f.Session, Map, npc).Combat;
        public SessionCritterCombat? FollowerCombat(string id) { Calls.Add("follower-combat"); return NpcCombat(id); }
        public SessionSpellCaster? Caster => NoCaster ? null : Cast;
        public string CastIdOf(string victim) => victim;
        public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? Worn(string id) { Calls.Add($"worn {id}"); return WornNow; }
        public AreaAiHost? Ai => null;
        public void Died(string id, DeathAnimation death) => Deaths.Add((id, death));
        public void DamageLogged() => Calls.Add("logged");
        public void HeroDown(GameSessionOwner session) => Calls.Add("hero-down");
        public void LifeChanged() => Calls.Add("life");
        public void BodiesChanged() => Calls.Add("bodies");
        public void SyncCreated(GameSessionOwner session) => Calls.Add("sync");
        public void Trace(string line) => Traces.Add(line);
    }

    private static (AreaAiHostRebindTests.Fixture F, Live Live, AreaScriptCritterWrites Writes) Open()
    {
        var f = AreaAiHostRebindTests.Open();
        var live = new Live(f);
        return (f, live, new(live));
    }

    [TestMethod]
    public void A_scripts_kill_is_a_death_of_an_npc_of_the_shown_map_only()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        Assert.IsFalse(writes.CanKill(new(Map + 1, f.A)), "another map");
        Assert.IsFalse(writes.Kill(new(Map + 1, f.A)));
        Assert.IsFalse(writes.CanKill(new(Map, "nobody")), "no combat values");
        Assert.IsTrue(writes.CanKill(new(Map, f.A)));

        Assert.IsTrue(writes.Kill(new(Map, f.A)));

        Assert.IsTrue(f.Session.QueryNpcKilled(f.A));
        Assert.AreEqual(f.A, live.Deaths.Single().Id);
    }

    // The kill's step takes and prints the hit points the victim still has; a vetoed kill (pinned dead) and one of a dead NPC print nothing. (0x45D900 → 0x4B4390, ledger CH12, R5915-1; ARC-UI-5915.)
    [TestMethod]
    public void A_scripts_kill_queues_the_hit_points_it_took_and_a_vetoed_or_second_one_nothing()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        writes.Damage(f.A, 2, Normal, unresistable: true);
        live.Cast.TakeDamageSteps();
        var left = writes.Vitals(f.A)!.Value.HitPoints;

        Assert.IsTrue(writes.Kill(new(Map, f.A)));

        var step = live.Cast.TakeDamageSteps().Single();
        Assert.AreEqual((f.A, left, null, true), (step.Victim, step.Damage.HitPointDamage, step.Attacker, step.FromScript));
        Assert.IsTrue(step.Life.Events.HasFlag(LifeEvents.Died));
        writes.Kill(new(Map, f.A));
        Assert.IsEmpty(live.Cast.TakeDamageSteps(), "dead already");

        // The PC's kill is the session's; its host hands the life step over.
        writes.HeroKilled(new(GameSessionDisposition.Changed, GameSessionFailure.None, new LifeOutcome(LifeState.Unharmed, LifeState.Unharmed, LifeEvents.Died, 9, DeathAnimation.Plain) { StepDamage = 9 }, f.Session.Version));
        var hero = live.Cast.TakeDamageSteps().Single();
        Assert.AreEqual((SessionSpellCaster.Hero, 9, true), (hero.Victim, hero.Damage.HitPointDamage, hero.FromScript));

        f.Session.TakingDamageScript = _ => false;
        writes.Kill(new(Map, f.B));
        Assert.IsTrue(writes.Vitals(f.B)!.Value.HitPoints <= 0, "a vetoed kill still pins the hit points");
        Assert.IsEmpty(live.Cast.TakeDamageSteps(), "vetoed");
    }

    [TestMethod]
    public void A_scripts_damage_takes_hit_points_and_a_heal_gives_them_back()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        var full = writes.Vitals(f.A)!.Value;

        Assert.AreEqual("damaged 3", writes.Damage(f.A, 3, Normal, unresistable: true));
        Assert.AreEqual(full.HitPoints - 3, writes.Vitals(f.A)!.Value.HitPoints);
        CollectionAssert.IsSubsetOf(new[] { "logged", "bodies", "life" }, live.Calls);
        Assert.AreEqual(0, live.Deaths.Count);
        CollectionAssert.DoesNotContain(live.Calls, $"worn {f.A}", "normal damage wears no armour");

        Assert.AreEqual("nothing to heal", writes.HealHitPoints(f.A, 0));
        Assert.AreEqual("no combat values", writes.HealHitPoints("nobody", 3));
        Assert.AreEqual("healed", writes.HealHitPoints(f.A, 3));
        Assert.AreEqual(full.HitPoints, writes.Vitals(f.A)!.Value.HitPoints);
    }

    [TestMethod]
    public void A_scripts_damage_says_why_nothing_happened_and_who_it_killed()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        live.NoCaster = true;
        Assert.AreEqual("no cast host", writes.Damage(f.A, 3, Normal, true));
        live.NoCaster = false;
        live.Cast.TakingDamage = (_, _) => false;
        Assert.AreEqual("cancelled by the victim's taking-damage script", writes.Damage(f.A, 3, Normal, true));
        live.Cast.TakingDamage = null;
        Assert.AreEqual("nothing applied", writes.Damage("nobody", 3, Normal, true));

        StringAssert.StartsWith(writes.Damage(f.A, 10_000, Normal, true), "damaged ");
        Assert.AreEqual(f.A, live.Deaths.Single().Id);
        Assert.AreEqual("nothing healed: dead", writes.HealHitPoints(f.A, 3));
    }

    [TestMethod]
    public void Fire_damage_asks_for_the_armour_wear_and_only_a_follower_of_the_pc_is_asked_for_a_near_death_line()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        live.WornNow = new Dictionary<EquipmentSlot, SessionWearItem>();

        writes.Damage(f.A, 2, Fire, unresistable: true);

        CollectionAssert.Contains(live.Calls, $"worn {f.A}");
        Assert.IsTrue(live.Traces.Any(t => t.StartsWith($"ARC-DEV-245 script-armour-wear victim={f.A}", StringComparison.Ordinal)));
        CollectionAssert.DoesNotContain(live.Calls, "follower-combat", "a free NPC's combat is not read for the line");
    }

    [TestMethod]
    public void Heals_of_fatigue_and_poison_go_through_the_life_step()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        var full = writes.Vitals(f.A)!.Value;
        writes.Damage(f.A, 5, 4, unresistable: true);
        Assert.AreEqual(full.Fatigue - 5, writes.Vitals(f.A)!.Value.Fatigue);

        Assert.IsFalse(writes.HealFatigue(new(Map + 1, f.A), 2), "another map");
        Assert.IsTrue(writes.HealFatigue(new(Map, f.A), 2));
        Assert.AreEqual(full.Fatigue - 3, writes.Vitals(f.A)!.Value.Fatigue);

        // ARC-SCRIPT-1593: a negative poison heal raises the level by its size (the PC's: the invented NPC's facts take no poison).
        int Poison() => f.Session.QueryLife(SessionLifeTarget.Hero).View!.Record.State.PoisonLevel;
        Assert.AreEqual("healed", writes.HealLife(AiSchedulerRules.Pc, 0, -7));
        Assert.AreEqual(7, Poison());
        Assert.AreEqual("healed", writes.HealLife(AiSchedulerRules.Pc, 0, 7));
        Assert.AreEqual(0, Poison());
        Assert.AreEqual("healed", writes.HealLife(f.A, 3, 0));
        Assert.AreEqual(full.Fatigue, writes.Vitals(f.A)!.Value.Fatigue);
        Assert.AreEqual("no combat values", writes.HealLife("nobody", 1, 0));
    }

    [TestMethod]
    public void A_transform_carries_the_percentages_over_after_the_new_critter_is_synced()
    {
        var (f, live, writes) = Open();
        using var _ = f;
        var full = writes.Vitals(f.B)!.Value;

        Assert.IsTrue(writes.CarryTransformVitals(f.Session, f.B, 50, 100));

        Assert.AreEqual("sync", live.Calls[0]);
        var (hitPoints, _) = AreaUseScriptHost.TransformDamage(50, full.MaxHitPoints, 100, full.MaxFatigue);
        Assert.AreEqual(full.HitPoints - hitPoints, writes.Vitals(f.B)!.Value.HitPoints);
        Assert.IsFalse(writes.CarryTransformVitals(f.Session, "nobody", 50, 50));
    }
}
