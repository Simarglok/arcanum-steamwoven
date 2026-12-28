using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using GamepadLab.Core;

namespace Arcanum.World;

/// <summary>ARC-WORLD-096: a rectangle in area pixels (the AREA plan's drawing space).</summary>
public readonly record struct AreaPixelRect(double X, double Y, double Width, double Height)
{
    /// <summary>The restock's screen test (0x463CC0..0x463D1B): the rectangles overlap, strictly on every side.</summary>
    public bool Meets(AreaPixelRect other) =>
        X < other.X + other.Width && Y < other.Y + other.Height && other.X < X + Width && other.Y < Y + Height;
}

/// <summary>ARC-WORLD-096: what the viewer shows, for the restock host: the shown map, the game window in area pixels at the viewer's
/// zoom (null when no map is shown; the screen test), the window's size at zoom 1 (the merchant search's area, which a display zoom
/// must not change) and an object's drawn rectangle on the shown map.</summary>
public interface IAreaRestockScreen
{
    int? ShownMap { get; }
    AreaPixelRect? GameWindow { get; }
    (double Width, double Height) WindowSize { get; }
    /// <summary>The union of the drawn rectangles of the object's T0 body on the shown map, or null when it draws none.</summary>
    AreaPixelRect? BodyRect(Arcanum.Data.Area.AreaObjectKey key);
}

/// <summary>
/// ARC-WORLD-096: the AREA viewer's restock host (the original's live objects for the restock event, ledger RK1–RK9; contract
/// docs/world/barter-runtime.md). It reads the holders' T0 restock fields and persistent items from the inventory maps, death and the PC
/// leader from the session, the screen from the viewer, the inventory sources and item prototypes from the barter data (null when they
/// failed to load: every set is <see cref="SessionRestockSetStatus.Unsupported"/>, so a restock keeps the lists, and no item is known); the
/// <see cref="AreaEventWorld"/> answers <see cref="ISessionRestockWorld"/> through it. NPC positions are the cells the AI host has them on
/// (<see cref="AreaInventoryHost.NpcLiveCell"/>, ARC-WORLD-2357), else their T0 cells.
/// </summary>
public sealed class AreaRestockHost
{
    private readonly GameSessionOwner _session;
    private readonly AreaInventoryHost _inventory;
    private readonly AreaBarterData? _data;
    private readonly IAreaRestockScreen _screen;
    // ARC-RENDER-3418: a map row's combat fields are read once; the row never changes, and the viewer asks for worn items often.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Arcanum.Data.Area.AreaObjectRecord, CombatFieldRead> _rowFields = new();

    private readonly Func<uint, bool>? _artExists;

    /// <param name="artExists">ARC-RENDER-5131: whether a critter art id's file exists (<see cref="AreaCritterArtFiles.Exists"/>); null: the wield does not ask.</param>
    public AreaRestockHost(GameSessionOwner session, AreaInventoryHost inventory, AreaBarterData? data, IAreaRestockScreen screen, Func<uint, bool>? artExists = null)
    {
        _artExists = artExists;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _data = data;
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
    }

    public GameSessionOwner Session => _session;
    public AreaInventoryHost Inventory => _inventory;
    public AreaBarterData? Data => _data;

