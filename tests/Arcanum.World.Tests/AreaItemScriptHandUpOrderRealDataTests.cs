using Arcanum.Data.Fixes;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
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
/// ARC-SCRIPT-4091 (ledger IHR1–IHR3), opt-in (DAT_ROOT): the two installed item runs whose handed-up request a later run follows before the host applied it. Item 6050's wield-off 30077 damages
/// the wearer now and then; item 6054's insert-item script 1239 toggles a scenery of its place. A later run that asks nothing about shared state is made, at a rewield, a swap and a following move.
/// The damage itself is a stand-in that records what the shown map's use host was asked.
/// </summary>
[TestClass]
public sealed class AreaItemScriptHandUpOrderRealDataTests
{
    private sealed record Installed(AreaSnapshot Snapshot, AreaObjectRecord Row, string Entity, SessionItemFacts Facts);

    private static Installed? Find(string root, ScriptContent content, int prototype, int point, int script)
    {
        (string Map, long X, long Y)? at = null;
        using (var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!)
        {
            var catalog = WorldCatalog.Open(stack);
            foreach (var map in catalog.Maps)
            {
                var item = catalog.ReadMobiles(map).Objects.FirstOrDefault(o => o.PrototypeNumber == prototype && o.Fields.TryGetValue(31, out var field)
                    && field.Elements.Any(e => e.Key == point && e.Words.Count == 3 && e.Words[2] == script));
                if (item?.Location is { } location) { at = (map.Name, location.X, location.Y); break; }
            }
        }
        if (at is not { } found) return null;
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", found.Map, "--area-map-sector", $"{found.X >> 6},{found.Y >> 6}"]), default);
        Assert.IsNotNull(result.Area, found.Map);
        var snapshot = result.Area!.Snapshot;
        var row = snapshot.Objects.First(o => o.PrototypeNumber == prototype && AreaUseScriptHost.LoadedSlot(o, point)?.Script == script);
        var fields = CombatFieldReader.Read(row).Fields!;
        var points = row.EffectiveFields.Single(f => f.Slot == 31).Elements.Where(e => e.Words.Count == 3 && e.Words[2] > 0).Select(e => (int)e.Key).ToArray();
        var facts = new SessionItemFacts(new((SessionItemType)row.Type, prototype, fields.Object.Name, fields.Object.Description), fields.Item!.Weight, fields.Item.MagickTechComplexity, 0, null, points);
        return new(snapshot, row, AreaUseScriptHost.EntityId(row), facts);
    }

