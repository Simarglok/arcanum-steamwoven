using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The story of a session and the values scripts keep on its hero, as one: what a save of them holds and what reading them costs. The hero is the half-elf fixture; all numbers are invented.
[TestClass]
public sealed class StorySaveTests
{
    // The save of Told() as commit a546592ff wrote it, the last one in which other code wrote into these classes (save schema 115). A change of the save schema edits it by hand; when the text differs
    // without one, correct the code, not the file.
    private const string SavedText = "StoryStateBeforeOwnMethods.json";

    // Every kind of story record once and changed again where it can be: quests in each state, one botched and mended with and one without a record, learned and quelled rumors, areas, reputations, town maps, notes, keys, kills,
    // injuries, script values set and cleared.
    private static GameSessionOwner Told()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        void Did(GameSessionMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        Did(owner.SetQuestState(owner.Version, 1005, SessionQuestState.Mentioned));
        Did(owner.SetQuestState(owner.Version, 1005, SessionQuestState.Accepted));
        Did(owner.SetQuestState(owner.Version, 1001, SessionQuestState.Completed));
        Did(owner.SetGlobalQuestState(owner.Version, 1002, SessionQuestState.Completed));
        Did(owner.SetQuestState(owner.Version, 1002, SessionQuestState.Completed));
        Did(owner.SetQuestState(owner.Version, 1003, SessionQuestState.Botched));
        Did(owner.SetQuestState(owner.Version, 1004, SessionQuestState.Accepted));
        Did(owner.SetQuestState(owner.Version, 1004, SessionQuestState.Botched));
        Did(owner.UnbotchQuest(owner.Version, 1004));
        Did(owner.SetQuestState(owner.Version, 1006, SessionQuestState.Botched));
        Did(owner.UnbotchQuest(owner.Version, 1006));
        Did(owner.SetGlobalQuestState(owner.Version, 1007, SessionQuestState.Botched));
        Did(owner.RaiseStoryState(owner.Version, 4));
        Did(owner.LearnRumor(owner.Version, 1010));
        Did(owner.LearnRumor(owner.Version, 1009));
        Did(owner.QuellRumor(owner.Version, 1009));
        Did(owner.QuellRumor(owner.Version, 1012));
        Did(owner.DiscoverArea(owner.Version, 7));
        Did(owner.ClearLastDiscoveredArea(owner.Version));
        Did(owner.DiscoverArea(owner.Version, 3));
        foreach (var reputation in new[] { 1020, 1010, 1030 }) Did(owner.AddReputation(owner.Version, reputation));
        Did(owner.RemoveReputation(owner.Version, 1010));
        Did(owner.RevealTownMap(owner.Version, 5));
        foreach (var cell in new[] { 9, 1, 40, 41 }) Did(owner.RevealTownMapCell(owner.Version, 6, cell));
        Did(owner.RevealTownMapCell(owner.Version, 2, 0));
        SessionTownNote[] notes = [new(200, 1, 10, 20, 0, "Mill"), new(202, 0, 30, 40, 1, "Well")];
        Did(owner.RecordTownNotes(owner.Version, 6, 203, notes[..1]));
        Did(owner.RecordTownNotes(owner.Version, 6, 203, notes));
        Did(owner.RecordTownNotes(owner.Version, 5, 203, notes));
        Did(owner.RecordTownNotes(owner.Version, 5, 203, []));
        foreach (var view in Enumerable.Range(0, 5).Where(SessionStoryLimits.IsMapNoteView).ToArray()) Did(owner.RecordMapNotes(owner.Version, view, 203, notes));
        Did(owner.RecordMapNotes(owner.Version, Enumerable.Range(0, 5).First(SessionStoryLimits.IsMapNoteView), 203, []));
        foreach (var key in new[] { 12, 4, 12 }) Did(owner.AddHeroKey(owner.Version, key));
        Did(owner.RecordHeroKill(owner.Version, 501, 5, 0, 0));
        Did(owner.RecordHeroKill(owner.Version, 502, 9, 20, -30));
        Did(owner.RecordHeroKill(owner.Version, 503, 2, -40, 50));
        Did(owner.RecordHeroKill(owner.Version, 504, 5, 20, 10));
        Did(owner.RecordHeroInjury(owner.Version, 502, 3));
        Did(owner.RecordHeroInjury(owner.Version, 501, 0));
        Did(owner.SetGlobalVariable(owner.Version, 1999, 6));
        Did(owner.SetPcVariable(owner.Version, 65535, -7));
        Did(owner.SetPcVariable(owner.Version, 3, 8));
        Did(owner.SetPcVariable(owner.Version, 3, 0));
        foreach (var flag in new[] { 31, 33, 40, 65535 }) Did(owner.SetPcFlag(owner.Version, flag, true));
        Did(owner.SetPcFlag(owner.Version, 33, false));
        return owner;
    }

