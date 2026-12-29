using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4455 (viewer rules S1b): the item aiming cursor, the item use goals 39 and 41, the trap devices and the healing kit run in the kit through the host's own decisions
/// (<see cref="AreaItemAimHost"/> in Arcanum.World, the viewer's host too). The kit's live side (<see cref="QuestItemAimLive"/>) builds the shown map's cast host over the world's hosts and answers the
/// interface questions with plain state: the item cursor is a flag (mode 16 is the viewer's stack), the inventory window a flag, the notices a list. Drift from the viewer is listed in docs/workflow/quest-scenarios.md.
/// </summary>
public sealed partial class QuestWorld
{
    private QuestItemAimLive? _aimLive;
    private AreaItemAimHost? _itemAim;
    private AreaSchematicData? _schematics;
    private AreaBarterData? _barter;

    /// <summary>The item aiming host of the shown map (the viewer's own class).</summary>
    public AreaItemAimHost ItemAim => _itemAim ??= new(AimLive);

    /// <summary>The module's file (the data the spell, schematic and barter tables load from).</summary>
    public string Module => _module;

    internal AreaObjectTargets? ObjectTargetsOrNull() => Targets();

    private (AreaUseScriptHost Use, AreaTraps Traps)? _kitTraps;

    /// <summary>The shown map's trap host (the viewer's <c>AreaTrapsNow</c>), built over the use-script host on first use; the kit does not walk or use into traps (its hero meets none).</summary>
    internal AreaTraps? TrapsOrNull()
    {
        if (Use is null) return null;
        if (_kitTraps is { } known && ReferenceEquals(known.Use, Use)) return known.Traps;
        var traps = new AreaTraps(Session, Use, Area.Snapshot.Objects, row => Targets()?.Gone(Session).Contains(row.Key) ?? false, () => null, prototypes: ReadPrototypes);
        _kitTraps = (Use, traps);
        return traps;
    }

    private Func<int, Arcanum.Data.Characters.PrototypeFile> ReadPrototypes() => (_createdPrototypes ??= ContentPrototypes.Open(_stack)).Read;

    // An item on the ground with no row here: its prototype's fields, and whether it is a trap (the viewer's wiring).
    internal void WireGroundItems(AreaSpellCastMap map) => (map.Prototypes, map.Trapped) = (ReadPrototypes, row => Use.IsTrap(row) == true);

    /// <summary>The kit's live side of the item aiming host.</summary>
    public QuestItemAimLive AimLive => _aimLive ??= new(this);

    /// <summary>The cast host of the shown map over this world's session, built on first use (the viewer's <c>SpellCasterNow</c>), or null when the module's spell data does not load.</summary>
    public SessionSpellCaster? Caster => AimLive.Caster;

    /// <summary>The module's schematic data (the items' kinds and weights): the facts a made item is created from.</summary>
    public AreaSchematicData Schematics => _schematics ??= AreaSchematics.LoadData(_module).Data ?? throw new InvalidOperationException("QUEST_SCHEMATICS");

    /// <summary>The module's item prototypes (the barter data's), for the facts of a healing kit.</summary>
    public AreaBarterData Barter => _barter ??= AreaBarterData.Load(_module).Data ?? throw new InvalidOperationException("QUEST_BARTER");

    // ARC-DEV-4765: the combat host's prototype reader (the viewer's CombatPrototype): null when the barter data does not load.
    internal Arcanum.Data.Combat.CombatFields? PrototypeFieldsOfCombat(int prototype) => (_barter ??= AreaBarterData.Load(_module).Data)?.Prototype(prototype);

    /// <summary>The set-up that gives the hero a made item of <paramref name="prototype"/> (the schematic data's kind unless <paramref name="kind"/> is given): created next to the hero as a script's create object does, and picked up.</summary>
    public string Give(int prototype, SessionItemKind? kind = null)
    {
        kind ??= Schematics.Kind(prototype) ?? throw new InvalidOperationException($"QUEST_GIVE_KIND {prototype}");
        Session.AttachItemWeights(Schematics.WeightOf);
        var created = Session.CreateGroundItem(Session.Version, kind.Value, new SessionMapId(MapNumber), Session.QueryActor().Cell, DropMap(), DropOwner.PcSide);
        if (created.Disposition != GameSessionDisposition.Changed || created.Item is null) throw new InvalidOperationException($"QUEST_GIVE_CREATE {prototype} {created.Disposition} {created.Failure}");
        var pick = Inventory.PickUp(Session, created.Item);
        if (!AreaInventoryHost.Moved(pick) || !Held().Contains(created.Item)) throw new InvalidOperationException($"QUEST_GIVE_PICK {prototype} {pick.Disposition} {pick.Failure}");
        return created.Item;
    }

