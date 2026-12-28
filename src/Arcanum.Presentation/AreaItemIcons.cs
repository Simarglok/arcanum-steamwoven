using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Data.Messages;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation;

public enum AreaItemIconStatus { InventoryArt, TypeIcon, NoIcon }

/// <summary>What an item entry of the hotkey bar shows (ARC-UI-032): its inventory art's frame when the art fits a slot, else the
/// interface art number of its type icon (0x554C20); <see cref="AreaItemIconStatus.NoIcon"/> when neither is known.</summary>
public sealed record AreaItemIcon(AreaItemIconStatus Status, AreaInterfaceFrame? Art, int? TypeIcon, string Detail);

/// <summary>ARC-UI-108: what an item window needs beyond the item's fields: the local PC, the labels, and the session with the item's
/// entity when the session keeps state for it (the units of an ammunition stack, the spell charges left, the condition); without them the
/// fields' own values are read.</summary>
public sealed record AreaItemWindowContext(SessionItemViewer Viewer, AreaGameBarTexts Texts, GameSessionOwner? Session = null, string? Entity = null)
{
    /// <summary>ARC-UI-2766: the coins of a gold pile as the session holds them (the hero's counter, a loot or barter holder's pile); null reads the item's own stored quantity.</summary>
    public int? GoldCoins { get; init; }
}

/// <summary>Explicit limits of the inventory art one viewer run reads from one module: distinct art ids, one file's size and the pixels
/// of all frames kept. An art id past them is refused and kept refused.</summary>
public sealed record AreaItemIconLimits(int MaxArts = 2048, int MaxFileBytes = 4 * 1048576, long MaxRgbaBytes = 32L * 1048576, int MaxPrototypes = 1024);

/// <summary>
/// ARC-UI-032: the icons of the hotkey bar's item entries (ledger HK12, HK17, HK18). An item's stored fields are its object row's when
/// a map of this run holds it (instance over prototype), else its kind's prototype's. Its inventory art (field 0x5D) names its file
/// through <c>art\item\item_inven.mes</c> (<see cref="AreaObjectArt.ResolveItemInventory"/>, 0x4EC290); the frame (the only one every
/// installed inventory art has) is shown when both sides are at most 32, otherwise the type icon (<see cref="HotkeyBarRules.ItemTypeIcon"/>),
/// also when the art does not read. Identified is the original's test (0x464370): complexity 0 or less, else the stored item flag 0x1
/// or the session's identification mark. Each art id and prototype is read once; owns the stack it is given; caller-serialized.
/// </summary>
public sealed class AreaItemIcons : IDisposable
{
    private const uint IdentifiedFlag = 0x1, HexedFlag = 0x40;

    private readonly ContentStack _stack;
    private readonly ContentPrototypes _prototypes;
    private readonly AreaItemIconLimits _limits;
    private readonly Dictionary<int, CombatFields?> _prototypeFields = [];
    private readonly Dictionary<int, int?> _unknownDescriptions = [];
    private readonly Dictionary<uint, (AreaInterfaceFrame? Frame, string Detail)> _arts = [];
    private readonly Dictionary<AreaMappingRole, IReadOnlyDictionary<int, string>?> _tables = [];
    private bool _disposed;
    private long _rgbaBytes;

    /// <summary>Told of every item picture the first time it is read, which is before a window draws it: the item's cells come from the picture's size.</summary>
    public Action<AreaInterfaceFrame>? PictureRead { get; set; }

    /// <param name="stack">The game's content stack; this object owns it and disposes it.</param>
    public AreaItemIcons(ContentStack stack, AreaItemIconLimits? limits = null)
    {
        _stack = stack ?? throw new ArgumentNullException(nameof(stack));
        _limits = limits ?? new();
        if (_limits.MaxArts <= 0 || _limits.MaxFileBytes <= 0 || _limits.MaxRgbaBytes <= 0 || _limits.MaxPrototypes <= 0) throw new ArgumentOutOfRangeException(nameof(limits));
        _prototypes = ContentPrototypes.Open(stack);
    }

