using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-035: the hover descriptions of the hotkey bar (docs/world/spell-cast-host.md#the-hotkey-bars-hover-descriptions-arc-ui-035; ledger
// HK19–HK23). The pointer entering a slot or a recent-action button shows its entry's description in the message window: a skill-bar
// button's hint, a spell's hint, an item's window (its type icon and its name in its colour); in a pane mode only the name, in the pane's
// text area. Leaving the slot takes the hint or item window away (the original blanks the window, Steamwoven shows the viewed entry again,
// ML7). The inventory window describes the item under a still pointer the same way (0x573C74).
public partial class TerrainViewerApp
{
    private protected int _hotkeyDescriptionsForSelfTest;

    private void HotkeySlotEntered(int entry)
    {
        if (_areaSession is not { } session) return;
        var dragged = _hotkeyDrag is { Kind: Arcanum.Presentation.Hud.HotkeyDragSourceKind.Entry } drag && drag.Entry == entry;
        DescribeHotkey(session, session.QueryHotkeys().Entries[entry], dragged);
    }

    private void HotkeyRecentEntered(int index)
    {
        if (_areaSession is not { } session) return;
        DescribeHotkey(session, session.QueryHotkeys().Recent[index], dragged: false);
    }

    /// <summary>The pointer left a slot or a recent-action button (0x550720): in the message mode the hint or item window goes; a name
    /// in a pane's text area stays.</summary>
    private void HotkeyDescriptionLeft()
    {
        if (_messageLog.PaneMode) return;
        _messageLog.ClearHover();
        _gameBarPanel?.MessageLog.Render();
    }

    /// <summary>0x550150 for <paramref name="entry"/>: the skill or spell hint is posted (shown only in the message mode and when no entry
    /// was stored in the last 3 s), the item window drawn; in a pane mode the name goes into the pane's text area.</summary>
    private protected void DescribeHotkey(GameSessionOwner session, HotkeyEntry entry, bool dragged)
    {
        if (!HotkeysActive || _gameBarContent is not { } content) return;
        var hover = AreaHoverDescriptions.Dispatch(entry, dragged);
        if (hover.Kind == AreaHotkeyHoverKind.None) return;
        AdoptSkillTexts(); AdoptSpellData();
        _hotkeyDescriptionsForSelfTest++;
        if (hover.Kind == AreaHotkeyHoverKind.Item) { DescribeItem(session, hover.Item!); return; }
        if (_messageLog.PaneMode)
        {
            if (_messageLog.ShowPaneName(MessagePaneMode, AreaHoverDescriptions.PaneName(hover, content.Texts, _spellData?.Data, item => item)))
                _gameBarPanel?.MessageLog.Render();
            return;
        }
        var data = _spellData?.Data;
        var hint = hover.Kind == AreaHotkeyHoverKind.Skill
            ? AreaHoverDescriptions.SkillHint(_skillTexts?.Texts, content.Texts, hover.Index)
            : AreaHoverDescriptions.SpellHint(hover.Index, AreaHoverDescriptions.SpellRow(session, data, hover.Index), data, content.Texts)
                with { Amount = SpellHintAmount(hover.Index, entry.Kind == HotkeyKind.ItemSpell ? entry.Item : null) };
        PostMessage(hint, hover.Kind == AreaHotkeyHoverKind.Skill ? "skill hint" : "spell hint", ofPointer: true);
    }

    /// <summary>What the hero's spell, or that of an item he holds, does now. Only the spells of the sixteen colleges: the names of the other records leave no room for it.</summary>
    private protected string SpellHintAmount(int spell, string? item = null) =>
        spell is >= 0 and < Arcanum.Data.Magic.SpellRecord.CollegeSpells ? SpellAmountText.Headline(SpellCasterNow()?.ForecastAmounts(spell, item)) : string.Empty;

    /// <summary>The weapon's spells replaced the spells or the other way round: the old mode's name goes (0x5506C0's mode build).</summary>
    private protected void ClearMessagePaneName()
    {
        if (_messageLog.PaneName is null) return;
        _messageLog.ClearPaneName();
        _gameBarPanel?.MessageLog.Render();
    }

    /// <summary>The bar mode a pane holds the window in: 8 the weapon's spells, 1 the spells, 2 the skills (ML8).</summary>
    private protected int MessagePaneMode => _itemPaneItem is not null ? 8 : _gameBar.IsOn(AreaBarButton.Spells) ? 1 : 2;

    /// <summary>0x57CCF0 for an item: the item's examine script first (<see cref="ExamineAllows"/>, ARC-DEV-326), then the item
    /// window in the message mode (0x554F10's first part), its name in a pane's text area. ARC-UI-1411 (ledger XR4): the original's wrapper
    /// describes any object, so an item lying on the map or held by an NPC (its map row)
    /// is described as well as the hero's own, an open window's and the barter panel's.</summary>
    private void DescribeItem(GameSessionOwner session, string item)
    {
        if (DescriptionOf(session, item, examine: true) is not { } described) return;
        var shown = _messageLog.PaneMode ? _messageLog.ShowPaneName(MessagePaneMode, described.Name, item: true)
            : _messageLog.ShowItem(AreaHoverDescriptions.ItemWindow(described));
        if (!shown) return;
        _gameBarPanel?.MessageLog.Render();
        // ARC-UI-3912: over a bar F10 hid the description goes to the popup.
        if (_messageLog.PaneMode) DrawMessagePopupPane(); else if (_messageLog.Shown is { } drawn) DrawMessagePopup(drawn);
    }

    /// <summary>What the item window says of an item; null when it says nothing. <paramref name="examine"/>: its examine script runs first and may decline.</summary>
    private AreaItemDescription? DescriptionOf(GameSessionOwner session, string item, bool examine)
    {
        // ARC-UI-2766: the hero's gold pile is named by the gold prototype's description (not the grid's empty kind) and holds the hero's coins.
        var kind = item == SessionHeroGrid.GoldEntity ? GoldPileKind() : InventoryItemKind(session, item) ?? PlacedItemKind(session, item) ?? RowlessItemKind(session, item);
        if (kind is null && ItemMapRow(item) is null) return null;
        var row = ItemMapRow(item);
        if (examine && !ItemExamineAllows(session, item, out row)) return null;
        var catalog = _hoverNames?.Catalog;
        var fallback = _inventoryHost is { } host ? host.ItemName(session, item, catalog, kind) : AreaInventoryHost.KindName(kind!.Value, catalog);
        return _hotkeyItemIcons?.Describe(kind ?? default, row, session.QueryItemIdentified(item), catalog, fallback, ItemWindowContext(session, item) is { } window ? window with { GoldCoins = GoldCoinsOf(session, item) } : null, session.QueryItemWeight(item))
            ?? new AreaItemDescription(null, fallback, AreaMessageColour.White);
    }

    /// <summary>ARC-UI-2766: the coins of a gold pile the item window describes: the hero's counter for the hero's pile, else the quantity of the loot or barter
    /// window's pile as its view shows it; null for any other item (the item's stored quantity then counts).</summary>
    private int? GoldCoinsOf(GameSessionOwner session, string item) =>
        item == SessionHeroGrid.GoldEntity ? session.QueryGold()
        : (InventoryOpen ? _inventoryPanel?.CurrentView?.LootGrid.FirstOrDefault(entry => entry.Entity == item)?.Quantity : null)
            ?? _barterPanel?.ArtView?.LootGrid.FirstOrDefault(entry => entry.Entity == item)?.Quantity;

    /// <summary>ARC-UI-1451: the kind of an item the hero dropped or threw that lies on the map, from the session's placed items (a made item
    /// has no map row; a kit item has none either). Null for any other item.</summary>
    private protected static SessionItemKind? PlacedItemKind(GameSessionOwner session, string item) =>
        session.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == item)?.Kind;

    /// <summary>ARC-UI-1458: the kind of a made or kit item that has no map row and that none of the hero's lists or the ground holds: one an NPC's or
    /// a container's list holds (a made item added to an NPC, a kit item the hero gave it), from the session. Null for any other item.</summary>
    private static SessionItemKind? RowlessItemKind(GameSessionOwner session, string item) =>
        session.QueryPrototypeItemKind(item);

    /// <summary>The map row of an item (one lying on the map, one an NPC or container holds, one the hero took), wherever its map is (ARC-WORLD-5810: <see cref="AreaInventoryHost.KnownRow"/>,
    /// so an item of a companion carried here from another map reads as at home); null for none.</summary>
    private protected AreaObjectRecord? ItemMapRow(string item) => _inventoryHost?.KnownRow(item);

    /// <summary>The first step of an item's description (<see cref="ExamineAllows"/> for an item with a row, <see cref="ExamineAllowsMade"/> for one the
    /// session made): false when the item's examine script answered skip default. <paramref name="row"/> is the item's map row, null for a made item.</summary>
    private bool ItemExamineAllows(GameSessionOwner session, string item, out AreaObjectRecord? row)
    {
        row = ItemMapRow(item);
        return row is not null ? ExamineAllows(row) : ExamineAllowsMade(session, item);
    }

    /// <summary>
    /// ARC-DEV-326 (B18, ledger HK22): the first step of every object description (0x57CD60, the call at 0x57CD93): the object's examine script
    /// (attachment point 0) runs with the hero as the triggerer, and the description follows only when it does not answer "skip default".
    /// The run's printed lines go to the message window as the original's print line does, its effects are the session's. An object with no
    /// script, a viewer without the script content or a run the viewer cannot apply (<see cref="AreaUseScriptHost.ExamineSkips"/>) describes as before.
    /// </summary>
    private protected bool ExamineAllows(AreaObjectRecord row)
    {
        if (_readyArea is not { } area || _areaSession is not { } session || UseScriptHost(area.Snapshot) is not { } host) return true;
        var ran = Awarded(host, host.RunExamine(row, session.Rules.Scripts));
        if (ran.Run is null && ran.Outcome == AreaScriptedUseOutcome.NoTeleport) return true;
        GD.Print($"ARC-DEV-326 examine entity={AreaUseScriptHost.EntityId(row)} outcome={ran.Outcome} run={ran.Run?.Outcome.ToString() ?? "-"} detail={ran.Detail}");
        foreach (var entry in ScriptLineEntries(ran.Printed)) PostMessage(entry, "script line");
        if (!AreaUseScriptHost.ExamineSkips(ran)) return true;
        _examineSkipsForSelfTest++;
        return false;
    }

    /// <summary>
    /// ARC-SCRIPT-1119 (HK24), ARC-UI-1458: the same first step for an item the session made (<c>made:n</c>) or one of the hero's starting kit (<c>kit:n</c>), which has no object row: its examine script is the
    /// prototype's point 0 (or the slot a run kept on the item), run by the session as an item run with the hero as the triggerer
    /// (<see cref="GameSessionOwner.RunItemExamine"/>). The description follows only when the answer is not "skip default"; the printed lines go to the
    /// message window. An item with no script, a viewer without the script content or a run the session cannot apply (refused, nothing applied)
    /// describes as before.
    /// </summary>
    private protected bool ExamineAllowsMade(GameSessionOwner session, string item)
    {
        if (RowlessItemKind(session, item) is null || _inventoryHost?.ItemScripts(session) is not { } host) return true;
        var ran = session.RunItemExamine(session.Version, item, host);
        if (ran.Scripts.Count == 0) return true;
        GD.Print($"ARC-SCRIPT-1119 examine entity={item} disposition={ran.Disposition} failure={ran.Failure} declined={ran.DeclinedBy?.ToString() ?? "-"}");
        foreach (var entry in AreaScriptMessages.Entries(ran.Messages.Select(message => new AreaPrintedLine(message.Kind, message.Text)))) PostMessage(entry, "script line");
        return ran.DeclinedBy is null;
    }

    private protected int _examineSkipsForSelfTest;

    /// <summary>ARC-UI-108: what the item window reads of the local PC and of the item's own state (null without a hero or the bars' texts).</summary>
    private AreaItemWindowContext? ItemWindowContext(GameSessionOwner? session, string? entity) =>
        session?.QueryItemViewer() is { } viewer && _gameBarContent?.Texts is { } texts ? new(viewer, texts, session, entity) : null;

    /// <summary>The still-pointer branch of the barter, identify and repair windows describes the item first (HK25); with the bars on but not drawn only its examine script runs. PROJECT: the
    /// original has no interface-on test here; it keeps an automated run without bars quiet.</summary>
    private void DescribeRestedItem(string item)
    {
        if (_areaSession is not { } session || !InterfaceBarsOn) return;
        _hotkeyDescriptionsForSelfTest++;
        if (_gameBarPanel is { Visible: true }) DescribeItem(session, item);
        else if (InventoryItemKind(session, item) is not null) ItemExamineAllows(session, item, out _);
    }

    /// <summary>The inventory window's still pointer rested on an item (or on none): a new item under it is described (0x573C74); the
    /// window keeps the last description when the pointer rests on no item.</summary>
    private void InventoryPointerStill(string? item)
    {
        if (item is null || _areaSession is not { } session || _gameBarPanel is not { Visible: true }) return;
        _hotkeyDescriptionsForSelfTest++;
        DescribeItem(session, item);
    }
}
