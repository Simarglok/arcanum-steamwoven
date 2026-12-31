using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The installed merchant of dialog 1727 promises a key he carries (node 151: a quest state, a flag, then the item). The talk goes on when the key was stolen from him before, and the key comes out of his shop container when it lies
/// there (ledger DAC5). Numbers only. Opt-in: <c>DAT_ROOT</c>; without it inconclusive.
/// </summary>
[TestClass]
public sealed class QuestScenarioShopContainerGift6944RealDataTests
{
    private const int Merchant = 1727, Promise = 146, Accepts = 147, Given = 151, Leaves = 152, Quest = 1083, Key = 4420;
    private static readonly CellCoord Shop = new(70218, 92110);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    [TestMethod, TestCategory("RealData")]
    [DataRow("his")]
    [DataRow("stolen")]
    [DataRow("in the container")]
    public void The_promise_of_the_key_is_kept_or_passed_over_and_the_talk_goes_on(string key)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "arcanum1-024-fixed", Shop);
        var speaker = world.Speaker(Merchant);
        var npc = AreaConversationState.EntityId(speaker.Row);
        var container = world.Inventory.SubstituteContainer(world.Session, npc);
        Assert.IsNotNull(container, "his shop container is in reach");
        var item = world.Session.QueryNamedItem(npc, Key)!.Entity;
        if (key == "stolen")
        {
            // As after a picked pocket: the hero has it, neither the merchant nor his container.
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.TakeItemFromNpc(world.Session.Version, npc, item, Accept).Disposition);
        }
        else if (key == "in the container")
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.TransferNamedItem(world.Session.Version, npc, container, Key, Accept).Disposition);

        var map = world.Area.Snapshot.RuntimeMap;
        world.Dialog.RequestScripted(speaker, new ScrDialogStart(new(map, AreaScriptHost.PcCode), new(map, npc), Merchant, 0, Promise));
        var talk = world.Dialog.Open!;
        Assert.IsTrue(world.Dialog.Choose(Accepts), $"{talk.Phase} at {talk.CurrentNode.Value}");
        Assert.AreEqual((DialogConversationPhase.AwaitingSelection, Given), (talk.Phase, talk.CurrentNode.Value));
        Assert.AreEqual(3, (int?)world.Session.QueryQuest(Quest)?.State);
        Assert.AreEqual(item, world.Session.QueryNamedItem(null, Key)?.Entity);
        Assert.IsNull(world.Session.QueryNamedItem(npc, Key));
        Assert.IsFalse(world.Session.QueryHolderItems(container)!.Any(held => held.Entity == item));
        Assert.IsTrue(world.Dialog.Choose(Leaves), "the reply behind the gift");
    }
}