    private static MesFile Effects(string root)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        return AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail) ?? throw new InvalidOperationException(detail);
    }

    private static AreaObjectRecord Twin(AreaObjectRecord row) => row with { Key = row.Key with { ObjectIdSha256 = new string('e', 64) } };

    private static (GameSessionOwner Session, AreaInventoryHost Inventory, AreaUseScriptHost Shown, List<int> Damaged) World(Installed item, AreaObjectRecord twin, SessionItemFacts twinFacts,
        ScriptContent content, MesFile effects, AreaObjectRecord[] others)
    {
        var snapshot = item.Snapshot;
        var twinEntity = AreaUseScriptHost.EntityId(twin);
        var map = new AreaInventoryMap(snapshot.RuntimeMap, new([], [new SessionSeedItem(item.Entity, item.Facts, new CellCoord(10, 20)), new SessionSeedItem(twinEntity, twinFacts, new CellCoord(10, 20))]),
            new Dictionary<string, AreaObjectRecord> { [item.Entity] = item.Row, [twinEntity] = twin });
        var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = number => EffectRules.ReadLoaded(effects, null, number) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var damaged = new List<int>();
        var shown = new AreaUseScriptHost(session, snapshot.RuntimeMap, [item.Row, twin, .. others], [map], content,
            new AreaScriptWorld(() => null, _ => false, _ => null, () => null, ScriptDamage: (_, amount, _, _) => { damaged.Add(amount); return "damaged"; }));
        inventory.ShownScripts = () => shown;
        return (session, inventory, shown, damaged);
    }

    private static SessionWearableItem Wearable(GameSessionOwner session, AreaInventoryHost inventory, string entity) => inventory.Wearable(session, entity, null)! with { HasItemSpells = false };

    private static void Changed(GameSessionDisposition disposition, GameSessionFailure failure, string what) =>
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (disposition, failure), what);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_damage_of_the_installed_wield_off_lands_inside_its_rewield_its_swap_and_before_a_following_move()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in hand-up order check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var item = Find(root, content, 6050, SessionScriptPoint.WieldOff, 30077);
        Assert.IsNotNull(item);
        var twin = Twin(item.Row);
        var (session, inventory, shown, damaged) = World(item, twin, item.Facts, content, Effects(root), []);
        using var owned = session;
        // ARC-SCRIPT-3787 (DF5): the Steamwoven rules leave this wield-off slot empty; the damage is the original's.
        Assert.AreEqual(GameSessionDisposition.Changed, session.SelectRules(RuleMode.Original));
        var twinEntity = AreaUseScriptHost.EntityId(twin);
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, item.Entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, twinEntity).Disposition);
        var slot = AreaInventoryHost.WearSlots(Wearable(session, inventory, item.Entity)).First();
        EquipmentMutationResult Wear(string entity) => session.Equip(session.Version, entity, slot, Wearable(session, inventory, entity), (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
        var first = Wear(item.Entity);
        Changed(first.Disposition, first.Failure, "the first wear");
        // ARC-SCRIPT-4671: every damage has landed when the call returns; nothing waits for the host.
        Assert.IsFalse(session.HasItemScriptHandUps);

        // A rewield: wield off and then wield on of the same item in one pass.
        var rewields = 0;
        for (var round = 0; round < 600 && rewields < 2; round++)
        {
            var before = damaged.Count;
            var planned = session.RewieldHeroAtLine(inventory.ItemScripts(session)!);
            Assert.AreEqual(GameSessionFailure.None, planned.Failure, $"rewield, round {round}");
            Assert.IsFalse(session.HasItemScriptHandUps);
            if (damaged.Count > before) rewields++;
        }
        Assert.AreEqual(2, rewields, "rewields whose wield-off damaged");

        // A swap: the displaced item's wield-off and the new item's wield-on in one move.
        var swaps = 0; var worn = item.Entity;
        for (var round = 0; round < 600 && swaps < 2; round++)
        {
            worn = worn == item.Entity ? twinEntity : item.Entity;
            var before = damaged.Count;
            var swapped = Wear(worn);
            Changed(swapped.Disposition, swapped.Failure, $"swap, round {round}");
            Assert.IsFalse(session.HasItemScriptHandUps);
            if (damaged.Count > before) swaps++;
        }
        Assert.AreEqual(2, swaps, "swaps whose wield-off damaged");

        // A following move after a take-off that damaged.
        var followed = 0;
        for (var round = 0; round < 600 && followed < 2; round++)
        {
            var before = damaged.Count;
            var off = session.Unequip(session.Version, slot, inventory.InsertCheck, inventory.ItemScripts(session));
            Changed(off.Disposition, off.Failure, $"take off, round {round}");
            var landed = damaged.Count > before;
            var on = Wear(worn);
            Changed(on.Disposition, on.Failure, $"wear after the take-off, round {round}");
            Assert.IsFalse(session.HasItemScriptHandUps);
            if (landed) followed++;
        }
        Assert.AreEqual(2, followed, "moves that followed a damage");
        Assert.IsTrue(damaged.All(amount => amount is >= 1 and <= 10), string.Join(",", damaged));
    }

    // ARC-SCRIPT-3787 (DF5, ledger TZ30), opt-in (DAT_ROOT): item 6050's wield-on adds effect 222 with the item cause; its wield-off slot holds 30077, which removes nothing and damages the wearer now and then.
    // Original keeps the effect (it adds up with each wear) and the damage; Steamwoven leaves the slot empty and takes the effect off with the item.
    private static (int Held, int Damaged, int Failures) WearCycles(RuleMode mode, int cycles)
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT")!;
        using var content = ConversationSessionFixture.Scripts(root);
        var item = Find(root, content, 6050, SessionScriptPoint.WieldOff, 30077);
        Assert.IsNotNull(item);
        var (session, inventory, _, damaged) = World(item, Twin(item.Row), item.Facts, content, Effects(root), []);
        using var owned = session;
        Assert.AreEqual(mode == RuleMode.Original ? GameSessionDisposition.Changed : GameSessionDisposition.NoChange, session.SelectRules(mode));
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, item.Entity).Disposition);
        var slot = AreaInventoryHost.WearSlots(Wearable(session, inventory, item.Entity)).First();
        var failures = 0;
        int Held() => session.QueryHeroEffects()!.Effects.Count(e => e.Number == ItemWieldOffFix.Effect && e.Cause == EffectCause.Item);
        var heldAfterFirstWear = -1;
        for (var i = 0; i < cycles; i++)
        {
            var on = session.Equip(session.Version, item.Entity, slot, Wearable(session, inventory, item.Entity), (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
            if (on.Failure != GameSessionFailure.None) failures++;
            if (i == 0) heldAfterFirstWear = Held();
            var off = session.Unequip(session.Version, slot, inventory.InsertCheck, inventory.ItemScripts(session));
            if (off.Failure != GameSessionFailure.None) failures++;
        }
        Assert.AreEqual(ItemWieldOffFix.EffectCount, heldAfterFirstWear, "entries one wear adds");
        return (Held(), damaged.Count, failures);
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Item_6050_keeps_its_effect_and_its_damage_in_the_original_rules()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 }) { Assert.Inconclusive("DAT_ROOT is required for the opt-in item 6050 check; this is not a synthetic pass."); return; }
        var (held, damaged, failures) = WearCycles(RuleMode.Original, 40);
        Assert.AreEqual(0, failures);
        Assert.AreEqual(40 * ItemWieldOffFix.EffectCount, held, "every wear's entries stay");
        Assert.IsTrue(damaged > 0, "the take-off damages the wearer now and then");
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Item_6050_takes_its_effect_off_and_does_no_damage_in_the_steamwoven_rules()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 }) { Assert.Inconclusive("DAT_ROOT is required for the opt-in item 6050 check; this is not a synthetic pass."); return; }
        var (held, damaged, failures) = WearCycles(RuleMode.Steamwoven, 40);
        Assert.AreEqual(0, failures);
        Assert.AreEqual(0, held, "the take-off removes what the wield-on added");
        Assert.AreEqual(0, damaged, "the empty slot damages nobody");
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_scenery_toggle_of_the_installed_insert_item_script_does_not_hold_back_a_following_wield()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in hand-up order check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var item = Find(root, content, 6054, SessionScriptPoint.InsertItem, 1239);
        Assert.IsNotNull(item);
        var scenery = item.Snapshot.Objects.Where(o => o.Type == (int)SessionResidentKind.Scenery).ToArray();
        // The following move: a second item of the same row with the installed wield-on 30051 on point 24 in place of the insert-item script.
        var twin = Twin(item.Row) with
        {
            EffectiveFields = [.. item.Row.EffectiveFields.Select(f => f.Slot == 31 ? f with { Elements = [new AreaSparseElement(SessionScriptPoint.WieldOn, [0, 0, 30051])] } : f)],
        };
        var twinFacts = item.Facts with { ScriptPoints = [SessionScriptPoint.WieldOn] };
        var (session, inventory, shown, _) = World(item, twin, twinFacts, content, Effects(root), scenery);
        using var owned = session;
        var twinEntity = AreaUseScriptHost.EntityId(twin);
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, twinEntity).Disposition);
        shown.ApplyItemScriptHandUps();
        var picked = inventory.PickUp(session, item.Entity);
        Changed(picked.Disposition, picked.Failure, "the pickup that toggles");
        Assert.IsFalse(session.HasItemScriptHandUps, "ARC-SCRIPT-4396 (IAT22): the toggle applied at its line, nothing waits for the host");
        var wearable = Wearable(session, inventory, twinEntity);
        var worn = session.Equip(session.Version, twinEntity, AreaInventoryHost.WearSlots(wearable).First(), wearable, (_, _) => true, inventory.InsertCheck, inventory.ItemScripts(session));
        Changed(worn.Disposition, worn.Failure, "the wield before the hand-up");
        shown.ApplyItemScriptHandUps();
        Assert.IsFalse(session.HasItemScriptHandUps);
    }

    // ARC-SCRIPT-4091 (ledger IHR3): which item scripts, of every item prototype and every item of the maps and terrain templates, hold the commands the order of an item run could show through: the scripts at the
    // session's item points and the thrown item's hit and miss points, with the scripts they call by number.
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_item_scripts_hold_the_recorded_commands_only()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in item script census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        var session = new HashSet<int>(); var thrown = new HashSet<int>();
        void Reach(HashSet<int> into, int number)
        {
            if (!into.Add(number) || content.Script(number) is not { Program: { } program }) return;
            foreach (var clause in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }))
                if (clause.Type == ScrCatalogue.Action.CallScript) Reach(into, clause.Value(0));
        }
        void Item(int type, WorldFieldValue? field)
        {
            if (type is < (int)SessionResidentKind.Weapon or > (int)SessionResidentKind.Generic) return;
            foreach (var e in field?.Elements ?? [])
            {
                if (e.Words.Count != 3 || e.Words[2] is <= 0 or > ScrCatalogue.MaxScriptNumber) continue;
                if (e.Key is SessionScriptPoint.Examine or SessionScriptPoint.Get or SessionScriptPoint.Drop or SessionScriptPoint.Throw or SessionScriptPoint.InsertItem or SessionScriptPoint.WieldOn
                    or SessionScriptPoint.WieldOff or SessionScriptPoint.RemoveItem or SessionScriptPoint.Transfer) Reach(session, (int)e.Words[2]);
                if (e.Key is ScrPoint.Hit or ScrPoint.Miss) Reach(thrown, (int)e.Words[2]);
            }
        }
        void Object(WorldObject o) => Item(o.Type, o.Fields.TryGetValue(31, out var own) ? own : o.PrototypeNumber is { } n ? Prototype(n)?.Fields.GetValueOrDefault(31) : null);
        foreach (var number in catalog.PrototypeNumbers)
            if (Prototype(number) is { } p) Item(p.Type, p.Fields.GetValueOrDefault(31));
        foreach (var map in catalog.Maps)
        {
            foreach (var sector in map.SectorFiles) foreach (var o in catalog.ReadSector(map, sector).Sector?.Objects ?? []) Object(o);
            foreach (var o in catalog.ReadMobiles(map).Objects) Object(o);
        }
        foreach (var path in stack.Keys("terrain/").Where(k => k.EndsWith(".sec", StringComparison.Ordinal)))
            foreach (var o in catalog.ReadResolvedSector(catalog.Maps[0], new(new(0, 0), WorldSectorSourceKind.Template, path, null, null)).Sector?.Objects ?? []) Object(o);
        string Holding(HashSet<int> scripts, params int[] actions) => string.Join(",", scripts.Order().Where(n => content.Script(n) is { Program: { } program }
            && program.Lines.Any(l => actions.Contains(l.OnTrue.Type) || actions.Contains(l.OnFalse.Type))));
        foreach (var set in new[] { session, thrown })
        {
            Assert.AreEqual("", Holding(set, ScrCatalogue.Action.AdjustReaction, ScrCatalogue.Action.SetReaction), "the one change the interpreter offers at its line");
        }
        Assert.AreEqual("", Holding(session, ScrCatalogue.Action.TransferItem, ScrCatalogue.Action.DestroyItemNamed), "refusal (b)");
        Assert.AreEqual("30077", Holding(session, ScrCatalogue.Action.Damage, ScrCatalogue.Action.DamageUnresistable));
        // 1239 toggles a looped scenery; the other four toggle their own item, which the session plans itself.
        Assert.AreEqual("1239,2892,3028,3030,3059", Holding(session, ScrCatalogue.Action.ToggleState));
        Assert.AreEqual("", Holding(session, ScrCatalogue.Action.Kill, ScrCatalogue.Action.CastSpell, ScrCatalogue.Action.CastSpellOn, ScrCatalogue.Action.Attack, ScrCatalogue.Action.TransformObject));
        Assert.AreEqual("1022,1343,29017,30008,30300", Holding(thrown, ScrCatalogue.Action.TransformObject), "the thrown transforms of TZ10");
    }
}
