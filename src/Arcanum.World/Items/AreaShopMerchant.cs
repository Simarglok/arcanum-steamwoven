using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

public enum AreaShopMapStatus
{
    /// <summary>The shop map and its merchant are loaded.</summary>
    Ready,
    /// <summary>The map list has no <c>SHOPPING_MAP</c> row: the original starts the game at once (OS2).</summary>
    NoShopMap,
    /// <summary>The shop map has no NPC: the original starts the game at once (OS2).</summary>
    NoMerchant,
    /// <summary>The project could not load it (the map list, the map or its inventory): the shop is the kit alone, with the reason.</summary>
    Failed,
}

/// <summary>
/// ARC-UI-038: the shop map the original's new game runs on behind the menu (the map list's <c>SHOPPING_MAP</c>, 0x40FF50 with 2): its
/// name, runtime map and start tile (where the original's game reset puts the PC, 0x4B9BE0), its inventory map (the session seed and the
/// object rows) and the merchant the opening shop barters with: the first NPC of the whole map (0x4B97E0 gives the map's size, 0x440B40
/// with the NPC mask 0x10000 lists the objects of every sector in their lists' order, leaving out the destroyed and switched-off ones,
/// ledger OS7) in the seed's order, with its stored fields.
/// </summary>
public sealed record AreaShopMap(string Name, int RuntimeMap, CellCoord Start, AreaInventoryMap Inventory, string Merchant, CombatFields MerchantFields)
{
    /// <summary>The object flags the search leaves out (0x440B40 against the mask 0x5E2F88, written 3 at 0x43A4F0 and 0x43AAC4: destroyed
    /// 0x1 and off 0x2).</summary>
    public const uint SkippedObjectFlags = 0x3;

    /// <summary>The merchant's object row.</summary>
    public AreaObjectRecord MerchantRow => Inventory.Row(Merchant);

    /// <summary>The merchant of an inventory map (the original's first NPC, OS7): the first NPC holder of the seed whose stored fields carry
    /// neither flag of <see cref="SkippedObjectFlags"/>; null when there is none. An NPC before it whose stored fields do not read stops the
    /// search (<paramref name="unreadable"/>: the project cannot tell whether the original would take it).</summary>
    /// <param name="read">The stored fields of a row (null: <see cref="CombatFieldReader.Read(AreaObjectRecord)"/>; a test's fields).</param>
    public static (string Entity, CombatFields Fields)? FirstNpc(AreaInventoryMap inventory, out string? unreadable, Func<AreaObjectRecord, CombatFields?>? read = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        read ??= row => CombatFieldReader.Read(row).Fields;
        unreadable = null;
        foreach (var holder in inventory.Seed.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc))
        {
            if (read(inventory.Row(holder.Entity)) is not { Npc: not null } fields) { unreadable = holder.Entity; return null; }
            if ((fields.Object.Flags & SkippedObjectFlags) == 0) return (holder.Entity, fields);
        }
        return null;
    }

    /// <summary>The shop map of a map list row and its built inventory map; <see cref="AreaShopMapStatus.NoMerchant"/> without an NPC and
    /// <see cref="AreaShopMapStatus.Failed"/> when the row has no start or names another runtime map than the inventory's.</summary>
    public static AreaShopMapLoad From(MapListEntry entry, AreaInventoryMap inventory, Func<AreaObjectRecord, CombatFields?>? read = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(inventory);
        if (entry.Start is not { } start || start.X > int.MaxValue || start.Y > int.MaxValue)
            return new(AreaShopMapStatus.Failed, null, $"the shop map {entry.Name} has no start tile");
        if (entry.Runtime != inventory.RuntimeMap)
            return new(AreaShopMapStatus.Failed, null, $"the shop map {entry.Name} is runtime map {entry.Runtime}, its inventory {inventory.RuntimeMap}");
        if (FirstNpc(inventory, out var unreadable, read) is not { } merchant)
            return unreadable is not null ? new(AreaShopMapStatus.Failed, null, $"the shop map {entry.Name}: the stored fields of NPC {unreadable} do not read")
                : new(AreaShopMapStatus.NoMerchant, null, $"the shop map {entry.Name} has no NPC");
        return new(AreaShopMapStatus.Ready, new(entry.Name, entry.Runtime, new((int)start.X, (int)start.Y), inventory, merchant.Entity, merchant.Fields),
            $"{entry.Name} (runtime map {entry.Runtime}) merchant {merchant.Entity}");
    }

    /// <summary>
    /// Loads the shop map of the module of <paramref name="launch"/> (a whole map through the viewer's area load: the launch's module,
    /// archives and game folder with the shop map's name, no sector, arrival or hero) and builds its inventory map. Never throws for data:
    /// a missing map list row is <see cref="AreaShopMapStatus.NoShopMap"/>, a load or inventory the project refuses is
    /// <see cref="AreaShopMapStatus.Failed"/> with the reason.
    /// </summary>
    public static AreaShopMapLoad Load(TerrainViewerArguments launch, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(launch);
        if (launch.GameRoot is null) return new(AreaShopMapStatus.Failed, null, "the launch names no game folder (--game-root)");
        MapListEntry? entry;
        try
        {
            var found = AreaContentRoot.Discover(launch.ModulePath);
            if (found.Status != AreaContentRootStatus.Ready) return new(AreaShopMapStatus.Failed, null, "the module's content did not mount: " + found.Detail);
            var opened = ContentStack.OpenShared(found.Plan!);
            if (opened.Status != ContentStackStatus.Ready) return new(AreaShopMapStatus.Failed, null, "the module's content did not open: " + opened.Status);
            using var stack = opened.Stack!;
            var list = MapList.Read(stack);
            if (list.Status != MapListStatus.Read) return new(AreaShopMapStatus.Failed, null, "the map list did not read: " + list.Status);
            entry = list.OfType(MapListType.Shopping);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new(AreaShopMapStatus.Failed, null, "the map list did not read: " + error.GetType().Name);
        }
        if (entry is null) return new(AreaShopMapStatus.NoShopMap, null, "the map list has no SHOPPING_MAP");
        TerrainLoadResult result;
        try
        {
            result = AreaLoadOperation.Execute(1, launch with { AreaMapName = entry.Name, AreaMapSector = null, AreaMapArrival = null, Hero = null, MainMenu = false },
                token);
        }
        catch (Exception error) when (error is InvalidOperationException or AreaException or IOException or InvalidDataException)
        {
            return new(AreaShopMapStatus.Failed, null, $"the shop map {entry.Name} did not load: {error.GetType().Name} {error.Message}");
        }
        if (result.Area is not { } area || result.AreaStepSnapshot is not { } steps)
            return new(AreaShopMapStatus.Failed, null, $"the shop map {entry.Name} loaded without its objects");
        var build = AreaInventoryMap.Build(area.Snapshot, steps, token);
        if (build.Map is null) return new(AreaShopMapStatus.Failed, null, $"the shop map {entry.Name} has no inventory ({build.Status} {build.Detail})");
        return From(entry, build.Map);
    }
}

