using Arcanum.Session;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Which item sound a move between two holders, onto the ground, by the use icon or on the bet box plays (ledger ARC-UI-6260, addresses there).</summary>
[TestClass]
public sealed class AreaItemMoveSoundsTests
{
    [TestMethod]
    public void AMoveOutOfItsHolderSoundsOnceAtItsReleaseAndNeverAgainWithItsResult()
    {
        AreaInventoryDropKind[] own = [AreaInventoryDropKind.PutBack, AreaInventoryDropKind.GridMove, AreaInventoryDropKind.TakeOffTo, AreaInventoryDropKind.Wear, AreaInventoryDropKind.UseIcon];
        foreach (var kind in Enum.GetValues<AreaInventoryDropKind>())
        {
            Assert.AreEqual(!own.Contains(kind), AreaItemMoveSounds.AtRelease(kind), $"{kind} at the release");
            Assert.AreEqual((own.Contains(kind), (string?)null), AreaInventoryDrag.ReleaseSounds(kind, null), $"{kind} has one drop sound, not two");
        }
    }

    [TestMethod]
    public void ARightReleaseIsSilentOnlyWhenTheReceivingSideRefusesTheItem()
    {
        static InventoryMutationResult Rejected(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, null, default);
        Assert.IsTrue(AreaItemMoveSounds.QuickMove(null), "nothing answered yet: a question or a steal attempt");
        Assert.IsTrue(AreaItemMoveSounds.QuickMove(Rejected(GameSessionFailure.GoldShort)), "a price refusal");
        Assert.IsTrue(AreaItemMoveSounds.QuickMove(Rejected(GameSessionFailure.ItemNotDroppable)), "a no-drop item");
        Assert.IsFalse(AreaItemMoveSounds.QuickMove(Rejected(GameSessionFailure.InsertRefused)), "no room, too heavy");
        Assert.IsTrue(AreaItemMoveSounds.QuickMove(Rejected(GameSessionFailure.InsertRefused) with { DeclinedBy = SessionScriptPoint.Get }), "a script's refusal comes after the lift");
    }

    [TestMethod]
    public void TheUseIconPutsTheItemBackWithItsSoundUnlessTheOwnWindowThrowsIt()
    {
        var bomb = new AreaItemUseFacts("bomb", AreaItemUseFacts.GenericType, AreaItemUseFacts.CanUseBoxFlag | AreaItemUseFacts.UseIsThrowFlag, 0, false, false);
        Assert.IsFalse(AreaItemMoveSounds.UseIcon(bomb, ownWindow: true), "lifted for a throw");
        Assert.IsTrue(AreaItemMoveSounds.UseIcon(bomb, ownWindow: false), "another holder's window throws nothing");
        Assert.IsTrue(AreaItemMoveSounds.UseIcon(bomb with { ItemFlags = AreaItemUseFacts.UseIsThrowFlag }, ownWindow: true), "an item that cannot be used");
        Assert.IsTrue(AreaItemMoveSounds.UseIcon(bomb with { ItemFlags = AreaItemUseFacts.CanUseBoxFlag }, ownWindow: true), "a plain use");
        Assert.IsTrue(AreaItemMoveSounds.UseIcon(null, ownWindow: true), "facts that do not read");
    }

    [TestMethod]
    public void CoinsDropAndAmmunitionIsPickedUpAfterTheirCountAndOnlyAWonItemSoundsAgain()
    {
        Assert.AreEqual(ItemSoundAction.Drop, AreaItemMoveSounds.Counted(SessionItemType.Gold));
        Assert.AreEqual(ItemSoundAction.Pickup, AreaItemMoveSounds.Counted(SessionItemType.Ammo));
        Assert.IsTrue(AreaItemMoveSounds.WonBet(true, SessionItemType.Weapon));
        Assert.IsFalse(AreaItemMoveSounds.WonBet(false, SessionItemType.Weapon), "a lost bet moves nothing");
        Assert.IsFalse(AreaItemMoveSounds.WonBet(true, SessionItemType.Ammo), "won ammunition is silent");
    }

    [TestMethod]
    public void AnItemThatLeavesTheGameCursorUnthrownSoundsOnlyWhenItGoesBackToItsHero()
    {
        Assert.IsTrue(AreaItemMoveSounds.CursorPutBack(sameGame: true, heroHolds: true, defaultThrow: false), "a right click, a window, a throw that cannot start, a teleport");
        Assert.IsFalse(AreaItemMoveSounds.CursorPutBack(sameGame: false, heroHolds: false, defaultThrow: false), "a loaded game");
        Assert.IsFalse(AreaItemMoveSounds.CursorPutBack(sameGame: true, heroHolds: false, defaultThrow: false), "the hero lost it");
        Assert.IsFalse(AreaItemMoveSounds.CursorPutBack(sameGame: true, heroHolds: true, defaultThrow: true), "a default throw refused: the weapon never left the hand");
    }
}
