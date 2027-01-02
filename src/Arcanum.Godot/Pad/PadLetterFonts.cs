using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The fonts of the writings, each read when it is first drawn. A letter that a font lacks comes from that of the interface, and so do all of them when the file cannot be read.</summary>
internal sealed class PadLetterFonts(Font behind)
{
    private readonly Dictionary<PadLetter, (Font Font, double Grow)> _read = [];

    /// <summary>The font, and how much larger it is set than that of the interface.</summary>
    public (Font Font, double Grow) Of(PadLetter letter)
    {
        if (_read.TryGetValue(letter, out var known)) return known;
        var wanted = PadLetters.Fonts[letter];
        if (AreaHdTextFont.ReadFile(wanted.File.Folder, wanted.File.FileName, wanted.File.PackagedName) is not { } data)
        {
            GD.PushWarning($"The font {wanted.File.FileName} of a writing was not read; the one of the interface stands in.");
            return _read[letter] = (behind, 1);
        }
        var file = new FontFile { Data = data, Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light, SubpixelPositioning = TextServer.SubpixelPositioning.Auto, AllowSystemFallback = false };
        var server = TextServerManager.GetPrimaryInterface();
        var font = new FontVariation { BaseFont = file, Fallbacks = [behind] };
        var features = new Godot.Collections.Dictionary { [server.NameToTag("lnum")] = 1 };
        if (!wanted.Kerned) features[server.NameToTag("kern")] = 0;
        font.OpentypeFeatures = features;
        if (wanted.Weight is { } weight) font.VariationOpentype = new() { [server.NameToTag("wght")] = weight };
        return _read[letter] = (font, wanted.Grow);
    }
}
