using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Movement;

/// <summary>Who slips on ice (ledger R6965-1).</summary>
[TestClass]
public sealed class IceSlipRulesTests
{
    [TestMethod]
    [DataRow(8, 14, false), DataRow(8, 15, true), DataRow(8, 20, true), DataRow(1, 7, false), DataRow(1, 8, true), DataRow(13, 19, false), DataRow(13, 20, true)]
    public void A_roll_above_dexterity_and_six_slips(int dexterity, int rolled, bool slips) => Assert.AreEqual(slips, IceSlipRules.Slips(0, 0, dexterity, () => rolled));

    [TestMethod]
    public void With_dexterity_8_six_of_the_twenty_numbers_slip() =>
        Assert.AreEqual(6, Enumerable.Range(1, IceSlipRules.RollMaximum).Count(rolled => IceSlipRules.Slips(0, 0, 8, () => rolled)));

    [TestMethod]
    [DataRow(14), DataRow(19)]
    public void From_14_to_19_a_number_is_drawn_and_nobody_slips(int dexterity)
    {
        var draws = 0;
        Assert.IsFalse(IceSlipRules.Slips(0, 0, dexterity, () => { draws++; return IceSlipRules.RollMaximum; }));
        Assert.AreEqual(1, draws);
    }

    [TestMethod]
    [DataRow(0x2, 0, 1, DisplayName = "floating"), DataRow(0x4, 0, 1, DisplayName = "Body of Air"), DataRow(0, 0x1000, 1, DisplayName = "never slips"), DataRow(0, 0, 20, DisplayName = "Dexterity 20")]
    public void These_draw_no_number(int spellFlags, int flags2, int dexterity) =>
        Assert.IsFalse(IceSlipRules.Slips(spellFlags, flags2, dexterity, () => throw new AssertFailedException("a number was drawn")));
}
