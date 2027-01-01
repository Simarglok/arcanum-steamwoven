using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The generic greeting (0x4132A0) asks for the top of the speaker's chain of leaders (0x45DDA0), the barter phrase and the directions for its direct leader (0x45DE00). A real session with
/// invented rows and texts.</summary>
[TestClass]
public sealed class FollowersFollowerGreeting6958Tests
{
    private const int SpellFlagsSlot = 19;
    private const long Summoned = 0x4000;
    private const string Reaction = "line 10000";
    private static readonly DialogReactionQuery Query = new(AreaConversationState.Npc(0), AreaConversationState.PcParticipant);

    private static AreaObjectRecord Row(char id, bool summoned = false)
    {
        var row = AreaAiRouteTests.Npc(0, [], 1, (0, 0), (0, 0));
        return row with
        {
            Key = row.Key with { ObjectIdSha256 = new string(id, 64) },
            EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot != SpellFlagsSlot), new(SpellFlagsSlot, AreaPresence.Value, AreaValueOrigin.Instance, summoned ? Summoned : 0, [], null)],
        };
    }

    private static string Id(AreaObjectRecord row) => AreaConversationState.EntityId(row);

    private static void Lead(GameSessionOwner session, AreaObjectRecord follower, AreaObjectRecord leader) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, Id(follower), Id(leader)).Disposition);

    private static void Join(GameSessionOwner session, AreaObjectRecord row) =>
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Id(row)).Disposition);

    // Every line of the class and NPC files is its own number, one at the start of each block of 50.
    private static AreaGreetingTexts Texts()
    {
        var lines = MesFile.Parse(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(20, 480).Select(block => $"{{{block * 50}}}{{line {block * 50}}}")))).File!;
        var files = new MesFile?[GeneratedDialogFiles.Count];
        Array.Fill(files, lines);
        return new(AreaGreetingTextsStatus.Ready, GeneratedDialogFiles.Create(files), new MesFile?[4], "synthetic");
    }

    // The greeting port of the speaker before a hero without body armour, whose company the script host judges.
    private static AreaGreeting Greeting(GameSessionOwner session, AreaObjectRecord speaker, params AreaObjectRecord[] shown)
    {
        var host = new AreaUseScriptHost(session, 1, shown, [], null, AreaScriptEmptyWorld.World);
        var state = new AreaConversationState(session, new(1), [Id(speaker)], 50, new HashSet<int> { 0 });
        return new(session, new(0, speaker, 1, 0, 0), state, new DialogPcFacts(DialogPcGender.Male, 8, false, 3), Texts(), null)
        {
            BadAssociates = () => host.HasBadAssociates(host.Pc),
            PcArtCode = () => 0,
        };
    }

    private static string Said(AreaGreeting greeting) =>
        DialogGenericGreeting.Say(greeting, Query, new("P", "N"), DialogTextEncoding.Windows1252, 1000).Text;

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_summoned_follower_of_a_companion_says_its_reaction_line_at_any_depth(RuleMode mode)
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        session.SelectRules(mode);
        var (companion, minion, summon) = (Row('a'), Row('b'), Row('c', summoned: true));
        AreaObjectRecord[] shown = [companion, minion, summon];
        Join(session, companion);
        Lead(session, summon, companion);
        var greeting = Greeting(session, summon, shown);
        var facts = greeting.Facts(Query)!;
        Assert.IsTrue(facts.States.HasFlag(DialogGreetingStates.BadAssociates | DialogGreetingStates.PcArtCodeZero), "the creature is bad company of the bare hero: slots 1 and up would speak");
        Assert.AreEqual((false, true), (facts.NpcLedByPc, facts.NpcChainEndsAtPc), "the barter phrase and the directions keep the direct leader");
        var direct = Said(Greeting(session, companion, shown));
        Assert.AreEqual(direct, Said(greeting), "as a direct follower");
        Lead(session, minion, companion);
        Lead(session, summon, minion);
        Assert.AreEqual(direct, Said(Greeting(session, summon, shown)), "two leaders up");
        Assert.AreEqual(Reaction, direct);
    }

    [TestMethod]
    public void A_direct_follower_has_both_facts_and_a_chain_that_ends_at_an_npc_neither()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var (companion, boss, pet) = (Row('a'), Row('b'), Row('c'));
        Join(session, companion);
        Lead(session, pet, boss);
        var led = Greeting(session, companion, companion, boss, pet).Facts(Query)!;
        Assert.AreEqual((true, true), (led.NpcLedByPc, led.NpcChainEndsAtPc));
        foreach (var speaker in new[] { boss, pet })
        {
            var greeting = Greeting(session, speaker, companion, boss, pet);
            var facts = greeting.Facts(Query)!;
            Assert.AreEqual((false, false), (facts.NpcLedByPc, facts.NpcChainEndsAtPc));
            Assert.AreNotEqual(Reaction, Said(greeting), "a stranger speaks of the missing clothes");
        }
    }
}
