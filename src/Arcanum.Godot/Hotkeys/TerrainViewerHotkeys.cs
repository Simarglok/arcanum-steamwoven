using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-022: the original's hotkey bar in the AREA view (ledger "Hotkey bar", HK rows). The keys 1..0 activate the session's entries 0..9
// and A the latest recent action, as 0x54DE50 → 0x57F1D0 and 0x57DC60 do (not while another critter acts in a turn-based round). The bar's
// art and its drag and drop are ARC-UI-027 (TerrainViewerHotkeyBar.cs); the viewer keeps stand-in keys: Ctrl+1..0 puts the latest recent action on that entry
// (a stand-in for the skill bar, which the viewer does not draw: the original drags from the bars, not from the recent-action buttons, HK13), Ctrl+Shift+1..0 empties the entry, and 1..0 while an item is held in the
// inventory window drops it on the entry. A spell pressed in the spell pane and the palette's Prowl action (the skill bar's prowling
// button) become the latest recent action (0x57EFA0). The activation carries out what the viewer has: a spell (the spell UI's activation),
// an item's spell (its weapon wielded first), the four skill-bar buttons (prowling, pick pocket, disarm traps, the repair button's inventory window), a weapon's or armour's hotkey wear and
// an item's use, the bag's own (UseSlotItem). ARC-UI-1113: the pick pocket button arms the pick pocket's cursor.
public partial class TerrainViewerApp
{
    private protected string? _hotkeyNotice;
    private protected int _hotkeyActivations;

    private bool HotkeysActive => SpellMapActive && _areaSession?.QueryHero() is not null;

    /// <summary>ARC-UI-5240: whether the key that makes an item's hot key use it on the hero is held (Shift, ledger HK1); the bar's lamp shows it, so both read it here.</summary>
    private protected bool HotkeyOnHeroHeld => Godot.Input.IsKeyPressed(Key.Shift);

