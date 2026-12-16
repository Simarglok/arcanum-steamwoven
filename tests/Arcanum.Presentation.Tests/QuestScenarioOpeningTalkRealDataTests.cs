using Arcanum.Data.Maps;
using Arcanum.Data.Content;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4423 (<c>DAT_ROOT</c>): the headless twin of the windowed stage <c>opening</c> (ARC-SCRIPT-047). The AI turns on with the hero
/// where a new game puts them; Virgil's heartbeat 1100 runs from their AI tick and, with the hero in reach, calls their dialog point 1324, which opens
/// their talk with no input and removes itself. Ids only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioOpeningTalkRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const int Heartbeat = 1100, Dialog = 1324, Item = 2804;

    [TestMethod, TestCategory("RealData")]
    public void Virgils_heartbeat_opens_the_opening_talk_once()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        CellCoord start;
        using (var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!)
        {
            var at = MapList.Read(stack).OfType(MapListType.Start)!.Start!.Value;
            start = new(checked((int)at.X), checked((int)at.Y));
        }
        var world = QuestWorld.Open(root, Map, start);
        try
        {
            var virgil = world.HeartbeatNpc(Heartbeat);
            world.Name(virgil, Dialog.ToString());
            world.StartAi();
            Assert.IsTrue(world.WaitUntil(() => world.Dialog.ConversationOpen, 2000), "their conversation opened by itself");
            Assert.AreEqual(virgil, AreaConversationState.EntityId(world.Dialog.Flow.Speaker!.Row), "the talk is with the NPC whose heartbeat ran");
            Assert.AreEqual(AreaConversationStartStatus.Started, world.Dialog.Flow.VoiceStart?.Status);
            Assert.AreEqual(Dialog, world.Dialog.Flow.VoiceStart?.DialogScript);
            Assert.IsFalse(world.Dialog.Flow.Scripted, "a talk at the dialog point resumes their dialog slot");
            var open = world.Dialog.Open!;
            // ARC-SCRIPT-1987: node 1's `in -2804` hands over the item Virgil wears, so the talk goes on to its first replies.
            Assert.AreEqual(DialogConversationPhase.AwaitingSelection, open.Phase);
            Assert.IsTrue(world.Session.QueryPcInventory().Any(item => item.Kind.Name == Item), "the item of node 1 is in the hero's pack");
            Assert.IsFalse(world.Session.QueryHolderItems(virgil)?.Any(item => item.Facts.Kind.Name == Item && item.Facts.Worn) == true, "Virgil no longer wears it");
            Assert.AreEqual(0, world.Use.Slot(new(world.MapNumber, virgil), ScrPoint.Heartbeat)?.Script, "the heartbeat removed itself");
            world.Dialog.Flow.EndConversation(open, resume: false);
            Assert.IsFalse(world.Dialog.ConversationOpen);
            world.Wait(200);
            Assert.IsFalse(world.Dialog.ConversationOpen, "no second opening talk");
        }
        finally { world.Dispose(); }
    }
}
