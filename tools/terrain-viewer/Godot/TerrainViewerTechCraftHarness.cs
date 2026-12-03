using Arcanum.Data.Technology;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Technology;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-362: the technology smoke harness. The steps a technology check on the player's data needs, written once so the stage "tech-craft" and the
// stages and checks that follow it (the status table of the technology audit, ARC-RES-104 T-b) share them: wait for the schematic data of the module, give
// the hero unspent points, buy a degree on the sheet's tech page (the sheet's own + press), put a component item in the pack (the session creates it by
// prototype, the hero picks it up), assemble a learned schematic through the schematic window (its own button, its own session call), list what the hero
// holds, and damage or heal the hero. Every step Requires its own effect, so a stage built from them cannot pass on a step that did nothing. Prints no game text.
public partial class TerrainViewerApp
{
    internal const int TechDisciplineHerbology = 0, TechDisciplineGunSmithy = 4;
    internal const string TechCraftCode = "ARC-DEV-362";

    /// <summary>The NPC a technology stage lends to hold ammunition it must hand to the hero (null: none).</summary>
    internal string? TechSmokeAmmoNpc;

    internal static void TechSmokeRequire(bool value, string why)
    {
        if (value) return;
        GD.Print($"{TechCraftCode} tech-craft smoke FAIL: " + why);
        throw new InvalidOperationException("AREA_TECH_CRAFT_SMOKE_FAILED");
    }

    /// <summary>The schematic data of the module (catalogue, texts, the prototypes' facts and kinds), loaded in the background at the area's start.</summary>
    internal async Task<AreaSchematicData> TechSmokeDataAsync()
    {
        for (long until = 0; _schematicData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptSchematicData(); }
        TechSmokeRequire(_schematicData is { Status: AreaSchematicDataStatus.Ready, Data: not null }, $"schematic data {_schematicData?.Status} {_schematicData?.Detail}");
        return _schematicData!.Data!;
    }

