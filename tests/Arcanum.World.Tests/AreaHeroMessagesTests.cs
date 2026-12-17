using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4749: the order of the hero's message entries and what waits for the texts (the viewer's message smoke keeps the drawn window and the sounds).</summary>
[TestClass]
public sealed class AreaHeroMessagesTests
{
    private sealed class Live : IAreaHeroMessagesLive
    {
        public readonly List<string> Calls = [];
        public object? Session { get; set; } = new();
        public bool TextsThere = true;
        public SessionEncumbranceChange? Change;
        public readonly List<SessionBlessingReceipt> Blessings = [];
        public readonly List<SessionItemRefusalReceipt> Refusals = [];
        public AreaLevelTexts? LevelTexts(TimeSpan wait) => TextsThere ? AreaLevelTexts.None : null;
        public LogbookTexts? BlessingTexts() => TextsThere ? LogbookTexts.Create(false) : null;
        public SessionEncumbranceChange? EncumbranceChange() => Change;
        public IReadOnlyList<SessionBlessingReceipt> TakeBlessingReceipts() => Take(Blessings);
        public IReadOnlyList<SessionItemRefusalReceipt> TakeItemRefusalReceipts() => Take(Refusals);
        private static T[] Take<T>(List<T> list) { var taken = list.ToArray(); list.Clear(); return taken; }
        public void LightCharacterButton() => Calls.Add("light");
        public void ClearMessageWindow() => Calls.Add("clear");
        public void PostEncumbrance(AreaMessageEntry entry, SessionEncumbranceChange change) => Calls.Add($"encumbrance {change.Level}");
        public void PostBlessing(AreaMessageEntry entry, SessionBlessingReceipt receipt) => Calls.Add($"blessing {receipt.Number}");
        public void PostItemRefused(AreaMessageEntry entry, SessionItemRefusalReceipt receipt) => Calls.Add($"refused {receipt.Message}");
        public void PostLevelUp(AreaMessageEntry entry, SessionLevelUp level) => Calls.Add($"level {level.Level}");
    }

    private static SessionExperienceAward Award(params int[] levels) =>
        new(1, levels.Length, 0, null, LevelUps: [.. levels.Select(level => new SessionLevelUp(level, 1, null))]);

    private static Live Full() => new()
    {
        Change = new(1, 2, 3),
        Blessings = { new(SessionBlessingKind.Blessing, 52) },
        Refusals = { new(4) },
    };

    [TestMethod]
    public void The_button_lights_first_then_encumbrance_blessings_refusals_and_levels_are_posted()
    {
        var live = Full();
        new AreaHeroMessages().Show(live, Award(2, 3));
        CollectionAssert.AreEqual(new[] { "light", "encumbrance 2", "blessing 52", "refused 4", "level 2", "level 3" }, live.Calls);
    }

    [TestMethod]
    public void Everything_waits_for_the_texts_and_is_posted_once()
    {
        var live = Full();
        live.TextsThere = false;
        var messages = new AreaHeroMessages();
        messages.Show(live, Award(2));
        messages.Show(live, null);
        CollectionAssert.AreEqual(new[] { "light" }, live.Calls);
        Assert.AreEqual((1, 1), (live.Blessings.Count, live.Refusals.Count), "the receipts stay with the session");
        live.TextsThere = true;
        messages.Flush(live, TimeSpan.Zero);
        messages.Flush(live, TimeSpan.Zero);
        CollectionAssert.AreEqual(new[] { "light", "encumbrance 2", "blessing 52", "refused 4", "level 2" }, live.Calls);
        live.Change = new(2, 0, 0);
        messages.Flush(live, TimeSpan.Zero);
        Assert.AreEqual("encumbrance 0", live.Calls[^1], "a newer change is shown");
    }

    [TestMethod]
    public void Another_session_empties_the_window_and_the_queue_and_only_its_own_end_does()
    {
        var live = new Live { TextsThere = false };
        var messages = new AreaHeroMessages();
        messages.Show(live, Award(2));
        live.Calls.Clear();
        var first = live.Session;
        live.Session = null;
        messages.Sync(live);
        messages.End(live, null);
        messages.End(live, new object());
        Assert.IsEmpty(live.Calls);
        live.Session = new();
        live.TextsThere = true;
        messages.Flush(live, TimeSpan.Zero);
        CollectionAssert.AreEqual(new[] { "clear" }, live.Calls, "the old session's level-up is dropped");
        live.Calls.Clear();
        messages.End(live, first);
        Assert.IsEmpty(live.Calls);
        messages.End(live, live.Session);
        CollectionAssert.AreEqual(new[] { "clear" }, live.Calls);
    }
}
