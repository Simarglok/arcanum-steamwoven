using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-063: the lift of a held item onto the game cursor (ledger IW18, TT1) and the held cursor's image (CU7), no game data.</summary>
[TestClass]
public sealed class AreaHeldThrowTests
{
    private static SessionGridMoveItem Facts(SessionItemType type, bool noDrop = false, params int[] points) =>
        new(new SessionItemKind(type, 9000, 0, 0), noDrop, points);

    [TestMethod]
    public void AnOrdinaryItemIsLifted()
    {
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Generic)));
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Weapon, false, SessionScriptPoint.Use)));
        // A wield-off script matters only for a worn item (the session's own rule).
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Weapon, false, SessionScriptPoint.WieldOff)));
    }

    [TestMethod]
    public void TheLiftRefusesOnlyTheNoDropFlagAndTheScriptMixesTheThrowCannotRun()
    {
        // ARC-COMBAT-1955: the removal's and the throw script run at the throw through the session's host, so the lift lets them through; a throw script with an insert-item script stays NOT READY, then the no-drop flag (the remove check).
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Generic, false, SessionScriptPoint.Throw)));
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Generic, false, SessionScriptPoint.RemoveItem)));
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Armor, false, SessionScriptPoint.WieldOff)));
        // ARC-COMBAT-2183: the give-back of a refusing throw script runs the insert-item script, so a throw script with one no longer refuses the lift (then the no-drop flag does).
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Generic, false, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem)));
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, AreaHeldThrow.Lift(Facts(SessionItemType.Generic, true, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem)));
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, AreaHeldThrow.Lift(Facts(SessionItemType.Generic, true)));
        StringAssert.Contains(AreaHeldThrow.Refusal(GameSessionFailure.ItemNotDroppable, "Ring"), "Ring cannot be dropped");
        StringAssert.Contains(AreaHeldThrow.Refusal(GameSessionFailure.AttackUnsupported, "Coins"), "needs a count");
    }

    [TestMethod]
    public void AnAmmunitionStackTakesTheStackPathOfTheLift()
    {
        // ARC-UI-086 (QW5): the stack path runs no remove check and no remove-item event, so a stack is refused only for the throw script with an insert-item script.
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Ammo)));
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Ammo, true, SessionScriptPoint.RemoveItem)), "no-drop and remove-item do not apply");
        // ARC-COMBAT-2182: the stack's throw script runs at the throw, so it no longer refuses the lift; only the insert-item mix does.
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Ammo, false, SessionScriptPoint.Throw)));
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, AreaHeldThrow.Lift(Facts(SessionItemType.Ammo, false, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem)));
    }

    [TestMethod]
    public void TheGoldPileTakesTheStackPathToo()
    {
        // ARC-UI-094 (HG1, QW5): the hero's gold pile is lifted by its coins; no remove check applies.
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Gold)));
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Gold, true, SessionScriptPoint.RemoveItem)));
        Assert.AreEqual(GameSessionFailure.None, AreaHeldThrow.Lift(Facts(SessionItemType.Gold, false, SessionScriptPoint.Throw)), "ARC-COMBAT-2182: the throw script of the split coins runs at the throw");
    }

    private static byte[] Solid(int width, int height, byte r, byte a = 255) =>
        Enumerable.Range(0, width * height).SelectMany(_ => new[] { r, (byte)0, (byte)0, a }).ToArray();

    private static byte[] Pixel(AreaInterfaceFrame frame, int x, int y) => frame.Rgba.Skip((y * frame.Width + x) * 4).Take(4).ToArray();

    [TestMethod]
    public void TheCursorArtLiesOverTheItemArtTwoPixelsInside()
    {
        // The cursor art's own hot point (the gauntlet's (0, 3)) is not used: its top-left is on the pointer, at (2, 2) of the item art.
        var cursor = new AreaInterfaceFrame(4, 5, Solid(4, 5, 200), 0, 3);
        var held = AreaHeldCursor.Compose(10, 8, Solid(10, 8, 50), cursor)!;
        Assert.AreEqual((10, 8, 2, 2), (held.Width, held.Height, held.HotX, held.HotY));
        CollectionAssert.AreEqual(new byte[] { 50, 0, 0, 255 }, Pixel(held, 0, 0), "the item art's top-left");
        CollectionAssert.AreEqual(new byte[] { 50, 0, 0, 255 }, Pixel(held, 1, 2), "left of the cursor art");
        CollectionAssert.AreEqual(new byte[] { 200, 0, 0, 255 }, Pixel(held, 2, 2), "the cursor art's top-left, over the item art");
        CollectionAssert.AreEqual(new byte[] { 200, 0, 0, 255 }, Pixel(held, 5, 6), "the cursor art's bottom-right");
        CollectionAssert.AreEqual(new byte[] { 50, 0, 0, 255 }, Pixel(held, 9, 7), "the item art's bottom-right");
    }

    [TestMethod]
    public void AHeldItemGoesBackByItselfForTheFirstReasonOnly()
    {
        static bool Yes() => true;
        static bool No() => false;
        static bool Never() => throw new AssertFailedException("asked of a game that is no longer shown");
        Assert.IsNull(AreaHeldThrow.GoesBack(shown: true, windowOpen: false, Yes, Yes));
        Assert.AreEqual("the map changed", AreaHeldThrow.GoesBack(shown: false, windowOpen: true, Never, Never));
        Assert.AreEqual("a window opened", AreaHeldThrow.GoesBack(shown: true, windowOpen: true, No, No));
        Assert.AreEqual("the hero cannot act", AreaHeldThrow.GoesBack(shown: true, windowOpen: false, No, No));
        Assert.AreEqual("the hero no longer holds it", AreaHeldThrow.GoesBack(shown: true, windowOpen: false, Yes, No));
    }

    [TestMethod]
    public void ARefusedStartKeepsTheItemOnlyForACompanion()
    {
        Assert.AreEqual((null, null), AreaHeldThrow.NotStarted(AreaHeroThrowRefusal.None));
        Assert.AreEqual(("throwing at a companion is NOT READY (the item stays on the cursor)", null), AreaHeldThrow.NotStarted(AreaHeroThrowRefusal.Companion));
        Assert.AreEqual((null, "its facts do not read here"), AreaHeldThrow.NotStarted(AreaHeroThrowRefusal.NoFacts));
        Assert.AreEqual((null, "it is still in flight"), AreaHeldThrow.NotStarted(AreaHeroThrowRefusal.InFlight));
        Assert.AreEqual((null, "the hero cannot act"), AreaHeldThrow.NotStarted(AreaHeroThrowRefusal.CannotAct));
    }

    [TestMethod]
    public void TheStatusLineOfAThrow()
    {
        var at = new CellCoord(3, 4);
        Assert.AreEqual("Axe thrown at 3,4", AreaHeldThrow.Thrown("Axe", at, null, rolled: false, hit: false, null));
        Assert.AreEqual("Axe thrown at 3,4: it lands there", AreaHeldThrow.Thrown("Axe", at, null, rolled: true, hit: true, null));
        Assert.AreEqual("Axe thrown at 3,4: it missed and flies to 5,6", AreaHeldThrow.Thrown("Axe", at, null, rolled: true, hit: false, new CellCoord(5, 6)));
        Assert.AreEqual("Axe thrown at 3,4: it missed", AreaHeldThrow.Thrown("Axe", at, null, rolled: true, hit: false, null));
        Assert.AreEqual("Axe thrown at 3,4: it will hit npc:7", AreaHeldThrow.Thrown("Axe", at, "npc:7", rolled: true, hit: true, null));
        Assert.AreEqual("Axe thrown at 3,4: it missed", AreaHeldThrow.Thrown("Axe", at, "npc:7", rolled: true, hit: false, null));
    }

    [TestMethod]
    public void TheComposeBlendsAlphaAndRefusesTooLargeOrEmptyArt()
    {
        var half = new AreaInterfaceFrame(1, 1, [100, 0, 0, 128], 0, 0);
        var held = AreaHeldCursor.Compose(4, 4, Solid(4, 4, 0, 0), half)!;
        CollectionAssert.AreEqual(new byte[] { 100, 0, 0, 128 }, Pixel(held, 2, 2), "over transparent the cursor's own pixel");
        held = AreaHeldCursor.Compose(4, 4, Solid(4, 4, 0), half)!;
        Assert.AreEqual(255, Pixel(held, 2, 2)[3]);
        Assert.AreEqual(50, Pixel(held, 2, 2)[0]);
        var cursor = new AreaInterfaceFrame(2, 2, Solid(2, 2, 1), 0, 0);
        Assert.IsNull(AreaHeldCursor.Compose(AreaHeldCursor.MaxSide + 1, 4, Solid(AreaHeldCursor.MaxSide + 1, 4, 1), cursor), "wider than Godot allows");
        Assert.AreEqual(AreaHeldCursor.MaxSide, AreaHeldCursor.Compose(AreaHeldCursor.MaxSide, 4, Solid(AreaHeldCursor.MaxSide, 4, 1), cursor)!.Width);
        Assert.IsNull(AreaHeldCursor.Compose(0, 4, [], cursor));
        Assert.IsNull(AreaHeldCursor.Compose(2, 2, new byte[3], cursor));
    }
}
