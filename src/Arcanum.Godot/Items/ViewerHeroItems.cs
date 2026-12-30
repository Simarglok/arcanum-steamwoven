using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the classes of the hero's things ask of the open inventory window. An answer is asked anew each time.</summary>
internal interface IInventoryWindowPort
{
    /// <summary>Whether the inventory window is open.</summary>
    bool InventoryOpen { get; }
    /// <summary>Whether a game with its inventories runs on the shown map.</summary>
    bool InventoryActive { get; }
    /// <summary>The partner of the open inventory window; null in the hero's own.</summary>
    string? InventoryHolder { get; }
    /// <summary>The inventory host, which reads the facts and names of items.</summary>
    AreaInventoryHost? InventoryHost { get; }
    /// <summary>The name tables; null before they are read.</summary>
    ObjectDescriptionCatalog? Names { get; }
    /// <summary>What the inventory window shows.</summary>
    AreaInventoryView InventoryView(string? holder);
    /// <summary>The status line of the program is written anew.</summary>
    void RefreshReadyStatus();
}

/// <summary>What <see cref="ViewerHeroItems"/> asks of the client.</summary>
internal interface IHeroItemsPort : IInventoryWindowPort
{
    /// <summary>The open window is drawn again with the text in its status line.</summary>
    void ShowStatus(string? holder, string text);
    ISessionItemTriggers? ItemTriggersNow();
    /// <summary>A wear the player asked for, with the art test of the hero's body.</summary>
    EquipmentMutationResult HeroWear(GameSessionOwner session, string item, EquipmentSlot slot, SessionWearableItem wearable, ISessionItemTriggers? triggers);
    /// <summary>What the item window says of an item; null when it says nothing.</summary>
    AreaItemDescription? Describe(GameSessionOwner session, string item, bool examine);
    SessionItemKind? KindOf(GameSessionOwner session, string item);
    /// <summary>The spell, of the hero or of an item, that waits for a thing of the bag; null when none does.</summary>
    (SessionSpellCaster Caster, int Spell, ulong Mask)? ChoiceOfThing { get; }
    /// <summary>What the cursor that waits for a thing noted last; it has no line in the window.</summary>
    string ChoiceNotice { get; }
    void ForgetChoiceNotice();
}

/// <summary>What a page of the pad asks about the things in the open window: of the running game (<see cref="ViewerHeroItems"/>) or of the shop before a new one (<see cref="ViewerShopItems"/>).</summary>
internal interface IViewerThingFacts
{
    /// <summary>The state of the game the answers hold for.</summary>
    (GameSessionVersion, GameRules)? Version { get; }
    SessionItemKind? KindOf(string item);
    /// <summary>What the item window says of an item; null when it says nothing.</summary>
    /// <param name="examine">The item's examine script runs first, as when the pointer comes to rest on it, and may decline.</param>
    AreaItemDescription? Describe(string item, bool examine);
    AreaItemUseFacts? UseFacts(string item);
    /// <summary>What the move of a thing between the hero and the holder an open window shows would meet; null when its facts do not read.</summary>
    /// <param name="take">The holder's thing would go to the hero; else the hero's to the holder.</param>
    AreaExchangeForecast? ExchangeForecast(string holder, string item, bool take);
    /// <summary>The places on the hero's body a thing of the shown holder can be worn on.</summary>
    IReadOnlyList<EquipmentSlot> HolderWearSlots(string item);
}

/// <summary>The hero's things in the open inventory window: wearing, taking off, repairing, and what the game tells of one.</summary>
internal sealed class ViewerHeroItems(ViewerScene scene, IHeroItemsPort client) : IViewerThingFacts
{
    private readonly ViewerScene _scene = scene;
    private readonly IHeroItemsPort _client = client;

    /// <summary>What the last <see cref="Repair"/> answered; null when it asked nothing.</summary>
    internal SessionRepairResult? LastRepair { get; private set; }

    /// <summary>What the session answered to the last act in a window with two sides; the window's moves note it.</summary>
    internal AreaMoveAnswers Answers { get; } = new();

    private bool Ready => _client.InventoryOpen && _client.InventoryActive;
    private AreaInventoryHost Host => _client.InventoryHost!;
    private string NameOf(string item) => Host.ItemName(_scene.Session!, item, _client.Names);

