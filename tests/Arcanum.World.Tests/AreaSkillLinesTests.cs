using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Which line tells how a repair, a lock or a trap ended (0x57AA90, 0x57AB10, 0x57AB70, 0x57AA10, ledger ARC-UI-6770).</summary>
[TestClass]
public sealed class AreaSkillLinesTests
{
    private static SessionRepairResult Repair(GameSessionDisposition disposition, ItemRepairStatus? status, int amount) =>
        new(disposition, GameSessionFailure.None, null, amount, status, null, false, default);

    [TestMethod]
    [DataRow(ItemRepairStatus.Repaired, 7, SkillResultLines.Success)]
    [DataRow(ItemRepairStatus.Repaired, 0, SkillResultLines.Failure)]
    [DataRow(ItemRepairStatus.NothingToRepair, 0, SkillResultLines.NothingToRepair)]
    public void ARepairThatWasMadeHasItsLine(ItemRepairStatus status, int amount, int line) =>
        Assert.AreEqual(line, AreaSkillLines.Repair(Repair(GameSessionDisposition.Changed, status, amount)));

    private static SessionPickLockResult Pick(GameSessionDisposition disposition, PickLockOutcome? outcome) =>
        new(disposition, GameSessionFailure.None, null, null, outcome, null, false, default);

    [TestMethod]
    [DataRow(true, true, false, SkillResultLines.LockSuccess, SkillResultLines.LockSuccess)]
    [DataRow(true, false, false, SkillResultLines.LockFailure, SkillResultLines.LockFailure)]
    [DataRow(true, false, true, SkillResultLines.LockFailure, SkillResultLines.LockFailure)]
    [DataRow(false, true, false, SkillResultLines.LockSuccess, null)]
    [DataRow(false, false, false, null, null)]
    public void APickTellsOfALockedOneAndOfTheHerosOwnLocking(bool locked, bool success, bool critical, int? hero, int? follower)
    {
        var pick = Pick(GameSessionDisposition.Changed, PickLockRules.Resolve(locked, success, critical));
        Assert.AreEqual(hero, AreaSkillLines.PickLock(pick, hero: true));
        Assert.AreEqual(follower, AreaSkillLines.PickLock(pick, hero: false));
    }

    private static SessionDisarmRoll Disarm(GameSessionDisposition disposition, TrapDisarm? outcome) =>
        new(disposition, GameSessionFailure.None, null, null, false, false, outcome is { } made ? new(default, made, 0, null, default) : null, default);

    [TestMethod]
    [DataRow(TrapDisarm.Removed, SkillResultLines.TrapSuccess)]
    [DataRow(TrapDisarm.RemovedWithDevice, SkillResultLines.TrapSuccess)]
    [DataRow(TrapDisarm.Failed, SkillResultLines.TrapFailure)]
    [DataRow(TrapDisarm.Sprung, SkillResultLines.TrapFailure)]
    [DataRow(TrapDisarm.NotKnown, SkillResultLines.TrapFailure)]
    [DataRow(TrapDisarm.NotTrapped, SkillResultLines.TrapFailure)]
    public void WorkOnATrapIsASuccessOnlyWhenItIsGone(TrapDisarm outcome, int line) =>
        Assert.AreEqual(line, AreaSkillLines.Disarm(Disarm(GameSessionDisposition.Changed, outcome)));

    [TestMethod]
    public void ARefusedStartIsSilent()
    {
        Assert.IsNull(AreaSkillLines.Repair(Repair(GameSessionDisposition.Rejected, null, 0)));
        Assert.IsNull(AreaSkillLines.PickLock(Pick(GameSessionDisposition.Rejected, null), hero: true));
        Assert.IsNull(AreaSkillLines.Disarm(Disarm(GameSessionDisposition.Rejected, null)));
    }

    [TestMethod]
    public void OnlyTheSuccessesFloatInWhite() =>
        CollectionAssert.AreEqual(new[] { SkillResultLines.Success, SkillResultLines.LockSuccess, SkillResultLines.TrapSuccess }, SkillResultLines.All.Where(SkillResultLines.Good).ToArray());
}
