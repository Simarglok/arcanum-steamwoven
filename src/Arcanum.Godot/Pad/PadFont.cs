using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The font of the pad's interface and of the launcher: Alegreya, which every package carries, with Latin and Cyrillic.</summary>
/// <param name="Tall">The top of a tall letter over the base line, as a part of the em.</param>
/// <param name="Letters">From there down to the bottom of a hanging letter, as a part of the em.</param>
/// <param name="Capital">The height of a capital, as a part of the em.</param>
/// <param name="Own">The font of the project was read; otherwise the engine's own stands in.</param>
internal sealed record PadFont(Font Plain, Font Firm, Font Heavy, double Tall, double Letters, double Capital, bool Own)
{
    private const int Weight = 500, FirmWeight = 600, HeavyWeight = 750, Probe = 200;

    /// <summary>Metamorphous, which stands for the letters of the original's sheet; null when it was not read.</summary>
    internal static Font? OfTheSheet() => AreaHdTextFont.ReadFile("metamorphous", "Metamorphous-Regular.ttf", "metamorphous-regular.bin") is not { } data ? null
        : new FontFile { Data = data, Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light, SubpixelPositioning = TextServer.SubpixelPositioning.Auto, AllowSystemFallback = false };

    /// <param name="behind">The font that draws a letter this one has not, as in the name of a folder; null: such a letter is not drawn.</param>
    internal static PadFont Read(Font? behind = null)
    {
        if (AreaHdTextFont.ReadFile() is not { } data || AreaHdFontRaster.Open(data, Weight) is not { } raster)
        {
            GD.PushWarning("The font of the gamepad interface was not read; the engine's own is used.");
            return new(ThemeDB.FallbackFont, ThemeDB.FallbackFont, ThemeDB.FallbackFont, .74, .95, .71, false);
        }
        var (high, hanging, capital) = (raster.Shape("d", Probe)!.Value, raster.Shape("p", Probe)!.Value, raster.Shape("H", Probe)!.Value);
        var tall = -raster.Offset(Probe, high.Index, high.Font).Y / (double)Probe;
        var (picture, offset) = raster.Picture(Probe, hanging.Index, hanging.Font);
        var letters = tall + (offset.Y + picture!.GetHeight()) / (double)Probe;
        var file = new FontFile { Data = data, Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light, SubpixelPositioning = TextServer.SubpixelPositioning.Auto, AllowSystemFallback = false };
        return new(Face(Weight), Face(FirmWeight), Face(HeavyWeight), tall, letters, -raster.Offset(Probe, capital.Index, capital.Font).Y / (double)Probe, true);

        Font Face(int weight)
        {
            var server = TextServerManager.GetPrimaryInterface();
            var face = new FontVariation
            {
                BaseFont = file, VariationOpentype = new() { [server.NameToTag("wght")] = weight },
                OpentypeFeatures = new() { [server.NameToTag("lnum")] = 1 },
            };
            if (behind is not null) face.Fallbacks = [behind];
            return face;
        }
    }
}
