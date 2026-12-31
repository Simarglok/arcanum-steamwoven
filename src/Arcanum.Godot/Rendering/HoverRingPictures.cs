using System.Diagnostics;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The textures of the hover rings of HD (<see cref="AreaHoverRingDrawn"/>). They are painted once, beside the game's thread, from the first picture of the world with HD on;
/// until they are ready the original's frames are drawn. (ARC-UI-6872)
/// </summary>
internal sealed class HoverRingPictures : IDisposable
{
    private Task<(byte[][] Pictures, long Milliseconds)>? _painting;
    private ImageTexture[]? _textures;

    /// <summary>HD is on: the pictures are painted, and become textures when they are ready.</summary>
    internal void Prepare()
    {
        if (_textures is not null) return;
        _painting ??= Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            var pictures = new byte[AreaHoverRingDrawn.Pictures][];
            for (var picture = 0; picture < pictures.Length; picture++) pictures[picture] = AreaHoverRingDrawn.Render(picture);
            return (pictures, watch.ElapsedMilliseconds);
        });
        if (!_painting.IsCompleted) return;
        var (painted, milliseconds) = _painting.GetAwaiter().GetResult();
        _textures = Array.ConvertAll(painted, pixels =>
        {
            using var image = Image.CreateFromData(AreaHoverRingDrawn.Width * AreaHoverRingDrawn.Scale, AreaHoverRingDrawn.Height * AreaHoverRingDrawn.Scale, false, Image.Format.L8, pixels);
            return ImageTexture.CreateFromImage(image);
        });
        _painting = null;
        GD.Print($"ARC-UI-6872 hover rings of HD: {_textures.Length} pictures painted in {milliseconds} ms");
    }

    /// <summary>What HD draws in the place of <paramref name="frame"/>, which <paramref name="ring"/> draws; null when that frame itself is drawn.</summary>
    internal (ImageTexture Texture, AreaDrawCommand Command)? For(AreaHoverRingFrame? frame, AreaDrawCommand ring) =>
        _textures is { } textures && frame?.Drawn is { } picture ? (textures[picture], AreaHoverRingDrawn.Command(ring, frame)) : null;

    /// <summary>The number of the picture a texture shows; -1 for another texture.</summary>
    internal int PictureOf(ImageTexture? texture) => Array.IndexOf(_textures ?? [], texture);

    public void Dispose()
    {
        foreach (var texture in _textures ?? []) texture.Dispose();
        _textures = null; _painting = null;
    }
}
