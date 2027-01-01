using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>ARC-DEV-4737: what a programmatic window open (a script, a talk goal, a heartbeat) does about what is open.</summary>
public enum AreaProgrammaticOpen
{
    /// <summary>No window is open: the way is clear.</summary>
    Clear,
    /// <summary>A dialog is open and the opener is the dialog's own: it refuses at once (0x567460).</summary>
    DialogStays,
    /// <summary>The opener refuses for the hero's state before it pops, so the open window stays (SA52).</summary>
    RefusedForHero,
    /// <summary>The open windows leave through their own End routines, then the new one opens.</summary>
    Replace,
}

/// <summary>ARC-DEV-4737: the key that reaches the global handler over an open window, after the layout's routing.</summary>
public enum AreaOverKey { Other, Escape, QuickSave, Digit, Sleep, Character, Inventory, Logbook, Schematics, WorldMap }

/// <summary>ARC-DEV-4737: what the viewer does with a key pressed over an open window.</summary>
public enum AreaOverKeyStep
{
    /// <summary>Not a global key here: the window's own handling gets it.</summary>
    NotTaken,
    /// <summary>Escape: the in-play menu's route.</summary>
    Menu,
    /// <summary>The O key: the options route decides; when it does not take the key, ask again with <c>OptionsTried</c>.</summary>
    Options,
    QuickSave,
    /// <summary>A number key: an item held over the inventory is dropped on the entry first, else the slot is picked.</summary>
    Hotkey,
    /// <summary>Taken and nothing happens: the focus is elsewhere.</summary>
    Swallow,
    /// <summary>The opener of this window refuses for the hero: taken, the open window stays.</summary>
    RefusedForHero,
    Sleep,
    /// <summary>The open window leaves and the key's window opens.</summary>
    ReplaceWindow,
}

/// <summary>ARC-DEV-4737: the facts of <see cref="AreaInterfaceRules.OverKey"/>.</summary>
/// <param name="OptionsKey">The key is O by its code or its place on the keyboard.</param>
/// <param name="OptionsTried">The options route did not take the key.</param>
/// <param name="Mode">The top mode of the stack.</param>
/// <param name="Silenced">A character key silenced by the held modifiers.</param>
/// <param name="Asking">The inventory window asks a question.</param>
/// <param name="QuickSaveCloses">A window that F7 closes before it saves is open (<see cref="AreaInterfaceWindows.QuickSaveCloses"/>).</param>
/// <param name="WindowOwn">The key's own window is the open one.</param>
/// <param name="Focused">The world has the focus and no text field or control of the interface does.</param>
public readonly record struct AreaOverKeyFacts(bool AnyWindowOpen, bool PanelOutsideStack, InterfaceMode Mode, bool Conversation, bool Pressed,
    bool Echo, bool OptionsKey = false, bool OptionsTried = false, bool Silenced = false, bool Asking = false, bool QuickSaveCloses = false,
    bool SleepOpen = false, bool SleepActive = false, bool WindowOwn = false, bool WindowActive = false, bool WindowRefusedForHero = false,
    bool Focused = true);

/// <summary>
/// ARC-DEV-111, ARC-DEV-4737: the decisions about the interface's modes that need more than the stack (<see cref="InterfaceModes"/>):
/// what owns the input, what drops a target mode, what a programmatic open, a key or a right press does over an open window. Godot-free.
/// </summary>
public static class AreaInterfaceRules
{
    /// <summary>The panels outside the stack (the palette, the save list, the main menu, the hero-death cover, a movie, the bug report);
    /// each owns the input while it is open.</summary>
    public static bool PanelOutsideStack(bool palette, bool saveList, bool mainMenu, bool deathCover, bool movie, bool report) =>
        palette || saveList || mainMenu || deathCover || movie || report;

    /// <summary>ARC-MAGIC-1128, ARC-MAGIC-1336: a spell's target mode stands over the inventory or a loot window, an item's over the
    /// inventory: the window is the cursor's picking surface.</summary>
    public static bool TargetOverInventory(AreaInterfaceWindows windows, bool aimingItem)
    {
        ArgumentNullException.ThrowIfNull(windows);
        return windows.IsOpen(InterfaceMode.SpellTarget) && (windows.IsOpen(InterfaceMode.Inventory) || windows.IsOpen(InterfaceMode.Loot))
            || aimingItem && windows.IsOpen(InterfaceMode.ItemTarget) && windows.IsOpen(InterfaceMode.Inventory);
    }

    /// <summary>ARC-DEV-111 (SA51): what drops an open target mode. The in-play menu does not (it is no mode).</summary>
    /// <remarks>SA51 reads the menu's start at 0x541180.</remarks>
    public static bool DropsTargets(bool palette, bool anyWindowOpen, bool targetOverInventory, bool deathCover, bool movie, bool report) =>
        palette || anyWindowOpen && !targetOverInventory || deathCover || movie || report;

