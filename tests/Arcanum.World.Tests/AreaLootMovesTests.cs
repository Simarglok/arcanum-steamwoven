using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// The loot window's moves name the session's call for each kind of holder: a body, a container and a junk pile the session made. Entities and numbers are invented.
[TestClass]
public sealed class AreaLootMovesTests
{
    [TestMethod]
    public void The_window_names_what_went_in_what_lies_beside_and_what_was_refused()
    {
        var version = default(GameSessionVersion);
        InventoryMutationResult Result(GameSessionDisposition disposition, GameSessionFailure failure = GameSessionFailure.None) => new(disposition, failure, "made:1", null, version);
        Assert.AreEqual("put 25 of Gold into the holder", AreaLootMoves.GivenText(Result(GameSessionDisposition.Changed), "Gold", 25));
        StringAssert.Contains(AreaLootMoves.GivenText(Result(GameSessionDisposition.Changed) with { OnTile = true }, "Gold", 25), "the recipient cannot take it");
        Assert.AreEqual("put nothing: 0 of Gold", AreaLootMoves.GivenText(Result(GameSessionDisposition.NoChange), "Gold", 0));
        StringAssert.StartsWith(AreaLootMoves.GivenText(Result(GameSessionDisposition.Rejected, GameSessionFailure.GoldShort), "Gold", 5), "not moved: ");
        Assert.AreEqual("took 3 of Bullets", AreaLootMoves.TakenText(Result(GameSessionDisposition.Changed), "Bullets", 3));
        Assert.AreEqual("took nothing: 0 of Bullets", AreaLootMoves.TakenText(Result(GameSessionDisposition.NoChange), "Bullets", 0));
    }
}
