using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The pictures and the fonts of the window of schematics, made from its art; the pictures serve the gamepad's page too.</summary>
internal static class AreaSchematicLook
{
    private static readonly int[] Fonts = [AreaSchematicWindowLayout.NameFontArt, AreaSchematicWindowLayout.DescriptionFontArt, AreaSchematicWindowLayout.GlyphFontArt, AreaSchematicWindowLayout.SlotGlyphFontArt];

    public static (Dictionary<int, Texture2D[]> Frames, AreaSchematicWindowFonts Fonts) Of(AreaSchematicArtContent content)
    {
        var art = content.Art;
        var frames = AreaSchematicWindowLayout.ArtNumbers.Concat(art.Keys).Distinct()
            .Where(number => art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready && load.Frames.Count > 0 && !Fonts.Contains(number))
            .ToDictionary(number => number, number => art[number].Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray());
        AreaArtFontFace[] faces = [.. Fonts.Select(number => new AreaArtFontFace(art[number].Frames))];
        return (frames, new(faces[0], faces[1], faces[2], faces[3]));
    }
}