public sealed record AreaShopMapLoad(AreaShopMapStatus Status, AreaShopMap? Map, string Detail);

/// <summary>
/// ARC-UI-038: the opening shop's barter (window 15's refresh, 0x545E80, ledger OS2, OS7) on a session made for the new character on the
/// shop map, as the original's new game runs on it behind the menu: the shop map's seed is attached, the merchant forgets the PC
/// (0x4C0F50), its inventory regenerates (0x463E20: a merchant without a source of its own keeps only its persistent items) and then its
/// substitute container's (0x45F650 → 0x463E20), and the barter window opens on the hero and the merchant (0x572240 with 1: the
/// container's gold moves to the merchant and both lists are identified, then the window's restock schedule of the container). The
/// session stays the shop's until <see cref="Take"/> hands it to the game (whose start wields the best items and teleports the PC to
/// the start map, OS5), or <see cref="Dispose"/> drops it (the shop's Back: the next opening makes the kit and the shop anew).
/// </summary>
public sealed class AreaShopSession : IDisposable
{
    private GameSessionOwner? _owner;
    private readonly AreaBarterData _data;
    private readonly AreaItemScriptHost? _itemScripts;

    private AreaShopSession(GameSessionOwner owner, AreaShopMap map, AreaBarterData data, AreaInventoryHost inventory, AreaItemScriptHost? itemScripts, AreaBarter barter,
        SessionBarterOpenResult opened, SessionRegenerateResult merchant, SessionRegenerateResult? container)
    {
        _owner = owner; _data = data; _itemScripts = itemScripts; Map = map; Inventory = inventory; Barter = barter; Opened = opened; MerchantRegeneration = merchant;
        ContainerRegeneration = container;
    }

    public AreaShopMap Map { get; }
    /// <summary>The inventory host of the shop map (its rows name and describe the merchant's wares).</summary>
    public AreaInventoryHost Inventory { get; }
    public AreaBarter Barter { get; }
    /// <summary>The barter open's session part (the moved coins, the identified items).</summary>
    public SessionBarterOpenResult Opened { get; }
    public SessionRegenerateResult MerchantRegeneration { get; }
    /// <summary>The substitute container's regeneration; null without a container.</summary>
    public SessionRegenerateResult? ContainerRegeneration { get; }
    /// <summary>The shop's session; null once taken or disposed.</summary>
    public GameSessionOwner? Owner => _owner;

