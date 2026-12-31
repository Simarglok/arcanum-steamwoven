using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>Item object types of the v119 schema (5..14). The session keeps its own copy so it needs no data reader.</summary>
public enum SessionItemType { Weapon = 5, Ammo = 6, Armor = 7, Gold = 8, Food = 9, Scroll = 10, Key = 11, KeyRing = 12, Written = 13, Generic = 14 }

/// <summary>Inventory holders the session admits in a map seed. A PC record is not a seed holder: the session owns the PC's list.</summary>
public enum SessionHolderKind { Container = 2, Npc = 16 }

/// <summary>
/// Script attachment points the inventory rules look at, numbered as the source's script attachment
/// points (docs/research/scr-event-dispatcher.md), which are also the key of an object's script array element.
/// </summary>
public static class SessionScriptPoint
{
    public const int Examine = 0;
    public const int Use = 1;
    public const int Destroy = 2;
    public const int Get = 4;
    public const int Drop = 5;
    /// <summary>ARC-COMBAT-023: the item's throw script (0x4B3C00: point 6, whose skip default refuses the throw).</summary>
    public const int Throw = 6;
    public const int InsertItem = 21;
    public const int WieldOn = 24;
    public const int WieldOff = 25;
    public const int RemoveItem = 28;
    public const int Transfer = 32;
    /// <summary>The last point, <c>SAP_CRITICAL_MISS</c>; script arrays have no other keys.</summary>
    public const int Last = 35;
}

/// <summary>What identifies an item to a player and to a save: type, prototype, numeric name class (<c>OBJ_F_NAME</c>, the
/// key negative IN compares) and description number (the display name source).</summary>
public readonly record struct SessionItemKind(SessionItemType Type, int Prototype, int Name, int Description);

/// <summary>
/// T0 facts of one item, taken by the host from the map's inventory view. <see cref="ScriptPoints"/> lists the attachment
/// points with a script (any order, no duplicates). <see cref="InventoryLocation"/> is the serialized slot (1000..1008 are
/// worn slots); <see cref="Quantity"/> exists for gold and ammunition only, and (ARC-WORLD-066) <see cref="AmmoType"/> for
/// ammunition only (0..<see cref="SessionAmmoRecord.AmmoTypes"/> − 1).
/// </summary>
public sealed record SessionItemFacts(SessionItemKind Kind, int Weight, int Complexity, int InventoryLocation, int? Quantity,
    IReadOnlyList<int> ScriptPoints)
{
    /// <summary>ARC-WORLD-066: the ammunition type (field 0x8F) of an ammunition item; null for any other item.</summary>
    public int? AmmoType { get; init; }

    /// <summary>ARC-SCRIPT-2397 (ledger IV15, IV18): the map data's own off bit of the item (object flag 0x2 of field 0x13). The original keeps the flag word through every move, so an item the data stores off that reaches the ground (an NPC's drop, a spill) lies switched off there; a script's toggle (<see cref="GameSessionOwner.QueryItemOff"/>) flips it from this value.</summary>
    public bool OffInData { get; init; }

    /// <summary>ARC-WORLD-123: the key number (field 0xBA) of a key item, which the key ring lists and a lock compares; null for any other item.</summary>
    public int? KeyId { get; init; }

    /// <summary>The key numbers (field 0xC2) of a key ring in stored order, as the session keeps them; empty for an empty ring and any other item.</summary>
    public IReadOnlyList<int> RingKeys { get; init; } = [];

    /// <summary>ARC-WORLD-062: the item flag 0x20000 (field 0x57) that keeps a dropped item from decaying.</summary>
    public bool NoDecay { get; init; }

    /// <summary>ARC-WORLD-1158: the item flag 0x20 (field 0x57) "not droppable": the remove check (0x466DA0) refuses the item's drop (the grid, wear and throw paths). ARC-WORLD-1299: a dead body's inventory walk (0x463860) ignores it and lays the item down like any other.</summary>
    public bool NoDrop { get; init; }

    /// <summary>ARC-WORLD-1299: the item flag 0x10 (field 0x57) "no display": a dead body's inventory walk destroys such an item (0x463860). A seed that does not say reads as clear.</summary>
    public bool NoDisplay { get; init; }

    /// <summary>ARC-WORLD-2493: the object flag 0x400000 (field 0x13) "invulnerable" of the item's data: the one thing the original's inventory-on-destroy (0x4639E0) asks of an item, which it takes out of a destroyed holder and drops. A seed that does not say reads as clear.</summary>
    public bool Invulnerable { get; init; }

    /// <summary>ARC-WORLD-1299: the spell flag 0x4000 (field 0x14) "summoned": a dead body's inventory walk destroys such an item (0x463860). A seed that does not say reads as clear.</summary>
    public bool Summoned { get; init; }

    /// <summary>ARC-WORLD-085: the magic weight adjustment (field 0x5A), which the holder's power scales into the item's weight.</summary>
    public int MagicWeight { get; init; }

    /// <summary>ARC-WORLD-085: the weight facts the session keeps for the item once it tracks it.</summary>
    public SessionItemWeight WeightFacts => new(Weight, MagicWeight, Complexity, Hexed, UnknownDescription, KeyId: KeyId is >= 0 ? KeyId : null);

    /// <summary>ARC-WORLD-4191: item flag 0x40 (hexed) of the item's map record, kept with its weight facts so the pack still knows it away from the map.</summary>
    public bool Hexed { get; init; }

    /// <summary>ARC-WORLD-4191: the item's unknown description number (field 0x62) as its map record holds it (0 when the host does not say); the name of the item while it is magickal and not identified.</summary>
    public int UnknownDescription { get; init; }

    /// <summary>ARC-WORLD-063: the item's size in inventory cells (its inventory art's frame in 32-pixel cells, 0x461780), which decides
    /// whether a junk pile has room for it; 1 × 1 when the host does not know it (the original's size when the art does not read).</summary>
    public int InventoryWidth { get; init; } = 1;

    /// <inheritdoc cref="InventoryWidth"/>
    public int InventoryHeight { get; init; } = 1;

    /// <summary>The largest side in cells (0x461780 of a 0-pixel side wraps to 2^27); a seed with a size outside 1..this is refused.</summary>
    public const int MaxInventoryCells = 1 << 27;

    public bool HasScript(int point) => ScriptPoints.Contains(point);

    /// <summary>Worn slots, helmet 1000 to boots 1008 (the source's wear locations).</summary>
    public bool Worn => InventoryLocation is >= 1000 and <= 1008;
}