    /// <summary>The hero has at least <paramref name="need"/> unspent points: an experience award while its auto-level scheme is off (a scheme would spend the points).</summary>
    internal static void TechSmokeEnsurePoints(GameSessionOwner session, int need)
    {
        var scheme = session.QueryHero()!.Advancement.AutoLevelScheme;
        if (session.QueryHeroExperience() is { UnspentPoints: var have } && have >= need) return;
        if (scheme != 0) session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0);
        for (var round = 0; round < 40 && session.QueryHeroExperience() is { } now && now.UnspentPoints < need; round++)
            session.AwardHeroExperience(session.Version, Math.Max(2000, (now.ToNextLevel ?? 0) * 4 / 3 + 1));
        if (scheme != 0) session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, scheme);
        TechSmokeRequire(session.QueryHeroExperience() is { } after && after.UnspentPoints >= need, $"an experience award buys {need} points ({session.QueryHeroExperience()?.UnspentPoints})");
    }

    /// <summary>One frame of a technology stage's clock (twenty ticks to the second): the spell caster's tick, the hero's runs and one world frame with the stick released.</summary>
    internal void TechSmokeFrame()
    {
        _areaSmokeTime++;
        SpellSmokeTick(); SmokeTickHeroRuns();
        WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
    }

    /// <summary>The hero's degree in a discipline.</summary>
    internal static int TechSmokeDegree(GameSessionOwner session, int discipline) => session.QueryHeroTechnology()!.Value[discipline].Degree;

    /// <summary>One + press of the sheet's tech page (the sheet must be open: its editor takes the points); the degrees it bought.</summary>
    internal int TechSmokeBuyDegree(int discipline)
    {
        var session = _areaSession!;
        TechSmokeRequire(SheetOpen && session.HeroEditorOpen, "the sheet is open with its editor for a tech page press");
        var before = TechSmokeDegree(session, discipline);
        PressTech(discipline, spend: true);
        return TechSmokeDegree(session, discipline) - before;
    }

    /// <summary>Everything the hero holds (kit, pack and made items) with its kind, without the made items that still lie on the ground.</summary>
    internal static List<(string Entity, SessionItemKind Kind)> TechSmokeHeldKinds(GameSessionOwner session)
    {
        var ground = session.QueryPlacedItems().Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
        return session.QueryHeroKit().Select(item => (item.Entity, item.Kind)).Concat(session.QueryPcInventory().Select(item => (item.Entity, item.Kind)))
            .Concat(session.QueryMadeItems().Select(item => (item.Entity, item.Kind))).Where(item => !ground.Contains(item.Entity)).DistinctBy(item => item.Entity).ToList();
    }

    /// <summary>The entities the hero holds.</summary>
    internal static HashSet<string> TechSmokeHeld(GameSessionOwner session) => TechSmokeHeldKinds(session).Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);

    /// <summary>The multiset of what the hero holds as "prototype|units|place" lines (units of an ammunition stack, 1 otherwise; worn slot or bag), sorted.</summary>
    internal static string[] TechSmokeHeldLines(GameSessionOwner session)
    {
        var worn = session.QueryEquipment().Worn.ToDictionary(item => item.Entity, item => item.Slot);
        return TechSmokeHeldKinds(session).Select(item => $"{item.Kind.Prototype}|{session.QueryAmmo(item.Entity)?.Units ?? 1}|{(worn.TryGetValue(item.Entity, out var at) ? "worn:" + at : "bag")}")
            .OrderBy(line => line, StringComparer.Ordinal).ToArray();
    }

    /// <summary>The prototype of an item the hero holds, or null.</summary>
    internal static int? TechSmokePrototype(GameSessionOwner session, string entity) =>
        TechSmokeHeldKinds(session).Where(item => item.Entity == entity).Select(item => (int?)item.Kind.Prototype).FirstOrDefault();

    /// <summary>The prototype's item (of <paramref name="kind"/> when the schematic data has no kind for it, as a written document) is created next to the hero (by the session, as a script's create object does) and picked up through the inventory host.</summary>
    internal string TechSmokeGive(AreaSchematicData data, int prototype, SessionItemKind? kind = null)
    {
        var session = _areaSession!;
        kind ??= data.Kind(prototype);
        TechSmokeRequire(kind is not null && _inventoryHost is not null && AreaDropMapNow() is not null, $"prototype {prototype} has a kind and the host a drop map");
        session.AttachItemWeights(data.WeightOf);
        if (kind!.Value.Type == SessionItemType.Ammo)
        {
            // The session does not create ammunition on the ground: a stack is put in the list of an NPC (TechSmokeAmmoNpc, set by the stage) and the hero takes it through the barter port, as the cave's bullets are taken.
            TechSmokeRequire(TechSmokeAmmoNpc is { } holder && data.AmmoOf(prototype) is { } ammo, $"prototype {prototype} is ammunition: an NPC to hold it and its ammunition facts");
            var given = session.AddItemToNpc(session.Version, TechSmokeAmmoNpc!, kind.Value, _inventoryHost!.InsertCheck, data.AmmoOf(prototype));
            TechSmokeRequire(given.Disposition == GameSessionDisposition.Changed && given.Item is not null, $"the NPC was given ammunition prototype {prototype}: {given.Disposition} {given.Failure}");
            var units = data.AmmoOf(prototype)!.Value.Units;
            var taken = session.TakeAmmoFromNpc(session.Version, TechSmokeAmmoNpc!, given.Item!, units, kind.Value, _inventoryHost.InsertCheck, _inventoryHost!.ItemScripts(session));
            TechSmokeRequire(AreaInventoryHost.Moved(taken) && taken.Item is not null, $"the hero took the ammunition prototype {prototype} from the NPC: {taken.Disposition} {taken.Failure}");
            return taken.Item!;
        }
        var created = session.CreateGroundItem(session.Version, kind!.Value, new SessionMapId(CurrentAreaMap), session.QueryActor().Cell, AreaDropMapNow()!, DropOwner.PcSide);
        TechSmokeRequire(created.Disposition == GameSessionDisposition.Changed && created.Item is not null, $"prototype {prototype} was created: {created.Disposition} {created.Failure}");
        var pick = _inventoryHost!.PickUp(session, created.Item!);
        TechSmokeRequire(AreaInventoryHost.Moved(pick) && TechSmokeHeld(session).Contains(created.Item!), $"prototype {prototype} was picked up: {pick.Disposition} {pick.Failure}");
        return created.Item!;
    }

    /// <summary>The record's alternative of the list with the smallest complexity (the one a degree-1 hero can use), as a prototype number.</summary>
    internal static int TechSmokeCheapest(AreaSchematicData data, IEnumerable<int> bases)
    {
        // Ammunition cannot be created on the ground by the session (a created item is not an ammunition stack), so the alternatives that are not ammunition come first.
        var all = bases.Select(b => b + SchematicAlternatives.PrototypeOffset).Where(p => data.Facts(p) is not null).ToArray();
        var prototypes = all.Where(p => data.Kind(p)?.Type != SessionItemType.Ammo).ToArray();
        if (prototypes.Length == 0) prototypes = all;
        TechSmokeRequire(prototypes.Length > 0, "a component alternative has facts");
        return prototypes.OrderBy(p => Math.Abs(data.Facts(p)!.Value.Complexity)).ThenBy(p => p).First();
    }

    /// <summary>The result of one assembly through the window: what the hero's pack gained and lost, the product's prototype and the window's message.</summary>
    internal sealed record TechSmokeCraftResult(int Record, int[] ComponentPrototypes, string[] Made, string[] Consumed, string Message);

    /// <summary>
    /// A learned record of a discipline is assembled as the player does it: the two components (the cheapest alternative of each list) are put in the pack, the
    /// schematic window opens (T), shows the discipline's page of the record and its assemble button works. Requires the window's button to allow it, the products to
    /// be new made items of the product's prototype, and both components to be gone from the pack. The window is closed again. <paramref name="tab"/> is the window's tab (found records
    /// are on the Found tab); with <paramref name="probe"/> a button that does not assemble closes the window and returns no products (the message names the button) instead of failing.
    /// </summary>
    internal TechSmokeCraftResult TechSmokeCraft(AreaSchematicData data, int discipline, int record, AreaSchematicTab tab = AreaSchematicTab.Learned, bool probe = false)
    {
        var session = _areaSession!;
        var read = data.Catalog.Read(record).Record;
        TechSmokeRequire(read is not null, $"the catalogue reads record {record}");
        var components = new[] { TechSmokeCheapest(data, read!.Component1.Bases), TechSmokeCheapest(data, read.Component2.Bases) };
        var given = components.Select(prototype => TechSmokeGive(data, prototype)).ToArray();
        var afterGive = TechSmokeHeld(session);
        var kindsGiven = TechSmokeHeldKinds(session);
        var countGiven = components.Distinct().ToDictionary(p => p, p => kindsGiven.Where(k => k.Kind.Prototype == p).Sum(k => session.QueryAmmo(k.Entity)?.Units ?? 1));
        TechSmokeRequire(given.All(afterGive.Contains), "the components are in the pack");

        OpenSchematics();
        TechSmokeRequire(SchematicsOpen, "the schematic window opens: " + _schematicsStatus);
        SelectSchematicTab(tab);
        SelectSchematicDiscipline(discipline);
        for (var turns = 0; turns < 24 && _schematicsPanel!.View is { } view && view.Record != record; turns++) TurnSchematicPage(1);
        var shown = _schematicsPanel!.View;
        TechSmokeRequire(shown is { Placeholder: false } && shown.Record == record, $"the window shows record {record} (shows {shown?.Record})");
        if (probe && shown!.Button != AssemblyButton.CanAssemble) { EndSchematics(byPlayer: true); return new(record, components, [], [], "button " + shown.Button); }
        TechSmokeRequire(shown!.Button == AssemblyButton.CanAssemble, $"record {record} can be assembled (button {shown.Button})");
        AssembleSchematic();
        var message = _schematicMessage ?? "";
        TechSmokeRequire(!message.StartsWith("not assembled", StringComparison.Ordinal), $"record {record} was assembled: {message}");
        EndSchematics(byPlayer: true);
        TechSmokeRequire(!SchematicsOpen, "the schematic window closed");

        var heldAfter = TechSmokeHeld(session);
        var made = heldAfter.Except(afterGive).OrderBy(e => e, StringComparer.Ordinal).ToArray();
        // Leftover components of a refused probe may stand in the pack, so what was spent is counted by prototype, not by the entities given.
        var consumed = given.Where(e => !heldAfter.Contains(e)).ToArray();
        var kindsAfter = TechSmokeHeldKinds(session);
        int Count(List<(string Entity, SessionItemKind Kind)> kinds, int prototype) => kinds.Where(k => k.Kind.Prototype == prototype).Sum(k => session.QueryAmmo(k.Entity)?.Units ?? 1);
        var lost = components.GroupBy(p => p).All(g => countGiven[g.Key] - Count(kindsAfter, g.Key) == g.Count());
        TechSmokeRequire(made.Length == read.Quantity || (made.Length == 1 && session.QueryAmmo(made[0])?.Units is { } units && units >= read.Quantity && units % read.Quantity == 0), $"record {record} made {read.Quantity} product(s) ({made.Length}; an ammunition product is one stack of the quantity times the item's units, stack {(made.Length == 1 ? session.QueryAmmo(made[0])?.Units.ToString() ?? "none" : "-")})");
        TechSmokeRequire(lost, $"the two components are gone ({consumed.Length} of the given entities)");
        return new(record, components, made, consumed, message);
    }

    /// <summary>The hero's hit points now.</summary>
    internal static int TechSmokeHeroHitPoints(GameSessionOwner session) => session.QueryHeroLife()!.Status.HitPoints;

    /// <summary>The hero's fatigue points now.</summary>
    internal static int TechSmokeHeroFatigue(GameSessionOwner session) => session.QueryHeroLife()!.Status.Fatigue;

    /// <summary>The hero is hurt down to one hit point and to a fatigue of one; the hit points and the fatigue lost.</summary>
    internal static (int HitPoints, int Fatigue) TechSmokeHurtHero(GameSessionOwner session)
    {
        var hitPoints = TechSmokeHeroHitPoints(session); var fatigue = TechSmokeHeroFatigue(session);
        TechSmokeRequire(hitPoints > 1 && fatigue > 1, $"the hero has hit points and fatigue to lose ({hitPoints}, {fatigue})");
        var hit = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = hitPoints - 1, Fatigue = fatigue - 1 });
        TechSmokeRequire(hit.Disposition == GameSessionDisposition.Changed && TechSmokeHeroHitPoints(session) == 1 && TechSmokeHeroFatigue(session) == 1,
            $"the hero was hurt to 1 hit point and 1 fatigue ({hit.Disposition} {hit.Failure}, {TechSmokeHeroHitPoints(session)}, {TechSmokeHeroFatigue(session)})");
        return (hitPoints - 1, fatigue - 1);
    }
}
