using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Presentation.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in ARC-SCRIPT-6943 (<c>DAT_ROOT</c>, the game folder): node 134 of installed dialog 1727 offers a hero of intelligence 8 its reply 135, which asks for intelligence 5, and with a background that speaks like an
/// idiot (55, 74, 75) reply 136 for 4 and below instead. Identifiers only.</summary>
[TestClass]
public sealed class QuestScenarioDumbBackgroundRealDataTests
{
    private const int Script = 1727, Node = 134, Clever = 135, Dull = 136;

    [TestMethod, TestCategory("RealData")]
    public void Node_134_of_dialog_1727_offers_the_dull_reply_to_backgrounds_55_74_and_75_only()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        var document = data.Content!.Dialog(Script, DataFixProfile.Steamwoven).Document!;
        foreach (var (background, dumb) in new[] { (54, false), (55, true), (56, false), (74, true), (75, true) })
        {
            using var stage = new DialogStage(Script, data with { Hero = data.Hero! with { Definition = data.Hero.Definition! with { Background = background } } }, _ => { });
            Assert.AreEqual(8, stage.Host.Pc.Intelligence);
            var talk = stage.Begin(document, Node);
            Assert.IsNull(talk.Failure);
            CollectionAssert.AreEqual(new[] { dumb ? Dull : Clever }, talk.Options.Select(option => option.ResponseId.Value).Where(id => id is Clever or Dull).ToArray(), $"background {background}");
        }
    }
}