    /// <summary>The entities the hero holds (kit, pack and made items that no longer lie on the ground).</summary>
    public HashSet<string> Held()
    {
        var ground = Session.QueryPlacedItems().Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
        return Session.QueryHeroKit().Select(item => item.Entity).Concat(Session.QueryPcInventory().Select(item => item.Entity)).Concat(Session.QueryMadeItems().Select(item => item.Entity))
            .Where(entity => !ground.Contains(entity)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The cell of a target the item goals or the lock pick goal walks to (a container's "inv:" string): registered by the scenario, read by the hero's ports.</summary>
    public Dictionary<string, CellCoord> TargetCells { get; } = new(StringComparer.Ordinal);

    /// <summary>The lock pick the hero's goal 67 asked for (target string, item): the frame's safe point of the kit.</summary>
    public (string Target, string Item)? LockpickAsked { get; internal set; }
}

/// <summary>
/// ARC-DEV-4455: the kit's side of <see cref="IItemAimLive"/>. The cast host is the viewer's composition with the kit's hosts: no line of fire, no companions, no AI movers (the NPCs stand on their stored cells),
/// no violence filter, summon or teleport hosts (a spell the scenario does not cast needs none). What the interface does is state here: <see cref="WindowIsOpen"/>, <see cref="CursorIsOpen"/>, <see cref="Notices"/>.
/// </summary>
public sealed class QuestItemAimLive(QuestWorld world) : IItemAimLive
{
    private readonly AreaSpellDataReader _spells = new();
    private (GameSessionOwner Owner, SessionSpellCaster Caster, AreaSpellCastMap Map, SessionItemTileUse Use)? _cast;

    /// <summary>The inventory window is open (the use icon's window); a scenario sets it before the use icon.</summary>
    public bool WindowIsOpen { get; set; }
    /// <summary>Mode 16 is open.</summary>
    public bool CursorIsOpen { get; private set; }
    /// <summary>The notices the host posted, in order.</summary>
    public List<string> Notices { get; } = [];
    /// <summary>The last use's (item, step, message).</summary>
    public (string Item, AiItemUseStep Step, string Message)? LastUse { get; private set; }
    /// <summary>The window's status lines the host wrote.</summary>
    public List<string> WindowStatuses { get; } = [];

    public GameSessionOwner? Session => world.Session;
    public bool InventoryReady => true;
    public SessionSpellRecord[]? Records => _spells.Now(world.Module, world.Session.Rules.Data) is null ? null : _spells.Records;

    private (SessionSpellCaster Caster, AreaSpellCastMap Map, SessionItemTileUse Use)? Cast()
    {
        if (Records is null) return null;
        var owner = world.Session;
        if (_cast is { } known && ReferenceEquals(known.Owner, owner)) return (known.Caster, known.Map, known.Use);
        var grid = (AreaGridSession)world.Hero.Session!;
        var runtimeMap = world.Area.Snapshot.RuntimeMap;
        var map = new AreaSpellCastMap(owner, runtimeMap, grid.Snapshot, world.Area.Snapshot.Objects, world.Combat, () => world.HeroCell, () => null, key => world.PcOverlay.IsRemoved(key),
            placed: () => CompanionPlaces(runtimeMap), visitors: () => [.. Companions(runtimeMap)?.CastVisitors() ?? [], .. world.Inventory.FallenHere(world.Session, runtimeMap)],
            held: Holds, objects: row => world.ObjectTargetsOrNull()?.Target(owner, row.Key, trapped => world.Use.IsTrap(trapped) == true), dropMap: () => world.DropMap());
        world.WireGroundItems(map);
        var sceneries = world.CreatedSceneryTargets();
        map.CreatedTarget = entity => world.TrapsOrNull()?.LaidTarget(entity) ?? sceneries.Target(entity);
        var caster = new SessionSpellCaster(owner, _spells.Record, map, world.Events,
            id => ItemSpells(id, true) ?? world.Combat.NpcItemSpells(owner, id) ?? world.Combat.ContainerItemSpells(owner, id));
        // The shown map's combat world as the kit knows it: the round's own once a round host runs (ARC-MAGIC-5564), else the hero alone (no NPC is scanned), no NPC facts.
        var combat = world.RoundWorldOrNull() ?? new AreaCombatWorld(runtimeMap, () => AreaCombatScan.Critters([], world.HeroCell, _ => null, new AreaSectorEntries()), _ => null);
        caster.ItemTriggers = new SessionItemTriggers(caster, combat);
        caster.CastCombat = combat;
        var use = new SessionItemTileUse(caster, combat);
        _cast = (owner, caster, map, use);
        return (caster, map, use);
    }

    private bool Holds(string id) => world.Held().Contains(id);

    // ARC-MAGIC-4644: the group's companions in the cast map, composed as the viewer's (SpellPlacedCompanions, SpellVisitingCompanions).
    private AreaCompanionGroup? Companions(int runtimeMap) => world.Group() is { } group && group.Map.RuntimeMap == runtimeMap ? group : null;

    private Dictionary<AreaObjectKey, (long X, long Y)?> CompanionPlaces(int runtimeMap)
    {
        var placed = new Dictionary<AreaObjectKey, (long X, long Y)?>();
        Companions(runtimeMap)?.PlaceForCast(placed);
        foreach (var (_, row) in world.Inventory.FallenHere(world.Session, runtimeMap)) placed.TryAdd(row.Key, (row.WorldX!.Value, row.WorldY!.Value));
        return placed;
    }

    public SessionSpellCaster? Caster => Cast()?.Caster;
    public AreaSpellCastMap? CastMap => Cast()?.Map;
    public SessionItemSpells? ItemSpells(string item) => ItemSpells(item, false);
    private SessionItemSpells? ItemSpells(string item, bool thrownOnMap) => world.Inventory.ItemSpells(world.Session, item, null, thrownOnMap);
    public SessionItemTileUse? ItemTileUse => Cast()?.Use;
    public ISessionItemTriggers? ItemTriggers => Caster?.ItemTriggers;
    public AreaItemUseFacts? UseFacts(string item) => world.Inventory.UseFacts(world.Session, item, null);
    public SessionHealingItem? HealingItem(string item) => world.Inventory.HealingItem(world.Session, item, null);
    public string ItemName(string item) => world.Inventory.ItemName(world.Session, item, null);
    public HeroRequestHost Requests => world.Actions.Requests;
    public AreaHeroRunsHost? Runs => world.Actions.Runs;

    public bool WindowOpen => WindowIsOpen;
    public void CloseWindow() => WindowIsOpen = false;
    public void OpenWindow() => WindowIsOpen = true;
    public void WindowStatus(string text) => WindowStatuses.Add(text);
    public bool OpenCursor(bool overInventory) => CursorIsOpen = true;
    public void CloseCursor()
    {
        CursorIsOpen = false;
        world.ItemAim.Clear();
    }
    public void CancelOrders(string why) { }
    public bool ShiftHeld => false;
    public (bool Dead, bool Unconscious) HeroDown => world.Session.QueryHeroLife()?.Status is { } life ? (life.IsDead, life.IsUnconscious) : (false, false);
    public void Notice(string text) => Notices.Add(text);
    public void ShortOfActionPoints(int spell) => world.NoteActionPointRefusal(spell);
    public string? PostNoTarget(int message) => $"spell message {message}";

    // The kit runs no item use script (the items of the scenarios have none); a use script the facts name stops the use as the viewer's refusal does.
    public string? ItemUseScript(string item, bool reading, string? target) => (reading ? "not read" : "not used") + ": the kit runs no item use scripts";
    public void ReadItem(string item, bool scriptRan) { }
    public void ArmLockpick(string item) { }
    public AreaItemScriptHost? ItemScripts() => world.Inventory.ItemScripts(world.Session);
    public void PostScriptLines(IEnumerable<SessionScriptMessage> lines) { }
    public bool ChargeAction(int cost, string why) => world.RoundHost?.ChargeAction(cost, why) ?? true;
    public bool InTurnBasedRound => world.RoundHost?.InRound == true;
    public void SyncInventory() { }
    public void UsedItem(string item, AiItemUseStep step, string message) => LastUse = (item, step, message);
    public ISessionCombatWorld? CombatWorld => null;
    public void ResumeLoadedRound() { }
    public void HealShown(string message) { }

    public AreaUseScriptHost? UseHost => world.Use;
    public AreaTraps? Traps => world.TrapsOrNull();
    public IReadOnlyList<AreaObjectRecord>? MapRows => world.Area.Snapshot.Objects;
    public IReadOnlyList<string> TrapDeviceAlarm() => [];

    public AreaGridSession? Grid => world.Hero.Session as AreaGridSession;
    public CellCoord? ApproachCell(AreaGridSession grid, long x, long y, int range) => world.Actions.Adapter.ApproachCell(grid, x, y, range);
    public CellCoord? ReachCell(AreaGridSession grid, long x, long y, int range, bool portal) => world.Actions.Adapter.ReachCell(grid, x, y, range, portal);

    public void Log(string line) { }
}
