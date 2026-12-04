using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4022 (ledger IV104): the NPC wearer's chooser as the original reads it after item scripts changed the wearer: every value live. Numbers are invented.
[TestClass]
public sealed class NpcChooserReadsTests
{
    private static readonly EquipmentChooser Given = new() { DamageBonus = 3, MagickTechAptitude = 20, MeleeLevel = 11, BowLevel = 4, ThrowingLevel = 11, FirearmsLevel = 7 };
    private static readonly NpcChooserReads Start = new(1, 10, false, 11, 8);

    [TestMethod]
    public void TheDamageBonusAptitudeAndIntelligenceMoveWithTheWearer()
    {
        var now = (Start with { DamageBonus = 4, Aptitude = 5, ExtraordinaryIntelligence = true }).Apply(Given, Start)!;
        Assert.AreEqual((6, 15, true, 11, 4, 11, 7), (now.DamageBonus, now.MagickTechAptitude, now.ExtraordinaryIntelligence, now.MeleeLevel, now.BowLevel, now.ThrowingLevel, now.FirearmsLevel));
        Assert.AreEqual(Given, Start.Apply(Given, Start));
        Assert.AreEqual(100, (Start with { Aptitude = 200 }).Apply(Given, Start)!.MagickTechAptitude);
    }

    // Dexterity caps melee, bow and throwing, perception caps firearms: 8 caps at 7, 9..11 at 11, 12..14 at 15.
    [TestMethod]
    public void ALowerCapCutsALevelAndARaisedOneLeavesALevelUnderTheOldCap()
    {
        var lower = (Start with { Dexterity = 8, Perception = 5 }).Apply(Given, Start)!;
        Assert.AreEqual((7, 4, 7, 3), (lower.MeleeLevel, lower.BowLevel, lower.ThrowingLevel, lower.FirearmsLevel));
        var higher = (Start with { Perception = 9 }).Apply(Given with { FirearmsLevel = 4 }, Start)!;
        Assert.AreEqual(4, higher.FirearmsLevel);
    }

    // A level that stood at its old cap may be higher under the new one, by points the choice does not hold.
    [TestMethod]
    public void ARaisedCapOverALevelAtTheOldCapIsNotKnown()
    {
        Assert.IsNull((Start with { Dexterity = 12 }).Apply(Given, Start));
        Assert.IsNull((Start with { Perception = 9 }).Apply(Given, Start));
    }
}
