using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The refusals of the world map and the message of <c>mes/WorldMap.mes</c> each posts (ledger WM3, WM96, WM125, TP8).</summary>
[TestClass]
public sealed class AreaWorldMapMessagesTests
{
    [TestMethod]
    [DataRow(WorldMapOpenRefusal.UnderAttack, false, 600)]
    [DataRow(WorldMapOpenRefusal.AfterEncounter, false, 602)]
    [DataRow(WorldMapOpenRefusal.SectorBlocked, false, 605)]
    [DataRow(WorldMapOpenRefusal.NotAvailable, false, 605)]
    [DataRow(WorldMapOpenRefusal.UnderAttack, true, 600)]
    [DataRow(WorldMapOpenRefusal.AfterEncounter, true, 602)]
    [DataRow(WorldMapOpenRefusal.SectorBlocked, true, 605)]
    public void A_refused_open_posts_the_original_s_message(WorldMapOpenRefusal refusal, bool teleport, int number) =>
        Assert.AreEqual(number, AreaWorldMapMessages.Of(refusal, teleport));

    [TestMethod]
    public void The_project_s_own_refusals_post_nothing_but_the_missing_map_of_another_place()
    {
        foreach (var teleport in new[] { false, true })
            foreach (var refusal in new[] { WorldMapOpenRefusal.None, WorldMapOpenRefusal.Loading, WorldMapOpenRefusal.TransferPending, WorldMapOpenRefusal.HeroMoving })
                Assert.IsNull(AreaWorldMapMessages.Of(refusal, teleport), $"{refusal} {teleport}");
        Assert.AreEqual(605, AreaWorldMapMessages.Of(WorldMapOpenRefusal.NotOnStartMap, false));
        Assert.IsNull(AreaWorldMapMessages.Of(WorldMapOpenRefusal.NotAvailable, true), "a scripted open without a world map is silent");
        Assert.IsNull(AreaWorldMapMessages.Of(WorldMapOpenRefusal.NotOnStartMap, true));
    }

    [TestMethod]
    public void A_waypoint_without_a_route_is_601_and_every_other_refusal_of_the_map_view_is_silent()
    {
        foreach (var refusal in Enum.GetValues<AreaWorldMapRefusal>())
            Assert.AreEqual(refusal == AreaWorldMapRefusal.NoRoute ? 601 : null, AreaWorldMapMessages.Of(refusal), refusal.ToString());
    }

    [TestMethod]
    public void A_town_waypoint_is_610_without_a_path_and_611_when_the_town_is_full()
    {
        Assert.AreEqual(610, AreaWorldMapMessages.Of(AreaTownWaypointRefusal.Blocked));
        Assert.AreEqual(611, AreaWorldMapMessages.Of(AreaTownWaypointRefusal.TownCap));
        Assert.IsNull(AreaWorldMapMessages.Of(AreaTownWaypointRefusal.SharedCap), "the shared cap of 30 is silent");
        Assert.IsNull(AreaWorldMapMessages.Of(AreaTownWaypointRefusal.None));
    }

    [TestMethod]
    [DataRow(600)]
    [DataRow(601)]
    [DataRow(602)]
    [DataRow(605)]
    [DataRow(610)]
    [DataRow(611)]
    public void A_refusal_is_the_file_s_own_text_as_type_6_without_sound_and_not_stored(int number)
    {
        CollectionAssert.Contains(AreaWorldMapArtContent.TextNumbers.ToArray(), number, "the loader reads the text");
        var none = AreaWorldMapArtContent.Empty("none");
        Assert.IsNull(none.Refusal(number), "a file without the text: nothing is posted");
        var entry = (none with { Texts = new Dictionary<int, string> { [number] = "Synthetic refusal." } }).Refusal(number);
        Assert.AreEqual(AreaMessageEntry.Text(AreaMessageKind.Hover, "Synthetic refusal."), entry);
        Assert.IsFalse(entry!.Stored);
        var log = new AreaMessageLog();
        Assert.AreEqual(new AreaMessagePost(false, true, null), log.Post(entry, AreaMessageLog.QuietMilliseconds + 1));
        Assert.AreEqual(0, log.Count);
    }

    [TestMethod]
    public void No_number_makes_no_entry() => Assert.IsNull(AreaWorldMapArtContent.Empty("none").Refusal(null));

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): the installed file has each text. Prints lengths only.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_file_has_a_text_for_every_refusal()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        var content = AreaWorldMapArtContent.Load(Path.Combine(root, "modules", "Arcanum.dat"));
        foreach (var number in new[] { 600, 601, 602, 605, 610, 611 })
        {
            Assert.IsNotNull(content.Refusal(number), $"message {number}: {content.Detail}");
            Console.WriteLine($"{number} length={content.Refusal(number)!.Title.Length}");
        }
    }
}