    /// <summary>
    /// Opens the shop on <paramref name="owner"/>, a session made for the new character with its actor at the shop map's start and the
    /// window's choices and the editor's presses applied (as the start applies them). Null with the reason when a step is refused (the
    /// caller then disposes the session); the original's refused barter opening starts the game, which the caller decides.
    /// </summary>
    /// <param name="name">An item's name for the window (its entity and kind).</param>
    /// <param name="merchantName">The merchant's name.</param>
    /// <param name="effects">ARC-UI-1806: the effect rules of the new character's hero tables, for the merchant's sheet (its Gambling skill opens the bet and opposes the
    /// hero's check, as in the dialog's barter window); null: the merchant has no sheet and the bet gate refuses.</param>
    /// <param name="scriptContent">ARC-UI-1806: the script content (the generated dialog texts and the merchant's override dialog) the merchant's bet lines are read from, borrowed
    /// and asked at each line and at each item-script run of the opening regeneration (ARC-SCRIPT-3242); null or no content: no line is said (the gate's refusals then print nothing, as the dialog's window does without texts).</param>
    /// <param name="npcName">ARC-SCRIPT-2811 (ledger NM3): the merchant's name as a line's <c>@npcname@</c> prints it, its description taken as a recognized NPC (<see cref="AreaDialogNames.NpcNameSource"/>; the window's <paramref name="merchantName"/> is the
    /// not-yet-met description); null: the window's name.</param>
    /// <param name="artExists">Whether a critter art id's file exists, which the wear test of the merchant's figure asks last; null: only the art's parts are tested.</param>
    public static AreaShopSession? Open(GameSessionOwner owner, AreaShopMap map, AreaBarterData data, Func<string, SessionItemKind, string> name,
        string merchantName, out string? refused, Func<int, EffectRule?>? effects = null, Func<ScriptContent?>? scriptContent = null, Func<AreaObjectRecord, string?>? npcName = null,
        Func<uint, bool>? artExists = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(name);
        refused = null;
        var shopMap = new SessionMapId(map.RuntimeMap);
        if (owner.QueryActor().Map != shopMap) { refused = $"the session's actor is on runtime map {owner.QueryActor().Map.RuntimeMap}, not the shop map's {map.RuntimeMap}"; return null; }
        owner.PlaceHeroOn(AreaCreationGround.Ground);
        var attached = owner.AttachMapInventory(shopMap, map.Inventory.Seed);
        if (attached.Disposition == GameSessionDisposition.Rejected) { refused = $"the shop map's inventory did not attach ({attached.Failure})"; return null; }
        // 0x4C0F50 (R6): the merchant forgets meeting the PC.
        var forgot = owner.ForgetReaction(owner.Version, map.Merchant);
        if (forgot.Disposition == GameSessionDisposition.Rejected) { refused = $"the merchant did not forget the PC ({forgot.Failure})"; return null; }
        var inventory = new AreaInventoryHost([map.Inventory], prototypeFields: data.Prototype);
        var restock = new AreaRestockHost(owner, inventory, data, NoScreen.Instance, artExists);
        // ARC-SCRIPT-3242 (exe 0x463E20 → 0x4617F0 → 0x461810 / 0x466640): the regeneration of the merchant and its container runs the created items' get (4) and insert-item (21) scripts and the clear's remove-item scripts (28), with the holder as the triggerer. The shop
        // map is the actor's map and the only map the host reads rows of, so its inventory map is the host's (the content is asked when a script runs; no shown map's use host exists before the game starts, see the limits in docs/world/inventory-runtime.md).
        var itemScripts = scriptContent is null ? null : AreaItemScriptHost.Lazy(owner, [map.Inventory], scriptContent, effects);
        var combat = new AreaCombatHost(inventory, data.Prototype, () => owner);
        var world = new AreaEventWorld(() => combat, () => null, restock: () => restock, itemScripts: () => itemScripts);
        AreaShopWearer.Describe(owner, inventory, combat, world);
        var merchantRegeneration = owner.RegenerateInventory(owner.Version, map.Merchant, world);
        if (merchantRegeneration.Disposition == GameSessionDisposition.Rejected) { refused = $"the merchant's inventory did not regenerate ({merchantRegeneration.Failure})"; return null; }
        var row = map.MerchantRow;
        if (AreaBarterMerchant.From(map.Merchant, merchantName, map.MerchantFields, data, owner) is not { } merchant)
        {
            refused = "the shop map's merchant is not an NPC";
            return null;
        }
        if (row is { WorldX: { } x, WorldY: { } y } && x is >= int.MinValue and <= int.MaxValue && y is >= int.MinValue and <= int.MaxValue)
            merchant = merchant.WithSubstitute(map.Inventory.Substitute(map.Merchant), new((int)x, (int)y), data);
        SessionRegenerateResult? containerRegeneration = null;
        if (merchant.Container is { } container)
        {
            containerRegeneration = owner.RegenerateInventory(owner.Version, container, world);
            if (containerRegeneration.Disposition == GameSessionDisposition.Rejected)
            {
                refused = $"the merchant's container did not regenerate ({containerRegeneration.Failure})";
                return null;
            }
        }
        var state = new AreaConversationState(owner, shopMap, [map.Merchant], AreaConversationProfile.Diagnostic.InitialReaction, scopes: [AreaConversationHost.Scope(row)], rows: [row]);
        // ARC-UI-1806: the bet in this window as in the dialog's: the merchant's Gambling skill from its stored sheet and its generated lines.
        var lines = new AreaShopLines(owner, row, state, scriptContent, npcName is null ? merchantName : AreaDialogNames.NpcName(npcName, row)!);
        var barter = new AreaBarter(owner, inventory, data, merchant, () => state.Reaction(0),
            delta => owner.AdjustReaction(owner.Version, map.Merchant, state.NpcFactsFor(0), state.PcFactsFor(0), delta).Disposition == GameSessionDisposition.Changed, name,
            merchantGambling: () => effects is not null && AreaAdvancement.Npc(owner, map.Merchant, map.MerchantFields, effects) is { } sheet
                ? owner.QueryNpcSkills(sheet.Loaded, sheet.Modifiers)[Arcanum.Simulation.Skills.Skill.Gambling] : null,
            npcLine: category => lines.Pick(GamblingRules.LineRange(category)))
        {
            // The shop's merchant stands alive and idle on its map: nothing takes its voice.
            Lines = new((first, last) => lines.Pick((first, last)), lines.PickClass, () => true),
        };
        var opened = barter.Open();
        // ARC-WORLD-090: a substitute container that is gone leaves the merchant trading from its own list.
        if (opened is { Disposition: GameSessionDisposition.Rejected, Failure: GameSessionFailure.UnknownHolder } && barter.Merchant.Container is not null)
        {
            barter = barter.WithoutContainer();
            opened = barter.Open();
        }
        if (opened.Disposition == GameSessionDisposition.Rejected) { refused = $"the barter window did not open ({opened.Failure})"; return null; }
        // The window's open schedules the shown object's restock: the container, else the merchant (RK2, RK9).
        if (AreaRestockHost.Schedule(owner, inventory, barter.Merchant.Container ?? barter.Merchant.Entity) is { Disposition: GameSessionDisposition.Rejected } schedule)
        {
            refused = $"the restock was not scheduled ({schedule.Failure})";
            return null;
        }
        return new(owner, map, data, inventory, itemScripts, barter, opened, merchantRegeneration, containerRegeneration);
    }

