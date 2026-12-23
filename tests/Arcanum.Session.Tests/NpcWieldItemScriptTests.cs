using Arcanum.Data.Characters;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;
using static Arcanum.Session.Tests.WieldEventScriptTests;

namespace Arcanum.Session.Tests;

// ARC-MAGIC-1684 (ledger IE3-IE6, RM3c; exe read 0x4654F0, 0x465170, 0x464AE0, 0x464C80): the item event scripts of an NPC's best-items wield (the regeneration's RK15 wield and the AI gate's re-wield). Each step runs the removal (wield off 25,
// remove item 28) and the insertion (insert item 21, wield on 24) of the item and of the occupant, the NPC as the triggerer, over the effect list the earlier steps left; a step the occupant's insert check refuses runs both moves. Scripts, numbers
// and entities are invented.
[TestClass]
public sealed class NpcWieldItemScriptTests
{
    private const string Guard = "oid:guard";
    internal const int Charm = 50, Genius = 51, AddCharm = 720, RemoveCharm = 721, AddGenius = 722, Broken = 723, Mark = 724, Say = 725, Play = 726;

    // The charm only touches the charisma (nothing the best-items choice reads); the genius raises the intelligence from 19 to the extraordinary 20.
    private static readonly SessionEffectDefinition CharmEffect = new(Charm, [new(EffectAttributeKind.Stat, 7, EffectChangeOperator.Add, 1)]);
    private static readonly SessionEffectDefinition GeniusEffect = new(Genius, [new(EffectAttributeKind.Stat, 4, EffectChangeOperator.Add, 1)]);

