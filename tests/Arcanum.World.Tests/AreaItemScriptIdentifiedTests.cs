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
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3748 (ledger WE5, WE7): the item script host answers the identified test (condition 47) of a wield's own item from its loaded row, so a wield whose script asks it applies for an identified and an
/// unidentified item. The synthetic script, item and effects are invented; the real-data check below wields the installed items whose wield-on scripts ask it.
/// </summary>
[TestClass]
public sealed class AreaItemScriptIdentifiedTests
{
    private const int ItemFlagsRowSlot = 36, Asking = 520, IdentifiedEffect = 168, UnidentifiedEffect = 169, ItemType = 14;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity => "oid:" + Key(0).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);

    // A generic item row (type 14; the session facts below call it armour, worn as a ring) with the wield-on script on point 24; item flags in slot 36, magick/tech complexity in slot 45.
    private static AreaObjectRecord Row(int type, uint itemFlags, int complexity) => new(Key(0), 0, type, 15199, "p", "p", "r", "s", AreaScope.Core, null, 10, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            new AreaFieldValue(30, AreaPresence.Array, AreaValueOrigin.Instance, null, [], null),
            new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(SessionScriptPoint.WieldOn, [0, 0, Asking])], null),
            Field(36, itemFlags), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, complexity),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, 0), Field(60, 0), Field(61, 0),
        ], true, true, true);

    private static SessionItemFacts Facts() => new(new(SessionItemType.Armor, 15199, 6000, 6001), 1, 0, 0, null, [SessionScriptPoint.WieldOn]);

    private static AreaInventoryMap Map(AreaObjectRecord row) =>
        new(1, new([], [new SessionSeedItem(Entity, Facts(), new CellCoord(10, 20))]), new Dictionary<string, AreaObjectRecord> { [Entity] = row });

    // Line 0: if the attachee is identified add effect 168 to the triggerer and return; else line 1 adds effect 169.
    private static byte[] Script()
    {
        (int Type, (byte Kind, int Value)[] Operands) Do(int type, params (byte, int)[] operands) => (type, operands);
        var lines = new[]
        {
            (Do(ScrCatalogue.Condition.Identified, (1, 0)), Do(ScrCatalogue.Action.Goto, (3, 2)), Do(ScrCatalogue.Action.AddEffect, (0, 0), (3, UnidentifiedEffect), (3, 5))),
            (Do(ScrCatalogue.Condition.True), Do(ScrCatalogue.Action.ReturnRunDefault), Do(ScrCatalogue.Action.ReturnRunDefault)),
            (Do(ScrCatalogue.Condition.True), Do(ScrCatalogue.Action.AddEffect, (0, 0), (3, IdentifiedEffect), (3, 5)), Do(ScrCatalogue.Action.ReturnRunDefault)),
            (Do(ScrCatalogue.Condition.True), Do(ScrCatalogue.Action.ReturnRunDefault), Do(ScrCatalogue.Action.ReturnRunDefault)),
        };
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Item1), (44, lines[line].Item2), (88, lines[line].Item3) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static EffectRule? Tables(int number) => number is IdentifiedEffect or UnidentifiedEffect
        ? new(number, true, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 1)]) : null;

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3748-");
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
            Write($"scr/{Asking:D5}asking.scr", Script());
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static EquipmentMutationResult Wield(GameSessionOwner session, AreaInventoryHost inventory)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity).Disposition);
        var ring = new SessionWearableItem(Facts().Kind, [SessionScriptPoint.WieldOn], false,
            new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } });
        return session.Equip(session.Version, Entity, EquipmentSlot.Ring1, ring, (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
    }

    [TestMethod]
    [DataRow(0u, 0, IdentifiedEffect)]
    [DataRow(0u, -20, IdentifiedEffect)]
    [DataRow(0x1u, 40, IdentifiedEffect)]
    [DataRow(0u, 40, UnidentifiedEffect)]
    public void A_wield_whose_script_asks_the_identified_test_applies_by_the_item_s_row(uint itemFlags, int complexity, int effect)
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var inventory = new AreaInventoryHost([Map(Row(ItemType, itemFlags, complexity))], scripts: content) { EffectRules = Tables };
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var worn = Wield(session, inventory);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure));
            CollectionAssert.AreEqual(new[] { effect }, session.QueryHeroEffects()!.Effects.Select(e => e.Number).ToArray());
        });
    }

    // ARC-SCRIPT-3787 (DF5): the host reads the wield-off slot of the item prototype 6050 holding script 30077 as empty under the Steamwoven rules and as the row's own under the Original rules, and tells the
    // session to take that item's effects off; another prototype, another script or another point keeps its slot in both modes. The row is synthetic (invented fields, the installed numbers).
    [TestMethod]
    public void The_fixed_wield_off_slot_reads_empty_in_the_steamwoven_rules_only()
    {
        static AreaObjectRecord With(AreaObjectRecord row, int prototype, int script) => row with
        {
            PrototypeNumber = prototype,
            EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == 31 ? f with { Elements = [new AreaSparseElement(SessionScriptPoint.WieldOn, [0, 0, Asking]), new AreaSparseElement(SessionScriptPoint.WieldOff, [0, 0, script])] } : f)],
        };
        var item = new ScrObjectRef(1, Entity);
        foreach (var (prototype, script, mode, empty) in new[]
        {
            (Arcanum.Data.Fixes.ItemWieldOffFix.Prototype, Arcanum.Data.Fixes.ItemWieldOffFix.WieldOffScript, RuleMode.Steamwoven, true),
            (Arcanum.Data.Fixes.ItemWieldOffFix.Prototype, Arcanum.Data.Fixes.ItemWieldOffFix.WieldOffScript, RuleMode.Original, false),
            (Arcanum.Data.Fixes.ItemWieldOffFix.Prototype + 1, Arcanum.Data.Fixes.ItemWieldOffFix.WieldOffScript, RuleMode.Steamwoven, false),
            (Arcanum.Data.Fixes.ItemWieldOffFix.Prototype, Arcanum.Data.Fixes.ItemWieldOffFix.WieldOffScript + 1, RuleMode.Steamwoven, false),
        })
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            session.SelectRules(mode);
            var host = new AreaItemScriptHost(session, [Map(With(Row(ItemType, 0, 0), prototype, script))], null);
            Assert.AreEqual(empty, host.Slot(item, SessionScriptPoint.WieldOff) is null, $"{prototype} {script} {mode}");
            Assert.AreEqual(empty, host.WieldOffTakesEffectsOff(Entity), $"{prototype} {script} {mode}");
            Assert.AreEqual(Asking, host.Slot(item, SessionScriptPoint.WieldOn)?.Script, "the wield-on slot is never touched");
        }
    }

    [TestMethod]
    public void The_host_answers_the_identified_test_for_the_pc_and_for_a_row_only()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var host = new AreaItemScriptHost(session, [Map(Row(ItemType, 0, 40))], null);
        var item = new ScrObjectRef(1, Entity);
        Assert.AreEqual(false, host.IsIdentified(item));
        Assert.AreEqual(false, host.IsIdentified(host.Player()!.Value), "the PC is no item");
        Assert.IsNull(host.IsIdentified(new ScrObjectRef(1, "made:1")), "an item without a loaded row");
        Assert.IsNull(host.IsIdentified(new ScrObjectRef(2, Entity)), "a map the host does not hold");
        Assert.AreEqual(false, new AreaItemScriptHost(session, [Map(Row(2, 0x1, 0))], null).IsIdentified(item), "a row of no item type");
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_installed_item_whose_wield_on_script_asks_the_identified_test_is_wielded()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in identified-wield check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var placed = new List<(string Map, int Prototype, int Script, long X, long Y)>();
        MesFile effects;
        var discovery = ContentMountPlan.Discover(root);
        using (var stack = ContentStack.Open(discovery.Plan!).Stack!)
        {
            var catalog = WorldCatalog.Open(stack);
            effects = AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail) ?? throw new InvalidOperationException(detail);
            foreach (var map in catalog.Maps)
            {
                var mobiles = catalog.ReadMobiles(map).Objects;
                foreach (var item in mobiles)
                {
                    if (!item.Fields.TryGetValue(31, out var scripts)) continue;
                    var wield = scripts.Elements.FirstOrDefault(e => e.Key == SessionScriptPoint.WieldOn && e.Words.Count == 3 && Asks(content, (int)e.Words[2]));
                    if (wield is null) continue;
                    placed.Add((map.Name, item.PrototypeNumber!.Value, (int)wield.Words[2], item.Location!.Value.X, item.Location.Value.Y));
                }
            }
        }
        Assert.AreEqual(35, placed.Count, string.Join("; ", placed));
        var wields = new List<(int Prototype, int Script, bool Identified, string Outcome)>();
        foreach (var found in placed)
        {
            var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
                "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
                "--game-root", root, "--area-map", found.Map, "--area-map-sector", $"{found.X >> 6},{found.Y >> 6}"]), default);
            Assert.IsNotNull(result.Area, found.Map);
            var snapshot = result.Area!.Snapshot;
            var row = snapshot.Objects.First(o => o.PrototypeNumber == found.Prototype && AreaUseScriptHost.LoadedSlot(o, SessionScriptPoint.WieldOn)?.Script == found.Script);
            var entity = AreaUseScriptHost.EntityId(row);
            var fields = CombatFieldReader.Read(row).Fields!;
            var points = row.EffectiveFields.Single(f => f.Slot == 31).Elements.Where(e => e.Words.Count == 3 && e.Words[2] > 0).Select(e => (int)e.Key).ToArray();
            var facts = new SessionItemFacts(new((SessionItemType)row.Type, found.Prototype, fields.Object.Name, fields.Object.Description), fields.Item!.Weight, fields.Item.MagickTechComplexity,
                0, null, points);
            // The item alone on the ground beside the hero, with its loaded row: unidentified as the data holds it, and a copy whose row carries the identified flag 0x1.
            foreach (var flagged in new[] { false, true })
            {
                var used = flagged ? row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == ItemFlagsRowSlot ? f with { Presence = AreaPresence.Value, Number = (f.Number ?? 0) | 1 } : f)] } : row;
                var map = new AreaInventoryMap(snapshot.RuntimeMap, new([], [new SessionSeedItem(entity, facts, new CellCoord(10, 20))]), new Dictionary<string, AreaObjectRecord> { [entity] = used });
                using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
                // ARC-SCRIPT-3787 (DF5): item 6050's installed wield-off and its effect stay only in the Original rules; the Steamwoven rules are pinned in AreaItemScriptHandUpOrderRealDataTests.
                session.SelectRules(RuleMode.Original);
                var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = number => EffectRules.ReadLoaded(effects, null, number) };
                Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
                Assert.AreEqual(flagged || fields.Item.MagickTechComplexity < 1 || (fields.Item.Flags & 0x1) != 0, inventory.ItemScripts(session)!.IsIdentified(new(snapshot.RuntimeMap, entity)), found.ToString());
                Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, entity).Disposition, found.ToString());
                // The item spells of a wear are the trigger host's, not this script question's: they are left out here.
                var wearable = inventory.Wearable(session, entity, null)! with { HasItemSpells = false };
                var slot = AreaInventoryHost.WearSlots(wearable).First();
                // The wield-off of 6050 may damage the wearer, which only the shown map's use host can check and apply, as the viewer gives it; the damage is a stand-in that records what was asked.
                var damaged = new List<(string Victim, int Amount, int Type)>();
                AreaUseScriptHost? shown = null;
                if (found.Prototype == 6050)
                {
                    shown = new AreaUseScriptHost(session, map.RuntimeMap, [used], [map], content,
                        new AreaScriptWorld(() => null, _ => false, _ => null, () => null, ScriptDamage: (victim, amount, type, _) => { damaged.Add((victim, amount, type)); return "damaged"; }));
                    inventory.ShownScripts = () => shown;
                }
                var worn = session.Equip(session.Version, entity, slot, wearable, (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
                if (found.Prototype == 8096 && worn.Disposition == GameSessionDisposition.Changed)
                    AssertScaledTriples(session.QueryHeroEffects()!.Effects);
                string outcome;
                if (worn.Disposition != GameSessionDisposition.Changed) outcome = $"wield {worn.Failure} {worn.Refusal}";
                else
                {
                    var off = session.Unequip(session.Version, slot, inventory.InsertCheck, inventory.ItemScripts(session));
                    outcome = off.Disposition == GameSessionDisposition.Changed ? "worn and taken off" : $"worn, take off {off.Failure}";
                    if (off.Disposition == GameSessionDisposition.Changed && found.Prototype != 6050) Assert.AreEqual(0, session.QueryHeroEffects()!.Effects.Count, found.ToString());
                    if (off.Disposition == GameSessionDisposition.Changed && shown is not null) TakeOffRepeatedly(session, inventory, shown, damaged, entity, slot, wearable);
                }
                wields.Add((found.Prototype, found.Script, flagged, outcome));
            }
        }
        var other = wields.Where(w => w.Outcome != "worn and taken off").Select(w => $"{w.Prototype} {w.Script} {w.Identified} {w.Outcome}").ToArray();
        CollectionAssert.AreEquivalent(new[]
        {
            // The fixture's half-elf is refused armour of another size by the wear check, before any script.
            "8119 30086 False wield WearRefused WrongSize", "8119 30086 True wield WearRefused WrongSize",
            "8082 30115 False wield WearRefused WrongSize", "8082 30115 True wield WearRefused WrongSize",
            "8108 30147 False wield WearRefused WrongSize", "8108 30147 True wield WearRefused WrongSize",
        }, other, string.Join("; ", other));
        Assert.AreEqual(2, wields.Count(w => w is { Prototype: 6057, Script: 30059, Outcome: "worn and taken off" }), "the installed staff of the issue");
        // ARC-SCRIPT-3760: script 30155 adds an effect with the race cause (line 15), and its wield-off lines remove it by number.
        Assert.AreEqual(2, wields.Count(w => w is { Prototype: 8096, Script: 30155, Outcome: "worn and taken off" }), "the installed item 8096");
    }

    // ARC-SCRIPT-3015 (TZ29, TZ30): the installed item 6050 comes off again and again; its wield-off 30077 asks get magick-tech adjustment (80) without a target, and now and then plays a sound and damages the wearer,
    // which the shown map's use host applies from the hand-up.
    private static void TakeOffRepeatedly(GameSessionOwner session, AreaInventoryHost inventory, AreaUseScriptHost shown, List<(string Victim, int Amount, int Type)> damaged, string entity, EquipmentSlot slot,
        SessionWearableItem wearable)
    {
        shown.ApplyItemScriptHandUps();
        var rounds = 0;
        for (; rounds < 400 && damaged.Count < 3; rounds++)
        {
            var worn = session.Equip(session.Version, entity, slot, wearable, (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure), $"wield, round {rounds}");
            shown.ApplyItemScriptHandUps();
            var off = session.Unequip(session.Version, slot, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (off.Disposition, off.Failure), $"take off, round {rounds}");
            shown.ApplyItemScriptHandUps();
        }
        Assert.AreEqual(3, damaged.Count, $"damage in {rounds} take-offs");
        Assert.IsTrue(damaged.All(d => d.Victim == Arcanum.Simulation.Ai.AiSchedulerRules.Pc && d.Amount is >= 1 and <= 10 && d.Type == 0), string.Join("; ", damaged));
        // The wield-off slot holds a script that removes nothing, and nothing else of the original's take-off removes an effect (TZ30): the wield-on's effect stays and adds up with every wear.
        var effects = session.QueryHeroEffects()!.Effects;
        Assert.AreEqual(2 * (rounds + 1), effects.Count, "two entries of effect 222 for each wear");
        Assert.IsTrue(effects.All(e => e is { Number: 222, Cause: EffectCause.Item }), string.Join("; ", effects.Distinct()));
    }

    // ARC-SCRIPT-3760: the wield-on of 8096 adds its three effects once per scaled step, each with its own cause.
    private static void AssertScaledTriples(IReadOnlyList<SessionEffect> effects)
    {
        var triple = new[] { new SessionEffect(240, EffectCause.Item), new SessionEffect(245, EffectCause.Race), new SessionEffect(237, EffectCause.Item) };
        Assert.IsTrue(effects.Count > 0 && effects.Count % 3 == 0, $"{effects.Count} entries");
        CollectionAssert.AreEqual(Enumerable.Range(0, effects.Count).Select(i => triple[i % 3]).ToArray(), effects.ToArray(), string.Join("; ", effects));
    }

    private static bool Asks(ScriptContent content, int script) => script > 0 && content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program }
        && ScrAdmission.ReachableLines(program, 0).Any(n => program.Lines[n].Condition.Type == ScrCatalogue.Condition.Identified);
}
