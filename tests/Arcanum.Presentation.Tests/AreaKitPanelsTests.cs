using System.Globalization;
using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class AreaKitPanelsTests
{
    private static JsonElement Manifest()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "tools", "steamwoven_ui", "kit.json"))) folder = folder.Parent;
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder!.FullName, "tools", "steamwoven_ui", "kit.json")));
        return document.RootElement.Clone();
    }

    [TestMethod]
    public void The_four_pop_up_panels_are_the_manifest_s_parts_at_their_master_size()
    {
        // ARC-UI-3335.
        CollectionAssert.AreEquivalent(new[] { 292, 565, 822, 826 }, AreaKitPanels.Table.Keys.ToArray());
        var parts = Manifest().GetProperty("parts").EnumerateArray().ToDictionary(part => part.GetProperty("id").GetString()!);
        foreach (var (art, spec) in AreaKitPanels.Table)
        {
            Assert.AreEqual(art.ToString(CultureInfo.InvariantCulture), parts[spec.Part].GetProperty("source_arts")[0].GetString(), spec.Part);
            Assert.AreEqual((spec.MasterWidth, spec.MasterHeight), (parts[spec.Part].GetProperty("size")[0].GetInt32(), parts[spec.Part].GetProperty("size")[1].GetInt32()), spec.Part);
        }
    }

    [TestMethod]
    public void A_panel_is_the_set_s_part_at_the_table_s_size_else_none()
    {
        var half = SteamwovenKitSet.FromParts(SteamwovenStep.Half, "/kit/x1-2", [new("hardware.fate_base", 450, 426), new("hardware.sleep_base", 408, 272), new("hardware.mess_rot", 738, 192)]);
        Assert.AreEqual("hardware.fate_base", SteamwovenKitComposer.Panel(half, 292)!.Value.Id);
        Assert.IsNull(SteamwovenKitComposer.Panel(half, 565), "another size");
        Assert.IsNull(SteamwovenKitComposer.Panel(half, 822), "not in the set");
        Assert.IsNull(SteamwovenKitComposer.Panel(half, 7), "no window draws art 7");
    }

    [TestMethod]
    public void The_shadow_lies_outside_the_panel_and_falls_down_and_right()
    {
        Assert.AreEqual((13f / 3.6f, 16f / 3.6f, .7f), (AreaKitPanels.ShadowOffset, AreaKitPanels.ShadowSigma, AreaKitPanels.ShadowStrength));
        const float width = 250, height = 237;
        // Nothing on the panel, so none shows through the Fate window's openings (223..241, 4..17).
        foreach (var (x, y) in new[] { (0f, 0f), (232f, 10f), (249.9f, 236.9f) }) Assert.AreEqual(0f, AreaKitPanels.ShadowAt(width, height, x, y));
        // Half of the strength on the moved rectangle's edge, more towards the panel, and lighter on the upper left.
        Assert.AreEqual(.35f, AreaKitPanels.ShadowAt(width, height, width + 13f / 3.6f, height / 2), 1e-3f);
        Assert.IsTrue(AreaKitPanels.ShadowAt(width, height, width + .5f, height / 2) > .5f);
        Assert.IsTrue(AreaKitPanels.ShadowAt(width, height, -.5f, height / 2) < .15f);
        Assert.AreEqual(AreaKitPanels.ShadowAt(width, height, width + 3, height / 2), AreaKitPanels.ShadowAt(width, height, width / 2, height + 3), 1e-3f);
        // The node holds all of it: under a hundredth is left at its rim.
        Assert.AreEqual(17, AreaKitPanels.ShadowReach);
        Assert.IsTrue(AreaKitPanels.ShadowAt(width, height, width + AreaKitPanels.ShadowReach, height / 2) < .01f);
    }
}
