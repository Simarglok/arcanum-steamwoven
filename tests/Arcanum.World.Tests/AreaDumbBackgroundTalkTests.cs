using System.Text;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A hero whose background speaks like an idiot (55, 74, 75; the dumb test 0x45FC00, ledger BG5) talks as one of intelligence 1 over a real session, whatever its intelligence is; the quest reply (0x4C4C00) and the
/// logbook read the plain number. Invented dialog, phrases and quest row (ARC-SCRIPT-6943).</summary>
[TestClass]
public sealed class AreaDumbBackgroundTalkTests
{
    // Node 1: replies for 5 and up, 4 and below, 1 and below, a generated goodbye, a class phrase and a quest reply; node 10 has no reply for anybody, so the farewell is generated.
    private const string Dialog = "{1}{Hello.}{}{}{}{}{}{2}{Clever.}{}{5}{}{10}{}{3}{Dull.}{}{-4}{}{10}{}{4}{One.}{}{-1}{}{10}{}{5}{q:1000}{}{1}{}{10}{}{6}{i:}{}{1}{}{0}{}"
        + "{10}{Well?}{}{}{}{}{}{11}{Nobody.}{}{20}{}{0}{}{30}{Later.}{}{}{}{}{}{40}{normal quest}{}{1}{}{0}{}{60}{dull quest}{}{1}{}{0}{}";

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.Latin1.GetBytes(text)).File!;

    private static AreaGreetingTexts Texts()
    {
        var files = new MesFile?[GeneratedDialogFiles.Count];
        files[(int)GeneratedDialogFile.PcToMale] = Mes("{400}{clever bye}");
        files[(int)GeneratedDialogFile.DumbPcToMale] = Mes("{400}{dull bye}");
        files[(int)GeneratedDialogFile.ClassPcToMale] = Mes("{3000}{clever class}");
        files[(int)GeneratedDialogFile.ClassDumbPcToMale] = Mes("{3000}{dull class}");
        int[] quest = [1, 0, .. Enumerable.Repeat(40, 7), .. Enumerable.Repeat(40, 7), .. Enumerable.Repeat(60, 7)];
        return new(AreaGreetingTextsStatus.Ready, GeneratedDialogFiles.Create(files), new MesFile?[4], "synthetic", QuestReplies: QuestReplyTable.Create(new Dictionary<int, int[]> { [1000] = quest }));
    }

    private static string Offered(DialogConversation talk) => string.Join("|", talk.Options.Select(option => option.Text));

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(54, false)]
    [DataRow(55, true)]
    [DataRow(56, false)]
    [DataRow(74, true)]
    [DataRow(75, true)]
    public void The_replies_and_phrases_follow_the_dumb_background_and_the_quest_reply_does_not(int background, bool dumb)
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog, npc: true, shared: ConversationSessionFixture.CreateWithHero(background: background));
        f.Host.GreetingTexts = Texts();
        // The fixture's speaker with an NPC's stored fields, a male one, so that a phrase knows whom it is said to.
        var stored = AreaAiRouteTests.Npc(0, [], 1, (0, 0), (0, 0)).EffectiveFields.Where(field => field.Slot != 31);
        var speaker = f.Speaker with { Row = f.Speaker.Row with { EffectiveFields = [.. stored, f.Speaker.Row.EffectiveFields.Single(field => field.Slot == 31)] } };
        Assert.IsTrue(CombatFieldReader.Read(speaker.Row).Fields?.Critter is { } critter && critter.BaseStats[26] == 1, "a male NPC");
        Assert.AreEqual(new DialogPcFacts(DialogPcGender.Male, 8, dumb, 3), f.Host.Pc);

        var start = f.Host.Begin(speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        var talk = start.Conversation!;
        Assert.AreEqual(dumb ? "Dull.|One.|normal quest|dull class" : "Clever.|normal quest|clever class", Offered(talk));
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual(dumb ? "dull bye" : "clever bye", Offered(talk), "the farewell of a node with no reply");
    }

    [TestMethod]
    public void A_save_and_load_keeps_it()
    {
        using var session = ConversationSessionFixture.CreateWithHero(background: 55);
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Assert.AreEqual(session.QueryHeroDialogFacts(), loaded.QueryHeroDialogFacts());
        Assert.IsTrue(loaded.QueryHeroDialogFacts()!.IsDumb);
    }
}