    [TestMethod]
    public void A_save_from_before_the_state_was_closed_loads_and_is_written_again_as_it_was()
    {
        var text = File.ReadAllText(Saved());
        using (var owner = Told()) Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(owner.Capture()), "the same story ends in the same save");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    // The bars read the stamp every frame.
    [TestMethod]
    public void The_interface_stamp_allocates_the_same_with_and_without_areas_and_reputations()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        long Bytes()
        {
            owner.QueryHeroInterfaceStamp();
            GC.Collect(); // waits out a background collection that would falsify the reading
            var before = GC.GetAllocatedBytesForCurrentThread();
            owner.QueryHeroInterfaceStamp();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var without = Bytes();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DiscoverArea(owner.Version, 7).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddReputation(owner.Version, 1020).Disposition);
        Assert.AreEqual(without, Bytes());
    }

    // What the session reads every frame, every heartbeat and at each line of a script: the view of the list itself, not a copy, and nothing is allocated for it.
    [TestMethod]
    public void Reading_the_state_allocates_nothing()
    {
        using var owner = Told();
        var saved = owner.Capture();
        Assert.AreEqual(GameSessionFailure.None, Story.Restore(saved.Story, saved.Clock.GameTimestampMs, out var story));
        var seen = 0;
        void Read()
        {
            for (var i = 0; i < 100; i++)
            {
                if (story.Quests.TryGetValue(1001, out var quest) && quest.State == SessionQuestState.Completed && story.SharedQuestState(1007) == SessionQuestState.Botched && story.SharedQuestState(1008) == SessionQuestState.Accepted) seen++;
                if (story.Rumors.ContainsKey(1010) && story.QuelledRumors.Contains(1012) && story.StoryState == 4) seen++;
                if (story.Reputations[1].Reputation == 1030 && story.HasReputation(1020) && !story.HasReputation(1010)) seen++;
                if (story.KnownAreas.Contains(7) && story.LastArea == 3 && story.KnownAreasStamp() != 0) seen++;
                if (story.RevealedTownMaps.Contains(5) && story.IsTownMapCellRevealed(6, 41) && !story.IsTownMapCellRevealed(6, 42) && story.HasRoomForTownMapCells(7)) seen++;
                if (story.TownNotes.TryGetValue(6, out _) && !story.TownNotes.ContainsKey(5) && story.MapNotes.Count == 1) seen++;
                if (story.HeroKeys.Count == 3 && story.HeroKeys[1] == 4 && story.KillTotal == 4 && story.KillRecords[0].NameId == 502 && story.Injuries[1].Kind == 0) seen++;
                if (owner.QueryPcFlag(31) && !owner.QueryPcFlag(33) && owner.QueryPcVariable(65535) == -7 && owner.QueryPcVariable(3) == 0) seen++;
            }
        }
        Read();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Read();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(1600, seen, "every read saw the story");
    }

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
