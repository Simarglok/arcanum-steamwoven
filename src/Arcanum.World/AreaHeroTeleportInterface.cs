namespace Arcanum.World;

/// <summary>ARC-DEV-4447 (viewer rules S2d): an interface surface a script's teleport of the hero meets: the windows of the mode stack, the target modes, and the viewer's Esc menu (with the options screen) and save or load list.</summary>
public enum HeroTeleportSurface
{
    /// <summary>The inventory window (and the loot window, which is the inventory family: <see cref="Loot"/> closes with it).</summary>
    Inventory,
    Loot,
    Barter,
    ItemService,
    Dialog,
    /// <summary>A spell, skill, item or follower-order target mode.</summary>
    TargetMode,
    WorldMap,
    Sheet,
    Logbook,
    Schematics,
    Reading,
    Sleep,
    Fate,
    /// <summary>The Esc menu, its options screen and the other screens it leads to.</summary>
    MainMenu,
    /// <summary>The save window or the load window.</summary>
    SaveList,
}

/// <summary>What a script's hero teleport does to a surface.</summary>
public enum HeroTeleportFate
{
    /// <summary>The surface stays as it is.</summary>
    Stays,
    /// <summary>The surface closes (the new map opens over a clean interface).</summary>
    Closes,
    /// <summary>The surface stays: it is put aside while the new map loads and comes back over it (MT5), with its state.</summary>
    StaysCarriedAcrossLoad,
}

/// <summary>What the viewer reads to know whether a script's teleport of the hero must wait: its own surfaces and the state of the Esc menu and the save list.</summary>
public readonly record struct HeroTeleportHoldState(
    bool PaletteOpen = false, bool ReportModalOpen = false, bool HeroDeathCovering = false, bool MovieCovering = false, bool LoadPending = false,
    bool MainMenuOpen = false, bool SaveListOpen = false, bool SaveListAsksQuestion = false,
    bool MenuExists = false, bool MenuOnMainRoot = false, bool QuitQuestionPending = false, bool MenuAwaitsScene = false, bool MenuLoadingSave = false, bool MenuDeferred = false);

/// <summary>What opening a surface under a teleport leaves for the save window's preview and the menu's input.</summary>
public readonly record struct HeroTeleportMenuNote(bool TeleportUnderMenu, bool SaveThumbnailStale);

/// <summary>
/// ARC-DEV-4447 (viewer rules S2d; ARC-SCRIPT-3603 ledger IV59-IV61, ARC-SCRIPT-3630 MT1-MT6): the decision table of a script's hero teleport against the interface, moved out of the Godot viewer.
/// The original's change of place puts the item held on a window's or the game's cursor back (0x575770) on either kind of move; on the same map every window stays; on another map every window
/// leaves in the order of <see cref="ClosingOrder"/> (0x4D3E20 → 0x573590 inventory family, 0x568830 dialog, then the rest the original pops after the new map opened, 0x57CE10); the Esc menu, the
/// options screen and a save or load list stay on every move and are carried across the load of another map (MT4, MT5). The ping waits (<see cref="Held"/>) under the viewer's own surfaces and
/// the menu states in which the original runs no ping (MT1, MT2). Pure functions; the viewer builds the state and applies the answers. Godot-free.
/// </summary>
public static class AreaHeroTeleportInterface
{
    /// <summary>True on either kind of move: the item held on a window's cursor or on the game cursor goes back before the teleport.</summary>
    public static bool PutsHeldItemBack => true;

    /// <summary>What the teleport does to <paramref name="surface"/> on the same map or on another one.</summary>
    public static HeroTeleportFate Fate(HeroTeleportSurface surface, bool sameMap) => surface switch
    {
        // ARC-UI-5101 (ledger FW5): the map change and teleport hooks never reach the Fate window's closer (0x56FC40); it stays on any map.
        HeroTeleportSurface.Fate => HeroTeleportFate.Stays,
        HeroTeleportSurface.MainMenu or HeroTeleportSurface.SaveList => sameMap ? HeroTeleportFate.Stays : HeroTeleportFate.StaysCarriedAcrossLoad,
        _ => sameMap ? HeroTeleportFate.Stays : HeroTeleportFate.Closes,
    };

    private static readonly HeroTeleportSurface[] Order =
    [
        HeroTeleportSurface.Inventory, HeroTeleportSurface.Barter, HeroTeleportSurface.ItemService, HeroTeleportSurface.Dialog, HeroTeleportSurface.TargetMode, HeroTeleportSurface.WorldMap,
        HeroTeleportSurface.Sheet, HeroTeleportSurface.Logbook, HeroTeleportSurface.Schematics, HeroTeleportSurface.Reading, HeroTeleportSurface.Sleep,
    ];

    /// <summary>The surfaces an other-map teleport closes, in the order it closes them (each only when open; the target modes are always cancelled). The loot window closes with <see cref="HeroTeleportSurface.Inventory"/>; the same map closes none.</summary>
    public static IReadOnlyList<HeroTeleportSurface> ClosingOrder(bool sameMap) => sameMap ? [] : Order;

    /// <summary>True when the script's teleport must wait this frame (the viewer's own surfaces; a menu state in which the original runs no ping or the viewer's menu is no in-play window).</summary>
    public static bool Held(HeroTeleportHoldState s)
    {
        if (s.PaletteOpen || s.ReportModalOpen || s.HeroDeathCovering || s.MovieCovering || s.LoadPending) return true;
        // A save window's question is the original's modal box (0x5416A0), whose loop runs no ping.
        if (s.SaveListOpen && s.SaveListAsksQuestion) return true;
        if (!s.MenuExists) return false;
        // The main menu and what it leads to stand over no game being played; the quit question is the modal box too; a menu between its own window and the save list's takes the teleport once one of them stands.
        return s.MenuOnMainRoot || s.QuitQuestionPending || s.MenuAwaitsScene || s.MenuLoadingSave || s.MenuDeferred || (!s.MainMenuOpen && !s.SaveListOpen);
    }

    /// <summary>True when the Esc menu or a save list is up as another map is about to load: they are put aside and brought back (MT5).</summary>
    public static bool CarriesAcrossLoad(bool mainMenuOpen, bool saveListOpen) => mainMenuOpen || saveListOpen;

    /// <summary>After a teleport was taken: the menu and list take no input while its fades run, and an open save window's preview (taken at its open) shows the place left, so it is taken again at the save (MT6).</summary>
    public static HeroTeleportMenuNote NoteUnderMenu(bool mainMenuOpen, bool saveListOpen, bool saveListIsSaveMode) => new(mainMenuOpen || saveListOpen, saveListOpen && saveListIsSaveMode);
}