/// <summary>One item of a map seed: in exactly one holder's list (no cell) or on the ground at a cell.</summary>
public sealed record SessionSeedItem(string Entity, SessionItemFacts Facts, CellCoord? Cell);

/// <summary>
/// One holder of a map seed with its list in serialized order. <see cref="Dead"/> is the host's life fact (true only
/// when it knows the NPC is dead); <see cref="HasSubstituteInventory"/> is a non-null substitute-inventory handle.
/// </summary>
public sealed record SessionSeedHolder(string Entity, SessionHolderKind Kind, bool Dead, bool HasSubstituteInventory,
    IReadOnlyList<int> ScriptPoints, IReadOnlyList<string> Items)
{
    /// <summary>ARC-DEV-4901 (ledger GH1..GH8): the gold stack the critter's gold handle names when it is not in the critter's own list (the stack of another
    /// holder of the same seed); null otherwise. Read only by the Original setting <c>ItemRuleProfile.StaleGoldHandleSharesStack</c>.</summary>
    public string? StaleGoldHandle { get; init; }

    /// <summary>The container is a junk pile (description 3023, prototype 3043): an item given to it decays there.</summary>
    public bool JunkPile { get; init; }

    /// <summary>The cell a junk pile stands on, where the last item left in it is dropped (0x463540); null for any other holder.</summary>
    public CellCoord? PileCell { get; init; }
}

/// <summary>
/// The loaded T0 inventory of one map, built by the host from its data (for the Crash Site, the ARC-DATA-012 Area view
/// plus life from the step rules). It is a baseline, not session state: it is never saved and is attached again after a
/// restore.
/// </summary>
public sealed record SessionMapInventorySeed(IReadOnlyList<SessionSeedHolder> Holders, IReadOnlyList<SessionSeedItem> Items)
{
    /// <summary>ARC-COMBAT-024: the seed covers a window of its map (the streamed main map), not the whole map: an item the session
    /// took from the map elsewhere is not in it (<see cref="GameSessionOwner.AttachMapInventory"/>).</summary>
    public bool Window { get; init; }

    public const int MaxItems = 2048;
    public const int MaxHolders = 2048;
    public const int MaxListLength = 512;
}

/// <summary>An item the PC took from the world, with the map it came from and its saved kind.</summary>
public readonly record struct SessionPcItem(string Entity, SessionMapId Origin, SessionItemKind Kind);

/// <summary>An item of the hero's starting kit (ARC-WORLD-015): entity <c>kit:n</c> and its saved kind. Kit items came from
/// no map; in the PC's inventory they precede every item it took from the world.</summary>
public readonly record struct SessionKitItem(string Entity, SessionItemKind Kind);

