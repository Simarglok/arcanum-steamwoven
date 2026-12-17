namespace Arcanum.Presentation;

/// <summary>ARC-DEV-4737: the surfaces the game bar's button rules read, as the viewer has them at the press.</summary>
/// <param name="WorldModal">A window that stops the world is open.</param>
public readonly record struct AreaBarSurfaces(bool Palette = false, bool Conversation = false, bool SaveList = false, bool MainMenu = false,
    bool WorldMap = false, bool Barter = false, bool ItemService = false, bool Reading = false, bool WorldModal = false);

/// <summary>ARC-DEV-4737: what a press of one of the bar's window buttons does.</summary>
public enum AreaBarWindowPress
{
    NotAvailable,
    /// <summary>The window is open: the press closes it.</summary>
    Close,
    /// <summary>The dialog or a panel outside the stack owns the input.</summary>
    OwnsInput,
    /// <summary>The window's opener refuses for the hero's state, so the open window stays.</summary>
    RefusedForHero,
    /// <summary>The other open windows close and this one opens.</summary>
    Open,
}

/// <summary>
/// ARC-UI-018, ARC-DEV-111 (SA40), ARC-DEV-4737: whether the game bars play and are shown, and what a press of each button may do, over
/// the facts the viewer has. A "refusal" is the notice the status line shows; null lets the button act. Godot-free: the viewer and the
/// headless table call the same code.
/// </summary>
public static class AreaGameBarRules
{
    /// <summary>ARC-UI-1120: the interface is on: the bars play with a session on a map, whatever window is open over them; F10 hides
    /// them (ARC-UI-3623); an automated run draws none unless its smoke asks.</summary>
    public static bool BarsOn(bool sessionOnMap, bool hiddenByPlayer, bool automated, bool askedBySmoke) =>
        sessionOnMap && !hiddenByPlayer && (!automated || askedBySmoke);

    /// <summary>ARC-UI-2576: the bars are shown: not under the main menu, the save list or the palette; outside the Steamwoven layout not
    /// under barter, the identify and repair windows or a reading either.</summary>
    public static bool Shown(bool barsOn, AreaBarSurfaces surfaces, bool steamwovenLayout) => barsOn && !surfaces.MainMenu && !surfaces.SaveList
        && !surfaces.Palette && (steamwovenLayout || !surfaces.Barter && !surfaces.ItemService && !surfaces.Reading);

    /// <summary>A window button: closes its window when it is open; otherwise opens it over the others, unless the dialog (its modal hook
    /// swallows the buttons) or a panel outside the stack owns the input, or the opener refuses for the hero.</summary>
    public static AreaBarWindowPress WindowButton(bool active, bool open, AreaBarSurfaces surfaces, bool refusedForHero) =>
        !active ? AreaBarWindowPress.NotAvailable
        : open ? AreaBarWindowPress.Close
        : surfaces.Palette || surfaces.Conversation || surfaces.SaveList || surfaces.MainMenu ? AreaBarWindowPress.OwnsInput
        : refusedForHero ? AreaBarWindowPress.RefusedForHero
        : AreaBarWindowPress.Open;

    public static string? WindowNotice(string name, AreaBarWindowPress press) => press switch
    {
        AreaBarWindowPress.NotAvailable => $"{name}: not available here",
        AreaBarWindowPress.OwnsInput => $"{name}: ignored while another window owns input",
        AreaBarWindowPress.RefusedForHero => $"{name}: not available for the hero as it is",
        _ => null,
    };

    public static string? CombatRefusal(bool active, AreaBarSurfaces surfaces) => !active ? "combat: not available here"
        : surfaces.WorldModal ? "combat: ignored while a window is open" : null;

    /// <summary>ARC-UI-2024 (DB2): the Skills toggle is consumed without effect while the dialog or the world map owns the input.</summary>
    public static string? SkillsRefusal(AreaBarSurfaces surfaces) => surfaces.Conversation || surfaces.WorldMap
        ? "skills: ignored while another window owns input" : null;

    /// <summary>A Spells press that turns the toggle on.</summary>
    public static string? SpellsRefusal(bool onSpellMapWithHero, AreaBarSurfaces surfaces) => !onSpellMapWithHero ? "spells: needs a hero on a map"
        : surfaces.WorldModal ? "spells: ignored while a window is open" : null;

    /// <summary>ARC-UI-1112: the button and the key F share this gate; an open Fate Point window always takes the press (it closes).</summary>
    /// <remarks>Both call one function of the original (0x56FBF0).</remarks>
    public static string? FateRefusal(bool active, bool open, AreaBarSurfaces surfaces) => !active ? "fate points: not available here"
        : !open && (surfaces.WorldModal || surfaces.Conversation || surfaces.Barter || surfaces.ItemService || surfaces.Reading || surfaces.WorldMap)
            ? "fate points: ignored while another window owns input" : null;

    /// <summary>ARC-WORLD-1160: the same opener as the key S. An open sleep window goes to the opener, which decides for itself.</summary>
    public static string? SleepRefusal(bool active, bool open, AreaBarSurfaces surfaces) => !active ? "sleep: not available here"
        : !open && (surfaces.Palette || surfaces.Conversation || surfaces.SaveList || surfaces.MainMenu || surfaces.WorldMap)
            ? "sleep: ignored while another window owns input" : null;
}
