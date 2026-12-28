using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>An NPC that takes an item in a dialog is asked for its weight and room (0x466510) through the AI host's check, whoever of the party gives it. Invented values, no original data.</summary>
[TestClass]
public sealed class AreaDialogHandOverRoomTests
{
    private static readonly DialogParticipantId Speaker = new(900);
    private static readonly string Item = AreaAiShotTests.Entity(2), Follower = AreaAiShotTests.Entity(3);

    [TestMethod]
    [DataRow("room", false, false)]
    [DataRow("room", true, false)]
    [DataRow("full", false, false)]
    [DataRow("full", false, true)]
    [DataRow("full", true, false)]
    [DataRow("full", true, true)]
    [DataRow("overloaded", false, false)]
    [DataRow("overloaded", true, false)]
    public void The_speaker_takes_the_item_only_with_room_and_strength_for_it(string state, bool byFollower, bool led)
    {
        var (session, ai, npc, _) = AreaAiShotTests.Open(null, bystander: true, ground: [AreaAiShotTests.Loose(2, new(11, 20), weight: 1)],
            slabRows: state == "full" ? [4, 4, 4] : [4, 4, 3], bowWeight: state == "overloaded" ? 100000 : 15);
        using var _ = session;
        void Done(InventoryMutationResult result) => Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition, $"{result.Failure}");
        if (byFollower)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Follower).Disposition);
            Done(session.PickUpItemByNpc(session.Version, Follower, Item, AreaInventoryHost.DiagnosticInsertCheck));
        }
        else Done(session.PickUpItem(session.Version, Item, AreaInventoryHost.DiagnosticInsertCheck));
        if (led) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        var host = new AreaInventoryHost([]) { NpcGridInsertCheck = ai.GridInsertCheck, NpcLiveCell = ai.Tile };
        var port = host.TakeItemDialogPort(session, participant => participant == Speaker ? npc : null);
        var name = (byFollower ? session.QueryHolderItems(Follower)! : session.QueryPcInventory().Select(item => new SessionInventoryItem(item.Entity, new(item.Kind, 0, 0, 0, null, [])))).Single(item => item.Entity == Item).Facts.Kind.Name;
        Assert.AreEqual(DialogCommandResult.Applied, port.Execute(new TakeItemCommand(Speaker, AreaConversationState.PcParticipant, name)), port.LastResult?.Failure.ToString());
        Assert.AreEqual(state == "room", session.QueryHolderItems(npc)!.Any(item => item.Entity == Item));
        Assert.AreEqual(state != "room" && !led, session.IsItemDestroyed(Item));
        Assert.AreEqual(state != "room" && led ? ai.Tile(npc) : null, session.QueryPlacedItems().SingleOrDefault(item => item.Entity == Item)?.Cell);
        int[] told = byFollower || state == "room" ? [] : [state == "full" ? 102 : 101];
        CollectionAssert.AreEqual(told, session.TakeItemRefusalReceipts().Select(receipt => receipt.Message).ToArray());
    }

    [TestMethod]
    public void Without_the_ai_hosts_check_every_item_fits()
    {
        var (session, _, npc, _) = AreaAiShotTests.Open(null, ground: [AreaAiShotTests.Loose(2, new(11, 20), weight: 1)], slabRows: [4, 4, 4]);
        using var _ = session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, Item, AreaInventoryHost.DiagnosticInsertCheck).Disposition);
        var name = session.QueryPcInventory().Single().Kind.Name;
        Assert.AreEqual(DialogCommandResult.Applied, new AreaInventoryHost([]) { NpcGridInsertCheck = _ => null }.TakeItemDialogPort(session, _ => npc).Execute(new TakeItemCommand(Speaker, AreaConversationState.PcParticipant, name)));
        Assert.IsTrue(session.QueryHolderItems(npc)!.Any(item => item.Entity == Item));
    }
}