    /// <summary>
    /// The restock schedule at an inventory window open (0x5733A9 in 0x5727B0, ledger RK2): the window's shown object (in the barter
    /// mode the merchant's substitute container when it has one, else the merchant, RK9; in the loot mode the looted holder) gets a new
    /// restock event when its T0 inventory source is not 0. Null when the object is no seed holder that stands on the actor's map (a junk pile, the
    /// PC): nothing is asked of the session.
    /// </summary>
    public static GameSessionMutationResult? Schedule(GameSessionOwner session, AreaInventoryHost inventory, string shown)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(shown);
        var runtimeMap = session.QueryActor().Map.RuntimeMap;
        var map = inventory.Maps.FirstOrDefault(found => found.RuntimeMap == runtimeMap);
        // ARC-DEV-386 (E1-c4): a critter the session created is a holder of its one-row map. An NPC of another map that stands here (a companion the hero dismissed or leads here) is one of its home map (ARC-WORLD-5892).
        if (map is null || !map.Seed.Holders.Any(holder => holder.Entity == shown))
            map = AreaInventoryHost.HolderOn(session, runtimeMap, shown) is null ? null : inventory.Resolver.Resolve(shown).Record?.Map;
        if (map is null) return null;
        return session.ScheduleRestock(session.Version, shown, map.RestockSeed(shown).InventorySource != 0);
    }

    /// <summary>The holder's facts (RK1, RK3): its seed kind and T0 restock fields, death and a PC leader from the session (an NPC), and
    /// whether its drawn body meets the game window (a container on the shown map; anything else is off screen). Null for an object that
    /// is no seed holder of that map.</summary>
    public RestockHolder? Facts(SessionMapId map, string entity)
    {
        if (Holder(map.RuntimeMap, entity) is not { } found) return null;
        var (inventoryMap, holder) = found;
        var seed = inventoryMap.RestockSeed(entity);
        if (holder.Kind == SessionHolderKind.Npc)
            // ARC-WORLD-4665: the restock (0x463C60) skips an NPC the dead test 0x45D8D0 calls dead, a maximum fallen under the damage included.
            return new(RestockHolderKind.Npc, seed.InventorySource, _session.QueryNpcDeadByLife(entity), _session.QueryPcLeader(entity) is not null, 0, false);
        return new(RestockHolderKind.Container, seed.InventorySource, false, false, seed.ContainerFlags, OnScreen(inventoryMap, entity));
    }

    /// <summary>
    /// ARC-DEV-386 (RK16, RK17): whether the restock body 0x463C60 that an object's creation runs does anything for <paramref name="entity"/>: a living NPC of the map with an inventory source and no PC leader
    /// (<see cref="RestockRules.Fire"/>). Otherwise it returns before the clear (a source of 0 is not cleared or dressed). <paramref name="beforeLeader"/> (ARC-MAGIC-053): the creation's restock runs
    /// before the summon effect makes the creature the summoner's follower (0x442260 inside 0x450C40), so a summoned creature's leader is not read.
    /// </summary>
    public bool GeneratesAtCreation(SessionMapId map, string entity, bool beforeLeader = false) =>
        Facts(map, entity) is { Kind: RestockHolderKind.Npc } facts && RestockRules.Fire(beforeLeader ? facts with { PcLeader = false } : facts, null).Step == RestockStep.Regenerate;

    /// <summary>Whether the container's drawn body meets the game window (0x43DFD0 against 0x5E8808..0x5E8814): only on the shown map.</summary>
    public bool OnScreen(SessionMapId map, string entity) =>
        Holder(map.RuntimeMap, entity) is { } found && OnScreen(found.Map, entity);

    private bool OnScreen(AreaInventoryMap map, string entity) =>
        _screen.ShownMap == map.RuntimeMap && _screen.GameWindow is { } window && _screen.BodyRect(map.Row(entity).Key) is { } body && body.Meets(window);

    /// <summary>
    /// The merchant search of an off-screen container (0x463D2F..0x463D72, RK3): the NPCs of the game-window-sized area around it (0x440FC0
    /// with the NPC mask: the tile rectangle that holds the four corners of a window-sized screen rectangle centred on the container's
    /// tile, RK9), the first whose substitute container (<see cref="AreaInventoryHost.SubstituteContainer"/>, 0x45F650: no leader, field 0x126,
    /// within 20 tiles) it is; null when none is. The list skips a destroyed or switched off object (0x440B40) and not a dead one: a monster generator is off, so its copies answer for the
    /// chest and the generator does not (ledger R6391-3). The critters the session created come first, the newest before the older (an object is added at the head of its sector's list; the project's order after a load too, VL10), then the map's NPCs in the seed's
    /// order. ARC-WORLD-2357: an NPC stands where the AI host has it now (<see cref="AreaInventoryHost.NpcLiveCell"/>), else on its T0 cell; the container on its T0 cell.
    /// </summary>
    public string? Merchant(SessionMapId map, string container)
    {
        if (Holder(map.RuntimeMap, container) is not { Holder.Kind: SessionHolderKind.Container } found || Cell(found.Map, container) is not { } at)
            return null;
        var (minX, minY, maxX, maxY) = Vicinity(at, _screen.WindowSize);
        var made = _inventory.Resolver.CreatedOn(map.RuntimeMap).OrderByDescending(entity => SessionCreatedObject.Number(entity)).Select(entity => (Map: _inventory.Resolver.CreatedMap(entity)!, Entity: entity));
        var placed = found.Map.Seed.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc).Select(holder => (found.Map, holder.Entity));
        foreach (var (own, npc) in made.Concat(placed))
            if (_inventory.SubstituteContainer(_session, npc) == container && _inventory.SubstituteReachCell(_session, npc) is { } cell && cell.X >= minX && cell.X <= maxX && cell.Y >= minY && cell.Y <= maxY &&
                !AreaCreatedCritters.Gone(_session, map.RuntimeMap, npc, own.Row(npc)))
                return npc;
        return null;
    }

    /// <summary>Whether the map's rows cover every sector of the merchant search's area around the container (<see cref="Merchant"/>): always for a whole map, not at the edge of a window whose neighbouring sectors are not read.</summary>
    public bool AreaListed(SessionMapId map, string container)
    {
        if (Holder(map.RuntimeMap, container) is not { } found || found.Map.CoreSectors is not { } read || Cell(found.Map, container) is not { } at) return true;
        var (minX, minY, maxX, maxY) = Vicinity(at, _screen.WindowSize);
        for (var x = minX >> 6; x <= maxX >> 6; x++)
            for (var y = minY >> 6; y <= maxY >> 6; y++)
                if (!read.Contains((x, y))) return false;
        return true;
    }

    /// <summary>The tile rectangle (inclusive) of 0x440FC0 around <paramref name="center"/>: the tiles under the four corners of a
    /// <paramref name="window"/>-sized screen rectangle centred on the tile's centre, and every tile between them.</summary>
    public static (int MinX, int MinY, int MaxX, int MaxY) Vicinity(CellCoord center, (double Width, double Height) window)
    {
        var middle = AreaCellPicking.Center(center);
        var corners = new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }
            .Select(corner => AreaCellPicking.Pick(new Vec2(middle.X + corner.Item1 * window.Width / 2, middle.Y + corner.Item2 * window.Height / 2)) ?? center)
            .ToArray();
        return (corners.Min(cell => cell.X), corners.Min(cell => cell.Y), corners.Max(cell => cell.X), corners.Max(cell => cell.Y));
    }

    /// <summary>
    /// ARC-WORLD-101: the host's part of a generated-once container's seed (0x463E20 with flag 0x200, RK10): the container's T0 tile x (the
    /// low 32 bits of its location) and the session hero's player name bytes (0x441B60 on field 0x10E: <see cref="SessionHeroState.PlayerName"/>,
    /// empty when unset). A session without a hero seeds from the tile x alone, so its name is empty. Null for an object that is no container
    /// of that map's seed or a tile outside 32 bits.
    /// </summary>
    public SessionGeneratedOnceFacts? GeneratedOnceFacts(SessionMapId map, string container)
    {
        if (Holder(map.RuntimeMap, container) is not { Holder.Kind: SessionHolderKind.Container } found || Cell(found.Map, container) is not { } at) return null;
        return new(at.X, _session.QueryHero() is { } hero ? hero.PlayerName : []);
    }

    /// <summary>
    /// ARC-WORLD-103: the facts of an NPC's best-items wield after its regeneration (0x4654F0, RK15): the NPC as a wearer and as the choice
    /// scores it from its combat values (<paramref name="combat"/>, its fields on that map) in its session life state (the map data's when
    /// the session has none); an item's wear facts from its object row on that map, or (an item the session made, a kit item the hero gave)
    /// from its prototype's stored fields. The art lookup is the NPC's own art against the item (<see cref="ArtHolds"/>, ARC-RENDER-5123, ARC-RENDER-5131). Null for an object that is no NPC of that map's seed or without combat values.
    /// </summary>
    public SessionNpcWielder? Wielder(SessionMapId map, string npc, SessionCritterCombat? combat)
    {
        if (combat is null || Holder(map.RuntimeMap, npc) is not { Holder.Kind: SessionHolderKind.Npc } found) return null;
        // ARC-WORLD-3975: the chooser reads the aptitude with the adjustment of the sector the NPC stands in. ARC-SCRIPT-4045 (IV104): and every stat it scores with under the NPC's effect list
        // (the session's, else the loaded one), as the original's getters read the wearer live. ARC-AI-5508: a levelled follower's skills come from its saved sheet, as in the session's own attack.
        combat = _session.Levelled(combat);
        var state = _session.QueryLife(combat.Target).View?.Record.State ?? combat.Loaded;
        var inventoryMap = found.Map;
        SessionWearableItem? Item(SessionInventoryItem item)
        {
            // ARC-WORLD-5877: an item of another map than the NPC's own (one a companion picked up where it was carried to) is read from its own row too.
            if ((inventoryMap.TryGetRow(item.Entity, out var own) ? own : _inventory.KnownRow(item.Entity)) is { } row)
                return _rowFields.GetValue(row, static data => CombatFieldReader.Read(data)).Fields is { } fields ? SessionEquipmentFacts.Wearable(item.Facts.Kind, fields) : null;
            return _data?.Prototype(item.Facts.Kind.Prototype) is { } prototype ? SessionEquipmentFacts.Wearable(item.Facts.Kind, prototype) : null;
        }
        // ARC-RENDER-5123, ARC-RENDER-5131 (ledger BA6, BA11, BA12, WA8): the wear check's art test against the NPC's current art, read once here (a wield is rare; nothing runs per frame).
        uint? currentArt = null, baseArt = null;
        if (inventoryMap.TryGetRow(npc, out var npcRow) && _session.QueryTraitArt(npc) is null && FieldNumber(npcRow, 0) is { } stored)
        {
            baseArt = FieldNumber(npcRow, 23) ?? stored;
            // The art its worn body armour left (BA1, BA2), when that is no longer the armour of its map data.
            currentArt = AreaNpcWornArt.Changed(npcRow, npc, _session, entity => WornUseArt(map, npc, entity, Item)) ?? stored;
        }
        return new(combat.Wearer(state.Conditions), combat.Chooser(state), Item, (slot, item, worn) => ArtHolds(slot, item, worn, currentArt, baseArt, _artExists));
    }

    private uint? WornUseArt(SessionMapId map, string npc, string entity, Func<SessionInventoryItem, SessionWearableItem?> facts) =>
        _session.QueryMapHolder(map, npc)?.Items.FirstOrDefault(item => item.Entity == entity) is { } held ? facts(held)?.UseArt : null;

    /// <summary>
    /// The wear check's art test (0x464D20, ledger BA6, WA8): false refuses the item as not wieldable, so the wield skips it and takes a worn one off (BA11, BA12). Body armour (ARC-RENDER-5123): the
    /// armour part of the item's use art must stand in the NPC's art (<see cref="BodyArmorArtRules.WornArt"/>), and the art so built must have a file. Weapon (ARC-RENDER-5131): the art
    /// the NPC would attack with (<see cref="WeaponArtRules.AttackArt"/>, with the shield it holds) must hold the weapon's part and have a file. Shield: that art with the shield bit
    /// and the weapon it holds must have a file. An art type that holds no weapon refuses a weapon with a part and takes a shield (its art stays the drawn one). The body armour's file is asked
    /// for the unarmed stand: the original asks for the art as drawn at that moment (its animation and, in combat mode, its weapon part). Yes for another slot, an NPC without a stored art and one
    /// with a Trait body (EQ1 refuses it when the no-wear spell flags are set).
    /// </summary>
    /// <param name="worn">What the NPC wears at that moment, by slot.</param>
    /// <param name="exists">Whether a critter art id's file exists (<see cref="AreaCritterArtFiles.Exists"/>); null when the host has no art files: then only the parts are tested.</param>
    public static bool ArtHolds(EquipmentSlot slot, SessionWearableItem item, IReadOnlyDictionary<EquipmentSlot, SessionWearableItem> worn, uint? currentArt, uint? baseArt, Func<uint, bool>? exists)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(worn);
        if (currentArt is not { } art) return true;
        var critter = (art >> 28) is BodyArmorArtRules.CritterArt or BodyArmorArtRules.MonsterArt or BodyArmorArtRules.UniqueNpcArt;
        bool Exists(uint built) => !critter || exists is null || exists(built);
        switch (slot)
        {
            case EquipmentSlot.Armor:
                // The original refuses a unique NPC's art before it builds one (0x464D20).
                return art >> 28 != BodyArmorArtRules.UniqueNpcArt && BodyArmorArtRules.WornArt(art, baseArt ?? art, item.UseArt) is { } dressed &&
                    Exists(WeaponArtRules.WithShield(WeaponArtRules.WithWeapon(dressed, 0), 0) & ~(critter ? 31u << 6 : 0));
            case EquipmentSlot.Weapon:
                var part = BodyArmorArtRules.ItemArmor(item.UseArt);
                var armed = WeaponArtRules.AttackArt(art, item.UseArt, worn.TryGetValue(EquipmentSlot.Shield, out var shield) ? (int)shield.Kind.Type : null);
                return WeaponArtRules.ShownParts(armed).Weapon == part && Exists(armed);
            case EquipmentSlot.Shield:
                return Exists(WeaponArtRules.AttackArt(art, worn.TryGetValue(EquipmentSlot.Weapon, out var weapon) ? weapon.UseArt : null, WeaponArtRules.ArmorItemType));
            default:
                return true;
        }
    }

    private static uint? FieldNumber(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number is { } value ? unchecked((uint)value) : null;

    /// <summary>
    /// ARC-MAGIC-1561 (ledger RM3c, IE5, EQ12): the carried light of an NPC whose worn items the session recalculated, as the light recalculation 0x467E80 leaves it: the largest size of its worn items' light flags, each shrunk by its power ratio against the
    /// NPC's aptitude (<see cref="Arcanum.Simulation.Equipment.EquipmentRules.Light"/>); <see cref="Arcanum.Data.Lighting.CarriedLightSize.None"/> when no worn item gives any. The original recalculates when an item with light flags is wielded or unwielded
    /// and in the rewield a magick or tech point write runs (0x465530), and leaves the light as saved for any other item. Steamwoven reads the NPC as recalculated when the session dressed it (its worn record: the regeneration's and the AI gate's wields)
    /// or wrote its magick or tech points (TraitIdx stat 22 or 23), and then only when a worn item has light flags now, or one worn at load had, or one the session dressed it in since had (<see cref="GameSessionOwner.QueryNpcWoreLight"/>, ARC-RENDER-6242; else a light that comes from no worn item stays as saved). The light is derived once for each such change (ARC-RENDER-5731:
    /// <see cref="GameSessionOwner.QueryNpcWearStamp"/>), with the NPC's aptitude then, as the original stores the size it computed at the event; a host made anew (a map change, a load) derives it again. Null: the saved light stands (the NPC was not recalculated, or had no light item at load or since), and for an NPC the
    /// restock does not know (no wielder). ARC-RENDER-5731: the light belongs to the object, so its list is the one of the attached map that lists it (<see cref="GameSessionOwner.QueryNpcHolder"/>: the shown map's first, else the home map's of a companion
    /// carried here).
    /// </summary>
    public Arcanum.Data.Lighting.CarriedLightSize? NpcLight(string npc, IAreaEventObjects? objects)
    {
        if (objects is null) return null;
        // The cheap test first: the viewer asks for every NPC of the shown map and every companion each time the session changes, which every AI tick does.
        if (_session.QueryNpcWearStamp(npc) is not { } stamp) return null;
        if (!ReferenceEquals(_lightObjects, objects)) { _lights.Clear(); _lightObjects = objects; }
        if (_lights.TryGetValue(npc, out var kept) && kept.Stamp == stamp) return kept.Size;
        var (known, size) = RecalculatedLight(npc, objects);
        // An answer from facts that are not there yet (a list not attached, prototypes still loading) is not kept.
        if (known) _lights[npc] = (stamp, size); else _lights.Remove(npc);
        LightReads++;
        return size;
    }

    private readonly Dictionary<string, (int Stamp, Arcanum.Data.Lighting.CarriedLightSize? Size)> _lights = new(StringComparer.Ordinal);
    private IAreaEventObjects? _lightObjects;

    /// <summary>ARC-RENDER-5731: how often <see cref="NpcLight"/> read an NPC's worn items to answer, for the checks of what a walk costs.</summary>
    public long LightReads { get; private set; }

    private (bool Known, Arcanum.Data.Lighting.CarriedLightSize? Size) RecalculatedLight(string npc, IAreaEventObjects objects)
    {
        // ARC-RENDER-3418: the one holder, not the view of the whole map. The combat values are asked first: they read a home map nothing has read yet.
        var combat = objects.Critter(npc);
        if (_session.QueryNpcHolder(npc) is not var (map, listed)) return (false, null);
        if (Wielder(map, npc, combat) is not { } wielder || Holder(map.RuntimeMap, npc) is not { } found) return (false, null);
        // What it wears now: the host's worn items (a broken or destroyed item is taken off), each with the wear facts of its list entry.
        if (objects.Worn(_session, map.RuntimeMap, npc) is not { } wornNow) return (false, null);
        var worn = new List<Arcanum.Simulation.Equipment.EquipmentItem>();
        foreach (var item in wornNow)
        {
            // A worn item the host cannot describe leaves the light as saved: the recalculation would not know its flags.
            if (listed.Items.FirstOrDefault(entry => entry.Entity == item.Entity) is not { } entry || wielder.Items(entry) is not { } facts) return (false, null);
            worn.Add(facts.Item);
        }
        // A worn item without fields yet (its prototype still loading) is missing in what the host lists: that answer is not kept. A broken one that stays in its slot (a no-drop item) is missing for good.
        var known = listed.Items.All(item => !item.Facts.Worn || wornNow.Any(shown => shown.Entity == item.Entity) || _session.IsItemDestroyed(item.Entity) || _session.IsItemBroken(item.Entity));
        var carries = worn.Any(item => item.Light != 0);
        if (!carries)
        {
            // The light the load gave from a worn item (the seed's worn rows) is cleared when that item left. ARC-RENDER-6242: so is a light of no worn item once the session dressed the NPC in a light item (0x467CB0, 0x467E80); else that one stays.
            var atLoad = found.Holder.Items.Any(entity => found.Map.Seed.Items.FirstOrDefault(row => row.Entity == entity) is { Facts.Worn: true } row &&
                wielder.Items(new(row.Entity, row.Facts)) is { } facts && facts.Item.Light != 0);
            if (!atLoad && !_session.QueryNpcWoreLight(npc)) return (known, null);
        }
        return (known, Size(Arcanum.Simulation.Equipment.EquipmentRules.Light(worn, wielder.Chooser.MagickTechAptitude)));
    }

    /// <summary>ARC-MAGIC-1561: <see cref="NpcLight"/> for each of <paramref name="npcs"/>.</summary>
    public IReadOnlyDictionary<string, Arcanum.Data.Lighting.CarriedLightSize> NpcLights(IEnumerable<string> npcs, IAreaEventObjects? objects)
    {
        ArgumentNullException.ThrowIfNull(npcs);
        var lights = new Dictionary<string, Arcanum.Data.Lighting.CarriedLightSize>(StringComparer.Ordinal);
        foreach (var npc in npcs)
            if (NpcLight(npc, objects) is { } size) lights[npc] = size;
        return lights;
    }

    private static Arcanum.Data.Lighting.CarriedLightSize Size(Arcanum.Simulation.Combat.LightEmission light) => light switch
    {
        Arcanum.Simulation.Combat.LightEmission.Small => Arcanum.Data.Lighting.CarriedLightSize.Small,
        Arcanum.Simulation.Combat.LightEmission.Medium => Arcanum.Data.Lighting.CarriedLightSize.Medium,
        Arcanum.Simulation.Combat.LightEmission.Large => Arcanum.Data.Lighting.CarriedLightSize.Large,
        Arcanum.Simulation.Combat.LightEmission.ExtraLarge => Arcanum.Data.Lighting.CarriedLightSize.ExtraLarge,
        _ => Arcanum.Data.Lighting.CarriedLightSize.None,
    };

    /// <summary>Whether an item carries the persistent flag 0x2000 (RK5): one of <paramref name="map"/>'s data, else by its own row whatever map it comes from (an NPC dismissed away from home, an item of another map it was given); an item the session made carries none.</summary>
    public bool Persistent(SessionMapId map, string item) => _inventory.Map(map.RuntimeMap)?.Persistent(item) == true ||
        _inventory.CarriedItemRow(_session, item) is { } own && FieldNumber(own.Row, ObjectDisplayName.ItemFlagsSlot) is { } flags && RestockRules.Keeps(flags);

    /// <summary>
    /// The set of an inventory source as the regeneration reads it (0x4BF5D0, RK6, RK7): a parsed set generates; a set the load emptied
    /// generates the coins its loot line read before the failure (unreachable when that pair did not read); an unreachable set is
    /// <see cref="SessionRestockSetStatus.Unreachable"/>; the shapes the project refuses are <see cref="SessionRestockSetStatus.Unsupported"/>.
    /// </summary>
    public SessionRestockSet Set(int source)
    {
        if (_data is null) return new(SessionRestockSetStatus.Unsupported, null);
        var read = InventorySourceRules.Read(_data.Sources, _data.Buy, source, _data.Existing.Contains);
        return read.Status switch
        {
            InventorySourceStatus.Parsed when read.Set is { } set => new(SessionRestockSetStatus.Read,
                new(set.MinCoins, set.MaxCoins, Array.AsReadOnly(set.Items.Select(line => new RestockLine(line.Rate, line.BasicPrototype)).ToArray()))),
            InventorySourceStatus.Emptied => InventorySourceRules.LootCoins(_data.Sources, source) switch
            {
                { Status: InventorySourceCoinsStatus.Read } coins => new(SessionRestockSetStatus.Read, new(coins.Min, coins.Max, Array.Empty<RestockLine>())),
                { Status: InventorySourceCoinsStatus.Undefined } => new(SessionRestockSetStatus.Unreachable, null),
                _ => new(SessionRestockSetStatus.Unsupported, null),
            },
            InventorySourceStatus.Unreachable => new(SessionRestockSetStatus.Unreachable, null),
            _ => new(SessionRestockSetStatus.Unsupported, null),
        };
    }

    /// <summary>What a line's basic prototype creates (0x4ED8B0 on prototype number + 20): its object type, number, name and description
    /// from the prototype's stored fields, with an ammunition prototype's type and units; null for no item prototype the data holds.</summary>
    public SessionRestockItem? Item(int basicPrototype)
    {
        if (basicPrototype > int.MaxValue - 20 || _data?.Prototype(basicPrototype + 20) is not { } fields) return null;
        var type = (SessionItemType)fields.Object.Type;
        if (!Enum.IsDefined(type)) return null;
        var kind = new SessionItemKind(type, basicPrototype + 20, fields.Object.Name, fields.Object.Description);
        return type == SessionItemType.Ammo ? new(kind, fields.Ammo?.AmmoType, fields.Ammo?.Quantity) : new(kind);
    }

    /// <summary>The kind of a new gold pile (prototype 9076).</summary>
    public SessionItemKind PileKind => _data?.GoldKind() ?? new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0);

    // ARC-DEV-386 (E1-c4): a critter the session created on the map is a holder of its one-row map the resolver was given (RecordResolver.SetCreated), which is no map of the host's own.
    private (AreaInventoryMap Map, SessionSeedHolder Holder)? Holder(int runtimeMap, string entity) =>
        _inventory.Maps.FirstOrDefault(map => map.RuntimeMap == runtimeMap) is { } map && map.Seed.Holders.FirstOrDefault(holder => holder.Entity == entity) is { } holder
            ? (map, holder)
            : _inventory.Resolver.CreatedMap(entity) is { } created && created.RuntimeMap == runtimeMap && created.Seed.Holders.FirstOrDefault(holder => holder.Entity == entity) is { } made
                ? (created, made)
                // ARC-WORLD-4166: an NPC that stands in another window of the map than the shown one (a follower the hero walked away from its home window with) is listed by the window the resolver kept for it (read first by the combat host's identity lookup, which names the home map; this one reads nothing).
                : _inventory.Resolver.Resolve(entity).Record is { } kept && kept.Map.RuntimeMap == runtimeMap && kept.Map.Seed.Holders.FirstOrDefault(holder => holder.Entity == entity) is { } windowed
                    ? (kept.Map, windowed) : null;

    private static CellCoord? Cell(AreaInventoryMap map, string entity) =>
        map.Row(entity) is { WorldX: { } x, WorldY: { } y } && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue
            ? new((int)x, (int)y) : null;
}