    /// <summary>ARC-SKILLS-007: the hero repairs one of its items with the Repair skill (the original's skill-bar repair, which
    /// charges no action points and makes the hero the repairer).</summary>
    public void Repair(string item)
    {
        LastRepair = null;
        if (!Ready) return;
        var (holder, session) = (_client.InventoryHolder, _scene.Session!);
        string message;
        if (Host.RepairBaseline(session, item, _scene.Kit.Durability) is not { } baseline) message = "not repaired: no condition for this item";
        else
        {
            var result = LastRepair = session.RepairWithSkill(session.Version, item, baseline);
            message = result.Disposition == GameSessionDisposition.Rejected ? $"not repaired: {result.Failure}"
                : (result.Repair == Arcanum.Simulation.Items.ItemRepairStatus.NothingToRepair ? "nothing to repair"
                    : result.Amount > 0 ? $"repaired {result.Amount} hit point(s)" : "the repair restored nothing")
                + (result.FateUsed ? " (fate point)" : string.Empty);
            GD.Print($"ARC-SKILLS-007 repair item={item} disposition={result.Disposition} failure={result.Failure} status={result.Repair} amount={result.Amount} " +
                $"damage={result.Condition?.Damage} broken={result.Condition?.Broken}");
        }
        _client.ShowStatus(holder, message);
        _client.RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-UI-015: puts a PC item into a wear slot through the session (the original's drop of a held item on a doll slot, ledger IW3):
    /// the wear check and the occupant's no-drop flag and insert check refuse with a message, an occupant goes back to the pack. The art lookup is
    /// the hero's body art's (ARC-RENDER-5417). Moving, wearing and taking off cost
    /// no action points, in a turn-based round too (IW8). The item's scripts run through the item script host; its item spells through
    /// the cast host's triggers when the map has one.
    /// </summary>
    public void Wear(string item, EquipmentSlot slot)
    {
        if (!Ready) return;
        var (holder, session, name) = (_client.InventoryHolder, _scene.Session!, NameOf(item));
        string message;
        if (Host.Wearable(session, item, _scene.Kit.Wear) is not { } wearable) message = $"not worn: {name} has no wear values here";
        else
        {
            // The triggers first: building them may rebuild the cast host, which can end a spell goal and change the session.
            var triggers = _client.ItemTriggersNow();
            var result = _client.HeroWear(session, item, slot, wearable, triggers);
            message = AreaInventoryHost.WearText(result, name, slot, false, NameOf);
            GD.Print($"ARC-UI-015 wear item={item} slot={slot} disposition={result.Disposition} failure={result.Failure} refusal={result.Refusal} " +
                $"displaced={result.Displaced ?? "-"} rolled-back={result.RolledBack} scripts={result.Scripts.Count} spells={result.ItemSpells.Count} worn={session.QueryEquipment().Worn.Count}");
        }
        _client.ShowStatus(holder, message);
        _client.RefreshReadyStatus();
    }

    /// <summary>ARC-UI-015: takes a worn item off into the pack (the original's drop of a worn item on the grid, ledger IW4); the insert
    /// check (a Technophobia hero's technological item) and the item's no-drop flag refuse with a message.</summary>
    public void TakeOff(EquipmentSlot slot)
    {
        if (!Ready) return;
        var (holder, session) = (_client.InventoryHolder, _scene.Session!);
        var worn = session.QueryEquipment().Worn.FirstOrDefault(item => item.Slot == slot);
        var name = worn is null ? AreaInventoryHost.SlotName(slot) : NameOf(worn.Entity);
        var triggers = _client.ItemTriggersNow();
        var result = session.Unequip(session.Version, slot, Host.InsertCheck, Host.ItemScripts(session), triggers);
        var message = AreaInventoryHost.WearText(result, name, slot, true, NameOf);
        GD.Print($"ARC-UI-015 take-off slot={slot} disposition={result.Disposition} failure={result.Failure} refusal={result.Refusal} " +
            $"scripts={result.Scripts.Count} spells={result.ItemSpells.Count} worn={session.QueryEquipment().Worn.Count}");
        _client.ShowStatus(holder, message);
        _client.RefreshReadyStatus();
    }

    public AreaItemDescription? Describe(string item, bool examine) => _scene.Session is { } session ? _client.Describe(session, item, examine) : null;

    public SessionItemKind? KindOf(string item) => _scene.Session is { } session ? _client.KindOf(session, item) : null;

    public AreaItemUseFacts? UseFacts(string item) => _scene.Session is { } session ? _client.InventoryHost?.UseFacts(session, item, _scene.Kit.Use) : null;

    /// <summary>What a repair with the skill would do; null when the rules tell nothing ahead.</summary>
    public SessionRepairForecast? RepairForecast(string item) => _scene.Session is { } session && Host.RepairBaseline(session, item, _scene.Kit.Durability) is { } baseline ? session.Chances.Repair(item, baseline) : null;

    public AreaExchangeForecast? ExchangeForecast(string holder, string item, bool take) =>
        _scene.Session is not { } session || _client.InventoryHost is not { } host || KindOf(item) is not { } kind ? null
        : take ? AreaExchangeForecast.Take(session, host, holder, item, kind) : AreaExchangeForecast.Give(session, host, holder, item, kind);

    public IReadOnlyList<EquipmentSlot> HolderWearSlots(string item) =>
        _scene.Session is { } session && _client.InventoryHost is { } host && KindOf(item) is { } kind ? AreaInventoryHost.WearSlots(host.HolderItemWearable(session, item, kind)) : [];

    /// <inheritdoc cref="IHeroItemsPort.ChoiceNotice"/>
    public string ChoiceNotice => _client.ChoiceNotice;
    public void ForgetChoiceNotice() => _client.ForgetChoiceNotice();

    public bool Choosing => _client.ChoiceOfThing is not null;

    private readonly Dictionary<string, bool> _fits = new(StringComparer.Ordinal);
    private (GameSessionVersion, int, ulong)? _fitsOf;

    /// <summary>Whether the spell that waits for a thing takes this one, by the test its press makes. An answer is kept while the game and the spell are the same.</summary>
    public bool Fits(string item)
    {
        if (_scene.Session is not { } session || _client.ChoiceOfThing is not { } choice) return false;
        if (_fitsOf != (session.Version, choice.Spell, choice.Mask)) { _fits.Clear(); _fitsOf = (session.Version, choice.Spell, choice.Mask); }
        if (!_fits.TryGetValue(item, out var fits)) _fits[item] = fits = choice.Caster.PickTarget(SessionSpellCaster.Hero, choice.Spell, choice.Mask, item, null).Test.Passes;
        return fits;
    }

    public (GameSessionVersion, GameRules)? Version => _scene.Session is { } session ? (session.Version, session.Rules) : null;
}