    /// <summary>Opens the content stack of the game folder of <paramref name="modulePath"/>; null (with the reason) when it does not open.</summary>
    public static AreaItemIcons? Open(string modulePath, out string detail)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) { detail = $"not read ({found.Status} {found.Detail})"; return null; }
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) { detail = $"not read (content stack {opened.Status})"; return null; }
        detail = "content stack open";
        try { return new(opened.Stack!); }
        catch { opened.Stack!.Dispose(); throw; }
    }

    /// <summary>The icon of an item of <paramref name="kind"/>: from <paramref name="rowFields"/> (its object row's, when a map holds it),
    /// else its prototype's; <paramref name="identifiedMark"/> is the session's identification mark.</summary>
    public AreaItemIcon Icon(SessionItemKind kind, CombatFields? rowFields, bool identifiedMark, SessionItemWeight? tracked = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((rowFields ?? Tracked(Prototype(kind.Prototype), tracked)) is not { Item: { } item } fields) return new(AreaItemIconStatus.NoIcon, null, null, $"prototype {kind.Prototype}: no item fields");
        var (frame, detail) = InventoryArt(item.InventoryArt);
        if (frame is not null && HotkeyBarRules.ItemShowsInventoryArt(frame.Width, frame.Height)) return new(AreaItemIconStatus.InventoryArt, frame, null, detail);
        return HotkeyBarRules.ItemTypeIcon(Facts(fields, identifiedMark)) is { } icon
            ? new(AreaItemIconStatus.TypeIcon, null, icon, $"type icon {icon} ({detail})")
            : new(AreaItemIconStatus.NoIcon, null, null, $"no type icon ({detail})");
    }

    /// <summary>ARC-UI-051: the frame of an item's inventory art (field 0x5D) at any size, as the inventory window draws it on the grid and
    /// the doll (IW22); null with the reason when the fields or the art do not read.</summary>
    public (AreaInterfaceFrame? Frame, string Detail) InventoryFrame(SessionItemKind kind, CombatFields? rowFields)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((rowFields ?? Prototype(kind.Prototype)) is not { Item: { } item }) return (null, $"prototype {kind.Prototype}: no item fields");
        return InventoryArt(item.InventoryArt);
    }

    /// <summary>The frame a worn item has on the doll (ledger IW22, R6179-1): a weapon's or a piece of armour's paper-doll art, any other item's inventory art. A paper-doll art that does not read
    /// falls back to the inventory art, and <c>Failure</c> says why (PROJECT: the original leaves the slot's cover). (ARC-UI-6179)</summary>
    public (AreaInterfaceFrame? Frame, string Detail, string? Failure) WornFrame(SessionItemKind kind, CombatFields? rowFields)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string? failure = null;
        if ((rowFields ?? Prototype(kind.Prototype))?.Item?.PaperDollArt is { } art)
        {
            var (worn, read) = InventoryArt(art);
            if (worn is not null) return (worn, read, null);
            failure = $"paper-doll art 0x{art:X8}: {read}";
        }
        var (frame, detail) = InventoryFrame(kind, rowFields);
        return (frame, detail, failure);
    }

    /// <summary>ARC-UI-1884: the frame of an item art id of place 2 (<c>item_paper.mes</c>, <see cref="AreaObjectArt.ResolveItemPaper"/>), as the quantity pane's
    /// kind icon is drawn; null with the reason when the table, the name or the art does not read.</summary>
    public (AreaInterfaceFrame? Frame, string Detail) PaperFrame(uint aid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return InventoryArt(aid);
    }

    /// <summary>ARC-UI-035: an item as the item window names it (0x554F10's first part, HK22): its type icon (0x554C20, always the type
    /// icon there, never the inventory art), its name as 0x441B60 gives it (the description when the item is identified, else its
    /// unknown description; a key its key's name) and the name's colour (an identified hexed item orange, another magickal one blue).
    /// <paramref name="row"/> is the item's object row when a map holds it, else its prototype is read. A name that does not resolve
    /// falls back to <paramref name="fallbackName"/>.</summary>
    public AreaItemDescription Describe(SessionItemKind kind, AreaObjectRecord? row, bool identifiedMark, ObjectDescriptionCatalog? catalog, string fallbackName,
        AreaItemWindowContext? window = null, SessionItemWeight? tracked = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(fallbackName);
        var fields = row is not null ? CombatFieldReader.Read(row).Fields : Tracked(Prototype(kind.Prototype), tracked);
        if (fields is not { Item: { } item }) return new(null, fallbackName, AreaMessageColour.White);
        var facts = Facts(fields, identifiedMark);
        var colour = NameColour(facts);
        string? name = null;
        if (catalog is not null)
        {
            // The session's identification mark counts as the item flag 0x1 the name reads (0x464370).
            ObjectFieldReader read = row is not null ? slot => Int32(row, slot)
                : slot => slot switch
                {
                    ObjectDisplayName.ItemFlagsSlot => unchecked((int)item.Flags),
                    ObjectDisplayName.ItemComplexitySlot => item.MagickTechComplexity,
                    ObjectDisplayName.DescriptionSlot => kind.Description,
                    ObjectDisplayName.ItemUnknownDescriptionSlot => tracked is { UnknownDescription: > 0 } own ? own.UnknownDescription : UnknownDescription(kind.Prototype),
                    _ => null,
                };
            ObjectFieldReader marked = slot => slot == ObjectDisplayName.ItemFlagsSlot && identifiedMark && read(slot) is { } flags
                ? flags | (int)ObjectDisplayName.IdentifiedItemFlag : read(slot);
            var resolved = ObjectDisplayName.Resolve(fields.Object.Type, marked, catalog, CritterRecognition.Recognized);
            if (resolved.Message is { } message && MesText.Decode(message, AreaHoverIndex.TextProfile) is { Status: MesDecodeStatus.Decoded, Text: { Length: > 0 } text })
                name = text;
        }
        // ARC-UI-108: the lines after the name (0x554F10, OH12–OH18), when the local PC is known (the original describes nothing without one).
        AreaItemLines? lines = null;
        if (window is not null)
        {
            var (units, charges, condition) = EntityState(window, fields);
            lines = AreaItemWindowLines.Build(new(fields, facts.Identified, window.Viewer)
            {
                EffectsText = EffectsText(item.EffectsDescription), Units = units, GoldQuantity = window.GoldCoins ?? item.GoldQuantity, Charges = charges, Condition = condition,
            }, window.Texts.Text, AmmoName);
        }
        return new(HotkeyBarRules.ItemTypeIcon(facts), name ?? fallbackName, colour) { Lines = lines };
    }

    // The facts the session keeps of the item's own state (an ammunition stack's units, the charges left, the condition now).
    private static (int? Units, int? Charges, ItemCondition? Condition) EntityState(AreaItemWindowContext window, CombatFields fields)
    {
        if (window.Session is not { } session || window.Entity is not { } entity || entity.Length == 0) return (null, null, null);
        int? units = null, charges = null;
        ItemCondition? condition = null;
        try
        {
            // The original reads the stack's own quantity field whoever holds it (OH15), so the units are looked up by the stack, not by a holder.
            units = session.QueryAmmo(entity)?.Units;
            charges = session.QueryItemCharges(entity);
            if (SessionItemConditions.FromCombatFields(fields) is { } baseline) condition = session.QueryItemCondition(entity, baseline);
        }
        catch (ArgumentException) { /* the facts found so far stay; the fields' own fill the rest */ }
        return (units, charges, condition);
    }

    /// <summary>ARC-UI-108: the effects description 0x4D4080 gives for <paramref name="number"/>: from <c>item_effect.mes</c> (the base file,
    /// read at game start) below 30000, from the module's <c>gameitemeffect.mes</c> from there up; null for a number past the last one loaded,
    /// a missing table or message. An empty text is returned as it is (the window then draws the weapon's or armour's line).</summary>
    public string? EffectsText(int number)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (number < 0) return null;
        ReadEffectTables();
        var last = _gameEffects?.LastNumber ?? _effects?.LastNumber;
        if (last is null || number > last) return null;
        return Decoded(number >= ObjectDescriptionCatalog.GameDescriptionBase ? _gameEffects : _effects, number);
    }

    /// <summary>ARC-UI-108: an ammunition type's name (<c>item.mes</c> 0..3, read at game start: 0x4657D0), else the project's.</summary>
    public string AmmoName(int ammoType)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ReadEffectTables();
        return Decoded(_itemMes, ammoType) ?? (ammoType is >= 0 and < 4 ? ProjectAmmoNames[ammoType] : $"[{ammoType}]");
    }

    private static readonly string[] ProjectAmmoNames = ["Arrow", "Bullet", "Battery", "Fuel"];

    private MesFile? _effects, _gameEffects, _itemMes;
    private bool _effectsRead;

    private void ReadEffectTables()
    {
        if (_effectsRead) return;
        _effectsRead = true;
        _effects = Table(_stack, "mes/item_effect.mes", ContentLoadPhase.GameStart);
        _gameEffects = Table(_stack, "mes/gameitemeffect.mes", ContentLoadPhase.ModuleLoaded) is { Count: > 0 } module ? module : null;
        _itemMes = Table(_stack, "mes/item.mes", ContentLoadPhase.GameStart);
        if (_effects is { Count: 0 }) _effects = null;
    }

    private static MesFile? Table(ContentStack stack, string path, ContentLoadPhase phase)
    {
        if (ContentPhase.Candidate(stack.Resolve(path), phase) is not { } winner) return null;
        var read = stack.Read(winner);
        if (read.Status != ContentReadStatus.Read || read.Bytes is null) return null;
        var parsed = MesFile.Parse(read.Bytes);
        return parsed.Status == MesParseStatus.Parsed ? parsed.File : null;
    }

    private static string? Decoded(MesFile? table, int number) =>
        table?.Find(number) is { } message && MesText.Decode(message, AreaHoverIndex.TextProfile) is { Status: MesDecodeStatus.Decoded, Text: { } text } ? text : null;

    /// <summary>The item window's name font (0x554F10): orange (0x64C538) for an identified item with item flag 0x40 (hexed), else blue
    /// (0x64C470) for a positive complexity (magickal), else white (0x739F88).</summary>
    public static AreaMessageColour NameColour(HotkeyItemIconFacts facts) =>
        facts.Identified && facts.Hexed ? AreaMessageColour.Hexed : facts.Complexity > 0 ? AreaMessageColour.Magick : AreaMessageColour.White;

    private static int? Int32(AreaObjectRecord record, int slot)
    {
        AreaFieldValue? found = null;
        foreach (var field in record.EffectiveFields)
        {
            if (field.Slot != slot) continue;
            if (found is not null) return null;
            found = field;
        }
        return found is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= int.MaxValue ? (int)n : null;
    }

    /// <summary>The fields 0x554C20 reads, from an item's stored fields and the session's identification mark.</summary>
    public static HotkeyItemIconFacts Facts(CombatFields fields, bool identifiedMark)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var item = fields.Item ?? throw new ArgumentException("not an item", nameof(fields));
        return new(fields.Object.Type, item.MagickTechComplexity,
            item.MagickTechComplexity <= 0 || (item.Flags & IdentifiedFlag) != 0 || identifiedMark, (item.Flags & HexedFlag) != 0,
            CombatItemArt.Subtype(item.UseArtFragment), CombatItemArt.Coverage(item.InventoryArt), fields.Ammo?.AmmoType ?? 0,
            fields.Written?.Subtype ?? 0, item.Discipline);
    }

    /// <summary>ARC-WORLD-4191: an item with no map row of its own, read from its prototype's fields, over what the session kept of the map instance it came from (<see cref="SessionItemWeight"/>):
    /// its complexity (field 0x60) and hexed mark (item flag 0x40), which a map record may set apart from its prototype (the Hexed Dagger of Bessie Toone's mine is a plain dagger prototype), so that the
    /// item still shows as magickal and not identified after it left the map that held its row. The unknown description is read by <see cref="Describe"/>.</summary>
    public static CombatFields? Tracked(CombatFields? fields, SessionItemWeight? tracked)
    {
        if (fields?.Item is not { } item || tracked is not { } own) return fields;
        var complexity = own.Complexity != 0 ? own.Complexity : item.MagickTechComplexity;
        var flags = own.Hexed ? item.Flags | HexedFlag : item.Flags;
        return complexity == item.MagickTechComplexity && flags == item.Flags ? fields : fields with { Item = item with { MagickTechComplexity = complexity, Flags = flags } };
    }

    // A prototype's unknown description (field 0x62), read once, within the same prototype limit.
    private int? UnknownDescription(int prototype)
    {
        if (_unknownDescriptions.TryGetValue(prototype, out var known)) return known;
        if (_unknownDescriptions.Count >= _limits.MaxPrototypes) return null;
        var number = ObjectSoundReader.ReadPrototype(_prototypes.Read, prototype).Fields?.Item?.UnknownDescription;
        _unknownDescriptions[prototype] = number;
        return number;
    }

    private CombatFields? Prototype(int prototype)
    {
        if (_prototypeFields.TryGetValue(prototype, out var known)) return known;
        if (_prototypeFields.Count >= _limits.MaxPrototypes) return null;
        var fields = CombatFieldReader.ReadPrototype(_prototypes.Read, prototype).Fields;
        _prototypeFields[prototype] = fields;
        return fields;
    }

    private (AreaInterfaceFrame? Frame, string Detail) InventoryArt(uint aid)
    {
        if (_arts.TryGetValue(aid, out var known)) return known;
        var read = _arts.Count >= _limits.MaxArts ? (null, $"more than {_limits.MaxArts} inventory arts") : Read(aid);
        if (read.Frame is { } frame) _rgbaBytes += frame.Rgba.Length;
        _arts[aid] = read;
        if (read.Frame is { } picture) PictureRead?.Invoke(picture);
        return read;
    }

    private (AreaInterfaceFrame? Frame, string Detail) Read(uint aid)
    {
        Func<AreaMappingRole, int, string?> names = (role, key) => Table(role) is { } table && table.TryGetValue(key, out var name) ? name : null;
        var resolved = ((aid >> 12) & 3) == 2 ? AreaObjectArt.ResolveItemPaper(aid, names) : AreaObjectArt.ResolveItemInventory(aid, names);
        if (resolved.Path is not { } selection) return (null, $"inventory art {resolved.Status} {resolved.Detail}");
        var (picture, detail) = AreaItemPictureArt.Read(_stack, selection.Path, selection.Palette, _limits.MaxFileBytes, _limits.MaxRgbaBytes - _rgbaBytes);
        if (picture is null) return (null, detail);
        // The key names the palette, so each colour of one file asks the HD pack for its own picture.
        var query = HdInterfaceKey.Query(picture.Identity, 0, picture.Width, picture.Height, picture.Rgba, picture.Palette);
        return (UiSourceArtNames.Note(new(picture.Width, picture.Height, picture.Rgba, Hd: query), "item " + selection.Path[(selection.Path.LastIndexOf('/') + 1)..]), detail);
    }

    private IReadOnlyDictionary<int, string>? Table(AreaMappingRole role)
    {
        if (_tables.TryGetValue(role, out var known)) return known;
        var found = _stack.Resolve(AreaObjectArt.MappingPath(role));
        var table = found.Winner is { } winner && _stack.Read(winner) is { Status: ContentReadStatus.Read, Bytes: { } bytes } ? AreaObjectArt.ReadNameTable(bytes) : null;
        _tables[role] = table;
        return table;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stack.Dispose();
    }
}