    /// <summary>The wear facts of a ware the hero bought (not a kit item, whose facts are the kit's): from its object row's fields on the shop
    /// map, or for an item the regeneration made from its prototype's stored fields (as the restock host's NPC wield reads them); null for
    /// an item the hero does not hold or whose facts do not read.</summary>
    public SessionWearableItem? Wearable(string entity)
    {
        if (_owner is not { } owner) return null;
        // A map item the hero took, or (ARC-WORLD-055) an item the session made that the hero took from the merchant.
        SessionItemKind? kind = owner.QueryPcInventory().FirstOrDefault(item => item.Entity == entity) is { Entity: not null } taken ? taken.Kind
            : owner.QueryMadeItems().FirstOrDefault(item => item.Entity == entity) is { Entity: not null } made ? made.Kind : null;
        if (kind is not { } held) return null;
        var fields = Map.Inventory.TryGetRow(entity, out var row) ? CombatFieldReader.Read(row).Fields : _data.Prototype(held.Prototype);
        return fields is null ? null : SessionEquipmentFacts.Wearable(held, fields);
    }

    /// <summary>The hero's doll in this shop (ledger R6760-1): the wear moves on the shop's session, with the kit's wear facts by kit number. No spell of
    /// an item runs before the game has a map. Null once the session is taken or dropped.</summary>
    public AreaHeroDoll? HeroDoll(IReadOnlyList<SessionWearableItem?>? kitWear, Func<uint, bool>? artExists) =>
        _owner is null ? null : new(Inventory, kitWear, artExists, _itemScripts, null);

