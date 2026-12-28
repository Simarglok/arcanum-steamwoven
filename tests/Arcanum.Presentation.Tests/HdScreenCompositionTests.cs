using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.Session.Settings;
using Arcanum.Presentation.Steamwoven;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class HdScreenCompositionTests
{
    [TestMethod]
    [DataRow(2560, 1440, 1920, 1440)]
    [DataRow(1920, 1080, 1440, 1080)]
    [DataRow(3840, 2160, 2880, 2160)]
    [DataRow(3440, 1440, 1920, 1440)]
    [DataRow(1280, 800, 1066, 800)]
    [DataRow(2560, 1600, 2134, 1600)]
    [DataRow(1280, 1024, 1280, 960)]
    public void The_game_takes_the_centred_4_3_part_of_the_window(int width, int height, int expectedWidth, int expectedHeight)
    {
        var composition = HdScreenComposition.Of(width, height)!;
        Assert.AreEqual((expectedWidth, expectedHeight), (composition.Width, composition.Height));
        Assert.AreEqual(expectedHeight == height ? height / 600.0 : width / 800.0, composition.Scale, .002);
    }

    [TestMethod]
    [DataRow(1024, 768)]
    [DataRow(1600, 1200)]
    [DataRow(1366, 1024)]
    [DataRow(0, 768)]
    public void A_4_3_window_has_no_composition(int width, int height) => Assert.IsNull(HdScreenComposition.Of(width, height));

    [TestMethod]
    public void No_window_size_has_its_picture_scaled_by_the_engine()
    {
        for (var height = 480; height <= 2400; height++)
            foreach (var width in new[] { height * 16 / 9, height * 16 / 10, height * 21 / 9, height * 5 / 4, height * 10 / 16, 1087 })
            {
                if (HdScreenComposition.Of(width, height) is not { } composition) continue;
                if (composition.Height == height) Assert.AreEqual(composition.Width, (int)MathF.Floor((float)height * ((float)composition.Width / height)), $"{width}x{height}");
                else Assert.AreEqual(composition.Height, (int)MathF.Floor((float)width / ((float)width / composition.Height)), $"{width}x{height}");
                Assert.AreEqual(4 / 3.0, composition.Width / (double)composition.Height, 5.0 / composition.Height, $"{width}x{height}");
            }
    }

    [TestMethod]
    public void The_automatic_zoom_shows_the_originals_play_view_and_a_chosen_step_stays_whole()
    {
        foreach (var (width, height) in new[] { (2560, 1440), (1920, 1080), (3840, 2160), (1280, 800) })
        {
            var composition = HdScreenComposition.Of(width, height)!;
            var zoom = SteamwovenWorldZoom.Default(composition.Scale) * composition.ZoomScale(SteamwovenWorldZoom.Automatic);
            Assert.AreEqual(800, composition.Width / zoom, .51);
            Assert.AreEqual(400, composition.PlayHeight / zoom, 1e-9);
            for (var step = 1; step <= SteamwovenWorldZoom.MaxStep; step++) Assert.AreEqual(1, composition.ZoomScale(step));
            Assert.AreEqual(59 * composition.Scale, composition.ViewShift, 1e-9);
        }
    }

    [TestMethod]
    public void A_pointer_on_the_black_rests_on_the_border()
    {
        Assert.AreEqual((0.0, 700.0), HdScreenComposition.Held(-320, 700, 1920, 1440));
        Assert.AreEqual((1919.0, 0.0), HdScreenComposition.Held(2100, 0, 1920, 1440));
        Assert.AreEqual((640.5, 700.0), HdScreenComposition.Held(640.5, 700, 1920, 1440));
    }

    [TestMethod]
    public void The_setting_is_full_unless_it_says_original()
    {
        static AreaGameSettings Read(string text) => ViewerSettingsConfig.ReadGame(ArcanumConfig.Parse(text));
        Assert.AreEqual(HdScreen.Full, AreaGameSettings.Defaults.HdScreen);
        Assert.AreEqual(HdScreen.Original, Read("hd screen=original\n").HdScreen);
        foreach (var text in new[] { "", "hd screen=full\n", "hd screen=4:3\n", "hd screen=1\n", "hd screen=\n" }) Assert.AreEqual(HdScreen.Full, Read(text).HdScreen, text);
        Assert.AreEqual("original", ViewerSettingsConfig.GameChanges(AreaGameSettings.Defaults with { HdScreen = HdScreen.Original }).Single(change => change.Name == ViewerSettingsConfig.HdScreenLine).Value);
    }
}
