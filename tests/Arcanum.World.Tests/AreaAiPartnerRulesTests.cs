using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-WORLD-4183 (ledger FG6, FG9): the follower's exchange window holds no partner, every other talk or trade keeps its one.
[TestClass]
public sealed class AreaAiPartnerRulesTests
{
    [TestMethod]
    public void A_dialog_speaker_is_the_partner() => Assert.AreEqual("npc:a", AreaAiPartnerRules.Partner("npc:a", null, false, null));

    [TestMethod]
    public void A_merchants_barter_holds_the_merchant_with_or_without_the_dialog_under_it()
    {
        Assert.AreEqual("npc:m", AreaAiPartnerRules.Partner(null, "npc:m", false, null));
        Assert.AreEqual("npc:m", AreaAiPartnerRules.Partner("npc:m", "npc:m", false, null));
    }

    [TestMethod]
    public void A_followers_exchange_window_holds_nobody_even_over_its_dialog()
    {
        Assert.IsNull(AreaAiPartnerRules.Partner(null, "npc:f", true, null));
        Assert.IsNull(AreaAiPartnerRules.Partner("npc:f", "npc:f", true, null));
    }

    [TestMethod]
    public void An_item_service_holds_its_merchant_and_nothing_open_holds_nobody()
    {
        Assert.AreEqual("npc:s", AreaAiPartnerRules.Partner(null, null, false, "npc:s"));
        Assert.IsNull(AreaAiPartnerRules.Partner(null, null, false, null));
    }

    [TestMethod]
    public void Original_mode_holds_no_merchant_of_a_barter_and_steamwoven_holds_it()
    {
        Assert.AreEqual("npc:m", AreaAiPartnerRules.Partner(null, "npc:m", false, null, false));
        Assert.IsNull(AreaAiPartnerRules.Partner(null, "npc:m", false, null, true));
        // A dialog's own speaker is held in both modes; the switch concerns the barter's merchant only.
        Assert.AreEqual("npc:d", AreaAiPartnerRules.Partner("npc:d", "npc:m", false, null, true));
    }
}
