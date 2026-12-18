using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-4121 checks (<c>DAT_ROOT</c>, the game folder; ledger CW1–CW4): the item questions the NPCs of the main map a dialog can join reach, and such an NPC of another
/// main-map window answering them from its own list. Only numbers and outcomes are asserted and printed.</summary>
[TestClass]
public sealed class AreaCompanionWindowItemsRealDataTests
{
    private const int ScriptsField = 31, LocationField = 1, Dialog = 1046, CritterHitsScript = 3080, AskedName = 2855, FirstWorn = 1000, WornSlots = 9;

    private static WorldObject[] MainObjects(WorldCatalog catalog, WorldMap main) =>
        main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects).ToArray();

    [TestMethod, TestCategory("RealData")]
    public void The_item_questions_of_the_main_map_companions_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new SortedSet<int>();
        foreach (var key in stack.Keys("dlg/"))
            if (join.IsMatch(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray())) && int.TryParse(key.AsSpan(4, 5), out var number)) joining.Add(number);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        var npcs = new SortedDictionary<int, HashSet<(int Point, int Script)>>();
        foreach (var placed in MainObjects(catalog, main))
        {
            var field = placed.Fields.TryGetValue(ScriptsField, out var own) ? own : placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(ScriptsField) : null;
            var scripts = (field?.Elements ?? []).Where(e => e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber && e.Key is >= 0 and < ScrPoint.Count)
                .Select(e => (Point: (int)e.Key, Script: (int)e.Words[2])).ToArray();
            foreach (var dialog in scripts.Where(a => a.Point == ScrPoint.Dialog && joining.Contains(a.Script)))
            {
                if (!npcs.TryGetValue(dialog.Script, out var set)) npcs[dialog.Script] = set = [];
                set.UnionWith(scripts);
            }
        }
        ScriptContextCensus.Lookup Read(int number) => content.Script(number) switch
        {
            { Status: ScriptContentStatus.Read, Program: { } program } => new(program, false),
            { Status: ScriptContentStatus.NoName or ScriptContentStatus.NotFound } => new(null, true),
            _ => new(null, false),
        };
        var asks = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (dialog, scripts) in npcs)
        {
            var census = new ScriptContextCensus(Read);
            census.Add(new(ScriptContextCensus.DialogKind, dialog, 0));
            if (content.Dialog(dialog).Document is { } document)
                foreach (var line in document.Records.Where(r => r.Role == DlgRecordRole.Player && r.ResponseValue is < 0).Select(r => -r.ResponseValue!.Value).Distinct())
                    census.Add(new(ScriptContextCensus.DialogKind, dialog, line));
            foreach (var (point, number) in scripts.Where(a => a.Point != ScrPoint.Dialog))
                census.Attachment(point, 16, null, number);
            foreach (var context in census.Walk())
                if (Read(context.Script).Program is { } program)
                    foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
                        if (program.Lines[number].Condition is { Type: ScrCatalogue.Condition.HasItemNamed or ScrCatalogue.Condition.IsWieldingItem } condition)
                            asks.Add($"{dialog}:s{context.Script}:{number}:c{condition.Type}:focus{condition.Kind(0)}:name{condition.Value(1)}");
        }
        Console.WriteLine($"ARC-SCRIPT-4121 main-map-joinable={npcs.Count} asks={string.Join(" ", asks)}");
        Assert.AreEqual(17, npcs.Count);
        Assert.AreEqual($"{Dialog}:s{CritterHitsScript}:2:c21:focus1:name{AskedName}", string.Join(" ", asks));
        Assert.IsTrue(npcs[Dialog].Contains((ScrPoint.CritterHits, CritterHitsScript)));
    }

    [TestMethod, TestCategory("RealData")]
    public void A_joinable_npc_of_another_main_map_window_answers_its_item_questions_from_its_own_list()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        CellCoord Cell(int dialog)
        {
            var found = MainObjects(catalog, main).First(placed => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == (uint)dialog));
            var location = found.Fields[LocationField].Number!.Value;
            return new((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        }
        var at = Cell(Dialog);
        // Another window of the same map: the one around the joinable NPC of dialog 1645.
        var away = Cell(1645);
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var own = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None).Map!;
        var shown = new AreaMapRecords(launch, near: _ => away).Load(1, CancellationToken.None).Map!;
        var held = own.Seed.Holders.Single(holder => own.Row(holder.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y);
        var entity = held.Entity;
        Assert.IsFalse(shown.TryGetRow(entity, out _), "the other window does not list the NPC");

        using var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([shown], records: new AreaMapRecords(launch, nearEntity: (_, _) => at));
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var uses = new AreaUseScriptHost(session, 1, [], [], content, new AreaScriptWorld(() => away, _ => false, _ => null, () => null,
            CritterCell: _ => away, Companions: () => [new(entity, own.Row(entity), 1)]));
        var self = new ScrObjectRef(1, entity);
        var items = held.Items.Select(item => own.Seed.Items.Single(listed => listed.Entity == item)).ToArray();
        var names = items.Select(item => item.Facts.Kind.Name).ToArray();
        var worn = items.Where(item => item.Facts.InventoryLocation is >= FirstWorn and < FirstWorn + WornSlots).ToArray();
        Assert.IsTrue(names.Length > 0 && worn.Length > 0);
        Assert.IsFalse(names.Any(name => ((IScrObjectQueries)uses).HoldsItemNamed(self, name)), "before the list is attached");

        inventory.AttachCompanionHome(session, entity, 1);
        Assert.IsTrue(names.All(name => ((IScrObjectQueries)uses).HoldsItemNamed(self, name)));
        foreach (var item in worn) Assert.AreEqual(item.Facts.Kind.Name, ((IScrObjectQueries)uses).WieldedItemName(self, item.Facts.InventoryLocation));
        Console.WriteLine($"ARC-SCRIPT-4121 dialog={Dialog} items={names.Length} worn={worn.Length} wields-asked={worn.Any(item => item.Facts.Kind.Name == AskedName)} invulnerable={items.Count(item => item.Facts.Invulnerable)}");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_or_destroyed_joinable_npc_of_another_main_map_window_keeps_its_dropped_item_listed(bool destroyed)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        CellCoord Cell(int dialog)
        {
            var found = MainObjects(catalog, main).First(placed => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == (uint)dialog));
            var location = found.Fields[LocationField].Number!.Value;
            return new((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        }
        var at = Cell(Dialog);
        var away = Cell(1645);
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var own = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None).Map!;
        var shown = new AreaMapRecords(launch, near: _ => away).Load(1, CancellationToken.None).Map!;
        var held = own.Seed.Holders.Single(holder => own.Row(holder.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y);
        var worn = held.Items.Select(item => own.Seed.Items.Single(listed => listed.Entity == item)).First(item => item.Facts.Kind.Name == AskedName);

        using var session = ConversationSessionFixture.CreateWithHero(1);
        AreaInventoryHost Host() => new([shown], records: new AreaMapRecords(launch, nearEntity: (_, _) => at));
        var inventory = Host();
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            AreaCompanionPlacement.Edits(held.Entity, new(1), at, new(1), away, NeighborDirection.XPlus)).Disposition);
        inventory.AttachCompanionHome(session, held.Entity, 1);
        if (destroyed) Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyMapNpc(session.Version, new(1), held.Entity, away).Disposition);
        else Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(held.Entity, new LifeFacts(), LifeState.Unharmed)).Disposition);
        // What a critical miss's weapon drop writes (a destroy writes the same key for an invulnerable item; this NPC holds none).
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            [new(new(1), MapChangeKey.ForEntity(worn.Entity, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(away))]).Disposition);

        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var next = Host();
        Assert.AreEqual(GameSessionFailure.None, next.Attach(loaded));
        Assert.IsFalse(loaded.QueryMapInventory(new(1))!.Ground.Any(ground => ground.Item.Entity == worn.Entity), "before the list is attached");
        next.AttachFallenWindowHolders(loaded, 1);
        Assert.AreEqual(away, loaded.QueryMapInventory(new(1))!.Ground.Single(ground => ground.Item.Entity == worn.Entity).Cell);
        Assert.AreEqual(held.Items.Count - 1, loaded.QueryMapHolder(new(1), held.Entity)!.Items.Count);
        // ARC-SCRIPT-4864: the dead NPC's own body (its stored row's key, which the home read draws it under) opens its list; a destroyed one leaves no body.
        var target = next.Target(loaded, 1, own.Row(held.Entity).Key);
        if (destroyed) Assert.IsNull(target);
        else Assert.AreEqual((AreaInventoryTargetKind.DeadNpc, held.Entity), (target?.Kind ?? default, target?.Entity));
        Console.WriteLine($"ARC-SCRIPT-4131 dialog={Dialog} destroyed={destroyed} listed={held.Items.Count}");
    }
}