    /// <summary>
    /// The game's start on this session (0x5412E0 with the new-game flag, OS5): the best weapon and body armour into empty slots, the
    /// kit's wear facts by kit number and a bought ware's from its shop row (<see cref="AreaNewCharacter.WieldStart"/>), their wield scripts through the shop's host, then the PC is
    /// teleported to the start map's tile (<paramref name="startMap"/>, <paramref name="start"/>) by the session's change of place (<see cref="AreaNewGameStart"/>). Null on success, else why the session
    /// refused it: the session is not taken, but a wield done before a refused teleport stays (the caller drops the shop then).
    /// </summary>
    public string? Start(IReadOnlyList<SessionWearableItem?> kitWear, SessionMapId startMap, CellCoord start, Func<uint, bool>? artExists = null)
    {
        ArgumentNullException.ThrowIfNull(kitWear);
        if (_owner is not { } owner) return "the shop's session is gone";
        if (AreaNewCharacter.WieldStart(owner, kitWear, Wearable, artExists, _itemScripts) is { } wield) return wield;
        // ARC-DEV-115 (MIG11 S4, RL29): the teleport is the session's change of place with the start's flags (0x45), not a bare placement.
        return AreaNewGameStart.Run(owner, startMap, start, NeighborDirection.XPlus) is { } refused ? $"the start map's teleport was refused ({refused})" : null;
    }

    /// <summary>Hands the session to the game: this shop no longer disposes it.</summary>
    public GameSessionOwner Take()
    {
        var owner = _owner ?? throw new ObjectDisposedException(nameof(AreaShopSession));
        _owner = null;
        return owner;
    }

    public void Dispose()
    {
        _owner?.Dispose();
        _owner = null;
    }

    // The shop's merchant is regenerated directly, without the screen test of the restock event.
    private sealed class NoScreen : IAreaRestockScreen
    {
        public static NoScreen Instance { get; } = new();
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (0, 0);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }
}

/// <summary>
/// ARC-UI-1806: the opening shop's merchant lines for the bet, the quotes and the refusals (<see cref="AreaConversationHost.PickLine"/> without a conversation host: the shop map has no dialog
/// speakers): a random line of a range of the plain NPC files for the merchant, its own override line first, read from the player's generated files at each pick
/// and never stored. Null when nothing can be said (no content, texts that did not load, a range without an entry, a refused roll); the greeting texts are loaded once.
/// </summary>
internal sealed class AreaShopLines(GameSessionOwner owner, AreaObjectRecord row, AreaConversationState state, Func<ScriptContent?>? scriptContent, string merchantName)
{
    private AreaGreetingTexts? _texts;

    public string? Pick((int First, int Last) range) => Say((port, query, names) =>
        DialogFollowerComment.Say(port, query, range.First, range.Last, names, DialogTextEncoding.Windows1252, DialogConversationOptions.HardMaxTextBytes, null));

    /// <summary>The merchant's line of <paramref name="group"/> by its social class (<see cref="AreaConversationHost.PickClassLine"/>).</summary>
    public string? PickClass(int group) => Say((port, query, names) =>
        DialogFollowerComment.SayClass(port, query, group, names, DialogTextEncoding.Windows1252, DialogConversationOptions.HardMaxTextBytes));

    private string? Say(Func<AreaGreeting, DialogReactionQuery, DialogSpeakerNames, DialogGenericGreetingResult> say)
    {
        try
        {
            if (scriptContent?.Invoke() is not { } content) return null;
            _texts ??= AreaGreetingTexts.Load(content.Plan);
            if (_texts.Status != AreaGreetingTextsStatus.Ready) return null;
            var speaker = new AreaSpeaker(0, row, 0, 0, 0);
            var overrides = AreaGreeting.OverrideScript(speaker) is { } script && content.Dialog(script, owner.Rules.Data) is { Status: ScriptContentStatus.Read } read ? read.Document : null;
            var pc = owner.QueryHeroDialogFacts() ?? AreaConversationProfile.Diagnostic.Pc;
            var said = say(new AreaGreeting(owner, speaker, state, pc, _texts, overrides), new DialogReactionQuery(AreaConversationState.Npc(0), AreaConversationState.PcParticipant),
                AreaDialogNames.For(owner, AreaConversationProfile.Diagnostic.Names, merchantName));
            return said.Status == DialogGenericGreetingStatus.Said ? said.Text : null;
        }
        // As the host's line pick: a courtesy of the window, not its gate; a texts, facts or session failure says nothing (typed failure at the boundary).
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }
}