    private static EquipmentItem Armour(ArmorCoverage coverage, int ac) => new()
    {
        Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = coverage, Sizes = ArmorSizes.Medium, AcAdjustment = ac }, MagickTechComplexity = 40,
    };

    internal sealed class Host : ISessionItemScriptHost
    {
        public Dictionary<(string, int), int> Slots { get; } = [];
        public Dictionary<int, ScrProgram> Programs { get; } = new()
        {
            [AddCharm] = Program(Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Charm), N(5)))),
            [RemoveCharm] = Program(Do(C(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), N(Charm)))),
            [AddGenius] = Program(Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Genius), N(5)))),
            [Say] = Program(Do(C(ScrCatalogue.Action.PrintLine, N(1), N(6)))),
            // ARC-MAGIC-1830: plays script eye candy 7 on the wearer.
            [Play] = Program(Do(C(ScrCatalogue.Action.PlayScriptEyeCandy, N(7), (Triggerer, 0)))),
            // Keeps a count in the item's own slot (a run's change the session applies on any entity).
            [Mark] = Program(Do(C(ScrCatalogue.Action.Assign, (Counter, 0), N(7)))),
            // Adds an effect to the item instead of the wearer: not an effect the session can apply.
            [Broken] = Program(Do(C(ScrCatalogue.Action.AddEffect, (Attachee, 0), N(Charm), N(5)))),
        };
        public Dictionary<int, SessionEffectDefinition> Effects { get; } = new() { [Charm] = CharmEffect, [Genius] = GeniusEffect };

        public ScrSlot? Slot(ScrObjectRef attachee, int point) => Slots.TryGetValue((attachee.Code, point), out var script) ? new ScrSlot(script, 0, 0) : null;
        /// <summary>The rows of carried items the host reads (none unless set).</summary>
        public Dictionary<string, int[]> Carried { get; } = [];
        public IReadOnlyList<int>? CarriedRowPoints(string item) => Carried.GetValueOrDefault(item);
        public ScrScriptLookup Script(int number) => Programs.TryGetValue(number, out var program) ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => throw new InvalidOperationException("the session reads flags itself");
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, "line", "test");
        /// <summary>Called for each line printed for an NPC (a probe of what the session holds then).</summary>
        public Action? Printed { get; set; }
        public SessionPrintedLine PrintedLineForNpc(int script, int line)
        {
            Printed?.Invoke();
            return new(SessionPrintedLineStatus.Shown, "npc line", "test");
        }
        public SessionEffectDefinition? EffectDefinition(int number) => Effects.TryGetValue(number, out var rule) ? rule : null;
    }

    internal sealed class World : ISessionRestockWorld
    {
        public Host Scripts { get; } = new();
        public bool GivesScripts { get; set; } = true;
        public SessionInsertCheck Insert { get; set; } = _ => SessionInsertVerdict.Accepted;
        // Intelligence 19: one more makes it extraordinary, which the choice reads.
        public int[] Stored { get; set; } = [.. AttackStateTests.Stats()];
        public SessionLifeTarget Target { get; } = SessionCritterCombat.From(Guard, AttackStateTests.Npc()).Combat!.Target;
        public Dictionary<string, SessionWearableItem?> Wear { get; } = [];
        /// <summary>The damage bonus the host's chooser reads of the NPC.</summary>
        public int DamageBonus { get; set; }

        public World() { Stored[4] = 19; }

        /// <summary>The chooser the host gives (its damage bonus is <see cref="DamageBonus"/>).</summary>
        public EquipmentChooser Chooser { get; set; } = new() { MeleeLevel = 10, BowLevel = 10 };

        public void Weapon(string entity, int name, int min, int max, params int[] points) => Weapon(CombatSkill.Melee, entity, name, min, max, points);

        public void Weapon(CombatSkill skill, string entity, int name, int min, int max, params int[] points) =>
            Wear[entity] = new(Facts(SessionItemType.Weapon, name).Kind, points, false, new EquipmentItem
            {
                Kind = EquipmentItemKind.Weapon, Weapon = new EquipmentWeapon { Skill = skill, Damage = DamageRanges.None with { Normal = new(min, max) } },
            }) { Worth = max * 10, IdentifiedFlag = true };

        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => null;
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Unsupported, null);
        public SessionRestockItem? RestockItem(int basicPrototype) => null;
        public SessionItemKind RestockPileKind => new(SessionItemType.Gold, 9056, 3200, 33200);
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => Insert;
        /// <summary>Whether the host cannot read the NPC now (it was left in another window of the map).</summary>
        public bool CannotReadNpc { get; set; }
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) =>
            CannotReadNpc ? null : new(new EquipmentWearer(), Chooser with { DamageBonus = DamageBonus }, item => Wear.GetValueOrDefault(item.Entity), (_, _, _) => true);
        public SessionNpcWieldScripts? NpcWieldScripts(SessionMapId map, string npc) => GivesScripts ? new(Scripts, Target, Stored) : null;

        // The armour's worth is its armour class here (the better one is chosen).
        public void Wearable(string entity, int name, ArmorCoverage coverage, int ac, params int[] points) =>
            Wear[entity] = new(Facts(SessionItemType.Armor, name).Kind, points, false, Armour(coverage, ac)) { Worth = ac * 10, IdentifiedFlag = true };
    }

    // The guard holds the items given (entity, name, slot it wears them in or 0), all its own.
    private static GameSessionOwner Open(params (string Entity, int Name, int Location)[] items)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var seed = items.Select(item => new SessionSeedItem(item.Entity, Facts(item.Name >= 3900 ? SessionItemType.Weapon : SessionItemType.Armor, item.Name, item.Location), null)).ToArray();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], items.Select(item => item.Entity).ToArray())], seed)).Failure);
        return owner;
    }

    private static int Charms(GameSessionOwner owner, World world) => owner.QueryNpcEffects(world.Target)!.Entries.Count(e => e.Number == Charm && e.Cause == EffectCause.Item);

    private static (EquipmentSlot, string)[] Worn(GameSessionOwner owner) => owner.QueryNpcWorn(Guard)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray();

    // ARC-SCRIPT-4628 (IAT22; 0x461CA0): without the NPC's context the wield-off run adds the effect to an object the session does not hold: the loot is made first and stays, the failure is named.
    [TestMethod]
    public void LootingAWornScriptedHelmetWithoutTheNpcsContextKeepsTheLootAndNamesTheFailure()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var helm = new SessionSeedItem("helm", Facts(SessionItemType.Armor, 3800, 1000, 0, null, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem), null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, true, false, [], ["helm"])], [helm])).Failure);
        var world = new World();
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = AddCharm;
        world.Scripts.Slots[("helm", SessionScriptPoint.RemoveItem)] = Say;
        var looted = owner.LootItem(owner.Version, Guard, "helm", _ => SessionInsertVerdict.Accepted, world.Scripts);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (looted.Disposition, looted.Failure));
        CollectionAssert.AreEqual(new[] { "helm" }, owner.QueryPcInventory().Select(item => item.Entity).ToArray());
    }

    // ARC-MAGIC-1743 (IE3, IE5, IE6): the hero loots a worn scripted item off a body; with the NPC's context its wield-off run changes the NPC's own effects (the NPC is the triggerer), without it the run meets another object.
    [TestMethod]
    public void LootingAWornScriptedHelmetRunsWieldOffOverTheNpcsOwnEffects()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        var helm = new SessionSeedItem("helm", Facts(SessionItemType.Armor, 3800, 1000, 0, null, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem), null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior,
            new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, true, false, [], ["helm"])], [helm])).Failure);
        var world = new World();
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = AddCharm;
        world.Scripts.Slots[("helm", SessionScriptPoint.RemoveItem)] = Say;
        var looted = owner.LootItem(owner.Version, Guard, "helm", _ => SessionInsertVerdict.Accepted, world.Scripts, npcWearer: world.NpcWieldScripts(Exterior, Guard));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (looted.Disposition, looted.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity), (SessionScriptPoint.WieldOff, "helm"), (SessionScriptPoint.RemoveItem, "helm") },
            looted.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual(1, Charms(owner, world), "wield off ran over the NPC's own effect list");
        Assert.AreEqual("npc line", looted.Messages.Single().Text, "the NPC is the triggerer of the printed line");
        CollectionAssert.AreEqual(new[] { "helm" }, owner.QueryPcInventory().Select(item => item.Entity).ToArray());
    }

    [TestMethod]
    public void AScriptedHelmetIsWieldedAndItsWieldOnRunsWithTheNpcAsTriggerer()
    {
        using var owner = Open(("helm", 3800, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm") }, Worn(owner));
        Assert.AreEqual(1, Charms(owner, world), "wield on added the charm to the NPC's list");
        Assert.AreEqual("helm", result.Steps.Single().Wielded);
    }

    // ARC-SCRIPT-3760 (ledger TZ32): the cause 0 (race) of an add effect over an NPC wearer, added and removed by number.
    [TestMethod]
    public void AScriptedHelmetAddsARaceCauseEffectToTheNpcAndItsWieldOffRemovesIt()
    {
        const int Ward = 52;
        using var owner = Open(("helm", 3800, 0), ("crown", 3801, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff);
        world.Scripts.Effects[Ward] = new(Ward, [new(EffectAttributeKind.Resistance, 3, EffectChangeOperator.Percent, -5)]);
        world.Scripts.Programs[AddCharm] = Program(Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Ward), N(0))));
        world.Scripts.Programs[RemoveCharm] = Program(Do(C(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), N(Ward))));
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = RemoveCharm;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        Assert.AreEqual(EffectCause.Race, owner.QueryNpcEffects(world.Target)!.Entries.Single(e => e.Number == Ward).Cause);

        world.Wearable("crown", 3801, ArmorCoverage.Helmet, 9);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        Assert.IsFalse(owner.QueryNpcEffects(world.Target)!.Entries.Any(e => e.Number == Ward));
    }

    [TestMethod]
    public void WithoutAScriptContextTheScriptedHelmetIsLeftInThePackAsBefore()
    {
        using var owner = Open(("helm", 3800, 0));
        var world = new World { GivesScripts = false };
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionDisposition.NoChange, result.Disposition);
        var step = result.Steps.Single();
        Assert.AreEqual(("helm", GameSessionFailure.ItemScriptUnsupported), (step.Unsupported, step.Failure));
        Assert.AreEqual(0, Charms(owner, world));
    }

    [TestMethod]
    public void ABetterHelmetTakesTheScriptedOneOffAndItsWieldOffRuns()
    {
        using var owner = Open(("helm", 3800, 0), ("crown", 3801, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = RemoveCharm;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        Assert.AreEqual(1, Charms(owner, world));

        // The crown is worth more and has no scripts: the helmet is taken off (wield off removes the charm) and the crown put on.
        world.Wearable("crown", 3801, ArmorCoverage.Helmet, 9);
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "crown") }, Worn(owner));
        Assert.AreEqual(("helm", "crown"), (result.Steps.Single().TakenOff, result.Steps.Single().Wielded));
        Assert.AreEqual(0, Charms(owner, world), "the occupant's wield off ran");
    }

    [TestMethod]
    public void AnOccupantTheInsertCheckRefusesGoesBackAndTheScriptsOfBothMovesHaveRun()
    {
        using var owner = Open(("helm", 3800, 0), ("crown", 3801, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOff)] = RemoveCharm;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RewieldNpc(owner.Version, Guard, allSlots: true, world).Disposition);
        var version = owner.Version;

        // The pack has no room for the helmet: the crown stays in the pack, the helmet was unwielded (charm gone) and wielded again (charm back): the session changed although no worn item did.
        world.Wearable("crown", 3801, ArmorCoverage.Helmet, 9);
        world.Insert = _ => SessionInsertVerdict.NoRoom;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm") }, Worn(owner));
        Assert.AreEqual(SessionInsertVerdict.NoRoom, result.Steps.Single().Verdict);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition, "the scripts' changes are the session's");
        Assert.AreNotEqual(version, owner.Version);
        Assert.AreEqual(1, Charms(owner, world));
    }

    [TestMethod]
    public void AScriptTheSessionCannotApplyKeepsItsMoveAndTheOthersAreWielded()
    {
        using var owner = Open(("helm", 3800, 0), ("boots", 3802, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Wearable("boots", 3802, ArmorCoverage.Boots, 2);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = Broken;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        // The move is made before its script (IAD4): the item is worn and the walk names the failure.
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm"), (EquipmentSlot.Boots, "boots") }, Worn(owner));
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, result.Failure);
        Assert.AreEqual(0, Charms(owner, world));
    }

    // ARC-SCRIPT-4022: the choice reads the wearer's values live, so a script that moves them runs and the item is worn.
    [TestMethod]
    public void AScriptThatMovesWhatALaterChoiceReadsRunsAndTheLaterSlotIsStillDressed()
    {
        using var owner = Open(("helm", 3800, 0), ("boots", 3802, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Wearable("boots", 3802, ArmorCoverage.Boots, 2);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddGenius;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm"), (EquipmentSlot.Boots, "boots") }, Worn(owner));
        Assert.IsTrue(result.Steps.All(step => step.Unsupported is null));
        Assert.AreEqual(1, owner.QueryNpcEffects(world.Target)!.Entries.Count(e => e.Number == Genius));
    }

    // ARC-SCRIPT-4485 (IAT46): the move is made before its script, so an effect on a skill a weapon is scored with keeps nothing in the pack (the raised level itself is not read).
    [TestMethod]
    [DataRow(EffectAttributeKind.BasicSkill, (int)Skill.Melee)]
    [DataRow(EffectAttributeKind.TechSkill, 1)]
    [DataRow(EffectAttributeKind.BasicSkill, (int)Skill.PickPocket)]
    public void AnEffectOnAWeaponSkillKeepsTheScriptedItemWorn(EffectAttributeKind kind, int skill)
    {
        using var owner = Open(("helm", 3800, 0), ("sword", 3901, 0));
        var world = new World();
        world.Scripts.Effects[Charm] = new(Charm, [new(kind, skill, EffectChangeOperator.Add, 1)]);
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Weapon("sword", 3901, 10, 20);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm"), (EquipmentSlot.Weapon, "sword") }, Worn(owner));
        Assert.AreEqual(1, Charms(owner, world));
    }

    [TestMethod]
    [DataRow(16, true, "sword")]
    [DataRow(8, true, "bow")]
    [DataRow(null, true, "bow")]
    public void AScriptThatRaisesAKeyStatOverACappedWeaponSkillRunsAndTheChoiceReadsTheNewLevel(int? uncappedMelee, bool ringWorn, string weapon)
    {
        using var owner = Open(("ring", 3800, 0), ("sword", 3901, 0), ("bow", 3902, 0));
        var world = new World();
        world.Stored[1] = 8;
        world.Chooser = new() { MeleeLevel = 7, BowLevel = 6, Uncapped = uncappedMelee is { } free ? new(free, 6, 0, 0) : null };
        world.Scripts.Effects[Charm] = new(Charm, [new(EffectAttributeKind.Stat, 1, EffectChangeOperator.Add, 1)]);
        world.Wear["ring"] = new(Facts(SessionItemType.Armor, 3800).Kind, [SessionScriptPoint.WieldOn], false,
            new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring, Sizes = ArmorSizes.Medium } }) { Worth = 10, IdentifiedFlag = true };
        world.Weapon("sword", 3901, 10, 20);
        world.Weapon(CombatSkill.Bow, "bow", 3902, 12, 22);
        world.Scripts.Slots[("ring", SessionScriptPoint.WieldOn)] = AddCharm;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        CollectionAssert.AreEqual(ringWorn ? new[] { (EquipmentSlot.Ring1, "ring"), (EquipmentSlot.Weapon, weapon) } : [(EquipmentSlot.Weapon, weapon)], Worn(owner));
        Assert.AreEqual(ringWorn ? 1 : 0, Charms(owner, world));
    }

    // ARC-SCRIPT-4042: the same for firearms, whose key stat is the perception (7 at perception 8, 11 at 9).
    [TestMethod]
    public void AScriptThatRaisesThePerceptionOverACappedFirearmsLevelRuns()
    {
        using var owner = Open(("helm", 3800, 0), ("gun", 3901, 0));
        var world = new World();
        world.Stored[5] = 8;
        world.Chooser = new() { FirearmsLevel = 7, Uncapped = new(0, 0, 0, 16) };
        world.Scripts.Effects[Charm] = new(Charm, [new(EffectAttributeKind.Stat, 5, EffectChangeOperator.Add, 1)]);
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Weapon(CombatSkill.Firearms, "gun", 3901, 10, 20);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm"), (EquipmentSlot.Weapon, "gun") }, Worn(owner));
    }

    // ARC-SCRIPT-4022: after the weapon slot nothing reads the values, so a weapon-skill effect there gives nothing up.
    [TestMethod]
    public void AWeaponSkillEffectAfterTheWeaponSlotRuns()
    {
        using var owner = Open(("boots", 3802, 0), ("sword", 3901, 0));
        var world = new World();
        world.Scripts.Effects[Charm] = new(Charm, [new(EffectAttributeKind.BasicSkill, (int)Skill.Melee, EffectChangeOperator.Add, 1)]);
        world.Wearable("boots", 3802, ArmorCoverage.Boots, 2, SessionScriptPoint.WieldOn);
        world.Weapon("sword", 3901, 10, 20);
        world.Scripts.Slots[("boots", SessionScriptPoint.WieldOn)] = AddCharm;
        owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Weapon, "sword"), (EquipmentSlot.Boots, "boots") }, Worn(owner));
    }

    // ARC-SCRIPT-4039 (WB1, WB5, IV110): a worn weapon that still passes the wear check stays on; chosen again it runs no script.
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    public void AWornScriptedWeaponChosenAgainStaysOnAndRunsNoScript(bool scripts, bool itemSpells)
    {
        using var owner = Open(("club", 3900, 1004), ("stick", 3901, 0));
        var world = new World { GivesScripts = scripts };
        world.Weapon("club", 3900, 10, 20, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff);
        if (itemSpells) world.Wear["club"] = world.Wear["club"]! with { HasItemSpells = true };
        world.Weapon("stick", 3901, 1, 2);
        world.Scripts.Slots[("club", SessionScriptPoint.WieldOn)] = Say;
        world.Scripts.Slots[("club", SessionScriptPoint.WieldOff)] = Say;
        var revision = owner.Version.Revision;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: false, world);
        Assert.AreEqual((GameSessionDisposition.NoChange, GameSessionFailure.None, revision), (result.Disposition, result.Failure, owner.Version.Revision));
        Assert.AreEqual((0, 0), (result.Steps.Count, result.Messages.Count));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheWeaponChoiceReadsTheWearerWithTheWornWeaponsEffects(bool betterBow)
    {
        const int Might = 52, AddMight = 727, RemoveMight = 728;
        using var owner = Open(("club", 3900, 0), ("sword", 3901, 0));
        var world = new World();
        world.Scripts.Effects[Might] = new(Might, [new(EffectAttributeKind.Stat, 9, EffectChangeOperator.Add, 20)]);
        world.Scripts.Programs[AddMight] = Program(Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(Might), N(5))));
        world.Scripts.Programs[RemoveMight] = Program(Do(C(ScrCatalogue.Action.RemoveEffect, (Triggerer, 0), N(Might))));
        world.Weapon("club", 3900, 10, 14, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff);
        world.Scripts.Slots[("club", SessionScriptPoint.WieldOn)] = AddMight;
        world.Scripts.Slots[("club", SessionScriptPoint.WieldOff)] = RemoveMight;
        // The second weapon has no wear facts yet: the first call sees only the club.
        owner.RewieldNpc(owner.Version, Guard, allSlots: false, world);
        Assert.AreEqual(1, owner.QueryNpcEffects(world.Target)!.Entries.Count(e => e.Number == Might));

        // The host's chooser reads the wearer with the worn club's bonus; with it the club beats a weaker bow it loses to without it.
        world.DamageBonus = 20;
        var sword = betterBow ? 60 : 20;
        // A bow reads no damage bonus, so only the club's score moves with it.
        world.Wear["sword"] = new(Facts(SessionItemType.Weapon, 3901).Kind, [], false, new EquipmentItem
        {
            Kind = EquipmentItemKind.Weapon, Weapon = new EquipmentWeapon { Skill = CombatSkill.Bow, Damage = DamageRanges.None with { Normal = new(sword, sword + 4) } },
        });
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: false, world);
        Assert.AreEqual(betterBow ? "sword" : "club", Worn(owner).Single().Item2);
        Assert.AreEqual(betterBow ? 0 : 1, owner.QueryNpcEffects(world.Target)!.Entries.Count(e => e.Number == Might), "the wield-off runs only when the club leaves");
        Assert.AreEqual(betterBow ? 1 : 0, result.Steps.Count);
    }

    [TestMethod]
    public void AWornWeaponThatScoresNothingIsTakenOffAtTheEnd()
    {
        using var owner = Open(("bow", 3900, 1004));
        var world = new World();
        world.Wear["bow"] = new(Facts(SessionItemType.Weapon, 3900).Kind, [SessionScriptPoint.WieldOff], false, new EquipmentItem
        {
            Kind = EquipmentItemKind.Weapon,
            Weapon = new EquipmentWeapon { Skill = CombatSkill.Bow, Damage = DamageRanges.None with { Normal = new(5, 9) }, AmmoType = 0, AmmoConsumption = 1 },
        });
        world.Scripts.Slots[("bow", SessionScriptPoint.WieldOff)] = Say;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: false, world);
        Assert.AreEqual(0, owner.QueryNpcWorn(Guard)!.Worn.Count);
        Assert.AreEqual(("bow", (string?)null, 1), (result.Steps.Single().TakenOff, result.Steps.Single().Wielded, result.Messages.Count));
    }

    [TestMethod]
    public void AWornWeaponThatFailsTheWearCheckIsTakenOffAtTheStart()
    {
        using var owner = Open(("club", 3900, 1004), ("sword", 3901, 0));
        var world = new World();
        world.Weapon("club", 3900, 30, 40, SessionScriptPoint.WieldOff);
        world.Wear["club"] = world.Wear["club"]! with { Item = world.Wear["club"]!.Item with { Broken = true } };
        world.Weapon("sword", 3901, 1, 2);
        world.Scripts.Slots[("club", SessionScriptPoint.WieldOff)] = Say;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: false, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Weapon, "sword") }, Worn(owner));
        Assert.AreEqual(("club", "sword", 1), (result.Steps.Single().TakenOff, result.Steps.Single().Wielded, result.Messages.Count));
    }

    [TestMethod]
    public void AnItemWithNoMoveScriptNeedsNoScriptContext()
    {
        using var owner = Open(("boots", 3802, 0));
        var world = new World { GivesScripts = false };
        world.Wearable("boots", 3802, ArmorCoverage.Boots, 2);
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Boots, "boots") }, Worn(owner));
    }
    [TestMethod]
    public void AnAmuletThatMovesAWeaponSkillIsWornAndTheBetterWeaponStillReplacesTheOld()
    {
        // The amulet (medallion slot, before the weapon's) changes the melee skill; the worn weapon's wield off runs when the better one replaces it. Both moves are made.
        using var owner = Open(("amulet", 3803, 0), ("club", 3900, 1004), ("sword", 3901, 0));
        var world = new World();
        world.Scripts.Effects[Genius] = new(Genius, [new(EffectAttributeKind.BasicSkill, (int)Skill.Melee, EffectChangeOperator.Add, 1)]);
        world.Wearable("amulet", 3803, ArmorCoverage.Medallion, 3, SessionScriptPoint.WieldOn);
        world.Scripts.Slots[("amulet", SessionScriptPoint.WieldOn)] = AddGenius;
        world.Weapon("club", 3900, 1, 4, SessionScriptPoint.WieldOff);
        world.Scripts.Slots[("club", SessionScriptPoint.WieldOff)] = RemoveCharm;
        world.Weapon("sword", 3901, 10, 20);
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Medallion, "amulet"), (EquipmentSlot.Weapon, "sword") }, Worn(owner));
        Assert.IsTrue(result.Steps.All(step => step.Unsupported is null));
        Assert.AreEqual(("club", "sword"), (result.Steps.Last().TakenOff, result.Steps.Last().Wielded));
    }

    [TestMethod]
    public void StoredStatsThatDoNotFitTheCharacterRulesDoNotKeepAScriptedItemInThePack()
    {
        using var owner = Open(("helm", 3800, 0), ("boots", 3802, 0));
        var world = new World { Stored = [1, 2, 3] };
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Wearable("boots", 3802, ArmorCoverage.Boots, 2);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = AddCharm;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Helmet, "helm"), (EquipmentSlot.Boots, "boots") }, Worn(owner));
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
    }

    // ARC-MAGIC-1830: the eye candy a moved item's script plays comes back with the result of the AI gate's re-wield (the regeneration's wield reads the same plan).
    [TestMethod]
    public void TheEyeCandyAScriptPlaysComesBackWithTheResult()
    {
        using var owner = Open(("helm", 3800, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = Play;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        var candy = result.EyeCandies.Single();
        Assert.AreEqual((7, ScrEyeCandyKind.PlayScript, Guard), (candy.Number, candy.Kind, candy.Object.Code));
    }

    [TestMethod]
    public void TheLinesAScriptPrintsComeBackWithTheResult()
    {
        using var owner = Open(("helm", 3800, 0));
        var world = new World();
        world.Wearable("helm", 3800, ArmorCoverage.Helmet, 5, SessionScriptPoint.WieldOn);
        world.Scripts.Slots[("helm", SessionScriptPoint.WieldOn)] = Say;
        var result = owner.RewieldNpc(owner.Version, Guard, allSlots: true, world);
        Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition);
        Assert.AreEqual("npc line", result.Messages.Single().Text, "an NPC triggerer's line is read for the NPC");
    }
}
