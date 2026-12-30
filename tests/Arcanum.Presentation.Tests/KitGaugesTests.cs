using System.Globalization;
using System.Text.Json;
using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class KitGaugesTests
{
    private static SteamwovenKitSet Half(params int[] without) => SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2",
        KitGauges.Parts.Where(pair => !without.Contains(pair.Key)).Select(pair => new SteamwovenKitPart(pair.Value.Part, pair.Value.MasterWidth / 2, pair.Value.MasterHeight / 2)));

    [TestMethod]
    public void Every_gauge_is_a_part_of_the_manifest_made_from_its_art_at_the_table_s_size()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Arcanum.Steamwoven.sln"))) folder = folder.Parent;
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder!.FullName, "tools", "steamwoven_ui", "kit.json")));
        var parts = manifest.RootElement.GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        // The watch is a part of its own beside its art's: all frames in one picture, whole cells at every step.
        var watch = KitGauges.Parts[KitGauges.WatchArt];
        Assert.AreEqual(KitGauges.WatchFrames, parts[watch.Part].GetProperty("frames").GetInt32());
        Assert.AreEqual((0, 0), (watch.MasterWidth / KitGauges.WatchColumns % 6, watch.MasterHeight / (KitGauges.WatchFrames / KitGauges.WatchColumns) % 6));
        foreach (var (art, spec) in KitGauges.Parts.Where(pair => pair.Key != KitGauges.WatchArt))
        {
            Assert.AreEqual(art.ToString(CultureInfo.InvariantCulture), parts[spec.Part].GetProperty("source_arts")[0].GetString(), spec.Part);
            Assert.AreEqual((spec.MasterWidth, spec.MasterHeight), (parts[spec.Part].GetProperty("size")[0].GetInt32(), parts[spec.Part].GetProperty("size")[1].GetInt32()), spec.Part);
        }
    }

    [TestMethod]
    public void A_set_gives_each_gauge_its_part()
    {
        foreach (var (art, spec) in KitGauges.Parts) Assert.AreEqual(spec.Part, KitGauges.Of(Half(), art)?.Id);
        Assert.IsNull(KitGauges.Of(Half(), 1));
    }

    [TestMethod]
    public void The_pieces_of_one_picture_come_from_the_kit_together_or_not_at_all()
    {
        foreach (var group in KitGauges.Groups)
            foreach (var lacking in group)
            {
                foreach (var art in group) Assert.IsNull(KitGauges.Of(Half(lacking), art), $"art {art} without {lacking}");
                foreach (var other in KitGauges.Parts.Keys.Except(group)) Assert.IsNotNull(KitGauges.Of(Half(lacking), other), $"art {other} without {lacking}");
            }
    }

    [TestMethod]
    public void A_part_of_another_size_is_not_the_gauge_s() =>
        Assert.IsNull(KitGauges.Of(SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("gauge.timepnts", 9, 50)]), AreaClockLayout.NeedleArt));
}
