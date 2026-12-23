using System.Text;
using Arcanum.Data;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// A synthetic DLG driven through the real conversation runtime with the session's party port.
[TestClass]
public sealed class SessionDialogPartyPortTests
{
    private static readonly DialogParticipantId Pc = new(800);
    private static readonly DialogParticipantId Virgil = new(900);
    private static readonly DialogParticipantId Stranger = new(901);

    // Node 10 offers JO, WA-gated UW and a wait-free exit; node 30 follows the join.
    private static readonly DlgDocument Document = DlgReader.Read(Encoding.Latin1.GetBytes(
        Record("10", "?")
        + Record("11", "Come with me.", iq: "1", condition: "WA 0", response: "0", action: "JO 0 30")
        + Record("12", "Come along again.", iq: "1", condition: "WA 1", response: "0", action: "UW 0 30")
        + Record("30", "Together.")));

    [TestMethod]
    public void JoinThenWaitThenUnwaitThroughTheConversation()
    {
        using var owner = Create();
        var port = Port(owner, maxFollowers: 2);
        var talk = Talk(port, Virgil);
        Assert.AreEqual("Come with me.", talk.Options.Single().Text);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual(CompanionStanding.Following, owner.QueryCompanion("virgil").Standing);
        Assert.IsNull(port.LastRefusal);

        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, "virgil").Disposition);
        talk = Talk(port, Virgil);
        Assert.AreEqual("Come along again.", talk.Options.Single().Text);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[0].Token).Status);
        CollectionAssert.AreEqual(new[] { "virgil" }, owner.QueryParty().Followers.Select(f => f.Entity).ToArray());
        Assert.IsFalse(owner.QueryParty().Followers[0].Forced, "JO 0 / UW 0 never force");
    }

    [TestMethod]
    public void ARefusalStopsAtTheFrontierAndKeepsTheReason()
    {
        using var owner = Create();
        var port = Port(owner, maxFollowers: 1);
        Assert.AreEqual(GameSessionDisposition.Changed,
            owner.JoinParty(owner.Version, "sogg", PartyStateTests.Facts(), false).Disposition);

        var talk = Talk(port, Virgil);
        Assert.AreEqual(DialogConversationSelectStatus.AtFrontier, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual(DialogFrontierKind.JoinRefused, talk.Frontier!.Kind);
        Assert.AreEqual(FollowConsent.LimitReached, port.LastRefusal);
        Assert.AreEqual((2700, 2799), ((IDialogPartyPort)port).RefusalLines);
        Assert.AreEqual(CompanionStanding.Free, owner.QueryCompanion("virgil").Standing);
    }

    [TestMethod]
    public void UnmappedParticipantsAndAnotherPcAreRejectedWithoutEffect()
    {
        using var owner = Create();
        var port = Port(owner, maxFollowers: 2);
        Assert.AreEqual(DialogJoinResult.Rejected, port.Execute(new JoinCommand(Stranger, Pc)));
        Assert.AreEqual(DialogJoinResult.Rejected, port.Execute(new JoinCommand(Virgil, new DialogParticipantId(5))));
        Assert.AreEqual(DialogJoinResult.Rejected, port.Execute(new UnwaitCommand(Virgil, Pc)), "not waiting");
        Assert.ThrowsExactly<ArgumentException>(() => port.IsWaiting(new(Stranger, Pc)));
        Assert.ThrowsExactly<ArgumentException>(() => port.IsWaiting(new(Virgil, Virgil)));
        Assert.AreEqual(0L, owner.Version.Revision);

        var noFacts = new SessionDialogPartyPort(owner, Pc, npc => npc == Virgil ? "virgil" : null, _ => null);
        Assert.AreEqual(DialogJoinResult.Rejected, noFacts.Execute(new JoinCommand(Virgil, Pc)));
        Assert.AreEqual(0L, owner.Version.Revision);
    }

    // ARC-WORLD-2148 (0x415BA0 case 0x15): UW of a speaker an NPC leads runs the dialog's own check with the hero as the player first (the leader's charisma against the hero's), then the leader's check.
    [TestMethod]
    public void UnwaitOfASpeakerAnNpcLeadsRunsTheOuterCheckWithTheHeroFirst()
    {
        using var owner = Create();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, "virgil", "oid:mage").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, "virgil", new PartyWaitFacts(2, PersuasionTraining.None, 10, false)).Disposition);
        NpcLeaderUnwaitFacts Leader(int charisma) => new(PersuasionTraining.None, 0, 5, 3, new(-1000, 2001, 2001, 30), 0, 1, false, false, charisma);
        var heroCharisma = PartyStateTests.Facts().PcCharisma;
        SessionDialogPartyPort PortWith(int charisma) => new(owner, Pc, npc => npc == Virgil ? "virgil" : null, npc => npc == Virgil ? PartyStateTests.Facts() : null,
            npc => npc == Virgil ? Leader(charisma) : null);
        var version = owner.Version;
        var refused = PortWith(heroCharisma);
        Assert.AreEqual(DialogJoinResult.Refused, refused.Execute(new UnwaitCommand(Virgil, Pc)));
        Assert.AreEqual(FollowConsent.AlreadyInGroup, refused.LastRefusal);
        Assert.AreEqual(version, owner.Version, "a refusal changes nothing");
        Assert.IsTrue(owner.QueryCompanion("virgil").WaitFlag);
        var accepted = PortWith(heroCharisma - 1);
        Assert.AreEqual(DialogJoinResult.Accepted, accepted.Execute(new UnwaitCommand(Virgil, Pc)));
        Assert.IsFalse(owner.QueryCompanion("virgil").WaitFlag);
        Assert.AreEqual("oid:mage", owner.QueryLeader("virgil"));
        // Without the dialog's facts of the speaker nothing is unwaited.
        Assert.AreEqual(DialogJoinResult.Rejected, new SessionDialogPartyPort(owner, Pc, npc => npc == Virgil ? "virgil" : null, _ => null, _ => Leader(1)).Execute(new UnwaitCommand(Virgil, Pc)));
    }

    // ARC-SCRIPT-5410 (0x4AD950, 0x45DE90): the forced join ignores the follower limit alone and makes a forced follower.
    [TestMethod]
    public void AForcedJoinPassesTheFollowerLimitAndNothingElse()
    {
        using var owner = Create();
        var port = Port(owner, maxFollowers: 1);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, "sogg", PartyStateTests.Facts(), false).Disposition);
        Assert.AreEqual(DialogJoinResult.Refused, port.Execute(new JoinCommand(Virgil, Pc)));
        Assert.AreEqual(DialogJoinResult.Accepted, port.Execute(new JoinCommand(Virgil, Pc, Force: true)));
        Assert.IsTrue(owner.QueryParty().Followers.Single(follower => follower.Entity == "virgil").Forced);

        using var disliked = Create();
        var hates = new SessionDialogPartyPort(disliked, Pc, _ => "virgil", _ => PartyStateTests.Facts(reaction: -20));
        Assert.AreEqual(DialogJoinResult.Refused, hates.Execute(new JoinCommand(Virgil, Pc, Force: true)));
        Assert.AreEqual(FollowConsent.Dislike, hates.LastRefusal);
        Assert.AreEqual(CompanionStanding.Free, disliked.QueryCompanion("virgil").Standing);
    }

    // ARC-SCRIPT-5410 (0x4AA8C0): the same for the unwait.
    [TestMethod]
    public void AForcedUnwaitPassesTheFollowerLimit()
    {
        using var owner = Create();
        var port = Port(owner, maxFollowers: 1);
        Assert.AreEqual(DialogJoinResult.Accepted, port.Execute(new JoinCommand(Virgil, Pc)));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, "virgil").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, "sogg", PartyStateTests.Facts(maxFollowers: 1), false).Disposition);
        Assert.AreEqual(DialogJoinResult.Refused, port.Execute(new UnwaitCommand(Virgil, Pc)));
        Assert.IsTrue(owner.QueryCompanion("virgil").WaitBit);
        Assert.AreEqual(DialogJoinResult.Accepted, port.Execute(new UnwaitCommand(Virgil, Pc, Force: true)));
        CollectionAssert.AreEqual(new[] { "sogg", "virgil" }, owner.QueryParty().Followers.Select(follower => follower.Entity).ToArray());
        Assert.IsTrue(owner.QueryParty().Followers[1].Forced);
    }

    // ARC-SCRIPT-5410: under an NPC leader the dialog's check with the hero still refuses; past it nothing is checked again and the speaker is its leader's forced follower.
    [TestMethod]
    public void AForcedUnwaitUnderAnNpcLeaderRunsTheHerosCheckOnly()
    {
        using var owner = Create();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, "virgil", "oid:mage").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, "virgil", new PartyWaitFacts(2, PersuasionTraining.None, 10, false)).Disposition);
        var heroCharisma = PartyStateTests.Facts().PcCharisma;
        // The leader may lead nobody (0 followers) by its own facts: only an unforced unwait asks.
        SessionDialogPartyPort PortWith(int? charisma) => new(owner, Pc, _ => "virgil", _ => PartyStateTests.Facts(maxFollowers: 1),
            _ => charisma is { } value ? new(PersuasionTraining.None, 0, 5, 0, new(-1000, 2001, 2001, 30), 0, 1, false, false, value) : null);
        Assert.AreEqual(DialogJoinResult.Refused, PortWith(heroCharisma).Execute(new UnwaitCommand(Virgil, Pc, Force: true)));
        Assert.AreEqual(DialogJoinResult.Accepted, PortWith(null).Execute(new UnwaitCommand(Virgil, Pc, Force: true)));
        Assert.IsTrue(owner.QueryCompanion("virgil").WaitFlag, "without the leader's facts nothing is unwaited");
        Assert.AreEqual(DialogJoinResult.Refused, PortWith(heroCharisma - 1).Execute(new UnwaitCommand(Virgil, Pc)));
        Assert.AreEqual(DialogJoinResult.Accepted, PortWith(heroCharisma - 1).Execute(new UnwaitCommand(Virgil, Pc, Force: true)));
        Assert.IsFalse(owner.QueryCompanion("virgil").WaitFlag);
        Assert.AreEqual("oid:mage", owner.QueryLeader("virgil"));
    }

    private static SessionDialogPartyPort Port(GameSessionOwner owner, int maxFollowers) => new(owner, Pc,
        npc => npc == Virgil ? "virgil" : null,
        npc => npc == Virgil ? PartyStateTests.Facts(maxFollowers) : null);

    private static DialogConversation Talk(SessionDialogPartyPort party, DialogParticipantId npc)
    {
        var commands = new NoCommands();
        return DialogConversation.Start(Document,
            new DialogConversationRequest(new DialogNodeId(10), new DialogParticipants(new DialogId(700), Pc, npc),
                new DialogScriptLine(0), new DialogPcFacts(DialogPcGender.Male, 8, false, 0), new DialogSpeakerNames("Ada", "Virgil")),
            new DialogConversationPorts(commands, commands, null, Party: party), new DialogConversationOptions());
    }

    private static string Record(string id, string text = "", string alternate = "", string iq = "", string condition = "", string response = "", string action = "") =>
        $"{{{id}}}{{{text}}}{{{alternate}}}{{{iq}}}{{{condition}}}{{{response}}}{{{action}}}";

    private sealed class NoCommands : IDialogStateQueryPort, IDialogCommandPort
    {
        public LocalFlagReadResult Read(LocalFlagQuery query) => throw new InvalidOperationException();
        public DialogCommandResult Execute(LocalFlagWriteCommand command) => throw new InvalidOperationException();
        public DialogCommandResult Execute(QuestStateCommand command) => throw new InvalidOperationException();
        public DialogCommandResult Execute(RumorLogCommand command) => throw new InvalidOperationException();
    }
}
