using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5528 (0x42FA50, 0x4B4390, 0x45D5A0, 0x45DA20; ledger KC6, KC7): the collision damage of a knockback joins the cast host's damage steps with no attacker and fires the victim's worn items: going unconscious, then, with a credit
/// object, dying; for an NPC, a companion and the hero, against a wall and against another critter. Invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaKnockbackDamageStepTests
{
    private const string Hero = SessionSpellCaster.Hero, Ring = "oid:ring", Mail = "kit:1";
    private const uint GoingUnconscious = 0x8000000, Dying = 0x100000;
    private const int Deadly = 100_000;

    private sealed class Body(CellCoord at) : IAreaHeroPush
    {
        public CellCoord At = at;
        public int Rotation => 4;
        public bool Slide(CellCoord tile) { At = tile; return true; }
    }

    // The NPC wears one ring; nothing else is on the map.
    private sealed class CastMap(string npc) : ISpellCastMap
    {
        public SpellTargetObject? Object(string id) => id == Hero ? new(id, SpellTargetObject.Pc, new(14, 20)) : id == npc ? new(id, SpellTargetObject.Npc, new(10, 20)) : null;
        public IReadOnlyList<SpellTargetObject> ObjectsInSquare(SpellLocation centre, int radius, int typeMask) => [];
        public IReadOnlyList<SpellTargetObject> ObjectsAt(SpellLocation tile, int typeMask) => [];
        public bool TileBlocked(SpellLocation tile) => false;
        public bool PathExists(SpellTargetObject source, SpellLocation tile) => true;
        public int SectorKind(SpellLocation location) => 0;
        public int Direction(SpellLocation from, SpellLocation to) => 0;
        public IReadOnlyList<SpellTargetObject> Party(SpellTargetObject source) => [];
        public SpellLineOfFire LineOfFire(SpellObjectFacts parent, SpellLocation tile) => new(0, null);
        public Func<SessionCritterCombat?> Combat { get; init; } = () => null;
        public SpellCastCritter? Critter(string entity) => entity == npc && Combat() is { } combat ? new(combat, 0, 0, 0, 0, 0) : null;
        public CombatWeapon WieldedWeapon(string entity) => CombatWeapon.Unarmed();
        public IReadOnlyList<SpellAcidItem> WornItems(string entity) => entity == npc ? [new(Ring, 1001, false, 0)] : [];
        public (Combatant Combatant, AttackTargetKind Kind)? ObjectCombat(string id) => null;
        public bool DamageObject(string id, AttackDamage damage) => false;
    }

    private sealed class Triggers(Action<uint, string, string, string?> fired) : ISessionItemTriggers
    {
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null)
        {
            fired(eventMask, item, holder, other);
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Remove(string item, string holder) => SessionItemTriggerResult.None;
    }

    private sealed class Fixture : IDisposable
    {
        public readonly List<string> Log = [];
        public readonly List<SessionSpellDamageStep> Landed = [];
        public readonly List<KnockbackFinished> Ends = [];
        public readonly string Victim;
        public Body HeroBody { get; } = new(AreaAiRouteTests.HeroCell);
        public AreaAiRouteTests.Scene Scene { get; }
        public SessionSpellCaster Caster { get; }
        public AreaKnockbackHost Pushes { get; }
        public GameSessionOwner Session => Scene.Session;

        public Fixture(string who, Func<CellCoord, bool>? wall = null)
        {
            SessionSpellCaster? caster = null;
            Scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), () => HeroBody.At, companion: who == "companion", led: who == "companion", heroPush: HeroBody, wall: wall,
                heroKit: [new(new SessionItemKind(SessionItemType.Armor, 8114, 6002, 6003))], adjust: (_, scene) => scene with { Spells = () => caster });
            Victim = who == "hero" ? Hero : Scene.Npc;
            var item = who == "hero" ? Mail : Ring;
            caster = Caster = new SessionSpellCaster(Session, _ => null, new CastMap(Scene.Npc) { Combat = () => Scene.Combat!.Build(Session, Scene.Npc).Combat }, Scene.Events)
            {
                DamageStepApplied = step => { Landed.Add(step); Log.Add("number"); },
                ItemTriggers = new Triggers((mask, worn, holder, other) =>
                {
                    Assert.AreEqual((item, Victim), (worn, holder));
                    Log.Add(mask switch { GoingUnconscious => "unconscious", Dying => "dying", _ => $"{mask:X}" } + ":" + (other ?? "-"));
                }),
            };
            if (who == "hero")
                Assert.AreEqual(GameSessionFailure.None, Session.Equip(Session.Version, Mail, EquipmentSlot.Armor, new(Session.QueryHeroKit()[0].Kind, [], false,
                    new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } }), (_, _) => true, _ => SessionInsertVerdict.Accepted).Failure);
            Pushes = new(Session, new AreaAiKnockbackBodies(() => Scene.Host), (_, end) => { Ends.Add(end); Log.Add("end"); }, Scene.Host.RunEndNodes);
            Scene.Host.KnockbackEnds = Pushes.EndNodes;
        }

        public LifeOutcome Life => Landed.Single().Life;

        public void Push(CellCoord source, string? credit)
        {
            var step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, () => Pushes) };
            Assert.IsTrue(Pushes.Start(Victim, source, credit));
            for (var t = 0; t < 2000; t += 20) step.AdvanceHost(20);
        }

        public void Dispose() => Session.Dispose();
    }

    [TestMethod]
    [DataRow("npc")]
    [DataRow("companion")]
    [DataRow("hero")]
    public void ABumpQueuesOneStepWithNoAttackerAndAConsciousVictimsItemsStaySilent(string who)
    {
        using var f = new Fixture(who);
        f.Scene.Host.PushBump(f.Victim, 1, "oid:source");
        var step = f.Caster.TakeDamageSteps().Single();
        Assert.AreEqual((f.Victim, (string?)null, false), (step.Victim, step.Attacker, step.FromScript), "the credit object is no attacker; the near-death line is asked at the landing");
        Assert.AreEqual((1, 1), (step.Damage.Rolled.Normal, step.Damage.Rolled.Fatigue));
        CollectionAssert.AreEqual(new[] { "number" }, f.Log);
        Assert.AreEqual(0, f.Caster.TakeDamageSteps().Count);
    }

    [TestMethod]
    [DataRow("npc", "oid:source")]
    [DataRow("npc", null)]
    [DataRow("companion", "oid:source")]
    [DataRow("hero", "oid:source")]
    [DataRow("hero", null)]
    public void AKillingBumpFiresGoingUnconsciousThenDyingOnceEachAndDyingOnlyWithACreditObject(string who, string? credit)
    {
        using var f = new Fixture(who);
        f.Scene.Host.PushBump(f.Victim, Deadly, credit);
        Assert.IsTrue(f.Life.Events.HasFlag(LifeEvents.Died));
        CollectionAssert.AreEqual(credit is null ? new[] { "number", "unconscious:-" } : ["number", "unconscious:-", "dying:" + credit], f.Log);
    }

    [TestMethod]
    [DataRow("npc", false)]
    [DataRow("npc", true)]
    [DataRow("companion", false)]
    [DataRow("companion", true)]
    [DataRow("hero", false)]
    [DataRow("hero", true)]
    public void ACollisionWithAWallOrACritterHurtsThePushedOneOnly(string who, bool wall)
    {
        // The hero stands at (14, 20), the NPC at (10, 20): each is pushed at the other, or at a wall between them.
        using var f = new Fixture(who, wall ? cell => cell == new CellCoord(12, 20) : null);
        f.Push(who == "hero" ? new(16, 20) : new(8, 20), "oid:source");
        Assert.AreEqual(KnockbackOutcome.Blocked, f.Ends.Single().Outcome);
        Assert.AreEqual(f.Victim, f.Landed.Single().Victim);
        Assert.IsTrue(f.Life.After.HitPointDamage > 0);
        Assert.AreEqual(1, f.Log.Count(entry => entry == "number"));
        if (who == "hero") Assert.IsNull(f.Session.QueryLifeRecord(f.Scene.Npc), "the critter in the way is not hurt");
        else Assert.AreEqual(0, f.Session.QueryHeroLife()!.Record.State.HitPointDamage, "the critter in the way is not hurt");
        if (who == "npc") Assert.AreEqual((0, 0), f.Scene.Host.Movers.Of(f.Victim)!.Rest, "on its tile's centre");
    }

    [TestMethod]
    public void AFollowerTheBumpBringsBelowAFifthSaysItsNearDeathLineAsTheStepLands()
    {
        using var f = new Fixture("companion");
        SessionCritterCombat Combat() => f.Scene.Combat!.Build(f.Session, f.Victim).Combat!;
        var maximum = f.Session.QueryLife(Combat().Target).View!.Status.MaxHitPoints;
        var left = (maximum * 20 + 99) / 100;
        f.Session.ApplyDamage(f.Session.Version, Combat().Target, new LifeDamage { HitPoints = maximum - left });
        var said = new List<string>();
        f.Caster.DamageStepApplied = step => { if (AreaScriptCritterWrites.FollowerHurt(f.Session, f.Scene.Host, Combat, step.Victim, step.Life) is { } line) said.Add(line.Speaker); };
        f.Scene.Host.PushBump(f.Victim, 1, null);
        CollectionAssert.AreEqual(new[] { f.Victim }, said);
    }
}
