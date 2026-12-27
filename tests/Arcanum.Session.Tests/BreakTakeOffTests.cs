using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.EquipmentStateTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4264 (ledger IB2, IBS3, BTO1–BTO6; 0x43F1C0 → 0x464C80, else 0x461A70): the first break of a worn item takes it off as the unwield does (wield-off item spells, then points 25, 28 and 21, the holder as
// triggerer) before the BUST run; a refused unwield drops it on the holder's tile (point 5, then 25 and 28). Scripts, numbers and items are invented.
[TestClass]
public sealed class BreakTakeOffTests
{
    // An NPC's carry weight is read only for a map object's entity (the object state's prefix).
    private static readonly string Golem = ObjectStateVocabulary.EntityPrefix + "golem";
    private const string Vest = "golem-vest";
    private static readonly int[] Points = [SessionScriptPoint.InsertItem, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem];
    private static readonly ItemCondition Thin = new(5, 0, 0, false);

    private static readonly EquipmentItem Mail = new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } };

    // Every point of every item has a script that runs the default; the log keeps the points asked, with the spell steps and the BUST run between them.
    internal sealed class Host(List<string> log) : ISessionItemScriptHost, ISessionItemTriggers
    {
        public ScrSlot? Slot(ScrObjectRef attachee, int point) { log.Add($"point {point}"); return new ScrSlot(Numbered ? 900 + point : 900, 0, 0); }
        public bool Prints { get; init; }
        // Each point's script has its own number, so a printed line names the point it came from.
        public bool Numbered { get; init; }
        public ScrScriptLookup Script(int number) => ScrScriptLookup.Of(Prints
            ? Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnRunDefault))
            : Program(C(ScrCatalogue.Action.ReturnRunDefault)));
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
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, Numbered ? $"line {script - 900}" : "line", "test");
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null) { log.Add($"wear {item}"); return SessionItemTriggerResult.None; }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) { log.Add($"unwear {item} {holder} {eventMask == ItemSpellTriggerRules.Unwear}"); return SessionItemTriggerResult.None; }
        public SessionItemTriggerResult Remove(string item, string holder) { log.Add($"removal spells {item}"); return SessionItemTriggerResult.None; }
        public SessionItemTriggerResult EndRuns(string item, string holder) { log.Add($"end runs {item}"); return SessionItemTriggerResult.None; }
        public SessionItemTriggerResult Drop(string item, string holder) { log.Add($"drop spells {item} {holder}"); return SessionItemTriggerResult.None; }
    }

    private static SessionWearSide HeroSide(GameSessionOwner owner) => new()
    {
        Life = SessionLifeTarget.Hero,
        Worn = owner.QueryEquipment().Worn.ToDictionary(worn => worn.Slot, worn => new SessionWearItem(worn.Entity, Thin)),
    };

    private static void Break(GameSessionOwner owner, SessionWearSide side)
    {
        var result = owner.ApplyArmorWear(owner.Version, side);
        Assert.AreEqual((GameSessionDisposition.Changed, ItemBreakStep.Broken), (result.Disposition, result.Steps.Single().Item!.Value.Break));
    }

    private static GameSessionOwner Wearing(List<string> log, out Host host)
    {
        var owner = CreateWith(HalfElf());
        host = new Host(log);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Equip(owner.Version, "kit:2", EquipmentSlot.Armor, Wearable(2, Mail, Points, spells: true), Drawn, Accept, host, host).Disposition);
        log.Clear();
        owner.AttachHeldItemBust((_, _) => log.Add("bust"));
        return owner;
    }

    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    [TestMethod]
    public void TheHerosBrokenWornItemRunsTheUnwieldsPointsAndSpellsBeforeBust()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out var host);
        owner.HeroWearerScripts = () => host;
        owner.StandingItemTriggers = () => host;
        Break(owner, HeroSide(owner));
        CollectionAssert.AreEqual(new[]
        {
            "unwear kit:2 PLAYER True", $"point {SessionScriptPoint.WieldOff}", $"point {SessionScriptPoint.RemoveItem}", $"point {SessionScriptPoint.InsertItem}", "bust",
        }.Select(line => line.Replace("PLAYER", SessionEventKinds.PlayerEntity)).ToArray(), log);
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
        Assert.IsTrue(owner.QueryHeroKit().Any(item => item.Entity == "kit:2"), "in the hero's pack");
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(0, restored.QueryEquipment().Worn.Count);
    }

    [TestMethod]
    public void HostsThatThrowCountAsNoneForTheBreaksTakeOffAndAreTold()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out _);
        using var watch = new HostErrorWatch();
        owner.HeroWearerScripts = () => throw new InvalidOperationException("no scripts");
        owner.StandingItemTriggers = () => throw new OverflowException("no triggers");
        Break(owner, HeroSide(owner));
        CollectionAssert.AreEqual(new[] { "bust" }, log, "as without a host");
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
        CollectionAssert.AreEqual(new[] { "HeroWearerScripts", "StandingItemTriggers" }, watch.Told.Select(error => error.Hook).ToArray());
        Assert.IsTrue(watch.Told.All(error => error.Caller != "Asked"), "the caller of the common question is named");
    }

    // ARC-SCRIPT-4273 (ledger BTO4): the normal take-off asks the unwear executor before its points, in the one path the break uses.
    [TestMethod]
    public void TheHerosNormalTakeOffRunsTheUnwearExecutorBeforeItsPoints()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out var host);
        var off = owner.Unequip(owner.Version, EquipmentSlot.Armor, Accept, host, host);
        Assert.AreEqual(GameSessionDisposition.Changed, off.Disposition);
        CollectionAssert.AreEqual(new[]
        {
            "unwear kit:2 PLAYER True", $"point {SessionScriptPoint.WieldOff}", $"point {SessionScriptPoint.RemoveItem}", $"point {SessionScriptPoint.InsertItem}",
        }.Select(line => line.Replace("PLAYER", SessionEventKinds.PlayerEntity)).ToArray(), log);
        Assert.AreEqual(1, off.ItemSpells.Count, "the executor's result is reported with the move");
        Assert.AreEqual(owner.Version, off.Version);
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
    }

    [TestMethod]
    public void WithoutAScriptOrSpellHostTheBrokenItemOnlyLeavesItsSlot()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out _);
        Break(owner, HeroSide(owner));
        CollectionAssert.AreEqual(new[] { "bust" }, log);
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    [TestMethod]
    public void ARefusedUnwieldDropsTheHerosBrokenItemOnItsTile()
    {
        // The technophobe's insert check refuses the unwield of a technological item (BTO2).
        var log = new List<string>();
        using var owner = CreateWith(HalfElf() with { Background = SessionBackgrounds.Technophobia });
        var gear = Mail with { MagickTechComplexity = -10 };
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EquipBest(owner.Version, entity => entity == "kit:2" ? new(Kit[1].Kind, [], false, gear) : null, (_, _, _) => true, Accept).Disposition);
        var host = new Host(log);
        owner.HeroWearerScripts = () => host;
        owner.StandingItemTriggers = () => host;
        owner.AttachHeldItemBust((_, _) => log.Add("bust"));
        var cell = owner.QueryActor().Cell;
        Break(owner, HeroSide(owner));
        Assert.AreEqual(("kit:2", cell), owner.QueryPlacedItems().Select(item => (item.Entity, item.Cell)).Single());
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual("kit:2", restored.QueryPlacedItems().Single().Entity);
        CollectionAssert.AreEqual(new[] { "unwear kit:2 " + SessionEventKinds.PlayerEntity + " True", "removal spells kit:2", "bust" }, log, "no insert-item run on the drop");
    }

    // ARC-SCRIPT-4286 (ledger BTO4, PI2): the drop of a worn item runs the unwear executor before the wield-off and remove-item points, then the removal's spell steps.
    [TestMethod]
    public void TheHerosDropOfAWornItemRunsTheUnwearExecutorBeforeItsPoints()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out var host);
        var dropped = owner.DropHeroItem(owner.Version, "kit:2", new SessionGridMoveItem(Kit[1].Kind, false, Points), host, host);
        Assert.AreEqual(GameSessionDisposition.Changed, dropped.Disposition);
        CollectionAssert.AreEqual(new[]
        {
            "unwear kit:2 PLAYER True", $"point {SessionScriptPoint.WieldOff}", $"point {SessionScriptPoint.RemoveItem}", "removal spells kit:2",
        }.Select(line => line.Replace("PLAYER", SessionEventKinds.PlayerEntity)).ToArray(), log);
        Assert.AreEqual(2, dropped.ItemSpells.Count, "the executor's and the removal's results are reported with the move");
        Assert.AreEqual(owner.Version, dropped.Version);
        Assert.AreEqual("kit:2", owner.QueryPlacedItems().Single().Entity);
    }

    // ARC-SCRIPT-4286 (ledger BTO4, PI2): the swap of a worn item runs the occupant's unwear executor before the occupant's wield-off point 25 (and the report names it).
    [TestMethod]
    public void TheWearSwapRunsTheOccupantsUnwearExecutorBeforeItsPoints()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out var host);
        var swap = owner.Equip(owner.Version, "kit:3", EquipmentSlot.Armor, Wearable(3, Mail, Points, spells: true), Drawn, Accept, host, host);
        Assert.AreEqual(GameSessionDisposition.Changed, swap.Disposition);
        var unwear = log.IndexOf("unwear kit:2 " + SessionEventKinds.PlayerEntity + " True");
        Assert.IsTrue(unwear >= 0, string.Join(",", log));
        Assert.AreEqual($"point {SessionScriptPoint.WieldOff}", log[unwear + 1], "point 25 follows the executor at once");
        Assert.IsTrue(swap.ItemSpells.Count >= 1);
    }

    // ARC-SCRIPT-4286: a swap whose occupant check refuses has run the removals' executors; the items stay worn and their wear executors fire again (the original's rollback re-wears both).
    [TestMethod]
    public void ARefusedWearSwapRunsTheUnwearExecutorsAndWearsBothAgain()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out var host);
        var refused = owner.Equip(owner.Version, "kit:3", EquipmentSlot.Armor, Wearable(3, Mail, Points, spells: true), Drawn, _ => SessionInsertVerdict.NoRoom, host, host);
        Assert.IsFalse(refused.Disposition == GameSessionDisposition.Changed && !refused.RolledBack, "the swap is refused");
        var unwear = log.IndexOf("unwear kit:2 " + SessionEventKinds.PlayerEntity + " True");
        Assert.IsTrue(unwear >= 0 && log[unwear + 1] == $"point {SessionScriptPoint.WieldOff}", string.Join(",", log));
        Assert.IsTrue(log.Contains("wear kit:2"), "the occupant is worn again with its wear executor: " + string.Join(",", log));
        Assert.AreEqual("kit:2", owner.QueryEquipment().Worn.Single().Entity);
        Assert.IsTrue(refused.ItemSpells.Count >= 2);
    }

    // The same without item scripts: the executors still run before the insert check.
    [TestMethod]
    public void ARefusedWearSwapWithoutPointsRunsTheUnwearExecutorToo()
    {
        var log = new List<string>();
        var owner = CreateWith(HalfElf());
        using var _ = owner;
        var host = new Host(log);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Equip(owner.Version, "kit:2", EquipmentSlot.Armor, Wearable(2, Mail, null, spells: true), Drawn, Accept, null, host).Disposition);
        log.Clear();
        var refused = owner.Equip(owner.Version, "kit:3", EquipmentSlot.Armor, Wearable(3, Mail, null, spells: true), Drawn, _ => SessionInsertVerdict.NoRoom, null, host);
        Assert.AreEqual(GameSessionDisposition.Rejected, refused.Disposition);
        CollectionAssert.AreEqual(new[] { "unwear kit:2 " + SessionEventKinds.PlayerEntity + " True", "wear kit:2" }, log);
        Assert.AreEqual("kit:2", owner.QueryEquipment().Worn.Single().Entity);
    }

    // ARC-SCRIPT-4694: the lines the scripts of the take-off print reach the host, in the order of the runs.
    [TestMethod]
    public void TheHerosBrokenWornItemsTakeOffLinesReachTheHost()
    {
        var log = new List<string>();
        using var owner = Wearing(log, out _);
        var host = new Host(log) { Prints = true, Numbered = true };
        owner.HeroWearerScripts = () => host;
        owner.StandingItemTriggers = () => host;
        var printed = new List<string>();
        owner.ItemRunOutput = (lines, _) => printed.AddRange(lines.Select(line => line.Text));
        Break(owner, HeroSide(owner));
        CollectionAssert.AreEqual(new[] { $"line {SessionScriptPoint.WieldOff}", $"line {SessionScriptPoint.RemoveItem}", $"line {SessionScriptPoint.InsertItem}" }, printed);
    }

    [TestMethod]
    public void TheHerosDroppedBrokenItemsLinesReachTheHost()
    {
        var log = new List<string>();
        using var first = CreateWith(HalfElf() with { Background = SessionBackgrounds.Technophobia });
        int[] points = [SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem];
        var wearing = new Host(log);
        Assert.AreEqual(GameSessionDisposition.Changed, first.Equip(first.Version, "kit:2", EquipmentSlot.Armor, Wearable(2, Mail, points), Drawn, Accept, wearing).Disposition);
        // The technophobe cannot wear a technological item, so the worn record is made one in the save.
        using var owner = Restore(Decode(GameSessionSnapshotCodec.Encode(first.Capture()).Replace("\"complexity\":0,\"noDrop\"", "\"complexity\":-10,\"noDrop\"", StringComparison.Ordinal)));
        owner.AttachHeldItemBust((_, _) => { });
        var host = new Host(log) { Prints = true, Numbered = true };
        owner.HeroWearerScripts = () => host;
        owner.StandingItemTriggers = () => host;
        var printed = new List<string>();
        owner.ItemRunOutput = (lines, _) => printed.AddRange(lines.Select(line => line.Text));
        Break(owner, HeroSide(owner));
        Assert.AreEqual("kit:2", owner.QueryPlacedItems().Single().Entity);
        CollectionAssert.AreEqual(new[] { $"line {SessionScriptPoint.WieldOff}", $"line {SessionScriptPoint.RemoveItem}" }, printed);
    }

    private static SessionCritterCombat GolemCombat() => SessionCritterCombat.From(Golem, AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0)).Combat!;

    private static GameSessionOwner Npc(List<string> log, int weight, out Host host, out SessionWearSide side, bool noDrop = false)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        var facts = InventoryStateTests.Facts(SessionItemType.Armor, 2900, (int)EquipmentSlot.Armor, 0, null, Points) with { Weight = weight, NoDrop = noDrop };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new(Golem, SessionHolderKind.Npc, false, false, [], [Vest])], [new SessionSeedItem(Vest, facts, null)])).Failure);
        host = new Host(log);
        var context = new SessionNpcWieldScripts(host, GolemCombat().Target, AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0).Critter!.BaseStats.ToArray());
        var held = host;
        owner.NpcWearerScripts = npc => npc == Golem ? context : null;
        owner.StandingItemTriggers = () => held;
        owner.AttachHeldItemBust((_, _) => log.Add("bust"));
        side = new() { Life = GolemCombat().Target, Worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Armor] = new(Vest, Thin) } };
        return owner;
    }

    private static SessionItemFacts Listed(GameSessionOwner owner) => owner.QueryMapInventory(Exterior)!.Holders.Single(h => h.Entity == Golem).Items.Single(i => i.Entity == Vest).Facts;

    [TestMethod]
    public void AnNpcsBrokenWornItemGoesToItsPackWithTheUnwieldsPointsAndSpells()
    {
        var log = new List<string>();
        using var owner = Npc(log, weight: 0, out _, out var side);
        Break(owner, side);
        CollectionAssert.AreEqual(new[]
        {
            $"unwear {Vest} {Golem} True", $"point {SessionScriptPoint.WieldOff}", $"point {SessionScriptPoint.RemoveItem}", $"point {SessionScriptPoint.InsertItem}", "bust",
        }, log);
        Assert.IsFalse(Listed(owner).Worn);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(0, restored.QueryNpcWorn(Golem)!.Worn.Count);
    }

    /// <summary>ARC-COMBAT-5590: the pack's weight test reads the strength of a levelled follower's saved sheet: 5000 is above the recruit's 1000 and below the bought 7000.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALevelledFollowersPackTakesWhatItsBoughtStrengthCarries(bool levelled)
    {
        using var owner = Npc([], weight: 5000, out _, out var side);
        owner.AttachHolderCells(holder => holder == Golem ? new CellCoord(101, 200) : null);
        if (levelled)
        {
            var sheet = new AdvancementSheet(CharacterRace.Human, false, [14, 8, 8, 8, 8, 8, 8, 8], 0, 0, 9, 0, [.. new int[12]], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 5000, 0, 0);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.SetAutoLevelScheme(owner.Version, SessionSchemeTarget.ForNpc(new(Golem, sheet, 0)), 5).Disposition);
        }
        Break(owner, side);
        Assert.AreEqual(levelled, owner.QueryDroppedItem(Vest) is null);
    }

    [TestMethod]
    public void ARefusedUnwieldDropsAnNpcsBrokenItemOnItsTile()
    {
        // A load above the NPC's carry weight refuses the unwield (BTO2).
        var log = new List<string>();
        using var owner = Npc(log, weight: 30_000, out _, out var side);
        var cell = new CellCoord(101, 200);
        owner.AttachHolderCells(holder => holder == Golem ? cell : null);
        Break(owner, side);
        Assert.AreEqual(cell, owner.QueryDroppedItem(Vest)?.Cell);
        // ARC-SCRIPT-4286 (BTO4): the unwear executor comes before points 25 and 28 in the drop too.
        CollectionAssert.AreEqual(new[] { $"unwear {Vest} {Golem} True", $"point {SessionScriptPoint.WieldOff}", $"point {SessionScriptPoint.RemoveItem}", $"removal spells {Vest}", "bust" }, log);
        Assert.AreEqual(Arcanum.Simulation.Ai.DangerFlags.LookForArmor, owner.QueryDanger(Golem).Flags & Arcanum.Simulation.Ai.DangerFlags.LookForArmor);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        var facts = InventoryStateTests.Facts(SessionItemType.Armor, 2900, (int)EquipmentSlot.Armor, 0, null, Points) with { Weight = 30_000 };
        Assert.AreEqual(GameSessionDisposition.Changed, restored.AttachMapInventory(Exterior, new([new(Golem, SessionHolderKind.Npc, false, false, [], [Vest])], [new SessionSeedItem(Vest, facts, null)])).Disposition);
        Assert.AreEqual(cell, restored.QueryDroppedItem(Vest)?.Cell);
    }

    [TestMethod]
    public void ACriticalDropAfterTheBreakFindsTheNpcsSlotEmpty()
    {
        var log = new List<string>();
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        using var _ = owner;
        var facts = InventoryStateTests.Facts(SessionItemType.Weapon, 2901, (int)EquipmentSlot.Weapon, 0, null, Points);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new(Golem, SessionHolderKind.Npc, false, false, [], [Vest])], [new SessionSeedItem(Vest, facts, null)])).Failure);
        var host = new Host(log);
        var context = new SessionNpcWieldScripts(host, GolemCombat().Target, AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0).Critter!.BaseStats.ToArray());
        owner.NpcWearerScripts = _ => context;
        var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(Vest, Thin) };
        var wear = new AttackWear(DamageRecipient.Target, true, EquipmentSlot.Armor, 0, 10, false, false, AttackerWearKind.None, 0, false);
        var applied = owner.ApplyAttackWear(owner.Version, new SessionAttackWear
        {
            Resolution = new AttackResolution(AttackRefusal.None, AttackOutcome.Hit, AttackMissCause.None, HitLocation.Torso, false, false, null, null, null, FateUse.None, false, null, []) { Wear = wear },
            Attacker = new() { Life = SessionLifeTarget.Hero },
            Target = new() { Life = GolemCombat().Target, Worn = worn },
        });
        Assert.AreEqual(ItemBreakStep.Broken, applied.Steps.Single().Item!.Value.Break);
        log.Clear();
        var steps = owner.SpellWeaponDrop(GolemCombat().Target, worn, new CellCoord(101, 200), null, out var failure);
        Assert.AreEqual((GameSessionFailure.None, SessionCriticalStepOutcome.NoItem), (failure, steps.Single().Outcome));
        Assert.AreEqual(0, log.Count, "no point runs again");
        Assert.IsNull(owner.QueryDroppedItem(Vest));
    }

    [TestMethod]
    public void AnNpcsNoDropItemStaysWorn()
    {
        // The unwield and the drop both refuse it (BTO3).
        var log = new List<string>();
        using var owner = Npc(log, weight: 0, out var host, out var side, noDrop: true);
        owner.AttachHolderCells(_ => new CellCoord(101, 200));
        Break(owner, side);
        CollectionAssert.AreEqual(new[] { "bust" }, log);
        Assert.IsTrue(Listed(owner).Worn);
        Assert.IsNull(owner.QueryDroppedItem(Vest));
    }

    [TestMethod]
    public void WithoutTheNpcsContextNothingMovesAndBustStillRuns()
    {
        var log = new List<string>();
        using var owner = Npc(log, weight: 0, out _, out var side);
        owner.NpcWearerScripts = null;
        Break(owner, side);
        CollectionAssert.AreEqual(new[] { "bust" }, log);
        Assert.IsTrue(Listed(owner).Worn);
    }
}
