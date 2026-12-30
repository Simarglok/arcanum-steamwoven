using Arcanum.Session;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The line that tells how an attempt at a pocket ended (0x57A7F0, 0x57A8C0, ledger R6645-4): one for each attempt that was made, none for one that was refused.</summary>
[TestClass]
public sealed class AreaPickPocketLineTests
{
    private static SessionPickPocketResult Result(GameSessionDisposition disposition, int moved, bool noticed = false) =>
        new(disposition, disposition == GameSessionDisposition.Rejected ? GameSessionFailure.PickPocketOutOfTurn : GameSessionFailure.None, null, null, moved, null, null, noticed, null, false, default);

    [TestMethod]
    [DataRow(1, false, PickPocketRules.SuccessLine)]
    [DataRow(100, false, PickPocketRules.SuccessLine)]
    [DataRow(0, false, PickPocketRules.FailureLine)]
    [DataRow(0, true, PickPocketRules.FailureLine)]
    public void AnAttemptThatWasMadeHasItsLine(int moved, bool noticed, int line) =>
        Assert.AreEqual(line, AreaPickPocket.ResultLine(Result(GameSessionDisposition.Changed, moved, noticed)));

    [TestMethod]
    public void ARefusedAttemptHasNone() => Assert.IsNull(AreaPickPocket.ResultLine(Result(GameSessionDisposition.Rejected, 0)));
}
