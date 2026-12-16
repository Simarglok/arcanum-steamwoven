using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-3786 (ledger TZ34): the item script host plans the add and remove blessing and curse actions (25 to 28) and answers obj has blessing and obj has curse (8, 9) on the hero's lists, in the move. The synthetic
/// scripts, item and effects are invented; the real-data checks below wield and take off the installed item 8075 (wield-on 30010, wield-off 30011) and put items into the installed altars (transfer scripts 2140 to 2150).
/// </summary>
[TestClass]
public sealed class AreaItemScriptBlessingTests
{
    private const int On = 600, Off = 601, Called = 602, ItemType = 14, Blessing = 54, Curse = 55, BlessingEffect = 168, CurseEffect = 169;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity => "oid:" + Key(0).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);

    private static AreaObjectRecord Row() => new(Key(0), 0, ItemType, 15199, "p", "p", "r", "s", AreaScope.Core, null, 10, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            new AreaFieldValue(30, AreaPresence.Array, AreaValueOrigin.Instance, null, [], null),
            new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(SessionScriptPoint.WieldOn, [0, 0, On]), new AreaSparseElement(SessionScriptPoint.WieldOff, [0, 0, Off])], null),
            Field(36, 0), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, 0), Field(60, 0), Field(61, 0),
        ], true, true, true);

    private static SessionItemFacts Facts() => new(new(SessionItemType.Armor, 15199, 6000, 6001), 1, 0, 0, null, [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff]);

    private static (int Type, (byte Kind, int Value)[] Operands) Do(int type, params (byte, int)[] operands) => (type, operands);
    private static readonly (byte, int) Triggerer = (0, 0);
    private static (byte, int) N(int value) => (3, value);
    private static (int Type, (byte Kind, int Value)[] Operands) Return => Do(ScrCatalogue.Action.ReturnRunDefault);
    private static (int, (byte, int)[]) Always => Do(ScrCatalogue.Condition.True);

    private static byte[] Script(params ((int Type, (byte Kind, int Value)[] Operands) If, (int Type, (byte Kind, int Value)[] Operands) Then, (int Type, (byte Kind, int Value)[] Operands) Else)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].If), (44, lines[line].Then), (88, lines[line].Else) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static readonly (int, (byte, int)[]) Nothing = (ScrCatalogue.Action.DoNothing, []);

    private static byte[] AddsBlessing() => Script((Always, Do(ScrCatalogue.Action.AddBlessing, N(Blessing), Triggerer), Nothing), (Always, Return, Return));

    // Line 0: the triggerer holds the blessing: call the script that removes it, else add the curse. Line 1: has the curse: remove it.
    private static byte[] TakesOff() => Script(
        (Do(ScrCatalogue.Condition.HasBlessing, Triggerer, N(Blessing)), Do(ScrCatalogue.Action.CallScript, N(Called), N(0)), Do(ScrCatalogue.Action.AddCurse, N(Curse), Triggerer)),
        (Always, Return, Return));

    private static byte[] Removes() => Script((Always, Do(ScrCatalogue.Action.RemoveBlessing, N(Blessing), Triggerer), Nothing),
        (Do(ScrCatalogue.Condition.HasBlessing, Triggerer, N(Blessing)), Do(ScrCatalogue.Action.AddCurse, N(Curse), Triggerer), Nothing), (Always, Return, Return));

    private static EffectRule Rule(int number) => new(number, true, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 1)]);

    private static SessionEffectDefinition Definition(SessionBlessingKind kind, int number) => SessionEffectDefinition.FromRule(Rule(kind == SessionBlessingKind.Blessing ? BlessingEffect : CurseEffect));

    private static void WithContent(byte[] on, byte[] off, Action<ScriptContent> test, byte[]? called = null)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3786-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            Write($"scr/{On:D5}on.scr", on);
            Write($"scr/{Off:D5}off.scr", off);
            Write($"scr/{Called:D5}called.scr", called ?? Removes());
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaInventoryMap Map() => new(1, new([], [new SessionSeedItem(Entity, Facts(), new CellCoord(10, 20))]), new Dictionary<string, AreaObjectRecord> { [Entity] = Row() });

    private static (GameSessionOwner Session, AreaInventoryHost Inventory) Start(ScriptContent content, bool rules)
    {
        var session = ConversationSessionFixture.CreateWithHero();
        var inventory = new AreaInventoryHost([Map()], scripts: content);
        if (rules) inventory.BlessingEffects = Definition;
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity).Disposition);
        return (session, inventory);
    }

    private static EquipmentMutationResult Wield(GameSessionOwner session, AreaInventoryHost inventory) => session.Equip(session.Version, Entity, EquipmentSlot.Ring1,
        new SessionWearableItem(Facts().Kind, [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff], false, new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } }),
        (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));

    private static int[] Held(GameSessionOwner session, SessionBlessingKind kind) => session.QueryHeroBlessings(kind)!.Select(b => b.Number).ToArray();
    private static SessionEffect[] Effects(GameSessionOwner session) => session.QueryHeroEffects()!.Effects.ToArray();

    // ARC-SCRIPT-4611: with no shown map the wield-on's effect applies at its line, so the next line reads the raised strength (the planned run refused a stat read after an effect change of the same run).
    [TestMethod]
    public void With_no_shown_map_a_later_line_reads_the_effect_an_earlier_line_added()
    {
        var reads = Script(
            (Always, Do(ScrCatalogue.Action.GetStat, N(0), Triggerer, (2, 1)), Nothing),
            (Always, Do(ScrCatalogue.Action.AddEffect, Triggerer, N(BlessingEffect), N(5)), Nothing),
            (Always, Do(ScrCatalogue.Action.GetStat, N(0), Triggerer, (2, 0)), Nothing),
            (Do(ScrCatalogue.Condition.Equal, (2, 0), (2, 1)), Do(ScrCatalogue.Action.SetGlobalFlag, N(4)), Do(ScrCatalogue.Action.SetGlobalFlag, N(3))),
            (Always, Return, Return));
        WithContent(reads, TakesOff(), content =>
        {
            var (session, inventory) = Start(content, rules: true);
            using var _ = session;
            inventory.EffectRules = Rule;
            var worn = Wield(session, inventory);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure));
            bool Flag(int index) => session.Flags.Read(new(new(Guid.NewGuid()), session.Flags.Version, new(index))).Value == true;
            Assert.AreEqual((true, false), (Flag(3), Flag(4)), "the second read saw the added strength");
            CollectionAssert.AreEqual(new[] { new SessionEffect(BlessingEffect, EffectCause.Item) }, Effects(session));
        });
    }

    // ARC-SCRIPT-4611: a removal left collected (here after an eye candy) is planned over the list as the lines applied before it left it, not as it was before the move.
    [TestMethod]
    public void With_no_shown_map_a_collected_effect_removal_is_planned_over_the_list_the_applied_lines_left()
    {
        const int First = 60, Second = 61;
        var removes = Script(
            (Always, Do(ScrCatalogue.Action.RemoveEffect, Triggerer, N(First)), Nothing),
            (Always, Do(ScrCatalogue.Action.PlayScriptEyeCandy, N(30), Triggerer), Nothing),
            (Always, Do(ScrCatalogue.Action.RemoveEffect, Triggerer, N(Second)), Nothing),
            (Always, Return, Return));
        WithContent(removes, TakesOff(), content =>
        {
            var (session, inventory) = Start(content, rules: true);
            using var _ = session;
            foreach (var number in new[] { First, Second })
                Assert.AreEqual(GameSessionDisposition.Changed, session.AddHeroEffect(session.Version, SessionEffectDefinition.FromRule(Rule(number)), EffectCause.Item).Disposition);
            var worn = Wield(session, inventory);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure));
            Assert.AreEqual(0, Effects(session).Length);
        });
    }

    [TestMethod]
    public void A_wield_adds_the_blessing_and_the_take_off_removes_it_through_a_called_script()
    {
        WithContent(AddsBlessing(), TakesOff(), content =>
        {
            var (session, inventory) = Start(content, rules: true);
            using var _ = session;
            for (var round = 0; round < 2; round++)
            {
                var worn = Wield(session, inventory);
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure));
                CollectionAssert.AreEqual(new[] { Blessing }, Held(session, SessionBlessingKind.Blessing));
                CollectionAssert.AreEqual(new[] { new SessionEffect(BlessingEffect, EffectCause.Bless) }, Effects(session));
                // ARC-UI-3873: the item run's add leaves a receipt for the message window, a removal none.
                CollectionAssert.AreEqual(new SessionBlessingReceipt[] { new(SessionBlessingKind.Blessing, Blessing) }, session.TakeBlessingReceipts().ToArray());
                var off = session.Unequip(session.Version, EquipmentSlot.Ring1, inventory.InsertCheck, inventory.ItemScripts(session));
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (off.Disposition, off.Failure));
                // The called script removed the blessing and, reading it gone, added no curse.
                Assert.AreEqual(0, Held(session, SessionBlessingKind.Blessing).Length + Held(session, SessionBlessingKind.Curse).Length);
                Assert.AreEqual(0, Effects(session).Length);
                Assert.AreEqual(0, session.TakeBlessingReceipts().Count);
            }
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            Assert.AreEqual(0, loaded.QueryHeroBlessings(SessionBlessingKind.Blessing)!.Count);
        });
    }

    // ARC-SCRIPT-4637: over a shown map the removal applies at its line in the called script, after the caller has already asked about the list; the later lines, in the callee and back in the caller,
    // read it gone. No installed script asks after a removal.
    [TestMethod]
    [DataRow(SessionBlessingKind.Blessing)]
    [DataRow(SessionBlessingKind.Curse)]
    public void With_a_shown_map_a_line_after_a_removal_reads_the_new_list(SessionBlessingKind kind)
    {
        var (has, remove, number) = kind == SessionBlessingKind.Blessing
            ? (ScrCatalogue.Condition.HasBlessing, ScrCatalogue.Action.RemoveBlessing, Blessing)
            : (ScrCatalogue.Condition.HasCurse, ScrCatalogue.Action.RemoveCurse, Curse);
        (int, (byte, int)[]) Flag(int index) => Do(ScrCatalogue.Action.SetGlobalFlag, N(index));
        var asks = Script((Do(has, Triggerer, N(number)), Do(ScrCatalogue.Action.CallScript, N(Called), N(0)), Flag(1)),
            (Do(has, Triggerer, N(number)), Flag(2), Flag(3)), (Always, Return, Return));
        var removes = Script((Always, Do(remove, N(number), Triggerer), Nothing), (Do(has, Triggerer, N(number)), Flag(4), Flag(5)), (Always, Return, Return));
        WithContent(Script((Always, Return, Return)), asks, content =>
        {
            var (session, inventory) = Start(content, rules: true);
            using var _ = session;
            var shown = new AreaUseScriptHost(session, 1, [Row()], [Map()], content, new AreaScriptWorld(() => new CellCoord(10, 20), _ => false, _ => null, () => null));
            var used = 0;
            inventory.ShownScripts = () => { used++; return shown; };
            Assert.AreEqual(GameSessionDisposition.Changed, session.AddHeroBlessing(session.Version, kind, number, Definition(kind, number)).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, Wield(session, inventory).Disposition);
            used = 0;
            var off = session.Unequip(session.Version, EquipmentSlot.Ring1, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (off.Disposition, off.Failure));
            Assert.IsTrue(used > 0, "the take-off ran over the shown map");
            bool Set(int index) => session.Flags.Read(new(new(Guid.NewGuid()), session.Flags.Version, new(index))).Value == true;
            CollectionAssert.AreEqual(new[] { false, false, true, false, true }, Enumerable.Range(1, 5).Select(Set).ToArray(), "asked as held, then gone in the callee and in the caller");
            Assert.AreEqual(0, Held(session, kind).Length + Effects(session).Length);
        }, removes);
    }

    [TestMethod]
    public void A_take_off_without_the_blessing_adds_the_curse_and_it_is_saved()
    {
        var lifts = Script((Do(ScrCatalogue.Condition.HasCurse, Triggerer, N(Curse)), Do(ScrCatalogue.Action.RemoveCurse, N(Curse), Triggerer), Nothing), (Always, Return, Return));
        WithContent(lifts, TakesOff(), content =>
        {
            var (session, inventory) = Start(content, rules: true);
            using var _ = session;
            for (var round = 0; round < 2; round++)
            {
                Assert.AreEqual(GameSessionDisposition.Changed, Wield(session, inventory).Disposition);
                // The wield-on lifted the curse the take-off before it left.
                Assert.AreEqual(0, Held(session, SessionBlessingKind.Curse).Length + Effects(session).Length);
                Assert.AreEqual(GameSessionDisposition.Changed, session.Unequip(session.Version, EquipmentSlot.Ring1, inventory.InsertCheck, inventory.ItemScripts(session)).Disposition);
                CollectionAssert.AreEqual(new[] { Curse }, Held(session, SessionBlessingKind.Curse));
                CollectionAssert.AreEqual(new[] { new SessionEffect(CurseEffect, EffectCause.Curse) }, Effects(session));
                CollectionAssert.AreEqual(new SessionBlessingReceipt[] { new(SessionBlessingKind.Curse, Curse) }, session.TakeBlessingReceipts().ToArray());
            }
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            CollectionAssert.AreEqual(new[] { Curse }, loaded.QueryHeroBlessings(SessionBlessingKind.Curse)!.Select(b => b.Number).ToArray());
            CollectionAssert.AreEqual(Effects(session), loaded.QueryHeroEffects()!.Effects.ToArray());
        });
    }

    [TestMethod]
    public void A_host_without_a_blessing_rule_refuses_the_run_and_applies_no_blessing()
    {
        WithContent(AddsBlessing(), TakesOff(), content =>
        {
            var (session, inventory) = Start(content, rules: false);
            using var _ = session;
            var worn = Wield(session, inventory);
            // ARC-SCRIPT-4611 (IAD4): the item is worn before its script runs, so the refused run keeps the move and names the failure; no blessing applies.
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (worn.Disposition, worn.Failure));
            Assert.AreEqual(0, Held(session, SessionBlessingKind.Blessing).Length + Effects(session).Length);
            Assert.AreEqual(0, session.TakeBlessingReceipts().Count, "a refused run leaves no message");
        });
    }

    [TestMethod]
    public void With_no_shown_map_a_run_with_a_blessing_and_an_effect_action_applies_both_at_their_lines()
    {
        var both = Script((Always, Do(ScrCatalogue.Action.AddBlessing, N(Blessing), Triggerer), Nothing),
            (Always, Do(ScrCatalogue.Action.AddEffect, Triggerer, N(BlessingEffect), N(5)), Nothing), (Always, Return, Return));
        WithContent(both, TakesOff(), content =>
        {
            var (session, inventory) = Start(content, rules: true);
            using var _ = session;
            inventory.EffectRules = Rule;
            // ARC-SCRIPT-4611: each action applies at its line, as with a shown map (the planned run refused the pair).
            Assert.AreEqual(GameSessionFailure.None, Wield(session, inventory).Failure);
            CollectionAssert.AreEqual(new[] { Blessing }, Held(session, SessionBlessingKind.Blessing));
            Assert.AreEqual(2, Effects(session).Length);
        });
    }

    private static Func<SessionBlessingKind, int, SessionEffectDefinition?> InstalledRules(string root, out Func<int, EffectRule?> effects)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root, "Arcanum").Plan!).Stack!;
        var texts = LogbookTexts.Load(stack).Texts!;
        var game = AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail) ?? throw new InvalidOperationException(detail);
        var module = AreaStartingHero.Table(stack, AreaStartingHero.ModuleEffectsPath, ContentLoadPhase.ModuleLoaded, false, out detail);
        Func<int, EffectRule?> rules = number => EffectRules.ReadLoaded(game, module, number);
        effects = rules;
        // The viewer's rule of a blessing or curse number (TerrainViewerAreaLogbook.BlessingEffectOf).
        return (kind, number) => Arcanum.Data.Characters.BlessingRules.EffectOf((kind == SessionBlessingKind.Blessing ? texts.Blessings : texts.Curses)!, number).Effect is { } effect
            ? rules(effect) is { } rule ? SessionEffectDefinition.FromRule(rule) : new SessionEffectDefinition(effect, []) : null;
    }

    private static TerrainLoadResult LoadAt(string root, string map, long x, long y) => AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
        "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
        "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map, "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_item_of_wield_off_30011_is_wielded_and_taken_off()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in blessing-item check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var blessings = InstalledRules(root, out var effects);
        var found = 0;
        foreach (var (x, y) in new[] { (62023L, 65682L), (62023L, 65683L) })
        {
            var result = LoadAt(root, "arcanum1-024-fixed", x, y);
            var snapshot = result.Area!.Snapshot;
            var row = snapshot.Objects.Single(o => o.WorldX == x && o.WorldY == y && AreaUseScriptHost.LoadedSlot(o, SessionScriptPoint.WieldOff)?.Script == 30011);
            Assert.AreEqual(30010, AreaUseScriptHost.LoadedSlot(row, SessionScriptPoint.WieldOn)?.Script);
            var entity = AreaUseScriptHost.EntityId(row);
            var fields = CombatFieldReader.Read(row).Fields!;
            var points = row.EffectiveFields.Single(f => f.Slot == 31).Elements.Where(e => e.Words.Count == 3 && e.Words[2] > 0).Select(e => (int)e.Key).ToArray();
            var facts = new SessionItemFacts(new((SessionItemType)row.Type, row.PrototypeNumber, fields.Object.Name, fields.Object.Description), fields.Item!.Weight, fields.Item.MagickTechComplexity, 0, null, points);
            var map = new AreaInventoryMap(snapshot.RuntimeMap, new([], [new SessionSeedItem(entity, facts, new CellCoord(10, 20))]), new Dictionary<string, AreaObjectRecord> { [entity] = row });
            using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
            var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = effects, BlessingEffects = blessings };
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, entity).Disposition);
            var wearable = inventory.Wearable(session, entity, null)! with { HasItemSpells = false };
            var slot = AreaInventoryHost.WearSlots(wearable).First();
            for (var round = 0; round < 2; round++)
            {
                var worn = session.Equip(session.Version, entity, slot, wearable, (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure), $"wield {worn.Refusal}");
                CollectionAssert.AreEqual(new[] { 54 }, Held(session, SessionBlessingKind.Blessing));
                Assert.AreEqual(1, Effects(session).Count(e => e.Cause == EffectCause.Bless));
                var off = session.Unequip(session.Version, slot, inventory.InsertCheck, inventory.ItemScripts(session));
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (off.Disposition, off.Failure), "take off");
                Assert.AreEqual(0, Held(session, SessionBlessingKind.Blessing).Length);
                Assert.AreEqual(0, Effects(session).Length);
            }
            found++;
        }
        Assert.AreEqual(2, found);
    }

    // The eleven placed altars: map, location, transfer script, and the blessing the offering of the item its script names gives (0: the script's own lines turn it down, as for any other item).
    // Script 2146 asks the offered armour's coverage instead (get armor coverage, ARC-SCRIPT-3528): it takes a ring (coverage 5) for blessing 61 and turns other armour down.
    private const int RingAltar = 2146, RingBlessing = 61, InventoryArtSlot = 42;
    private static readonly (string Map, long X, long Y, int Script, int Blessing)[] Altars =
    [
        ("arcanum1-024-fixed", 104174, 35979, 2140, 55), ("arcanum1-024-fixed", 75470, 20076, 2141, 56), ("wheel clan", 574, 169, 2142, 57), ("arcanum1-024-fixed", 76114, 48117, 2143, 58),
        ("arcanum1-024-fixed", 55763, 76125, 2144, 0), ("arcanum1-024-fixed", 77795, 72800, 2145, 60), ("arcanum1-024-fixed", 104101, 104610, 2146, 0), ("arcanum1-024-fixed", 56484, 26978, 2147, 62),
        ("arcanum1-024-fixed", 40582, 76948, 2148, 63), ("temple of the derian ka", 377, 326, 2149, 0), ("arcanum1-024-fixed", 95837, 92252, 2150, 0),
    ];

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Items_are_offered_to_the_installed_altars()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in altar check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var blessings = InstalledRules(root, out var effects);
        // One installed armour row (the item 8075 above) stands for the offered item, renamed to the name number the script asks about.
        var source = LoadAt(root, "arcanum1-024-fixed", 62023, 65682).Area!.Snapshot.Objects.Single(o => o.WorldX == 62023 && o.WorldY == 65682 && AreaUseScriptHost.LoadedSlot(o, SessionScriptPoint.WieldOff)?.Script == 30011);
        // The session refuses one run with both a blessing or curse action and an effect action (their order is not known): none of the installed scripts of this slice has an add or remove effect action.
        foreach (var number in Altars.Select(altar => altar.Script).Concat([2190, 30010, 30011]))
        {
            var lines = content.Script(number).Program!;
            Assert.IsFalse(Enumerable.Range(0, lines.Count).SelectMany(n => new[] { lines.Lines[n].OnTrue.Type, lines.Lines[n].OnFalse.Type })
                .Any(type => type is ScrCatalogue.Action.AddEffect or ScrCatalogue.Action.RemoveEffect), $"script {number}");
        }
        var blessed = new List<int>();
        var ringsTaken = 0;
        foreach (var altar in Altars)
        {
            var result = LoadAt(root, altar.Map, altar.X, altar.Y);
            var snapshot = result.Area!.Snapshot;
            var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
            var row = snapshot.Objects.Single(o => o.WorldX == altar.X && o.WorldY == altar.Y && AreaUseScriptHost.LoadedSlot(o, SessionScriptPoint.Transfer)?.Script == altar.Script);
            // The temple window has no inventory view yet (#3761, GroundItemParented): its altar's holder is made from the row here.
            if (altar.Map == "temple of the derian ka") Assert.IsNull(build.Map, "#3761 is done: take the holder from the view");
            var holder = build.Map is null ? new SessionSeedHolder(AreaUseScriptHost.EntityId(row), SessionHolderKind.Container, false, false, [SessionScriptPoint.Transfer], [])
                : build.Map.Seed.Holders.Single(h => h.Entity == AreaUseScriptHost.EntityId(row));
            Assert.AreEqual(SessionHolderKind.Container, holder.Kind);
            CollectionAssert.Contains(holder.ScriptPoints.ToArray(), SessionScriptPoint.Transfer);
            var program = content.Script(altar.Script).Program!;
            // The name numbers the script asks the offered item about, and a name none of them is.
            var names = Enumerable.Range(0, program.Count).Select(n => program.Lines[n].Condition).Where(c => c.Type == ScrCatalogue.Condition.IsNamed).Select(c => c.Value(1)).Distinct().Order().Append(999999).ToArray();
            // The ring altar is offered the same row twice per name: with its own inventory art and as a ring.
            foreach (var (name, ring) in names.SelectMany(name => altar.Script == RingAltar ? new[] { (name, false), (name, true) } : [(name, false)]))
            {
                var fields = CombatFieldReader.Read(source).Fields!;
                // An empty script array (field 31), so the offered row reads whole (get armor coverage of script 2146 reads it).
                var offered = source with { EffectiveFields = [.. source.EffectiveFields.Where(f => f.Slot is not (21 or 31)), new AreaFieldValue(21, AreaPresence.Value, AreaValueOrigin.Instance, name, [], null), new AreaFieldValue(31, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null)] };
                if (ring) offered = offered with { EffectiveFields = [.. offered.EffectiveFields.Select(f => f.Slot == InventoryArtSlot ? f with { Number = (6L << 28) | (5L << 14) } : f)] };
                var entity = AreaUseScriptHost.EntityId(offered);
                var facts = new SessionItemFacts(new((SessionItemType)offered.Type, offered.PrototypeNumber, name, fields.Object.Description), 1, 0, 0, null, []);
                var map = new AreaInventoryMap(snapshot.RuntimeMap, new([holder with { Items = [] }], [new SessionSeedItem(entity, facts, new CellCoord(10, 20))]),
                    new Dictionary<string, AreaObjectRecord> { [entity] = offered, [holder.Entity] = row });
                using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
                var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = effects, BlessingEffects = blessings };
                Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
                var shown = new AreaUseScriptHost(session, map.RuntimeMap, [row, offered], [map], content, new AreaScriptWorld(() => new CellCoord((int)altar.X, (int)altar.Y), _ => false, _ => null, () => null));
                inventory.ShownScripts = () => shown;
                Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, entity).Disposition);
                var given = session.GiveItemToContainer(session.Version, holder.Entity, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session));
                var at = $"altar {altar.Script}, item name {name}: {given.Failure}";
                var granted = Held(session, SessionBlessingKind.Blessing);
                if (given.Disposition == GameSessionDisposition.Changed)
                {
                    shown.ApplyItemScriptHandUps();
                    if (altar.Script == RingAltar)
                    {
                        Assert.IsTrue(ring, at);
                        CollectionAssert.AreEqual(new[] { RingBlessing }, Held(session, SessionBlessingKind.Blessing), at);
                        ringsTaken++;
                        continue;
                    }
                    CollectionAssert.AreEqual(new[] { altar.Blessing }, granted, at);
                    Assert.AreEqual(1, Effects(session).Count(effect => effect.Cause == EffectCause.Bless), at);
                    blessed.Add(altar.Script);
                }
                else
                {
                    Assert.IsFalse(ring, at);
                    Assert.AreEqual((GameSessionDisposition.NoChange, GameSessionFailure.None, (int?)SessionScriptPoint.Transfer), (given.Disposition, given.Failure, given.DeclinedBy), at);
                    Assert.AreEqual(0, granted.Length + Held(session, SessionBlessingKind.Curse).Length, at);
                }
            }
        }
        CollectionAssert.AreEqual(Altars.Where(altar => altar.Blessing != 0).Select(altar => altar.Script).ToArray(), blessed);
        Assert.IsTrue(ringsTaken > 0, "the ring altar takes a ring");
    }
}
