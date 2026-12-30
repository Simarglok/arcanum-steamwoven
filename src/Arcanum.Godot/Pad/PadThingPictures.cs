using Arcanum.Data.Hd;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The textures the pad's canvas draws things with. A texture of the interface keeps one HD copy, made for the size it is drawn at, so one that is drawn at two sizes loses the copy of the first while that is still on the
/// screen. So the pad never draws a texture of the game's windows: a page names a thing by the window's texture, and the canvas draws its own, one for each thing, drawn size and place in a draw where it shows twice.
/// Bounded: past <see cref="Most"/> the ones not drawn longest go, never one of the last draw. All go with the game.
/// </summary>
internal sealed class PadThingPictures
{
    /// <summary>How many are kept while no more are on the screen: a full bag and the pages beside it.</summary>
    internal const int Most = 256;

    private sealed class Kept(HdInterfaceTexture texture) { public readonly HdInterfaceTexture Texture = texture; public long Drawn; }

    private readonly Dictionary<(HdSpriteQuery Thing, Vector2I Size, int Time), Kept> _kept = [];
    private readonly Dictionary<(HdSpriteQuery Thing, Vector2I Size), int> _times = [];
    private readonly List<(Texture2D Texture, Rect2 Place, Color Colour)> _shown = [];
    private ObjectMark? _game;
    private long _draw;

    /// <summary>What the last draw shows, in its order.</summary>
    internal IReadOnlyList<(Texture2D Texture, Rect2 Place, Color Colour)> Shown => _shown;
    internal int Count => _kept.Count;
    /// <summary>The bytes of the textures: the original's pixels and the HD copies.</summary>
    internal long Bytes => _kept.Values.Sum(kept => 4L * kept.Texture.GetWidth() * kept.Texture.GetHeight() + 4L * kept.Texture.AreaPixelSize.X * kept.Texture.AreaPixelSize.Y);

    /// <summary>In another game the pictures of the last one go; <paramref name="canvas"/>, which may still show them, is emptied first and draws again.</summary>
    public void InGame(ObjectMark? game, CanvasItem canvas)
    {
        if (ReferenceEquals(_game, game)) return;
        _game = game;
        if (_kept.Count == 0) return;
        RenderingServer.CanvasItemClear(canvas.GetCanvasItem());
        _kept.Clear(); _shown.Clear();
        canvas.QueueRedraw();
    }

    /// <summary>Before the first thing of a draw.</summary>
    public void Begin() { _draw++; _times.Clear(); _shown.Clear(); }

    /// <summary>Draws a thing. <paramref name="thing"/> is the window's texture and only says which one it is; one without a question for HD never changes and is drawn itself.</summary>
    public void Draw(CanvasItem canvas, Texture2D thing, Rect2 place, Color colour)
    {
        var own = thing is HdInterfaceTexture { FrameForBoard: { Hd: { } query } frame } ? Own(query, frame, place.Size) : thing;
        // The HD picture is made for the size that is claimed before the draw.
        ItemPictures.DrawnBy(canvas, own, place.Size.X / own.GetWidth());
        canvas.DrawTextureRect(own, place, false, colour);
        _shown.Add((own, place, colour));
    }

    /// <summary>After the last thing of a draw.</summary>
    public void End()
    {
        if (_kept.Count <= Most) return;
        foreach (var old in _kept.Where(pair => pair.Value.Drawn != _draw).OrderBy(pair => pair.Value.Drawn).Take(_kept.Count - Most).Select(pair => pair.Key).ToArray()) _kept.Remove(old);
    }

    private HdInterfaceTexture Own(HdSpriteQuery query, AreaInterfaceFrame frame, Vector2 size)
    {
        // A worker may end a copy between two draws of one texture, so the same thing twice in one draw is two textures.
        var drawn = (query, new Vector2I(Mathf.RoundToInt(size.X * 100), Mathf.RoundToInt(size.Y * 100)));
        var time = _times[drawn] = _times.GetValueOrDefault(drawn) + 1;
        if (!_kept.TryGetValue((drawn.query, drawn.Item2, time), out var kept)) _kept[(drawn.query, drawn.Item2, time)] = kept = new((HdInterfaceTexture)ItemPictures.Texture(frame));
        kept.Drawn = _draw;
        return kept.Texture;
    }
}
