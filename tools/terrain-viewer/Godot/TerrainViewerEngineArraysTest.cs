using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>The client's own list of pads begins as the engine's and follows the engine's connection signal: two pads come, one goes and comes back.</summary>
    private static void AssertConnectedPadsFollowTheSignal()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("connected pads self-test: " + why); }
        static void Tell(int pad, bool connected) => global::Godot.Input.Singleton.EmitSignal(global::Godot.Input.SignalName.JoyConnectionChanged, (long)pad, connected);
        var before = ConnectedPads.Ids;
        Require(before.SequenceEqual(global::Godot.Input.GetConnectedJoypads().Select(id => (int)id).Order()), "the engine's list at the start");
        // The two highest ids the engine gives, which no pad of this machine has.
        const int low = TerrainViewerApp.MachinePadIdCount - 2, high = TerrainViewerApp.MachinePadIdCount - 1;
        Require(!before.Contains(low) && !before.Contains(high), "a pad of the machine has a high id");
        using var window = new Window();
        var start = LauncherStartHold.Machine(window);
        Tell(high, true); Tell(low, true);
        Require(ConnectedPads.Ids.SequenceEqual([.. before, low, high]) && start.Pads().SequenceEqual(ConnectedPads.Ids), "two pads came");
        var walked = ConnectedPads.Ids;
        Tell(low, true);
        Require(ReferenceEquals(walked, ConnectedPads.Ids), "a pad told twice is one pad");
        Tell(low, false);
        Require(ConnectedPads.Ids.SequenceEqual([.. before, high]) && walked.Contains(low), "one of the two went");
        Tell(low, true);
        Require(ConnectedPads.Ids.SequenceEqual([.. before, low, high]), "it came back");
        Tell(low, false); Tell(high, false);
        Require(ConnectedPads.Ids.SequenceEqual(before), "both went");
    }

    /// <summary>The font reader's glyphs are the ones the engine's array holds: the same index, advance and font for every character of the project's font, and none for a character it lacks.</summary>
    private static void AssertFontGlyphsAreTheEngines()
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("font glyphs self-test: " + why); }
        Require(ThemeDB.FallbackFont.FindVariation(new()) == ThemeDB.FallbackFont.GetRids()[0], "the theme's font");
        var file = AreaHdFontPlaces.EbGaramond;
        var data = AreaHdTextFont.ReadFile(file.Folder, file.FileName, file.PackagedName);
        Require(data is not null, "the project's font is there");
        foreach (var weight in new int?[] { null, 500 })
        {
            var raster = AreaHdFontRaster.Open(data!, weight);
            Require(raster is not null, "the project's font opens");
            var (server, variation, font, features) = raster!.EngineForSelfTest;
            var fonts = variation.GetRids();
            Require(fonts.Count == 1 && fonts[0] == font, "the variation is the one font the reader names");
            var found = 0;
            foreach (var text in Enumerable.Range(32, 224).Select(code => ((char)code).ToString()).Append("\u4E2D").Append("ab"))
            {
                var shaped = server.CreateShapedText();
                server.ShapedTextAddString(shaped, text, fonts, 64, features, "en");
                server.ShapedTextShape(shaped);
                var glyphs = server.ShapedTextGetGlyphs(shaped);
                (int, double, Rid)? engine = glyphs.Count == 1 && (int)glyphs[0]["index"] is not 0 and var index && fonts.Contains((Rid)glyphs[0]["font_rid"])
                    ? (index, (double)glyphs[0]["advance"], (Rid)glyphs[0]["font_rid"]) : null;
                server.FreeRid(shaped);
                var own = raster.Shape(text, 64);
                Require(own == engine, $"U+{(int)text[0]:X4} of {text.Length} at weight {weight}: own {own}, the engine {engine}");
                if (own is not null) found++;
            }
            Require(found > 180 && raster.Shape("\u4E2D", 64) is null && raster.Shape("ab", 64) is null, $"{found} characters found");
        }
    }
}
