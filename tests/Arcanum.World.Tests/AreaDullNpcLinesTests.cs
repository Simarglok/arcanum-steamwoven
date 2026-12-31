using System.Collections.Immutable;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Data.Objects;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The generated class and race lines (0x418480, 0x4185F0) ask the dumb test (0x45FC00) for the speaker's effective intelligence: its stored or written value, a follower's record over it, under its effect list, clamped
/// at the end. A real session with invented rows, effects and texts (ARC-SCRIPT-6947).</summary>
[TestClass]
public sealed class AreaDullNpcLinesTests
{
    private const int StatsSlot = 38, SocialClassSlot = 85, EffectsSlot = 46, CausesSlot = 47, IntelligenceStat = 4, Number = 216, SocialClass = 2;

    // A male human of social class 2 with the given stored intelligence and, when asked, the entry its map data stores in the effect list.
    private static AreaObjectRecord Row(int intelligence, bool listed = false, char id = 'a')
    {
        static AreaFieldValue One(int slot, long value) => new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(0, [value])], null);
        var row = AreaAiRouteTests.Npc(0, [], 1, (0, 0), (0, 0));
        return row with
        {
            Key = row.Key with { ObjectIdSha256 = new string(id, 64) },
            EffectiveFields = [.. row.EffectiveFields.Select(field => field.Slot switch
            {
                StatsSlot => field with { Elements = [.. field.Elements.Select(element => element.Key == IntelligenceStat ? new AreaSparseElement(element.Key, [intelligence]) : element)] },
                SocialClassSlot => field with { Number = SocialClass },
                EffectsSlot when listed => One(EffectsSlot, Number),
                CausesSlot when listed => One(CausesSlot, 0),
                _ => field,
            })],
        };
    }

    private static SessionEffectDefinition Rule(int value) => new(Number, [new(EffectAttributeKind.Stat, IntelligenceStat, EffectChangeOperator.Add, value)]);

    private static SessionLifeTarget Target(GameSessionOwner session, AreaObjectRecord row) =>
        SessionCritterCombat.From(AreaConversationState.EntityId(row), AreaWrittenCritterFields.Read(session, row)!).Combat!.Target;

    private static void Add(GameSessionOwner session, AreaObjectRecord row, int value) =>
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, Target(session, row), Rule(value), EffectCause.Spell).Failure);

    // Every line of a file is its kind and its number, one at the start of each block of 50.
    private static AreaGreetingTexts Texts()
    {
        static MesFile Lines(string kind) => MesFile.Parse(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(20, 480).Select(block => $"{{{block * 50}}}{{{kind} {block * 50}}}")))).File!;
        var files = new MesFile?[GeneratedDialogFiles.Count];
        files[(int)GeneratedDialogFile.ClassMaleToMale] = files[(int)GeneratedDialogFile.RaceMaleToMale] = Lines("plain");
        files[(int)GeneratedDialogFile.ClassDumbMaleToMale] = files[(int)GeneratedDialogFile.RaceDumbMaleToMale] = Lines("dull");
        return new(AreaGreetingTextsStatus.Ready, GeneratedDialogFiles.Create(files), new MesFile?[4], "synthetic");
    }

    // The greeting (a class line) and the race line of group 1000 the NPC says to a male half-elf.
    private static (string Class, string Race) Said(GameSessionOwner session, AreaObjectRecord row)
    {
        var state = new AreaConversationState(session, new(1), [AreaConversationState.EntityId(row)], 50);
        var greeting = new AreaGreeting(session, new(0, row, 1, 0, 0), state, new DialogPcFacts(DialogPcGender.Male, 8, false, 3), Texts(), null);
        var query = new DialogReactionQuery(AreaConversationState.Npc(0), AreaConversationState.PcParticipant);
        DialogSpeakerNames names = new("P", "N");
        return (DialogGenericGreeting.Say(greeting, query, names, DialogTextEncoding.Windows1252, 1000).Text,
            DialogFollowerComment.SayRace(greeting, query, 1000, names, DialogTextEncoding.Windows1252, 1000).Text);
    }

    private static readonly (string, string) Plain = ("plain 10100", "plain 1200"), Dull = ("dull 10000", "dull 1000");

    [TestMethod]
    public void An_effect_that_lowers_the_intelligence_gives_the_dull_lines_while_it_lasts()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var row = Row(8);
        Assert.AreEqual(Plain, Said(session, row), "stored 8, no effect: offset by the social class and the listener's race");
        Add(session, row, -4);
        Assert.AreEqual(Dull, Said(session, row), "8 - 4: the dumb files, no offset");
        Assert.AreEqual(GameSessionFailure.None, session.RemoveNpcEffect(session.Version, Target(session, row), Number).Failure);
        Assert.AreEqual(Plain, Said(session, row), "the effect ended");
        Add(session, row, -3);
        Assert.AreEqual(Plain, Said(session, row), "5 is not dull");
    }

    [TestMethod]
    public void The_list_of_the_map_data_counts_as_the_race_effects_of_the_installed_half_ogres_do()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        session.NpcEffectRules = number => number == Number ? Rule(-4) : null;
        Assert.AreEqual(Dull, Said(session, Row(8, listed: true)));
        Assert.AreEqual(Plain, Said(session, Row(8, id: 'b')), "another NPC without the list");
    }

    [TestMethod]
    [DataRow(0, 4, 4)]
    [DataRow(0, 5, 5)]
    [DataRow(4, 1, 5)]
    [DataRow(0, 0, 1)]
    [DataRow(8, -20, 1)]
    [DataRow(25, -21, 4)]
    [DataRow(8, 40, 20)]
    public void The_stored_value_is_clamped_only_after_the_effects(int stored, int change, int now)
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var row = Row(stored);
        if (change != 0) Add(session, row, change);
        var fields = AreaWrittenCritterFields.Read(session, row);
        Assert.AreEqual(now, AreaWrittenCritterFields.Intelligence(session, row, fields));
        Assert.AreEqual(now, session.QueryNpcScriptStat(AreaConversationState.EntityId(row), Target(session, row), fields!.Critter!.BaseStats, IntelligenceStat, 0), "what a script reads");
        Assert.AreEqual(now <= 4 ? Dull : Plain, Said(session, row));
    }

    [TestMethod]
    public void A_written_value_and_a_followers_record_stand_under_the_effects()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var row = Row(8);
        var entity = AreaConversationState.EntityId(row);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, session.QueryActor().Map, entity, IntelligenceStat, 6).Disposition);
        Assert.AreEqual(Plain, Said(session, row), "written 6");
        Add(session, row, -2);
        Assert.AreEqual(Dull, Said(session, row), "written 6, less 2");
        ImmutableArray<int> stats = [8, 8, 8, 8, 9, 8, 8, 8], colleges = [5, .. new int[15]];
        var sheet = new AdvancementSheet(CharacterRace.Human, false, stats, 0, 0, 1, 0, [.. new int[12]], [.. new int[4]], colleges, [.. new int[8]], 0, 0, 0, 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.MasterNpcCollege(session.Version, new(entity, sheet, 0), 0).Disposition);
        Assert.AreEqual(7, AreaWrittenCritterFields.Intelligence(session, row, AreaWrittenCritterFields.Read(session, row)), "the record's 9, less 2");
        Assert.AreEqual(Plain, Said(session, row));
    }

    [TestMethod]
    public void A_created_critter_speaks_by_its_own_list()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var row = Row(8);
        var created = row with { Key = new(CreatedObjectRows.Source, 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId("oid:critter:1"), 0) };
        Add(session, created, -4);
        Assert.AreEqual((Dull, Plain), (Said(session, created), Said(session, row)));
    }
}
