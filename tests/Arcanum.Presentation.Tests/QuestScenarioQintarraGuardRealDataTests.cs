using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The two guards of the Qintarra map that hold a heartbeat script (1570) and no dialog script: when the hero has the reputation of the Stillwater murders, the heartbeat calls script 1082 at its line 9, a dialog action at node 49,
/// and that conversation opens (ledger TG11 b). Opt-in: <c>DAT_ROOT</c>; without it inconclusive.
/// </summary>
[TestClass]
public sealed class QuestScenarioQintarraGuardRealDataTests
{
    private const int Heartbeat = 1570, Node = 49, Murders = 1025, Warned = 2704;
    private static readonly CellCoord Post = new(2006, 2028);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true, DisplayName = "Steamwoven, pointed at before")]
    public void The_guards_heartbeat_opens_its_warning(RuleMode mode, bool pointedAt)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "qintarra", new(Post.X + 3, Post.Y + 1));
        var session = world.Session;
        session.SelectRules(mode);
        var guards = world.Area.Snapshot.Objects.Where(o => AreaGreeters.IsGreeter(o)
            && o.EffectiveFields.Any(f => f.Slot == 31 && f.Elements.Any(e => e.Key == Arcanum.Scripting.Scr.ScrPoint.Heartbeat && e.Words is [_, _, Heartbeat]))).ToArray();
        Assert.AreEqual(2, guards.Length, "the guards without a dialog script");
        if (pointedAt) foreach (var guard in guards) Assert.IsNotNull(world.Talk.Greeters.Of(guard.Key));
        Assert.AreEqual(GameSessionDisposition.Changed, session.AddReputation(session.Version, Murders).Disposition);
        world.StartAi();

        var opened = world.WaitUntil(() => world.Dialog.Open is not null, 600);

        var events = string.Join("; ", world.Log.Events.Select(e => e.Event.ToString()));
        Assert.IsTrue(opened, $"{world.Dialog.Flow.VoiceStart?.Status} {world.Dialog.Flow.VoiceStart?.Detail}: {events}");
        Assert.AreEqual(Node, world.Dialog.Open!.CurrentNode.Value);
        Assert.IsTrue(guards.Any(g => AreaConversationState.EntityId(g) == AreaConversationState.EntityId(world.Dialog.Flow.Speaker!.Row)), "with one of them");
        Assert.AreEqual(true, session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new FlagId(Warned))).Value, "the node's action ran");
        Assert.IsTrue(world.Dialog.Choose(50), "the hero agrees to leave");
        Assert.IsNull(world.Dialog.Open);
        Assert.IsFalse(world.WaitUntil(() => world.Dialog.Open is not null, 200), "he warns once");
    }
}