    /// <summary>The keys 1..0 and A while the AREA session has a hero. Returns true when the key belongs to the bar, so it is not reported as
    /// a reserved, unimplemented original key.</summary>
    private bool RouteHotkeyKey(WorldKeyDecision decision, WorldKeyModifiers modifiers)
    {
        var entry = decision.Key is >= WorldKey.Digit0 and <= WorldKey.Digit9 ? (decision.Key == WorldKey.Digit0 ? 9 : decision.Key - WorldKey.Digit1) : (int?)null;
        if (!HotkeysActive || entry is null && decision.Key != WorldKey.A) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || PanelOutsideStackOpen || ConversationOpen || WorldUiFocus) { _hotkeyNotice = "hotkey ignored: palette, menu, dialog or UI focus owns input"; RefreshAreaStatus(); return true; }
        var session = _areaSession!;
        // ARC-UI-027: the entry a drag holds is skipped by its key (0x57F1D0, HK8, HK15), and the stand-in keys leave it alone.
        var dragged = entry is { } held && _hotkeyDrag is { Kind: Arcanum.Presentation.Hud.HotkeyDragSourceKind.Entry } drag && drag.Entry == held;
        if (dragged && (modifiers & WorldKeyModifiers.Ctrl) != 0) { _hotkeyNotice = $"hotkey {KeyName(entry!.Value)}: being dragged"; RefreshAreaStatus(); return true; }
        if (entry is { } slot && (modifiers & WorldKeyModifiers.Ctrl) != 0)
        {
            GameSessionMutationResult? result = (modifiers & WorldKeyModifiers.Shift) != 0 ? session.ClearHotkey(session.Version, slot)
                : session.QueryHotkeys().Recent[0] is { IsEmpty: false } latest ? session.AssignHotkey(session.Version, slot, latest)
                : null;
            _hotkeyNotice = result is not { } done ? "no recent action to put on the bar" : $"hotkey {KeyName(slot)}: {done.Disposition} {done.Failure}";
            GD.Print($"ARC-UI-022 hotkey-set slot={slot} disposition={result?.Disposition.ToString() ?? "-"} failure={result?.Failure.ToString() ?? "-"} "
                + $"entry={session.QueryHotkeys().Entries[slot].Describe()}");
            RefreshAreaStatus();
            return true;
        }
        PressHotkey(entry, dragged);
        return true;
    }

    /// <summary>The press itself, the same for a key and for the pad: an entry of the bar, or without one the latest recent action.</summary>
    /// <returns>What came of it; null when nothing was activated, which <see cref="_hotkeyNotice"/> explains.</returns>
    private string? PressHotkey(int? entry, bool dragged = false)
    {
        var session = _areaSession!;
        // Another critter's turn ends the key handler for the digits (0x54DE50); the character A has no such test (HK8).
        var round = session.QueryCombatRound();
        var otherActs = entry is not null && InTurnBasedRound && round is not null && !round.Actor.IsHero;
        var target = entry is { } index ? session.QueryHotkeys().Entries[index] : session.QueryHotkeys().Recent[0];
        if (!HotkeyRules.KeyActivates(true, otherActs, false, target, dragged))
        {
            _hotkeyNotice = otherActs ? "hotkey ignored: another critter's turn" : dragged ? $"hotkey {KeyName(entry!.Value)}: being dragged" : $"hotkey {(entry is { } e ? KeyName(e) : "A")}: empty";
            RefreshAreaStatus();
            return null;
        }
        return ActivateHotkey(target, entry is { } at ? KeyName(at) : "A");
    }

    /// <summary>An item held in the inventory window dropped on entry <paramref name="slot"/> (the window owns every key while open).</summary>
    private bool DropHeldOnHotkey(InputEventKey key)
    {
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (!key.Pressed || key.Echo || routed is < Key.Key0 or > Key.Key9 || !HotkeysActive || _inventoryPanel?.Held is null) return false;
        DropHeldItemOnEntry(routed == Key.Key0 ? 9 : (int)(routed - Key.Key1));
        return true;
    }

    /// <summary>The item the inventory window holds dropped on entry <paramref name="slot"/> (by its key, or ARC-UI-027 a click on its slot).</summary>
    private void DropHeldItemOnEntry(int slot)
    {
        // ARC-UI-052: a looted holder's item is not the hero's: it does not go on the bar (it stays on the cursor).
        if (_inventoryPanel?.Held is not { } held || held.Partner || _areaSession is not { } session) return;
        if (held.Worn is not null)
        {
            _inventoryStatus = "a worn item cannot go on the hotkey bar here (not ready)";
            _inventoryPanel.Render(InventoryView(_inventoryPanel.Holder), _inventoryStatus);
            return;
        }
        _inventoryPanel.Hold(null);
        _sound.PlayReleasedItemSounds(held.Entity);
        // Also over the slot that holds the other one (0x462A30); the gamepad's own way of putting replaces it there.
        if (session.QueryHotkeyHoldsSameKind(held.Entity))
        {
            ShowSameKindOnBar();
            _inventoryPanel.Render(InventoryView(_inventoryPanel.Holder), _inventoryStatus = $"hotkey {KeyName(slot)}: the bar holds one like it");
            return;
        }
        var result = session.AssignHotkey(session.Version, slot, HotkeyEntry.ForItem(held.Entity));
        GD.Print($"ARC-UI-022 hotkey-drop slot={slot} item={held.Entity} disposition={result.Disposition} failure={result.Failure}");
        _inventoryStatus = $"hotkey {KeyName(slot)}: {result.Disposition} {result.Failure}";
        _inventoryPanel.Render(InventoryView(_inventoryPanel.Holder), _inventoryStatus);
    }

    /// <summary>A press of the spell pane or the skill bar becomes the latest recent action (0x57EFA0, before the activation).</summary>
    private void RecordRecentAction(HotkeyEntry action)
    {
        if (_areaSession is not { } session || session.QueryHero() is null) return;
        var result = session.RecordHotkeyAction(session.Version, action);
        if (result.Disposition == GameSessionDisposition.Rejected) GD.Print($"ARC-UI-022 recent-refused {action.Describe()} failure={result.Failure}");
    }

    /// <summary>ARC-UI-2068 (DB2, 0x54FCF0, 0x551A80(0)): a hotkey that acts while the dialog is open ends it first, through the dialog's leave case
    /// (0x5678D0: no script runs, nothing resumes), as a window opener's pop does (ARC-UI-1467). The original's bars stay under the dialog (both
    /// settings since ARC-UI-2269). No-op without an open dialog (the pop outside a dialog re-enters the current mode).</summary>
    private void EndDialogForHotkey()
    {
        if (!ConversationOpen) return;
        GD.Print("ARC-UI-2068 hotkey ends the dialog before it acts");
        EndConversation();
    }

    /// <summary>ARC-UI-2068, ARC-UI-2086 (0x57BC70, 0x57C080): the spell activation pops the dialog after its own refusal tests (a valid spell). A BEGIN area with the
    /// inventory bit 0x2000000 skips that pop in 0x57BC70 only because the inventory opener 0x572240 → 0x572510 pops first (0x551A80(0), the mode 3 leave
    /// ends the dialog) and then pushes mode 8: the dialog ends before the window opens, never stays below it (ARC-UI-2086, F1). The pop comes before the
    /// action-point test (ARC-RES-2087, ledger DB2 in docs/research/ledger/ui-audio.md), which is the viewer's order.</summary>
    private bool SpellEndsDialog(int spell) => SpellCasterNow() is not null && _spellRecords is { } records && spell >= 0 && spell < records.Length && records[spell].Data.Enabled;

    /// <summary>The activation (0x54FCF0): the PC's test, then the entry's type.</summary>
    /// <returns>What came of it.</returns>
    private protected string ActivateHotkey(HotkeyEntry entry, string key)
    {
        var session = _areaSession!;
        var life = session.QueryHeroLife()?.Status;
        _hotkeyActivations++;
        string outcome;
        if (!HotkeyRules.PcCanActivate(false, true, life?.IsDead == true, life?.IsUnconscious == true, false)) outcome = "the hero cannot act";
        else switch (entry.Kind)
        {
            case HotkeyKind.Spell:
                if (SpellEndsDialog(entry.Index)) EndDialogForHotkey();
                ActivateSpell(entry.Index);
                outcome = "spell " + entry.Index;
                break;
            case HotkeyKind.ItemSpell:
                outcome = ActivateItemSpellHotkey(session, entry.Item!, entry.Index);
                break;
            case HotkeyKind.Skill:
                // 0x579FA0: the opener pops the dialog unless the skill row keeps the pop for later (row 3, the repair button, mask bit 0x2000000): its inventory
                // opener 0x572240 → 0x572510 pops it (the mode 3 leave) just before it pushes the inventory window, so the dialog ends before the window opens (ARC-UI-2086).
                EndDialogForHotkey();
                outcome = ActivateSkillButton(session, (SkillBarButton)entry.Index);
                break;
            case HotkeyKind.Item:
                outcome = ActivateItemHotkey(session, entry.Item!);
                break;
            default:
                outcome = "empty";
                break;
        }
        _hotkeyNotice = $"hotkey {key}: {outcome}";
        GD.Print($"ARC-UI-022 hotkey-activate key={key} entry={entry.Describe()} outcome={outcome}");
        RefreshAreaStatus();
        return outcome;
    }

    // The type-4 branch: the wielded weapon goes straight to 0x57C080; another item is first wielded into slot 1004. The wield is a move, so
    // the entry empties (HK6); the original then reads the emptied entry and its cast is lost, here the item and spell read before the wield
    // are cast (HK4, a technical slip fixed in both modes). The session's wear is one step: the original takes the old weapon off first and
    // leaves it off when the wield fails (HK3).
    private string ActivateItemSpellHotkey(GameSessionOwner session, string item, int spell)
    {
        var held = session.QueryHeroKit().Any(kit => kit.Entity == item) || session.QueryPcInventory().Any(pc => pc.Entity == item)
            || session.QueryMadeItems().Any(made => made.Entity == item);
        var plan = HotkeyRules.PlanItemSpell(held, HeroWeapon() == item);
        if (plan == HotkeyItemSpellAction.Nothing) return "the hero no longer holds the item";
        if (plan == HotkeyItemSpellAction.WieldThenActivate && WearFromHotkey(session, item, EquipmentSlot.Weapon, HeroWearMessages.None) is { } refused) return refused;
        if (SpellCasterNow() is not { } caster || !HotkeyRules.SpellActivates(spell, caster.ItemTriggered)) return $"spell {spell} does not activate";
        if (SpellEndsDialog(spell)) EndDialogForHotkey();
        ActivateSpell(spell, item);
        return $"spell {spell} of {item}";
    }

    // The type-1 branch: its plan, carried out where the viewer has the step.
    private string ActivateItemHotkey(GameSessionOwner session, string item)
    {
        var planned = PlanItemHotkey(session, item);
        // A use refused for another's turn changes nothing on the screen, as the key's refusal; the original's click asks for no turn (R6588-2).
        if (planned is { Action: HotkeyItemAction.Use } waits && AnotherHasTheTurn && !session.Rules.Interface.QuickSlotClickIgnoresTurn) return UseItemFromSlot(waits.Item!, waits.TargetSelf);
        // 0x54FCF0: the item branch pops the dialog first, before it even tests that the hero still holds the item.
        EndDialogForHotkey();
        // It takes the open cursor off as well (R6910-2); a use has its own way, which closes the window when no cursor is open.
        if (planned is not { Action: HotkeyItemAction.Use }) LeaveCursorForSlot("a quick slot was pressed");
        if (planned is not { } plan) return "the item's facts do not read here";
        return plan.Action switch
        {
            HotkeyItemAction.Wear => WearFromHotkey(session, plan.Item!, (EquipmentSlot)plan.WearSlot) ?? $"{plan.Item} worn",
            HotkeyItemAction.Use => UseSlotItem(plan.Item!, plan.TargetSelf),
            HotkeyItemAction.Hold => HoldItemOnGameCursor(plan.Item!, "hotkey") ?? $"{plan.Item} on the cursor: left-click a tile to throw it, right-click puts it back",
            _ => "nothing for this item",
        };
    }

    // PROJECT: the gamepad's choice of a target stays open under a slot that chooses none (docs/input/controller-schemes.md, the ten slots). Its page follows the screen with the mouse in hand too.
    private void LeaveCursorForSlot(string why)
    {
        if (!(_pad.Plays && _pad.Layers.Top is PadChoicePage)) CloseTargetCursor(why);
    }

    private HotkeyItemPlan? PlanItemHotkey(GameSessionOwner session, string item)
    {
        if (SpellCasterNow() is not { } caster || caster.Item(item) is not { } facts) return null;
        int Wear(string entity) => _inventoryHost?.Wearable(session, entity, _areaKitWear) is { } wearable && EquipmentRules.WearSlot(wearable.Item) is { } at ? (int)at : -1;
        HotkeyItemFacts Facts(string entity, SessionItemSpells spells) => new(entity, spells.Type, spells.Flags, Wear(entity));
        var other = session.QueryHotkeySameKind(item) is { } same && caster.Item(same) is { } sameFacts ? Facts(same, sameFacts) : (HotkeyItemFacts?)null;
        return HotkeyRules.PlanItem(Facts(item, facts), other, true, HotkeyOnHeroHeld, _gameCursorItem?.Item ?? _inventoryPanel?.Held?.Entity);
    }

    // The hotkey wear (0x550000): the slot's occupant goes back to the pack; a refusal leaves both where they were. Null when worn.
    private protected string? WearFromHotkey(GameSessionOwner session, string item, EquipmentSlot slot, HeroWearMessages messages = HeroWearMessages.Hotkey)
    {
        if (WornSlotOf(session, item) == slot) return null;
        if (_inventoryHost?.Wearable(session, item, _areaKitWear) is not { } wearable) return $"{item} has no wear values here";
        var result = HeroWear(session, item, slot, wearable, ItemTriggersNow(), messages);
        return result.Disposition == GameSessionDisposition.Rejected ? $"not worn: {result.Failure} {result.Refusal}" : null;
    }

    private static EquipmentSlot? WornSlotOf(GameSessionOwner session, string item) =>
        session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Entity == item)?.Slot;

    /// <summary>The skill bar's button press (0x579FA0 → 0x57A0A0), the same for a hotkey entry of type 2 and for the skill pane's button
    /// (ARC-UI-1113): prowling toggles concealment, pick pocket and disarm traps arm the skill cursor (interface mode 2, each replacing the
    /// other), repair opens the inventory window. The caller has tested that the hero can act (0x45D8D0, 0x45D800).</summary>
    private string ActivateSkillButton(GameSessionOwner session, SkillBarButton button) => button switch
    {
        SkillBarButton.Prowling => ToggleProwlFromBar(session),
        SkillBarButton.PickPocket => ArmPickPocketFromBar(),
        SkillBarButton.DisarmTraps => ArmDisarmTraps(),
        SkillBarButton.Repair => OpenRepair(),
        _ => $"{button}: no such skill button",
    };

    private string ToggleProwlFromBar(GameSessionOwner session)
    {
        LeaveCursorForSlot("prowling pressed"); // 0x579FA0 leaves the open mode for every skill but the repair
        var result = session.ToggleHeroConcealment(session.Version);
        BindGaitPalette();
        return result.Disposition == GameSessionDisposition.Rejected ? $"prowl refused: {result.Failure}" : HeroConcealed ? "prowling" : "prowling off";
    }

    // The repair button opens the inventory to pick the item (0x57A0A0 slot 3); the viewer's window lists a Repair button per damaged item.
    private string OpenRepair()
    {
        if (!InventoryActive) return "repair: no inventory here";
        if (!InventoryOpen) OpenInventory();
        return InventoryOpen ? "repair: pick the item in the inventory window" : "repair: ignored while another window is open";
    }

    private static string KeyName(int slot) => slot == 9 ? "0" : (slot + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string HotkeyStatus()
    {
        if (!HotkeysActive) return "";
        var bar = _areaSession!.QueryHotkeys();
        var set = Enumerable.Range(0, HotkeyRules.Entries).Where(i => !bar.Entries[i].IsEmpty).Select(i => $"{KeyName(i)} {bar.Entries[i].Describe()}");
        return $" | hotkeys [{string.Join(", ", set)}] A {bar.Recent[0].Describe()}" + (_hotkeyNotice is null ? "" : ": " + _hotkeyNotice);
    }
}
