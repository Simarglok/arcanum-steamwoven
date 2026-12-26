using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Randomness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>What the parts of a session share: a change is counted before it is settled, and an answer names the version after it.</summary>
[TestClass]
public sealed class SessionCoreTests
{
    [TestMethod]
    public void AChangeIsCountedThenSettled()
    {
        var settled = new Settlement();
        var core = Core(settled);
        settled.Seen = () => core.Revision;
        var before = core.Version;
        Assert.AreEqual(new(GameSessionDisposition.Changed, GameSessionFailure.None, new(core.Identity, 8)), core.Changed());
        CollectionAssert.AreEqual(new long[] { 8 }, settled.Revisions, "once, after the count");
        Assert.IsFalse(core.IsCurrent(before));
        Assert.IsTrue(core.IsCurrent(core.Version));
    }

    [TestMethod]
    public void AChangeWithoutSettlingIsOnlyCounted()
    {
        var settled = new Settlement();
        var core = Core(settled);
        core.ReviseWithoutSettling();
        Assert.AreEqual(8, core.Revision);
        Assert.AreEqual(0, settled.Revisions.Count);
    }

    [TestMethod]
    public void ARefusalAndNoChangeCountNothing()
    {
        var core = Core(new());
        Assert.AreEqual(new(GameSessionDisposition.NoChange, GameSessionFailure.None, new(core.Identity, 7)), core.NoChange());
        Assert.AreEqual(new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidActor, new(core.Identity, 7)), core.Reject(GameSessionFailure.InvalidActor));
    }

    [TestMethod]
    public void AVersionOfAnotherSessionIsNotCurrent() => Assert.IsFalse(Core(new()).IsCurrent(Core(new()).Version));

    [TestMethod]
    public void AnEndedSessionNamesTheClassTheCallerKnows()
    {
        var core = Core(new());
        core.ThrowIfDisposed();
        core.Disposed = true;
        Assert.AreEqual(typeof(GameSessionOwner).FullName, Assert.ThrowsExactly<ObjectDisposedException>(core.ThrowIfDisposed).ObjectName);
    }

    private static SessionCore Core(Settlement settled) => new(7, settled)
    {
        Random = new SeededRandom(1), Actor = new(new(1), new CellCoord(2, 3), default), Rules = GameRules.Steamwoven, Difficulty = GameDifficulty.Normal,
    };

    private sealed class Settlement : ISessionSettlement
    {
        internal Func<long> Seen { get; set; } = () => 0;
        internal List<long> Revisions { get; } = [];
        public void Settle() => Revisions.Add(Seen());
    }
}