    /// <summary>ARC-UI-1125 (0x56BC00, 0x56D130, 0x567460 with 0x553320, SA40): an opener pops the stack and pushes its mode whoever
    /// calls it.</summary>
    public static AreaProgrammaticOpen ProgrammaticOpen(bool anyWindowOpen, bool fateOpen, bool conversation, InterfaceMode mode, bool refusedForHero) =>
        !anyWindowOpen && !fateOpen ? AreaProgrammaticOpen.Clear
        : conversation && mode == InterfaceMode.Dialog ? AreaProgrammaticOpen.DialogStays
        : refusedForHero ? AreaProgrammaticOpen.RefusedForHero
        : AreaProgrammaticOpen.Replace;

    /// <summary>ARC-DEV-111 (MIG16 S4; SA45, SA40, SA44; main loop 0x401560 and bar handler 0x54C8E0): with a window open, Escape, O, F7,
    /// the other windows' keys and the number row are global keys that the window does not handle.</summary>
    public static AreaOverKeyStep OverKey(AreaOverKey key, AreaOverKeyFacts facts)
    {
        if (!facts.AnyWindowOpen || facts.PanelOutsideStack) return AreaOverKeyStep.NotTaken;
        if (key == AreaOverKey.Escape) return AreaOverKeyStep.Menu;
        // ARC-UI-2026 (SA43): the dialog's handler lets the release of O through; the options window opens over any window.
        if (facts.OptionsKey && !facts.OptionsTried && !facts.Asking) return AreaOverKeyStep.Options;
        // ARC-DEV-323 (SL12; 0x401834): no window but the dialog takes F7 (R6918-1), so the quick save goes on over it, a cursor or a question over the window included.
        if (key == AreaOverKey.QuickSave && !facts.Conversation && facts.QuickSaveCloses)
            return AreaOverKeyStep.QuickSave;
        if (facts.Conversation || !facts.Pressed || facts.Echo || facts.Silenced) return AreaOverKeyStep.NotTaken;
        if (key == AreaOverKey.Digit) return facts.Asking ? AreaOverKeyStep.NotTaken : AreaOverKeyStep.Hotkey;
        // ARC-WORLD-1160: S asks the sleep opener for its own decision (0x57B180).
        if (key == AreaOverKey.Sleep && !facts.SleepOpen)
        {
            if (!facts.SleepActive || facts.Asking) return AreaOverKeyStep.NotTaken;
            return facts.Focused ? AreaOverKeyStep.Sleep : AreaOverKeyStep.Swallow;
        }
        // The own key toggles through the window's own handler.
        if (key is not (AreaOverKey.Character or AreaOverKey.Inventory or AreaOverKey.Logbook or AreaOverKey.Schematics or AreaOverKey.WorldMap)
            || facts.WindowOwn || !facts.WindowActive || facts.Asking) return AreaOverKeyStep.NotTaken;
        if (!facts.Focused) return AreaOverKeyStep.Swallow;
        return facts.WindowRefusedForHero ? AreaOverKeyStep.RefusedForHero : AreaOverKeyStep.ReplaceWindow;
    }

    /// <summary>The window mode a window key opens; null for a key that opens none.</summary>
    public static InterfaceMode? WindowOf(AreaOverKey key) => key switch
    {
        AreaOverKey.Character => InterfaceMode.Character,
        AreaOverKey.Inventory => InterfaceMode.Inventory,
        AreaOverKey.Logbook => InterfaceMode.Logbook,
        AreaOverKey.Schematics => InterfaceMode.Schematic,
        AreaOverKey.WorldMap => InterfaceMode.WorldMap,
        _ => null,
    };

    /// <summary>ARC-DEV-201 (0x54C8E0, table 0x54DA40): a right press outside the game view's window pops the world map, logbook, sheet,
    /// schematic or reading window; never under a dialog, on another's turn, with an item on the cursor or with Ctrl held (ARC-WORLD-020).</summary>
    public static bool RightPressPops(InterfaceMode mode, bool panelOutsideStack, bool conversation, bool anotherHasTheTurn, bool itemOnCursor,
        bool focused, bool ctrl, bool outsideGameView) => InterfaceModes.RightPressOutsidePops(mode) && !panelOutsideStack && !conversation
        && !anotherHasTheTurn && !itemOnCursor && focused && !ctrl && outsideGameView;

    /// <summary>ARC-DEV-201: the game view's window is the screen between the original's top and bottom strips of its 800 × 600 screen,
    /// drawn at <paramref name="factor"/> from <paramref name="screenLeft"/>; a press beside, above or below the screen is on neither strip (ARC-UI-6566).</summary>
    public static bool OutsideGameView(float x, float y, float viewHeight, float factor, float screenLeft) =>
        x >= screenLeft && x < screenLeft + AreaGameBarLayout.ScreenWidth * factor && y >= 0 && y < viewHeight
        && (y < AreaGameBarLayout.TopHeight * factor || y >= viewHeight - AreaGameBarLayout.BottomHeight * factor);
}
