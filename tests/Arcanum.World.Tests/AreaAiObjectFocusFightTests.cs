using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-1636 (VB2-2 gap d): an NPC whose COMBAT_FOCUS is an object that is no critter (a trap's shooter object, put there by the attack event 0x4A9650 → 0x4AABE0) fights it: the combat perform starts the attack goal on the object, the goal
/// walks to it and the hit step is the session's object attack (no skill roll), the attack event of the record goes out for the object as victim; a focus the object's break (busted) or removal (destroyed, off) made invalid is dropped by the
/// danger update and ends an attack in progress at the goal's attack-possible test (0x4294F0). Invented NPCs (the rebind tests' fixture) and an invented scenery, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiObjectFocusFightTests
{
    private static readonly CellCoord ShooterCell = new(61, 14), Adjacent = new(60, 14), Distant = new(54, 14);
    private const string Shooter = "oid:shooter";

    // A scenery (type 3) on the shooter's cell.
    private static AreaObjectRecord ShooterRow() => new(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 5, 500L, new string('f', 64), 100), 0, 3, 9999, "p", "p", "r", "s", AreaScope.Core, null,
        ShooterCell.X, ShooterCell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static AreaObjectAttackTarget SceneryTarget(AreaObjectRecord row, int points = 6) => new(Shooter, row, DamageableObjectKind.Scenery,
        new SessionObjectTarget(new SessionMapId(1), Shooter, new SessionObjectBaseline { Kind = DamageableObjectKind.Scenery, Points = points, Material = ObjectMaterial.Cloth, Cell = ShooterCell }), null, null, null);

    // A line-of-fire map with one object on one tile, or as a piece on every edge of that tile (a door on its edge).
    private sealed class Line(AreaObjectRecord? blocker, CellCoord at, bool onEdge = false) : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Contains(CellCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < 64 && tile.Y < 64;
        public CellCoord? Step(CellCoord from, int rotation) => new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y) is var next && Contains(next) ? next : null;
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => blocker is not null && onEdge && tile == at ? [new(blocker, LineOfFirePieceKind.Solid, 0)] : [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => blocker is not null && !onEdge && tile == at ? [new(blocker, false, 0)] : [];
    }

    private sealed class World
    {
        public required AreaAiObjectFacts? Facts { get; set; }
        public AreaObjectAttackTarget? Target { get; set; }
        public List<(string Who, AreaObjectAttackTarget? Target, SessionObjectAttackResult Result)> Struck { get; } = [];
    }

    private static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, World W) Open(CellCoord npcAt, AreaAiObjectFacts? facts = null, bool withTarget = true)
    {
        var f = AreaAiHostRebindTests.Open();
        var row = ShooterRow();
        var world = new World { Facts = facts ?? new AreaAiObjectFacts(3, ShooterCell), Target = withTarget ? SceneryTarget(row) : null };
        return (f, f.Build(SceneOf(f, world, npcAt)), world);
    }

    private static AreaAiScene SceneOf(AreaAiHostRebindTests.Fixture f, World world, CellCoord npcAt) =>
        f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.A, f.RowA, new(2, 2)), new(f.B, f.RowB, npcAt)])
            with
            {
                ObjectFacts = id => id == Shooter ? world.Facts : null,
                ObjectAttackTarget = id => id == Shooter ? world.Target : null,
                ObjectStruck = (who, _, target, result, _) => world.Struck.Add((who, target, result)),
            };

    // The attack event of the shooter puts the NPC into COMBAT_FOCUS on it; then one pass: the danger update and perform.
    private static void FocusAndPass(AreaAiHostRebindTests.Fixture f, AreaAiHost host)
    {
        host.SpellAttacked(Shooter, f.B);
        Assert.AreEqual(DangerState.CombatFocus, f.Session.QueryDanger(f.B).State, "the attack event gave the focus: " + host.TraceOf(f.B)?.Event);
        host.UpdateDanger(f.B);
        host.Perform(f.B);
    }

    // Steps the host frame by frame (50 ms) until the predicate holds or the frames run out.
    private static void StepUntil(AreaAiHost host, Func<bool> done, int frames = 400)
    {
        for (var frame = 0; frame < frames && !done(); frame++) host.Frames().AdvanceHost(50);
    }

    [TestMethod]
    public void An_object_is_never_a_dead_critter_and_is_gone_only_when_destroyed_or_off()
    {
        var (f, host, world) = Open(Adjacent);
        using var _ = f;
        Assert.IsFalse(host.DeadCritter(Shooter), "0x429450 and 0x4294F0 test death for a critter type only");
        Assert.IsTrue(host.DeadCritter("oid:nobody"), "an id the host knows nothing of is still answered dead");
        Assert.IsFalse(host.Gone(Shooter));
        world.Facts = new AreaAiObjectFacts(3, ShooterCell) { Destroyed = true };
        Assert.IsTrue(host.Gone(Shooter));
        world.Facts = new AreaAiObjectFacts(3, ShooterCell) { Off = true };
        Assert.IsTrue(host.Gone(Shooter));
        world.Facts = new AreaAiObjectFacts(3, ShooterCell) { Busted = true };
        Assert.IsFalse(host.Gone(Shooter), "a busted object is not gone: the focus test drops it, the goal's attack test does not");
    }

    [TestMethod]
    public void An_npc_next_to_the_object_attacks_it_with_the_session_object_attack_and_the_event_goes_out_for_the_object()
    {
        var (f, host, world) = Open(Adjacent);
        using var _ = f;
        var heroHp = f.Session.QueryHeroLife()!.Status.HitPoints;

        FocusAndPass(f, host);

        var run = host.RunOf(f.B) ?? throw new AssertFailedException("no run: " + host.TraceOf(f.B)?.Perform);
        Assert.AreEqual((GoalType.Attack, Shooter), (run.Bottom.Goal, run.Bottom.Target), "the attack goal on the object: " + host.TraceOf(f.B)?.Perform);
        StepUntil(host, () => world.Struck.Count > 0);

        Assert.IsTrue(world.Struck.Count > 0, "the swing's action frame hit the object: " + host.TraceOf(f.B)?.Hit);
        var (who, target, result) = world.Struck[0];
        Assert.AreEqual((f.B, Shooter), (who, target!.Entity));
        Assert.IsTrue(result.Object is { Damage: > 0 }, "it took damage with no skill roll: " + host.TraceOf(f.B)?.Hit);
        Assert.IsTrue(f.Session.QueryObject(world.Target!.Object!).Damage > 0);
        Assert.AreEqual(heroHp, f.Session.QueryHeroLife()!.Status.HitPoints, "the hero is not struck");
        Assert.AreEqual(nameof(AttackEventStop.ObjectVictim), host.TraceOf(Shooter)?.Event, "the record's attack event, the object being the victim");
        Assert.AreEqual(DangerState.CombatFocus, f.Session.QueryDanger(f.B).State, "the NPC keeps the focus while the object stands");
    }

    [TestMethod]
    public void An_npc_far_from_the_object_walks_to_it_and_then_attacks_it()
    {
        var (f, host, world) = Open(Distant);
        using var _ = f;

        FocusAndPass(f, host);
        Assert.AreEqual(((GoalType?)GoalType.Attack, (string?)Shooter), (host.RunOf(f.B)?.Bottom.Goal, host.RunOf(f.B)?.Bottom.Target), host.TraceOf(f.B)?.Perform);
        StepUntil(host, () => world.Struck.Count > 0);

        Assert.IsTrue(world.Struck.Count > 0, "it reached the object and struck it: " + host.TraceOf(f.B)?.Step + " / " + host.TraceOf(f.B)?.Hit);
        Assert.IsTrue(AiExecutorRules.Distance(host.Tile(f.B)!.Value, ShooterCell) <= 1, "from a tile next to it, at " + host.Tile(f.B));
    }

    [TestMethod]
    public void A_ranged_attack_on_the_object_focus_strikes_an_object_that_stops_the_line_instead()
    {
        // The line from the NPC (54, 14) to the shooter object (61, 14) is stopped by a chest on the next tile (55, 14), within the NPC's reach: as for a critter target (RA4) the chest takes the attack, the focus none.
        var chestCell = new CellCoord(55, 14);
        var chest = new AreaObjectRecord(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 6, 600L, new string('g', 64), 100), 0, 2, 9998, "p", "p", "r", "s", AreaScope.Core, null,
            chestCell.X, chestCell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);
        var chestTarget = new AreaObjectAttackTarget("sector:1:6", chest, DamageableObjectKind.Container,
            new SessionObjectTarget(new SessionMapId(1), "sector:1:6", new SessionObjectBaseline
            {
                Kind = DamageableObjectKind.Container, Points = 40, Material = ObjectMaterial.Cloth, Cell = chestCell,
                Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
            }), null, null, null);
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        var focusTarget = SceneryTarget(ShooterRow());
        var struck = new List<AreaObjectAttackTarget?>();
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.A, f.RowA, new(2, 2)), new(f.B, f.RowB, Distant)])
            with
            {
                ObjectFacts = id => id == Shooter ? new AreaAiObjectFacts(3, ShooterCell) : null, ObjectAttackTarget = id => id == Shooter ? focusTarget : null,
                LineOfFire = () => new Line(chest, chestCell), ObjectTarget = row => row.Key == chest.Key ? chestTarget : null, ObjectStruck = (_, _, target, _, _) => struck.Add(target),
            };
        var host = f.Build(scene);

        for (var attempt = 0; attempt < 5 && struck.Count == 0; attempt++) host.Hit(f.B, Shooter);

        Assert.AreEqual(1, struck.Count, host.TraceOf(f.B)?.Hit);
        Assert.AreEqual("sector:1:6", struck[0]!.Entity, "the chest took the attack: " + host.TraceOf(f.B)?.Hit);
        Assert.AreEqual(0, f.Session.QueryObject(focusTarget.Object!).Damage, "the focus was not struck through it");
    }

    [TestMethod]
    public void A_busted_object_is_dropped_as_the_focus_by_the_danger_update()
    {
        var (f, host, world) = Open(Adjacent);
        using var _ = f;
        host.SpellAttacked(Shooter, f.B);
        host.UpdateDanger(f.B);
        Assert.AreEqual(Shooter, f.Session.QueryDanger(f.B).Focus?.Entity, "a whole object stays the focus: " + host.TraceOf(f.B)?.Danger);

        world.Facts = new AreaAiObjectFacts(3, ShooterCell) { Busted = true };
        host.UpdateDanger(f.B);

        Assert.AreEqual(DangerState.None, f.Session.QueryDanger(f.B).State, "0x4AB990 says a busted object is no focus and nothing else is to fight: the NPC calms down, " + host.TraceOf(f.B)?.Danger);
        StringAssert.StartsWith(host.TraceOf(f.B)?.Danger, nameof(DangerUpdatePath.CalmDown));
    }

    [TestMethod]
    public void A_destroyed_object_ends_an_attack_in_progress_at_the_attack_possible_test()
    {
        var (f, host, world) = Open(Distant);
        using var _ = f;
        FocusAndPass(f, host);
        Assert.IsNotNull(host.RunOf(f.B), host.TraceOf(f.B)?.Perform);

        world.Facts = new AreaAiObjectFacts(3, ShooterCell) { Destroyed = true };
        StepUntil(host, () => host.RunOf(f.B) is null, 40);

        Assert.IsNull(host.RunOf(f.B), "the run ended: " + host.TraceOf(f.B)?.Step);
        Assert.AreEqual(0, world.Struck.Count, "no blow reached the gone object");
    }

    [TestMethod]
    public void An_object_the_session_cannot_damage_is_swung_at_with_no_effect()
    {
        var (f, host, world) = Open(Adjacent, withTarget: false);
        using var _ = f;
        FocusAndPass(f, host);
        StepUntil(host, () => host.TraceOf(f.B)?.Hit is not null, 100);

        StringAssert.Contains(host.TraceOf(f.B)?.Hit, "nothing the session damages");
        Assert.AreEqual(0, world.Struck.Count);
        Assert.AreEqual(DangerState.CombatFocus, f.Session.QueryDanger(f.B).State, "the focus stays: nothing made it invalid");
    }

    // ---- a follower's attack order (ledger R5766) ----

    private static CompanionOrderOutcome Order(AreaAiHostRebindTests.Fixture f, AreaAiHost host)
    {
        if (!f.Session.QueryCompanion(f.B).LedByPc) Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        var consent = new PartyConsentFacts(false, PersuasionTraining.None, 8, 0, 3, null, 50, new(-20, 300, 200, 5), 0, 3, 5);
        return AreaCompanionOrders.Send(f.Session, new(CompanionOrderType.Attack, CompanionOrderAddressing.All, [new(f.B, "b", 1, false, consent, Combat: host.OrderFacts(f.B))]) { Target = SessionCombatant.Critter(Shooter) }, host).Outcomes.Single();
    }

    [TestMethod]
    public void An_ordered_follower_locks_on_the_object_and_strikes_it_past_its_own_record_in_the_line()
    {
        var (f, host, world) = Open(Distant);
        using var _ = f;
        // The object stops the line to itself, as a door on its edge does.
        host = f.Build(SceneOf(f, world, Distant) with { LineOfFire = () => new Line(world.Target!.Row with { }, ShooterCell, onEdge: true) });
        var ordered = Order(f, host);
        Assert.AreEqual((CompanionOrderEffect.AttackLocked, true), (ordered.Effect, ordered.Locked));
        host.UpdateDanger(f.B);
        host.Perform(f.B);
        StepUntil(host, () => world.Struck.Count > 0);
        Assert.IsTrue(world.Struck.Count > 0, $"{host.TraceOf(f.B)?.Hit} / {host.TraceOf(f.B)?.Step} / {host.TraceOf(f.B)?.Perform} at {host.Tile(f.B)}");
        Assert.AreEqual(Shooter, world.Struck[0].Target!.Entity, host.TraceOf(f.B)?.Hit);
        Assert.IsTrue(world.Struck[0].Result.Object is { Damage: > 0 });
    }

    [TestMethod]
    public void An_order_on_an_object_that_cannot_break_is_given_up_in_Steamwoven_only()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var (f, host, world) = Open(Adjacent);
            using var _ = f;
            f.Session.SelectRules(mode);
            // A wall of a material that takes ten points off is not hurt by bare hands.
            world.Target = Hard(world.Target!.Row);
            Assert.IsTrue(Order(f, host).Locked);
            void Strike(int blows) { for (var pass = 0; pass < blows; pass++) { host.Hit(f.B, Shooter); host.UpdateDanger(f.B); } }

            Strike(FollowerRules.FutileBlows - 1);
            Assert.AreEqual(DangerState.CombatFocus, f.Session.QueryDanger(f.B).State, "not yet");
            Strike(1);
            Assert.AreEqual(FollowerRules.FutileBlows, world.Struck.Count, host.TraceOf(f.B)?.Hit);
            Assert.AreEqual(mode == RuleMode.Original ? DangerState.CombatFocus : DangerState.None, f.Session.QueryDanger(f.B).State, mode.ToString());
            Assert.AreEqual(mode != RuleMode.Original, host.GaveUpOn(f.B, Shooter));
            Assert.IsTrue(Order(f, host).Locked, "a new order begins afresh");
            Assert.IsFalse(host.GaveUpOn(f.B, Shooter));
        }
    }

    [TestMethod]
    public void A_break_that_leaves_the_object_standing_ends_the_order_at_once_in_Steamwoven()
    {
        var (f, host, world) = Open(Adjacent);
        using var _ = f;
        // A junk pile: its break sets the damage back to 0 (OD9).
        world.Target = new(Shooter, world.Target!.Row, DamageableObjectKind.Container, new SessionObjectTarget(new SessionMapId(1), Shooter, new SessionObjectBaseline
        {
            Kind = DamageableObjectKind.Container, Points = 1, Material = ObjectMaterial.Cloth, Cell = ShooterCell, JunkPile = true, Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0, true),
        }), null, null, null);
        Assert.IsTrue(Order(f, host).Locked);
        for (var blow = 0; blow < 100 && !host.GaveUpOn(f.B, Shooter); blow++) host.Hit(f.B, Shooter);
        Assert.IsTrue(world.Struck[^1].Result.Object is { Broken: true, Break: ObjectBreak.Spared }, host.TraceOf(f.B)?.Hit);
        host.UpdateDanger(f.B);
        Assert.AreEqual(DangerState.None, f.Session.QueryDanger(f.B).State);
    }

    // ---- the hero's own attack on an object, which his followers join (ledger R5766-9) ----

    // The host program of the hero's blows with nothing to show: the AI host, and a victim whose script lets the damage go on.
    public class StrikeLive : System.Reflection.DispatchProxy
    {
        internal AreaAiHost? Ai;
        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_AiBuilt" => Ai,
            nameof(IHeroStrikeLive.TakingDamageGoesOn) => true,
            _ => method.ReturnType is { IsValueType: true } type && type != typeof(void) ? Activator.CreateInstance(type) : null,
        };
    }

    private static IHeroStrikeLive Live(AreaAiHost host)
    {
        var live = System.Reflection.DispatchProxy.Create<IHeroStrikeLive, StrikeLive>();
        ((StrikeLive)(object)live).Ai = host;
        return live;
    }

    // B follows the hero: the party's own walk moves it, and the host built anew runs it as a follower.
    private static AreaAiHost Join(AreaAiHostRebindTests.Fixture f, World world)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.B).Disposition);
        var scene = SceneOf(f, world, Adjacent);
        return f.Build(scene with { Npcs = [new(f.A, f.RowA, new(2, 2))], Shared = scene.Shared with { Companions = () => [(f.B, f.RowB.Key, Adjacent)], Followers = new AreaAiRouteTests.Walks(new(f.B, f.RowB, Adjacent)) } });
    }

    private static (DangerState State, string? Focus, bool Locked) Fights(AreaAiHostRebindTests.Fixture f) =>
        f.Session.QueryDanger(f.B) is var danger ? (danger.State, danger.Focus?.Entity, (danger.Flags & DangerFlags.TargetLocked) != 0) : default;

    [TestMethod]
    public void The_heros_blow_on_an_object_gives_his_follower_the_focus_without_the_lock_and_he_strikes_it()
    {
        var (f, host, world) = Open(Adjacent);
        using var _ = f;
        var target = world.Target!;
        AreaHeroBlows.Object(Live(host), f.Session, new(target, null), target, 1);
        Assert.AreEqual(DangerState.None, Fights(f).State, "an NPC that is no follower stands by");
        host = Join(f, world);

        AreaHeroBlows.Object(Live(host), f.Session, new(target, null), target, 1);

        Assert.AreEqual((DangerState.CombatFocus, Shooter, false), Fights(f), $"{host.TraceOf(f.B)?.Event} / {host.TraceOf(Shooter)?.Event} / {f.Session.AttackObject(f.Session.Version, target.Attack(1, null, null))}");
        host.UpdateDanger(f.B);
        host.Perform(f.B);
        StepUntil(host, () => world.Struck.Count > 0);
        Assert.AreEqual((f.B, Shooter), (world.Struck[0].Who, world.Struck[0].Target!.Entity), host.TraceOf(f.B)?.Hit);
    }

    [TestMethod]
    public void A_blow_that_struck_an_object_in_the_line_tells_of_the_aimed_one_in_Original_and_of_none_in_Steamwoven()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var (f, host, world) = Open(Adjacent);
            using var _ = f;
            f.Session.SelectRules(mode);
            host = Join(f, world);
            var aimed = world.Target!;
            var inTheLine = new AreaObjectAttackTarget("oid:other", aimed.Row, aimed.Kind, aimed.Object! with { Entity = "oid:other" }, null, null, null);
            AreaHeroBlows.Object(Live(host), f.Session, new(aimed, null), inTheLine, 1, blocked: new(aimed, null));
            Assert.AreEqual(mode == RuleMode.Original ? (DangerState.CombatFocus, Shooter, false) : (DangerState.None, null, false), Fights(f), mode + ": " + host.TraceOf(f.B)?.Event);
        }
    }

    [TestMethod]
    public void The_heros_shot_tells_his_follower_where_it_strikes_its_target_and_not_where_it_strikes_another_object()
    {
        var (f, host, world) = Open(Adjacent);
        using var _ = f;
        host = Join(f, world);
        var result = f.Session.AttackObject(f.Session.Version, world.Target!.Attack(1, null, null));
        AreaHeroAttackEvents.ObjectShot(Live(host), result, world.Target!, aimed: false);
        Assert.AreEqual((DangerState.None, null, false), Fights(f), "a stray strike: the accidental bit");
        AreaHeroAttackEvents.ObjectShot(Live(host), result with { Disposition = GameSessionDisposition.Rejected }, world.Target!, aimed: true);
        Assert.AreEqual((DangerState.None, null, false), Fights(f), "a refused attack raises no event");
        AreaHeroAttackEvents.ObjectShot(Live(host), result, world.Target!, aimed: true);
        Assert.AreEqual((DangerState.CombatFocus, Shooter, false), Fights(f), host.TraceOf(f.B)?.Event);
    }

    [TestMethod]
    public void An_attacker_takes_the_follower_from_the_object_he_joined_on_but_not_from_an_ordered_one()
    {
        foreach (var ordered in new[] { false, true })
        {
            var (f, host, world) = Open(Adjacent);
            using var _ = f;
            host = Join(f, world);
            if (ordered) Assert.IsTrue(Order(f, host).Locked);
            else AreaHeroBlows.Object(Live(host), f.Session, new(world.Target!, null), world.Target!, 1);
            Assert.AreEqual((DangerState.CombatFocus, Shooter, ordered), Fights(f));
            host.SpellAttacked(f.A, f.B);
            var danger = f.Session.QueryDanger(f.B);
            Assert.AreEqual(ordered ? Shooter : f.A, danger.State == DangerState.Flee ? danger.FleeingFrom?.Entity : danger.Focus?.Entity, $"ordered={ordered} {danger.State}: {host.TraceOf(f.B)?.Event}");
        }
    }

    [TestMethod]
    public void A_follower_who_joined_on_an_object_that_cannot_break_gives_it_up_in_Steamwoven_and_is_not_called_back_by_the_next_blow()
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            var (f, host, world) = Open(Adjacent);
            using var _ = f;
            f.Session.SelectRules(mode);
            host = Join(f, world);
            var target = world.Target = Hard(world.Target!.Row);
            void HeroStrikes() => AreaHeroBlows.Object(Live(host), f.Session, new(target, null), target, 1);
            HeroStrikes();
            for (var pass = 0; pass < FollowerRules.FutileBlows; pass++) { Assert.AreEqual(DangerState.CombatFocus, Fights(f).State, $"{mode} {pass}"); host.Hit(f.B, Shooter); host.UpdateDanger(f.B); }
            Assert.AreEqual(mode == RuleMode.Original ? DangerState.CombatFocus : DangerState.None, Fights(f).State, mode.ToString());
            HeroStrikes();
            Assert.AreEqual(mode == RuleMode.Original ? DangerState.CombatFocus : DangerState.None, Fights(f).State, $"{mode}: {host.TraceOf(f.B)?.Event}");
            Assert.IsTrue(Order(f, host).Locked, "an order begins afresh");
        }
    }

    private static AreaObjectAttackTarget Hard(AreaObjectRecord row) => new(Shooter, row, DamageableObjectKind.Container, new SessionObjectTarget(new SessionMapId(1), Shooter, new SessionObjectBaseline
    {
        Kind = DamageableObjectKind.Container, Points = 500, Material = ObjectMaterial.Metal, Cell = ShooterCell, Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
    }), null, null, null);

    // A thrown grenade that lies on the map is the first attacker its explosion names, its thrower the second (0x453F20): the struck NPC takes the item as its focus and then answers the critter.
    [TestMethod]
    public void An_npc_struck_by_an_item_on_the_ground_answers_the_critter_that_threw_it()
    {
        var (f, host, _) = Open(Distant, new AreaAiObjectFacts(5, ShooterCell));
        using var _ = f;
        host.SpellAttacked(Shooter, f.B);
        Assert.AreEqual((nameof(AttackEventStop.ObjectAttacker), Shooter), (host.TraceOf(f.B)?.Event, f.Session.QueryDanger(f.B).Focus?.Entity));
        host.SpellAttacked(f.A, f.B);
        Assert.AreEqual((DangerState.Flee, f.A), (f.Session.QueryDanger(f.B).State, f.Session.QueryDanger(f.B).FleeingFrom?.Entity), "it answers the thrower (this weak one by flight)");
    }
}
