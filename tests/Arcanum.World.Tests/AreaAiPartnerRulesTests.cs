using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-WORLD-4184 (ledger FG6, FG9, FG13, GT139): only an open dialog holds its speaker; a barter or item service holds nobody, in both rule modes.
[TestClass]
public sealed class AreaAiPartnerRulesTests
{
    [TestMethod]
    public void A_dialog_speaker_is_the_partner() => Assert.AreEqual("npc:a", AreaAiPartnerRules.Partner("npc:a"));

    [TestMethod]
    public void Nothing_open_or_only_a_barter_or_item_service_open_holds_nobody() => Assert.IsNull(AreaAiPartnerRules.Partner(null));
}