/// <summary>A made item (ARC-TECHNOLOGY-004): entity <c>made:n</c> and its saved kind. Made items came from no map: the hero makes
/// them from schematics, and since ARC-WORLD-055 the session adds them to NPCs (one numbering); in the hero's inventory they follow
/// the items it took from the world. ARC-WORLD-083: its magick/tech complexity (field 0x60), which the original's object keeps through
/// every move (ledger MC1): an assembly product's from the host's facts for its prototype, 0 (neutral) where the session was given
/// none.</summary>
public readonly record struct SessionMadeItem(string Entity, SessionItemKind Kind, int Complexity = 0)
{
    internal const string Prefix = "made:";

    /// <summary>The number n of <c>made:n</c> (1 or more), or null for any other entity.</summary>
    internal static int? Number(string entity) =>
        entity.StartsWith(Prefix, StringComparison.Ordinal) && int.TryParse(entity.AsSpan(Prefix.Length), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 1 && entity == EntityOf(n) ? n : null;

    internal static string EntityOf(int number) => Prefix + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// ARC-WORLD-055: the items the session added to one NPC's inventory, keyed by the NPC's entity identity (the entity of its
/// home map, so the list follows a companion that visits another map, as the original carries a follower with its items).
/// The items are made items (<c>made:n</c>, numbered with the hero's), in the order they entered the NPC's list; in the NPC's
/// list they follow its seed items. ARC-WORLD-090: <see cref="Container"/> marks the list of a container instead (a merchant's substitute
/// container, which the barter window fills): <see cref="Npc"/> is then the container's entity.
/// </summary>
public sealed record SessionNpcInventory(string Npc, IReadOnlyList<SessionMadeItem> Items)
{
    public bool Container { get; init; }
}

/// <summary>
/// ARC-WORLD-066: the units of an ammunition stack the session tracks: every ammunition item the hero holds or placed, and any
/// other ammunition item whose units the session changed (a seed stack an NPC spent from, a stack an NPC received). Its ammunition
/// type (0..3, the original's tables) and its unit count (0 or more; the original never removes a stack at 0 by itself).
/// </summary>
public readonly record struct SessionAmmoRecord(string Entity, int AmmoType, int Units)
{
    /// <summary>The ammunition types of the original's tables (0x5B32A0, 0x5B32B0): arrows, bullets, charge cells, fuel.</summary>
    public const int AmmoTypes = 4;
    /// <summary>Charge cells (ARC-TECHNOLOGY-007).</summary>
    public const int Cells = 2;
}

/// <summary>
/// ARC-WORLD-071: the coins of an NPC's gold pile the session tracks: a seed pile whose coins it changed, or a pile it created in the
/// NPC's list (a <c>made:n</c> item of the gold prototype). Its coins are 1 or more (a move that empties a pile destroys it, NT1).
/// </summary>
public readonly record struct SessionGoldRecord(string Entity, int Quantity);

/// <summary>
/// ARC-WORLD-071: an item the hero gave an NPC that is not a made item: a kit item (<see cref="Origin"/> null) or an item the PC took
/// from the world, with the map it came from. It stays in the NPC's list (<see cref="SessionNpcInventory"/>) until it leaves it, and an
/// item the hero takes back returns to the list it came from.
/// </summary>
public readonly record struct SessionGivenItem(string Entity, SessionMapId? Origin);

/// <summary>Which of the hero's lists a placed item came from, and goes back to when it is picked up (ARC-WORLD-059). ARC-WORLD-081:
/// <see cref="Created"/> is an item a script created on the ground (create object, action 52); it was in no list and joins the made items
/// when picked up.</summary>
public enum SessionPlacedSource { Kit, Pc, Made, Created }

/// <summary>
/// One of the hero's items the session placed on the ground (ARC-WORLD-059): its entity and kind, the hero's list it came from
/// (<see cref="Origin"/>, the map whose seed lists it, for an item the PC took from the world), and the map and cell it lies on.
/// ARC-WORLD-083: a made item keeps its <see cref="SessionMadeItem.Complexity"/> on the ground (0 for any other source, whose seed
/// answers for a taken item). ARC-WORLD-081: a created item (<see cref="SessionPlacedSource.Created"/>, numbered <c>made:n</c> with the made
/// items) keeps its prototype's complexity; created items have their own budget and no hero is needed for them.
/// </summary>
public sealed record SessionPlacedItem(string Entity, SessionItemKind Kind, SessionPlacedSource Source, SessionMapId? Origin, SessionMapId Map,
    CellCoord Cell, int Complexity = 0);

/// <summary>
/// ARC-SCRIPT-1279 (ledger WO14, WO16): what the session wrote on one item's own fields through the script actions set written start (94, field 0xCB of a written item) and toggle item inventory
/// display (127, bit 0x10 of the item flags, field 0x57): the written start line the item now has (null: the data's), and whether the display bit is flipped against what the data stores (a toggle
/// is an exclusive-or, so the session keeps the parity, not the bit).
/// </summary>
public readonly record struct SessionItemFieldWrites(int? WrittenStart, bool DisplayFlipped)
{
    public bool IsEmpty => WrittenStart is null && !DisplayFlipped;
}

/// <summary>One item's written fields in a save (the <c>inventory</c> section's <c>itemFields</c>, schema 94).</summary>
public sealed record SessionItemFieldRecord(string Entity, SessionItemFieldWrites Writes);

/// <summary>ARC-RES-1441: the slot (a cell of the holder's grid, 0..959) the arrangement at a window's open gave one item of a seed holder's list.</summary>
public readonly record struct SessionHolderSlot(string Item, int Slot);

/// <summary>ARC-SCRIPT-2594 (schema 105): the tile an item last lay on after the session dropped it, kept after a pickup (the item's location field).</summary>
public sealed record SessionItemDrop(string Entity, Arcanum.Simulation.Movement.CellCoord Cell);

/// <summary>ARC-RES-1441 (schema 95): the arranged slots of one seed holder (a container or an NPC of a map's seed) in a save, by item entity in ordinal order; never empty.</summary>
public sealed record SessionHolderSlots(string Holder, IReadOnlyList<SessionHolderSlot> Slots);

/// <summary>
/// Saved inventory state: the PC's gold (ARC-WORLD-015: the hero's starting coins; 0 without a hero), the hero's starting
/// kit in kit number order, the items the PC took from the world in the order they entered its list, (ARC-TECHNOLOGY-004) the
/// items the hero made from schematics or took from an NPC that held made items, in the order they entered its list,
/// (ARC-WORLD-055) the made items the session added to NPCs, by NPC entity in ordinal order, and (ARC-WORLD-059) the hero's items
/// the session placed on the ground, in the order they were placed, and (ARC-WORLD-066) the ammunition stacks it tracks, by entity
/// in ordinal order.
/// </summary>
public sealed class SessionInventoryState
{
    internal SessionInventoryState(int gold, SessionKitItem[] kit, SessionPcItem[] pc, SessionMadeItem[] made, SessionNpcInventory[] npcs,
        SessionPlacedItem[] placed, SessionAmmoRecord[]? ammo = null, SessionGivenItem[]? given = null, SessionGoldRecord[]? piles = null,
        SessionItemScriptSlot[]? scriptSlots = null, SessionItemWeightRecord[]? weights = null,
        string[]? identified = null, int lastDiscardedMade = 0, SessionHeroGridItem[]? grid = null, SessionGeneratedContainer[]? generated = null,
        SessionNpcWear[]? npcWorn = null)
    {
        NpcWorn = Array.AsReadOnly(npcWorn ?? []);
        Generated = Array.AsReadOnly(generated ?? []);
        Grid = Array.AsReadOnly(grid ?? []);
        Identified = Array.AsReadOnly(identified ?? []);
        LastDiscardedMade = lastDiscardedMade;
        ScriptSlots = Array.AsReadOnly(scriptSlots ?? []);
        Ammo = Array.AsReadOnly(ammo ?? []);
        Weights = Array.AsReadOnly(weights ?? []);
        Given = Array.AsReadOnly(given ?? []);
        Piles = Array.AsReadOnly(piles ?? []);
        Gold = gold;
        Kit = Array.AsReadOnly(kit);
        Pc = Array.AsReadOnly(pc);
        Made = Array.AsReadOnly(made);
        Npcs = Array.AsReadOnly(npcs);
        Placed = Array.AsReadOnly(placed);
    }

    public int Gold { get; }
    public IReadOnlyList<SessionKitItem> Kit { get; }
    public IReadOnlyList<SessionPcItem> Pc { get; }
    public IReadOnlyList<SessionMadeItem> Made { get; }
    public IReadOnlyList<SessionNpcInventory> Npcs { get; }
    public IReadOnlyList<SessionPlacedItem> Placed { get; }
    public IReadOnlyList<SessionAmmoRecord> Ammo { get; }
    /// <summary>ARC-WORLD-071: the kit and taken items the hero gave NPCs, by entity in ordinal order.</summary>
    public IReadOnlyList<SessionGivenItem> Given { get; }
    /// <summary>ARC-WORLD-071: the gold piles whose coins the session tracks, by entity in ordinal order.</summary>
    public IReadOnlyList<SessionGoldRecord> Piles { get; }
    /// <summary>ARC-SCRIPT-042: the item script slots runs changed, by entity in ordinal order and then by point.</summary>
    public IReadOnlyList<SessionItemScriptSlot> ScriptSlots { get; }
    /// <summary>ARC-WORLD-085: the weight facts of the objects the session tracks, by entity in ordinal order (rows with a non-zero
    /// weight or adjustment only).</summary>
    public IReadOnlyList<SessionItemWeightRecord> Weights { get; }
    /// <summary>ARC-UI-019: the slots of the hero's items in its inventory grid, in slot order.</summary>
    public IReadOnlyList<SessionHeroGridItem> Grid { get; }
    /// <summary>ARC-WORLD-090: the items the session marked identified (item flag 0x1, a barter window's open and sale), by entity in
    /// ordinal order.</summary>
    public IReadOnlyList<string> Identified { get; }
    /// <summary>ARC-WORLD-094: the highest made number of a made item a regeneration discarded without a deleted-item record (0 when
    /// none), so a new made item never takes a discarded one's number.</summary>
    public int LastDiscardedMade { get; }
    /// <summary>ARC-WORLD-100: the containers with flag 0x200 the session generated once (their source and flag cleared, ledger RK10), by
    /// map and then entity in ordinal order.</summary>
    public IReadOnlyList<SessionGeneratedContainer> Generated { get; }
    /// <summary>ARC-WORLD-103: the worn items of the NPCs the session dressed (a regeneration's best-items wield, ledger RK15), by NPC entity
    /// in ordinal order; for such an NPC they replace the inventory locations of its map data.</summary>
    public IReadOnlyList<SessionNpcWear> NpcWorn { get; }

    /// <summary>ARC-SCRIPT-1279 (schema 94): the item fields scripts wrote (written start, inventory display bit), by entity in ordinal order; no row is empty.</summary>
    public IReadOnlyList<SessionItemFieldRecord> ItemFields { get; init; } = [];

    /// <summary>ARC-SCRIPT-1279: how many items carry written fields at once (two full lists, many times over).</summary>
    public const int MaxItemFields = 16384;

    /// <summary>ARC-SCRIPT-2594 (schema 105, ledger IV8): the tile of each item the session put on the ground and a pickup took up again, by entity in ordinal order (its location field in the original).</summary>
    public IReadOnlyList<SessionItemDrop> LastDrops { get; init; } = [];

    /// <summary>ARC-RENDER-4176 (schema 110, ledger BA1, BA2, BA10): the NPCs whose body-armour slot the session changed (a record gave it another item than it held), by entity in ordinal
    /// order: the wield hooks wrote their body art then, so it stays what the worn item (or none) gives even once the slot holds again what the map data lists. An older save holds none.</summary>
    public IReadOnlyList<string> NpcBodyArt { get; init; } = [];

    /// <summary>The NPCs the session dressed in an item with light flags, by entity in ordinal order: the light recalculation 0x467E80 wrote their light fields
    /// then, so an NPC that wears no light item any more is dark and does not get the light of its map data back (ARC-RENDER-6242, schema 116, ledger RM3d). An older save holds none.</summary>
    public IReadOnlyList<string> NpcWornLight { get; init; } = [];

    /// <summary>The key rings that hold a key, wherever they are, by entity in ordinal order (schema 117, ledger LB20): a ring without a row is empty.</summary>
    public IReadOnlyList<SessionKeyRingRecord> KeyRings { get; init; } = [];

    /// <summary>How many key rings with keys a session keeps (the installed data places 9 at most, many times over).</summary>
    public const int MaxKeyRings = 1024;

    /// <summary>ARC-RES-1441 (schema 95): the slots the arrangement at the open of a loot, steal or See Contents window gave the items of seed holders, by holder entity in ordinal order
    /// (<c>InventoryDomain.SlotsOf</c>); no row is empty.</summary>
    public IReadOnlyList<SessionHolderSlots> HolderSlots { get; init; } = [];

    /// <summary>ARC-RES-1441: how many holders keep arranged slots at once (as many as the dressed NPCs may, many times over).</summary>
    public const int MaxHolderSlots = 4096;

    /// <summary>ARC-WORLD-090: how many identified items a session keeps (two full lists, a merchant's and its container's, many times over).</summary>
    public const int MaxIdentified = 16384;
    /// <summary>ARC-WORLD-100: how many generated-once containers a session keeps (116 installed, many times over).</summary>
    public const int MaxGenerated = 4096;
    /// <summary>ARC-WORLD-103: how many dressed NPCs a session keeps (238 installed NPCs have an inventory source, many times over).</summary>
    public const int MaxNpcWorn = 4096;
}

public sealed record SessionInventoryItem(string Entity, SessionItemFacts Facts);

/// <summary>ARC-WORLD-100: a container with flag 0x200 the session generated once: its map and entity.</summary>
public readonly record struct SessionGeneratedContainer(SessionMapId Map, string Entity);

public sealed record SessionGroundItem(SessionInventoryItem Item, CellCoord Cell);

public sealed record SessionHolderInventory(string Entity, SessionHolderKind Kind, bool Dead, IReadOnlyList<SessionInventoryItem> Items);

/// <summary>ARC-WORLD-3118: an NPC holder's list and the attached map whose seed lists it (a companion carried to another map: its home map).</summary>
public readonly record struct SessionNpcHolder(SessionMapId Map, SessionHolderInventory Holder);

/// <summary>Detached current inventory of one attached map: its seed without the items the PC has taken or the session deleted,
/// each NPC holder's list followed by the made items the session added to that NPC (ARC-WORLD-055).</summary>
public sealed class SessionMapInventory
{
    internal SessionMapInventory(SessionMapId map, SessionGroundItem[] ground, SessionHolderInventory[] holders, SessionJunkPileInventory[]? junkPiles = null)
    {
        JunkPiles = Array.AsReadOnly(junkPiles ?? []);
        Map = map;
        Ground = Array.AsReadOnly(ground);
        Holders = Array.AsReadOnly(holders);
    }

    public SessionMapId Map { get; }
    /// <summary>Ground items in seed order.</summary>
    public IReadOnlyList<SessionGroundItem> Ground { get; }
    /// <summary>Holders in seed order, each list in its current order.</summary>
    public IReadOnlyList<SessionHolderInventory> Holders { get; }
    /// <summary>ARC-WORLD-063: the junk piles the session made on this map, in the order they were made, each with its items in the
    /// pile's order; an item in a pile is not in <see cref="Ground"/>.</summary>
    public IReadOnlyList<SessionJunkPileInventory> JunkPiles { get; }
}

/// <summary>
/// The PC's insert check (0x466510: carry weight, the Technophobia background against technology items,
/// free inventory room). It depends on the created character and its own items, which the session does not own, so the
/// host answers it per item.
/// </summary>
public enum SessionInsertVerdict { Accepted, TooHeavy, TechnologyRefused, NoRoom }

public delegate SessionInsertVerdict SessionInsertCheck(SessionInventoryItem item);

/// <summary>
/// Outcome of an item transfer. <see cref="Item"/> names the moved item (for negative IN, the one found); <see cref="Verdict"/>
/// is the insert check's answer when it ran (also on an <see cref="GameSessionFailure.InsertRefused"/> refusal).
/// </summary>
public readonly record struct InventoryMutationResult(GameSessionDisposition Disposition, GameSessionFailure Failure,
    string? Item, SessionInsertVerdict? Verdict, GameSessionVersion Version)
{
    /// <summary>ARC-SCRIPT-013: the item's insert-item script run, when one ran (also on a refusal of its effects).</summary>
    public ScrRunResult? InsertScript { get; init; }
    private readonly IReadOnlyList<SessionScriptMessage>? _messages;
    private readonly IReadOnlyList<SessionItemScriptRun>? _scripts;

    /// <summary>The lines the transfer's scripts printed, in order, for the host to show; empty when none.</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get => _messages ?? Array.Empty<SessionScriptMessage>(); init => _messages = value; }

    /// <summary>ARC-SCRIPT-041: every item script run of the transfer, in order (also on a refusal); empty without a script host.</summary>
    public IReadOnlyList<SessionItemScriptRun> Scripts { get => _scripts ?? Array.Empty<SessionItemScriptRun>(); init => _scripts = value; }

    /// <summary>ARC-SCRIPT-041: the point whose script returned skip default (<see cref="SessionScriptPoint.Get"/> or
    /// <see cref="SessionScriptPoint.Transfer"/>), so the item did not move; <see cref="Item"/> is null then, and the disposition is
    /// Changed only when that run wrote global flags.</summary>
    public int? DeclinedBy { get; init; }

    /// <summary>ARC-SCRIPT-3232 (ledger NT1, NT2): the move made a new pile or stack that its recipient refused (the get script skipped the default, <see cref="DeclinedBy"/>, or the insert check answered <see cref="Verdict"/>) and left on the tile where it was made (the hero's for the hero's
    /// stack); the call still reports success (<see cref="Item"/> names it, the source is changed, a payment stands).</summary>
    public bool OnTile { get; init; }

    /// <summary>ARC-WORLD-1283 (ledger NT2, VP5): the item message number the original shows to the PC when a transfer refuses at the item's remove check
    /// (0x466DA0: the no-drop flag, code 11; the message is item.mes 100 + code, <see cref="GameSessionOwner.NoDropMessage"/>, through 0x4673F0), set on that refusal
    /// whether the hero is the source or the recipient. A dialog <c>IN -name</c> that ends this way is <see cref="GameSessionDisposition.Changed"/> (the item laid at the PC's
    /// tile, as the original does after any transfer that did not end with the PC) and carries the number too; null otherwise.</summary>
    public int? PcMessage { get; init; }

    private readonly IReadOnlyList<SessionItemTriggerResult>? _itemSpells;

    /// <summary>ARC-MAGIC-022: what the item trigger host's executors did after the move (the pickup 0x4CBAA0 of an item the hero got,
    /// the removal's steps of an item it gave away); empty without a host.</summary>
    public IReadOnlyList<SessionItemTriggerResult> ItemSpells { get => _itemSpells ?? Array.Empty<SessionItemTriggerResult>(); init => _itemSpells = value; }
}

/// <summary>ARC-SCRIPT-041: one item script run of a transfer: the attachment point, the attachee's entity (the item, or
/// <see cref="SessionEventKinds.PlayerEntity"/> for the recipient's transfer script) and the dispatcher's result.</summary>
public sealed record SessionItemScriptRun(int Point, string Attachee, ScrRunResult Run);

/// <summary>A line a script printed (ARC-SCRIPT-013): the DLG line of <paramref name="Script"/>, the print action's second
/// number and the text the host built.</summary>
public sealed record SessionScriptMessage(int Script, int Line, int Kind, string Text);

public enum SessionPrintedLineStatus
{
    /// <summary>Show <see cref="SessionPrintedLine.Text"/>.</summary>
    Shown,
    /// <summary>The script's DLG is missing or keeps no record: the original's load fails and nothing is printed (ledger IS2).</summary>
    NoDialog,
    /// <summary>The line would do more than show text (an action field, generated text), cannot be decoded, or its DLG
    /// cannot be read here (a file the original might still load); the transfer is refused before any effect.</summary>
    Unsupported,
}

public sealed record SessionPrintedLine(SessionPrintedLineStatus Status, string Text, string Detail);

/// <summary>
/// ARC-SCRIPT-013: what the session needs from the host to run an item's insert-item script on a transfer. The dispatcher
/// reads the game through the <see cref="IScrHost"/> part (the item's slot, the script files, the session's global flags,
/// the player); <see cref="PrintedLine"/> reads the DLG line a print-line action shows (see
/// <see cref="Arcanum.Scripting.Scr.ScrPrintedLine"/>). Every call only reads; the session applies the run.
/// </summary>
public interface ISessionItemScriptHost : IScrHost
{
    SessionPrintedLine PrintedLine(int script, int line);

    /// <summary>
    /// ARC-SCRIPT-4017 (ledger IV94): the script points of the row of a map item the shown map's rows do not hold but the host reads (an item carried from another map or another window of the main map, read by identity; the original moves one
    /// object with its scripts and runs them on every map). With an answer the host's <see cref="IScrHost.Slot"/> answers that row's slots for the item, so its item-event scripts run here. Null when the shown rows hold the item, or the host
    /// reads no row of it: the session then keeps to the rows of its attached seeds, and refuses a script of another map's row.
    /// </summary>
    IReadOnlyList<int>? CarriedRowPoints(string item) => null;

    /// <summary>ARC-SCRIPT-3787 (DF5): whether the item's wield-off slot is the installed one that undoes nothing and the data rules fix it (the host reads its slot as empty); the session then takes off
    /// the entries <see cref="Arcanum.Data.Fixes.ItemWieldOffFix"/> names when the item is taken off.</summary>
    bool WieldOffTakesEffectsOff(string item) => false;

    /// <summary>
    /// ARC-AI-1655 (ledger IS2): the same line for a run whose triggerer is an NPC, not the PC (an NPC's ground pickup runs the item's get and insert-item scripts with the NPC as the triggerer): the original picks the text or the alternate text by
    /// the triggerer's gender when it is a critter. A host that does not know the NPC's gender answers a line whose two texts agree and is otherwise <see cref="SessionPrintedLineStatus.Unsupported"/> (the session then refuses the pickup); the default
    /// reads no line.
    /// </summary>
    SessionPrintedLine PrintedLineForNpc(int script, int line) => new(SessionPrintedLineStatus.Unsupported, string.Empty, "this host does not read a line for an NPC triggerer");

    /// <summary>
    /// ARC-SCRIPT-2811 (ledger NM4): the line of a print-line action with the objects of its context: <paramref name="triggerer"/> names <c>@pcname@</c> (an NPC triggerer by its not-yet-met description) and
    /// <paramref name="attachee"/> <c>@npcname@</c> (the item the script is attached to, by its shown name). A host that reads those names answers a line naming them; the default is <see cref="PrintedLineForNpc"/> or
    /// <see cref="PrintedLine"/> (a line naming either is then <see cref="SessionPrintedLineStatus.Unsupported"/>).
    /// </summary>
    SessionPrintedLine PrintedLineOf(int script, int line, ScrObjectRef? triggerer, ScrObjectRef? attachee, bool npcTriggerer) => npcTriggerer ? PrintedLineForNpc(script, line) : PrintedLine(script, line);

    /// <summary>ARC-SCRIPT-042: the rule of an effect number an add-effect action names (<see cref="SessionEffectDefinition.FromRule"/> of
    /// the module's effect rule), or null when the host has none; the session then refuses the move.</summary>
    SessionEffectDefinition? EffectDefinition(int number) => null;

    /// <summary>ARC-SCRIPT-3786 (ledger BC2, BC4): the effect rule an add blessing or add curse action of <paramref name="number"/> gives, or null when the host has none; the session then refuses the move.</summary>
    SessionEffectDefinition? BlessingEffect(SessionBlessingKind kind, int number) => null;

    /// <summary>ARC-SCRIPT-042: the identified test of an object (<see cref="IScrItemQueries.IsIdentified"/>), or null when the host does
    /// not know it; the session then refuses the move.</summary>
    bool? IsIdentified(ScrObjectRef obj) => null;

    /// <summary>
    /// ARC-SCRIPT-4380 (ledger IAT22), ARC-SCRIPT-4671: one item event's run, whose options apply at its line what the host can, as the
    /// original's actions write inside the action (IAD1): the shown map's use host's immediate options for the item the script is attached to.
    /// What they leave collected the session writes as the run ends, before the next run (<see cref="ISessionImmediateItemRun.ApplyHandUps"/>).
    /// <paramref name="addAward"/> takes the experience awards the run's quest writes give. Every host answers; the default applies nothing
    /// inside a line. Dispose the answer when the run is over.
    /// </summary>
    ISessionImmediateItemRun BeginImmediateRun(ScrRuleProfile rules, ScrAdmissionSet admission, ScrObjectRef item, Action<SessionExperienceAward> addAward, string? npcHolder = null) =>
        new CollectedItemRun(rules, admission);
}

/// <summary>ARC-SCRIPT-4671: the run of a host that applies nothing inside a line: the session writes the whole run as it ends.</summary>
public sealed class CollectedItemRun(ScrRuleProfile rules, ScrAdmissionSet admission) : ISessionImmediateItemRun
{
    public ScrRunOptions Options { get; } = new() { Rules = rules, Admission = admission };
    public bool Applied => false;
    public bool Failed => false;
    public void Dispose() { }
}

/// <summary>ARC-SCRIPT-4380: one item event's run applied at its lines (<see cref="ISessionItemScriptHost.BeginImmediateRun"/>). What applied stays applied whatever the run comes to (IAD4).</summary>
public interface ISessionImmediateItemRun : IDisposable
{
    /// <summary>The options of the run: each applicable request applies as its line runs.</summary>
    ScrRunOptions Options { get; }

    /// <summary>Whether any request applied at its line (the session then changed even when the run collected nothing).</summary>
    bool Applied { get; }

    /// <summary>Whether a request began to apply at its line and failed: the run is refused, the lines before it stay applied.</summary>
    bool Failed { get; }

    /// <summary>ARC-SCRIPT-4377: the applier's reason for the request that failed at its line, when it gave one.</summary>
    string? FailedWhy => null;

    /// <summary>ARC-SCRIPT-4671: why the run cannot be finished over what it left collected, when it needs the map's objects and the host has
    /// none (the session then refuses the run by that name); null when it can.</summary>
    string? LeftoverRefusal(ScrEffects effects) => null;

    /// <summary>ARC-SCRIPT-4671: the session has written the run: the host applies what was handed up to it
    /// (<see cref="GameSessionOwner.TakeItemScriptHandUps"/>) now, so the next run reads it. A host that applies none leaves them queued.</summary>
    void ApplyHandUps() { }
}

/// <summary>ARC-SCRIPT-013: how a transfer runs an item's insert-item script; ARC-SCRIPT-042: and an equipment move its item events.</summary>
public static class SessionItemScripts
{
    /// <summary>ARC-SCRIPT-3597: the object-state actions the host applies after the commit (the shown map's use host's; ARC-SCRIPT-3587: a thrown item's run admits the same). Declared before <see cref="OwnAdmission"/>, whose initializer reads it.</summary>
    public static IReadOnlyList<int> HandedUpObjectActions { get; } =
    [
        ScrCatalogue.Action.MakeFollow, ScrCatalogue.Action.CritterDisband, ScrCatalogue.Action.SetReaction, ScrCatalogue.Action.AdjustReaction, ScrCatalogue.Action.Attack,
        ScrCatalogue.Action.TransferItem, ScrCatalogue.Action.SetDayStandpoint, ScrCatalogue.Action.SetNightStandpoint, ScrCatalogue.Action.SetDayStandpointEx,
        ScrCatalogue.Action.SetNightStandpointEx, ScrCatalogue.Action.CastSpell, ScrCatalogue.Action.CastSpellOn, ScrCatalogue.Action.CastFreeSpell,
        ScrCatalogue.Action.CastUnresistableSpellBy, ScrCatalogue.Action.CastFreeUnresistableSpell, ScrCatalogue.Action.CastUnresistableSpellOn, ScrCatalogue.Action.StopSpellOnObject,
        ScrCatalogue.Action.SetLockState, ScrCatalogue.Action.ToggleOpenClosed, ScrCatalogue.Action.ToggleInvulnerability, ScrCatalogue.Action.Kill, ScrCatalogue.Action.Destroy,
        ScrCatalogue.Action.Damage, ScrCatalogue.Action.DamageUnresistable, ScrCatalogue.Action.HealHitPoints, ScrCatalogue.Action.HealFatigue, ScrCatalogue.Action.HealPoison,
        ScrCatalogue.Action.PerformAnimation, ScrCatalogue.Action.BecomeProne, ScrCatalogue.Action.WalkTo, ScrCatalogue.Action.RunTo, ScrCatalogue.Action.StopAttacking,
        ScrCatalogue.Action.StealCoins, ScrCatalogue.Action.CreateItem, ScrCatalogue.Action.SetWrittenStart, ScrCatalogue.Action.DestroyItemNamed,
        ScrCatalogue.Action.ToggleItemInventoryDisplay, ScrCatalogue.Action.GiveSpellMastery, ScrCatalogue.Action.SetFaction,
    ];

    /// <summary>
    /// ARC-SCRIPT-3893 (#3526): the set of an item event's runs while the host has a world service (<see cref="ISessionItemWorldHost.WorldService"/>): the whole interpreter set. The session answers what it plans in the move
    /// and the world service the rest; an effect a move cannot apply refuses the move. ARC-SCRIPT-4067: without adjust gold (35), which no item event reaches (ledger MSC13): a move
    /// cannot change the gold, so that line fails alone.
    /// </summary>
    public static ScrAdmissionSet Admission { get; } = new("latest-item-events", ScrAdmissionSet.Latest.Conditions, ScrAdmissionSet.Latest.Actions.Where(a => a != ScrCatalogue.Action.AdjustGold),
        ScrAdmissionSet.Latest.ValueKinds, ScrAdmissionSet.Latest.FocusKinds, ScrAdmissionSet.Latest.CounterIndexWraps);

    /// <summary>
    /// The commands an item event's script may use without a world service: <see cref="ScrAdmissionSet.S6"/> without the dialog action (no
    /// conversation starts from a transfer), with the story-state actions (get and set story state, 42 and 43, ARC-SCRIPT-2375: the session's story-state number, raised in the move's revision), set rumor (50) and rename (92, an item of the move); ARC-MAGIC-041 (TI8) keeps the
    /// deferred calls, call script in (54) and remove script call (125), which the move schedules and removes in the session's event queue as it
    /// commits (<c>ItemScriptRuns.Commit</c>); ARC-SCRIPT-3586 adds create object (52), toggle sector blocked (106), start schematic UI (129), use ammunition units (135) and set auto level scheme (139), which the host applies after the commit
    /// (<see cref="GameSessionOwner.TakeItemScriptHandUps"/>); ARC-SCRIPT-042 adds the item-effect commands of <see cref="ScrAdmissionSet.S14"/>:
    /// the identified and rewielding conditions, add and remove effect, call-ex, the magick-tech adjustment, play script eye candy and play
    /// sound (82; the eye candy and the sound stay in the runs' effects for the host to show and play); ARC-DEV-152 adds the value kinds of the
    /// script stores (<see cref="ScrAdmissionSet.StoreValueKinds"/>: global variables, the hero's variables and flags, read and written as the
    /// move's global flags are); ARC-DEV-366 adds get stat (33, ledger GS1), which the session answers for the hero from the effect list the
    /// move's earlier runs left (the tech books' insert script reads the holder's intelligence, XA9); ARC-SCRIPT-2335 (ledger IV1–IV8) adds the loop for, loop end and loop break
    /// (18 to 20), the looped-object and container vicinity focus kinds (10, 17, 18), the name condition (20) and change art number (59), which the display-case scripts of the temple
    /// items use, answered by <see cref="ISessionItemWorldHost"/>; ARC-SCRIPT-2336 (ledger FK8) adds the follower focus kinds every follower and any follower (2, 3: the triggerer's direct followers, answered by
    /// the same world part); ARC-SCRIPT-2346 (ledger IV9–IV11) adds toggle state (56), which flips the off flag of an item of the move (the attachee in the installed scripts).; ARC-SCRIPT-2347 (IV13–IV16) adds assign object (15, with the run's object variables as the focus kind 11), get object type (34), the quest state condition (6) and obj is dead (22), which the same part answers
    /// (as the use host reads them), and monster generator disabled (46), which the session answers from its generator table (IV13–IV15); ARC-SCRIPT-2374 (IV18–IV21) adds set PC quest state (16) and give quest experience (63), which the session applies in the move's own revision
    /// (a request for a PC only; at most one experience award, which may raise a level: the host takes its level-up messages and follower step, ARC-SCRIPT-2394, and a stat or power ratio read after it refuses the move).; ARC-SCRIPT-2376 (IV25) adds the scenery and critter vicinity kinds (15, 16, 8, 9: loop for and the like, the scan around the attachee item's location, answered by the same part)
    /// with call script in (54), already kept, into a dialog script. A script outside it refuses the move.
    /// ARC-SCRIPT-2378 (IV32–IV35) adds toggle monster generator (110), which the session applies to its generator table in the move's own revision.
    /// ARC-SCRIPT-2426 (IV36–IV39) adds distance between (71), which the host's world part answers by the locations of its two objects (<see cref="ISessionItemWorldHost.LocationOf"/>); an object it cannot place refuses the move.
    /// ARC-SCRIPT-2432 (IV40–IV43) adds change script (99): the run's own attachee and point are the run's result as before; any other object's slot is kept by the host's plan (<see cref="ISessionItemWorldHost.PlanObjectSlot"/>: a critter of the shown map with the loaded
    /// element), planned in the move's own revision, and a move that changes an object the host cannot keep is refused.
    /// ARC-SCRIPT-2375 (ledger IV28–IV31) adds get story state (42), set story state (43), set rumor (50) and rename (92), which the runs plan in the move (the story number and the rumor the PC learns, the name number of an item of the move).
    /// ARC-SCRIPT-2377 (ledger IV44–IV46) adds random (37, drawn from the session's own generator in the move: the draws are kept with the move), get social class and get origin (38, 39: the host's world part answers them from the object's row) and grant fate point (117: the hero's
    /// point, raised in the move's own revision).
    /// ARC-SCRIPT-3597 (ledger IV55) adds every other object-state action the use host applies (destroy 68, set written start 94, toggle item inventory display 127, the item actions, kill and the rest): the session hands these requests up
    /// and the host applies them after the commit through the shared applier, checked before the commit by the world host. Destroy of the item of an insert-item run (IV47, #2593) is refused by that check.
    /// ARC-SCRIPT-3786 (ledger TZ34) adds call script (7), the conditions obj has blessing and obj has curse (8, 9) and add and remove blessing and curse (25 to 28), which the runs plan on the hero's lists and effect list in the move
    /// (the altars' transfer scripts and the wield-off 30011).
    /// ARC-SCRIPT-3015 (ledger TZ29) adds get magick-tech adjustment (80), which the wield-off 30077 asks without an extra object (the interpreter answers it; a target that is there is not answered by this host and refuses the move).
    /// ARC-SCRIPT-3893 adds the clock actions (96 to 98, 105), which the session answers from its clock (script 1309's insert-item run reads the hour).
    /// ARC-SCRIPT-3598 (ledger IV56) adds use item with skill (79), teleport (44) and fade and teleport (102): handed up beside the run's effects, checked before the commit by the world host and applied by it after the commit.
    /// </summary>
    public static ScrAdmissionSet OwnAdmission { get; } = new("S14-item",
        ScrAdmissionSet.S6.Conditions.Concat([ScrCatalogue.Condition.Identified, ScrCatalogue.Condition.ItemsBeingRewielded, ScrCatalogue.Condition.IsNamed,
            ScrCatalogue.Condition.PcQuestState, ScrCatalogue.Condition.IsDead, ScrCatalogue.Condition.MonsterGenDisabled, ScrCatalogue.Condition.HasBlessing, ScrCatalogue.Condition.HasCurse]),
        ScrAdmissionSet.S6.Actions.Where(action => action is not ScrCatalogue.Action.Dialog)
            .Concat([ScrCatalogue.Action.SetRumor, ScrCatalogue.Action.Rename, ScrCatalogue.Action.AddEffect, ScrCatalogue.Action.RemoveEffect, ScrCatalogue.Action.CallScriptEx,
                ScrCatalogue.Action.MagickTechAdjustment, ScrCatalogue.Action.PlayScriptEyeCandy, ScrCatalogue.Action.PlaySound, ScrCatalogue.Action.GetStat,
                ScrCatalogue.Action.LoopFor, ScrCatalogue.Action.LoopEnd, ScrCatalogue.Action.LoopBreak, ScrCatalogue.Action.ChangeArtNumber, ScrCatalogue.Action.ToggleState,
                ScrCatalogue.Action.AssignObject, ScrCatalogue.Action.GetObjectType, ScrCatalogue.Action.SetPcQuestState, ScrCatalogue.Action.GiveQuestExperience, ScrCatalogue.Action.ToggleMonsterGenerator, ScrCatalogue.Action.ChangeScript, ScrCatalogue.Action.DistanceBetween,
                ScrCatalogue.Action.Random, ScrCatalogue.Action.GetSocialClass, ScrCatalogue.Action.GetOrigin, ScrCatalogue.Action.GrantFatePoint,
                ScrCatalogue.Action.PlaySoundOn, ScrCatalogue.Action.PlaySoundScheme, ScrCatalogue.Action.ShowBook, ScrCatalogue.Action.ShowPicture, ScrCatalogue.Action.ShowPlaque,
                ScrCatalogue.Action.Fade, ScrCatalogue.Action.EndGame, ScrCatalogue.Action.CreateObject, ScrCatalogue.Action.ToggleSectorBlocked, ScrCatalogue.Action.StartSchematicUi, ScrCatalogue.Action.UseAmmoUnits,
                ScrCatalogue.Action.SetAutoLevelScheme, ScrCatalogue.Action.GetMagickTechAdjustment,
                ScrCatalogue.Action.UseItemWithSkill, ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport,
                ScrCatalogue.Action.GetDaySinceStartup, ScrCatalogue.Action.GetCurrentHour, ScrCatalogue.Action.GetCurrentMinute, ScrCatalogue.Action.GetHoursSinceStartup,
                ScrCatalogue.Action.CallScript, ScrCatalogue.Action.AddBlessing, ScrCatalogue.Action.RemoveBlessing, ScrCatalogue.Action.AddCurse, ScrCatalogue.Action.RemoveCurse])
            .Concat(HandedUpObjectActions),
        ScrAdmissionSet.S6.ValueKinds.Concat(ScrAdmissionSet.StoreValueKinds),
        ScrAdmissionSet.S6.FocusKinds.Concat([ScrFocusKind.CurrentLoopedObject, ScrFocusKind.EveryContainerInVicinity, ScrFocusKind.AnyContainerInVicinity,
            ScrFocusKind.LocalObject, ScrFocusKind.EveryFollower, ScrFocusKind.AnyFollower,
            ScrFocusKind.EverySceneryInVicinity, ScrFocusKind.AnySceneryInVicinity, ScrFocusKind.EveryoneInVicinity, ScrFocusKind.AnyoneInVicinity]));

    /// <summary>ARC-SCRIPT-042: how many item script slots a session keeps (<see cref="GameSessionLimits.PolicyMaxPcItems"/> items with
    /// all eight item event points each).</summary>
    public const int MaxStoredSlots = GameSessionLimits.PolicyMaxPcItems * 8;

    /// <summary>
    /// ARC-SCRIPT-042, WE1: the cause an add-effect action names, as the original numbers its causes (race 0, bless 3, curse 4 and
    /// gender 9 read in the executable's callers of the effect add; the others in the same order: background 1, class 2, item 5,
    /// spell 6, injury 7, tech 8); null for any other number.
    /// </summary>
    public static EffectCause? Cause(int code) => code switch
    {
        0 => EffectCause.Race, 1 => EffectCause.Background, 2 => EffectCause.Class, 3 => EffectCause.Bless, 4 => EffectCause.Curse,
        5 => EffectCause.Item, 6 => EffectCause.Spell, 7 => EffectCause.Injury, 8 => EffectCause.Tech, 9 => EffectCause.Gender,
        _ => null,
    };
}

/// <summary>The items no seed shows (taken, made or deleted), by entity. ARC-COMBAT-5707: <see cref="Changing"/> is told an item before it enters or leaves the set, which takes a map item out of its holder's list or puts it back.</summary>
internal sealed class TakenItems : IReadOnlyCollection<string>
{
    private readonly HashSet<string> _items = new(StringComparer.Ordinal);

    internal Action<string>? Changing { get; set; }

    public int Count => _items.Count;

    public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    internal bool Contains(string entity) => _items.Contains(entity);

    /// <summary>Counts the entries and exits, each after it is made (<see cref="InventoryDomain.HolderWrites"/>).</summary>
    internal long Writes { get; private set; }

    internal bool Add(string entity)
    {
        if (_items.Contains(entity)) return false;
        Changing?.Invoke(entity);
        _items.Add(entity);
        Writes++;
        return true;
    }

    internal bool Remove(string entity)
    {
        if (!_items.Contains(entity)) return false;
        Changing?.Invoke(entity);
        _items.Remove(entity);
        Writes++;
        return true;
    }
}
