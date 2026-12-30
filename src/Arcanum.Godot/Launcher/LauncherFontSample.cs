using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>A short text of a place of the interface in the font that draws it now.</summary>
/// <param name="Ink">The colour its texts have in the game, <paramref name="Ground"/> what lies under them there.</param>
/// <param name="Scale">How much larger than the original's pixels, in a window 800 high.</param>
/// <param name="Face">Null while there are no letters: then nothing is shown.</param>
internal sealed record LauncherFontLook(string Text, (byte R, byte G, byte B) Ink, Color Ground, float Scale, AreaArtFontFace? Face);

/// <summary>The sample of a font beside its line, drawn as the game draws it, in one size for all fonts of the place. (ARC-UI-6532)</summary>
public partial class LauncherFontSample : Control
{
    private const int Edge = 8, Margin = 4;
    private const float Height = 130, Larger = 1.7f;
    private readonly ColorRect _ground = new() { ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore };
    private LauncherFontLook? _shown;
    private float _larger = 1;

    public LauncherFontSample()
    {
        (Name, Visible, ClipContents, MouseFilter, SizeFlagsHorizontal) = ("FontSample", false, true, MouseFilterEnum.Ignore, SizeFlags.ExpandFill);
        // The letters are blended in their own way, the ground is not: it stands behind them as a child.
        _ground.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_ground);
        AreaArtTextDraw.Prepare(this);
    }

    internal LauncherFontLook? Shown => Visible ? _shown : null;

    internal void Show(LauncherFontLook? font, LauncherLook look)
    {
        (_shown, Visible, _larger, CustomMinimumSize) = (font, font is { Face: not null }, look.Scale * Larger, new Vector2(0, look.Px(Height)));
        if (font is not null) _ground.Color = font.Ground;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_shown is not { Face: { } face } shown) return;
        var (width, (top, bottom)) = (face.Font.Measure(shown.Text).Width, Ink(face, shown.Text));
        if (width <= 0 || bottom <= top) return;
        var scale = Math.Min(shown.Scale * _larger, Math.Min((Size.Y - 2 * Margin) / (bottom - top), (Size.X - 2 * Edge) / width));
        AreaArtTextDraw.Text(this, face, shown.Text, (int)Math.Round((Size.X - width * scale) / 2), (int)Math.Round((Size.Y - (bottom + top) * scale) / 2), shown.Ink, scale: scale);
    }

    // The rows of the text's ink, in original pixels: the tails of a font file hang out of the original's frames, and the frames have empty rows.
    private static (float Top, float Bottom) Ink(AreaArtFontFace face, string text)
    {
        var (top, bottom) = (float.MaxValue, float.MinValue);
        foreach (var number in face.Font.Layout(text).Select(placed => placed.Glyph.Frame).Distinct())
        {
            if (face.PlaceBox(number, AreaArtTextBlend.Coverage) is { } box) { (top, bottom) = (Math.Min(top, box.Position.Y), Math.Max(bottom, box.End.Y)); continue; }
            if (AreaArtLetters.Beyond(number)) continue; // no frame of the font's to measure
            // A redrawn letter keeps to its frame, but its ink may be a pixel longer than the original's.
            var (frame, more) = (face.Frames[number], face.IsHd(number) ? 1 : 0);
            for (var row = 0; row < frame.Height; row++)
                for (var column = 0; column < frame.Width; column++)
                {
                    var at = (row * frame.Width + column) * 4;
                    if (frame.Rgba[at + 3] == 0 || frame.Rgba[at] <= 16) continue;
                    (top, bottom) = (Math.Min(top, row - more), Math.Max(bottom, row + 1 + more));
                    break;
                }
        }
        return (top, bottom);
    }
}
