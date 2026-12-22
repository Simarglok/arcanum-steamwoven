using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4447: the decision table of a script's hero teleport against the interface (the windows and menus of the stage talk-teleport), headless.</summary>
[TestClass]
public sealed class AreaHeroTeleportInterfaceTests
{
    private static readonly HeroTeleportSurface[] Windows =
    [
        HeroTeleportSurface.Inventory, HeroTeleportSurface.Loot, HeroTeleportSurface.Barter, HeroTeleportSurface.ItemService, HeroTeleportSurface.Dialog, HeroTeleportSurface.TargetMode,
        HeroTeleportSurface.WorldMap, HeroTeleportSurface.Sheet, HeroTeleportSurface.Logbook, HeroTeleportSurface.Schematics, HeroTeleportSurface.Reading, HeroTeleportSurface.Sleep,
    ];

    [TestMethod]
    public void SameMapEveryWindowAndMenuStays()
    {
        foreach (var s in Enum.GetValues<HeroTeleportSurface>()) Assert.AreEqual(HeroTeleportFate.Stays, AreaHeroTeleportInterface.Fate(s, sameMap: true), s.ToString());
        Assert.AreEqual(0, AreaHeroTeleportInterface.ClosingOrder(sameMap: true).Count);
        Assert.IsTrue(AreaHeroTeleportInterface.PutsHeldItemBack);
    }

    [TestMethod]
    public void OtherMapEveryWindowClosesAndMenusAreCarried()
    {
        foreach (var w in Windows) Assert.AreEqual(HeroTeleportFate.Closes, AreaHeroTeleportInterface.Fate(w, sameMap: false), w.ToString());
        // ARC-UI-5101 (FW5): the Fate Point window is no window of the teleport's order; it stays on any map.
        Assert.AreEqual(HeroTeleportFate.Stays, AreaHeroTeleportInterface.Fate(HeroTeleportSurface.Fate, sameMap: false));
        Assert.IsFalse(AreaHeroTeleportInterface.ClosingOrder(sameMap: false).Contains(HeroTeleportSurface.Fate));
        Assert.AreEqual(HeroTeleportFate.StaysCarriedAcrossLoad, AreaHeroTeleportInterface.Fate(HeroTeleportSurface.MainMenu, sameMap: false));
        Assert.AreEqual(HeroTeleportFate.StaysCarriedAcrossLoad, AreaHeroTeleportInterface.Fate(HeroTeleportSurface.SaveList, sameMap: false));
    }

    [TestMethod]
    public void OtherMapClosesInTheOriginalsOrder()
    {
        var order = AreaHeroTeleportInterface.ClosingOrder(sameMap: false);
        CollectionAssert.AreEqual(new[]
        {
            HeroTeleportSurface.Inventory, HeroTeleportSurface.Barter, HeroTeleportSurface.ItemService, HeroTeleportSurface.Dialog, HeroTeleportSurface.TargetMode, HeroTeleportSurface.WorldMap,
            HeroTeleportSurface.Sheet, HeroTeleportSurface.Logbook, HeroTeleportSurface.Schematics, HeroTeleportSurface.Reading, HeroTeleportSurface.Sleep,
        }, order.ToArray());
        // The loot window closes through the inventory step; every window kind is closed by the order (the loot one by its family).
        foreach (var w in Windows.Where(w => w != HeroTeleportSurface.Loot)) CollectionAssert.Contains(order.ToArray(), w);
        foreach (var step in order) Assert.AreEqual(HeroTeleportFate.Closes, AreaHeroTeleportInterface.Fate(step, sameMap: false), step.ToString());
        Assert.IsFalse(order.Contains(HeroTeleportSurface.MainMenu) || order.Contains(HeroTeleportSurface.SaveList));
        // The inventory family and the dialog go first, in the original's order (0x573590, then 0x568830).
        Assert.IsTrue(order.ToList().IndexOf(HeroTeleportSurface.Inventory) < order.ToList().IndexOf(HeroTeleportSurface.Dialog));
    }

    [TestMethod]
    public void NothingHoldsTheTeleportOfAPlayedGame() => Assert.IsFalse(AreaHeroTeleportInterface.Held(default));

    [TestMethod]
    public void TheViewersOwnSurfacesHold()
    {
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(PaletteOpen: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(ReportModalOpen: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(HeroDeathCovering: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MovieCovering: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(LoadPending: true)));
    }

    [TestMethod]
    public void MenuStatesThatHoldAndThatTake()
    {
        // The Esc menu of a played game and the options screen (menu up, not on the main root): the ping takes the teleport.
        Assert.IsFalse(AreaHeroTeleportInterface.Held(new(MainMenuOpen: true, MenuExists: true)));
        // The main menu root, the quit question, a scene being awaited, a save loading and a deferred command hold.
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MainMenuOpen: true, MenuExists: true, MenuOnMainRoot: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MainMenuOpen: true, MenuExists: true, QuitQuestionPending: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MainMenuOpen: true, MenuExists: true, MenuAwaitsScene: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MainMenuOpen: true, MenuExists: true, MenuLoadingSave: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MainMenuOpen: true, MenuExists: true, MenuDeferred: true)));
        // A menu with neither its screen nor a list on show (between them) takes the teleport only once one stands.
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(MenuExists: true)));
        Assert.IsFalse(AreaHeroTeleportInterface.Held(new(MenuExists: true, SaveListOpen: true)));
        // The save list: an open list takes it, its question (overwrite, delete) is the original's modal box and holds, also with no menu.
        Assert.IsFalse(AreaHeroTeleportInterface.Held(new(SaveListOpen: true)));
        Assert.IsTrue(AreaHeroTeleportInterface.Held(new(SaveListOpen: true, SaveListAsksQuestion: true)));
        Assert.IsFalse(AreaHeroTeleportInterface.Held(new(SaveListAsksQuestion: true)), "a question flag with no list up holds nothing");
        // No menu object: the menu states do not apply.
        Assert.IsFalse(AreaHeroTeleportInterface.Held(new(MenuOnMainRoot: true, QuitQuestionPending: true)));
    }

    [TestMethod]
    public void MenusAreCarriedAndAnOpenSaveWindowsPreviewGoesStale()
    {
        Assert.IsFalse(AreaHeroTeleportInterface.CarriesAcrossLoad(false, false));
        Assert.IsTrue(AreaHeroTeleportInterface.CarriesAcrossLoad(true, false));
        Assert.IsTrue(AreaHeroTeleportInterface.CarriesAcrossLoad(false, true));
        Assert.AreEqual(new HeroTeleportMenuNote(false, false), AreaHeroTeleportInterface.NoteUnderMenu(false, false, true));
        Assert.AreEqual(new HeroTeleportMenuNote(true, false), AreaHeroTeleportInterface.NoteUnderMenu(true, false, false));
        Assert.AreEqual(new HeroTeleportMenuNote(true, true), AreaHeroTeleportInterface.NoteUnderMenu(false, true, true));
        Assert.AreEqual(new HeroTeleportMenuNote(true, false), AreaHeroTeleportInterface.NoteUnderMenu(false, true, false), "a load window has no preview");
    }

    // ARC-SCRIPT-3642: a destination that fails to publish takes the handoff for a while; the carried screens are dropped only when no load runs and no handoff is held.
    [TestMethod]
    public void CarriedScreensSurviveAFailedPublishUntilTheLoadEnds()
    {
        Assert.IsFalse(AreaHeroTeleportInterface.DropsCarriedScreens(true, false, true), "the handoff is empty while the failed publish awaits the fallback");
        Assert.IsFalse(AreaHeroTeleportInterface.DropsCarriedScreens(true, true, true));
        Assert.IsFalse(AreaHeroTeleportInterface.DropsCarriedScreens(true, true, false));
        Assert.IsTrue(AreaHeroTeleportInterface.DropsCarriedScreens(true, false, false), "a load that ended without the scene drops them");
        Assert.IsFalse(AreaHeroTeleportInterface.DropsCarriedScreens(false, false, false));
    }

    // ARC-SCRIPT-3631 (ledger IV60, IV62): an NPC moved to another map alone closes the windows it is a party of, inventory family first, then the dialog.
    [TestMethod]
    public void DepartedNpcClosesTheWindowsItIsAPartyOf()
    {
        var all = new NpcDeparturePartiesOpen("npc:a", "npc:a", "npc:a", "npc:a");
        CollectionAssert.AreEqual(new[] { HeroTeleportSurface.Inventory, HeroTeleportSurface.Barter, HeroTeleportSurface.ItemService, HeroTeleportSurface.Dialog },
            AreaNpcDepartureInterface.Closing(["npc:a"], all).ToArray());
        CollectionAssert.AreEqual(new[] { HeroTeleportSurface.Barter }, AreaNpcDepartureInterface.Closing(["npc:a"], new(null, "npc:a", null, null)).ToArray());
        CollectionAssert.AreEqual(new[] { HeroTeleportSurface.Dialog }, AreaNpcDepartureInterface.Closing(["npc:z", "npc:a"], new(null, null, null, "npc:a")).ToArray());
    }

    [TestMethod]
    public void DepartedNpcLeavesWindowsOfOthersAlone()
    {
        Assert.AreEqual(0, AreaNpcDepartureInterface.Closing(["npc:a"], new("npc:b", "npc:b", "npc:b", "npc:b")).Count);
        Assert.AreEqual(0, AreaNpcDepartureInterface.Closing(["npc:a"], new(null, null, null, null)).Count);
        Assert.AreEqual(0, AreaNpcDepartureInterface.Closing([], new("npc:a", "npc:a", "npc:a", "npc:a")).Count);
    }
}
