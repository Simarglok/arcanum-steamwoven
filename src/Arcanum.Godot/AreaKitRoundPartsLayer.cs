using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3101: the round parts a view draws as separate arts while the kit's background shows (<see cref="AreaKitRoundParts"/>): a child layer of the view that draws each part through the shader of the rules, the art cut to the circle of its ring and
/// under it the generated soft shadow (a socket dome has none, ARC-UI-3347). A view collects what it would have drawn with <c>DrawTextureRect</c> into a list in its own <c>_Draw</c> and gives it to <see cref="Show"/> at its end; <see cref="Clear"/> hides the layer where the kit does not show
/// (the view then draws its parts as before). The shadows lie under every part of the layer (a part never takes the shadow of its neighbour). The shader works in the art's own units, so the cut is one device pixel wide at any scale and for the Legacy
/// frame as for a pack frame; a texture whose size is not the table's art size is drawn as it is. ARC-UI-3320: a part may be a kit face (<see cref="KitItem"/>: the master's own size and straight alpha, already cut to the same circle); it is stretched to the art's rectangle and goes through the same cut and shadow.
/// </summary>
internal sealed partial class AreaKitRoundPartsLayer : Control
{
    /// <summary>One part to draw: its art number, its texture and its rectangle in the view's coordinates. <paramref name="Kit"/> (ARC-UI-3320): the texture is a kit face (straight alpha, linear sampling, the master's own size), not the art's frame. <paramref name="Cut"/> and
    /// <paramref name="Region"/> (ARC-UI-5500): a round part painted into a larger picture (<see cref="AreaSheetPlainDomes"/>): the circle in that picture's units and the piece of it drawn into the rectangle; null for an art of its own.
    /// <paramref name="Over"/> (ARC-UI-5666): the kit's layers laid over the texture in the same rectangle, bottom first (the symbol and the overlay of the look), under the one cut and over the one shadow of the part.</summary>
    internal readonly record struct Item(int Art, Texture2D Texture, Rect2 Rect, bool Kit = false, Vector2 Shift = default, AreaKitRoundParts.Part? Cut = null, Rect2? Region = null, IReadOnlyList<Texture2D>? Over = null);

    private static Shader? _shader;
    private readonly Control _shadowHost = new() { Name = "Shadows", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _partHost = new() { Name = "Parts", MouseFilter = MouseFilterEnum.Ignore };
    internal readonly List<PartNode> _shadows = [];
    internal readonly List<PartNode> _parts = [];
    internal IReadOnlyList<int> _shown = [];
    internal IReadOnlyList<Item> _items = [];

    internal AreaKitRoundPartsLayer()
    {
        Name = "KitRoundParts";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_shadowHost); AddChild(_partHost);
    }

    /// <summary>True when the art has a round part (the view draws it through the layer while the kit shows) and <paramref name="texture"/> has the table's size.</summary>
    internal static bool Applies(int art, Texture2D? texture) =>
        texture is not null && AreaKitRoundParts.Of(art) is { } part && texture.GetWidth() == part.Width && texture.GetHeight() == part.Height;

    /// <summary>
    /// ARC-UI-3320: the item of a kit face of <paramref name="art"/> at the art's place (<paramref name="place"/>, in the view's units): the rectangle is the table's art size, whatever the master's size (the shader works in the art's units and the
    /// face, already cut to the circle at its own size, is stretched to it), or null when the art is no round part.
    /// </summary>
    internal static Item? KitItem(int art, Texture2D face, (int X, int Y) place) => KitItem(art, face, (place.X, place.Y), 1f);

    /// <summary>
    /// ARC-UI-3347: as <see cref="KitItem(int, Texture2D, ValueTuple{int, int})"/> for a view that draws in screen pixels: the art's rectangle at <paramref name="place"/> (units) times <paramref name="scale"/>. A socket dome's rectangle moves to the
    /// socket's centre first (<see cref="AreaKitRoundParts.SocketShift"/>).
    /// </summary>
    internal static Item? KitItem(int art, Texture2D face, (float X, float Y) place, float scale)
    {
        if (AreaKitRoundParts.Of(art) is not { } part) return null;
        var (dx, dy) = AreaKitRoundParts.SocketShift(art, place.X, place.Y);
        return new Item(art, face, new Rect2((place.X + dx) * scale, (place.Y + dy) * scale, part.Width * scale, part.Height * scale), true, new Vector2(dx, dy));
    }

    /// <summary>ARC-UI-5666: the item of a button whose kit face is layers (<see cref="AreaKitRingFaces.Layers"/>, bottom first) at the art's place, as <see cref="KitItem(int, Texture2D, ValueTuple{float, float}, float)"/>.</summary>
    internal static Item? KitItem(int art, IReadOnlyList<Texture2D> layers, (int X, int Y) place) =>
        KitItem(art, layers[0], place) is { } item ? item with { Over = [.. layers.Skip(1)] } : null;

    /// <summary>Hides every part: the view draws its arts as before.</summary>
    internal void Clear()
    {
        if (_shown.Count == 0) return;
        _shown = [];
        _items = [];
        _shadowHost.Visible = _partHost.Visible = false;
    }

    /// <summary>Shows exactly <paramref name="items"/> (each one a part <see cref="Applies"/> to).</summary>
    internal void Show(IReadOnlyList<Item> items)
    {
        if (items.Count == 0) { Clear(); return; }
        _shadowHost.Visible = _partHost.Visible = true;
        while (_parts.Count < items.Count)
        {
            var shadow = new PartNode(true); var part = new PartNode(false);
            _shadows.Add(shadow); _parts.Add(part);
            _shadowHost.AddChild(shadow); _partHost.AddChild(part);
        }
        for (var i = 0; i < _parts.Count; i++)
        {
            if (i >= items.Count) { _shadows[i].Visible = _parts[i].Visible = false; continue; }
            var (art, texture, rect, kit, shift, cut, region, over) = items[i];
            var part = cut ?? AreaKitRoundParts.Of(art)!.Value;
            _parts[i].Place(part, texture, rect, kit, region, over);
            _parts[i].SocketShift = shift;
            _shadows[i].Place(part, null, rect, false);
            _shadows[i].Visible = !AreaKitRoundParts.IsSocketDome(art) && !part.Shadowless;
        }
        _shown = [.. items.Select(item => item.Art)];
        _items = [.. items];
    }

    private static Shader Shared => _shader ??= new Shader { Code = AreaKitRoundParts.Shader };

    /// <summary>A part (the texture cut to the circle) or its shadow (the rectangle grown by the shadow's reach), one shader material each.</summary>
    internal sealed partial class PartNode : Control
    {
        private readonly bool _shadow;
        internal readonly ShaderMaterial _material = new() { Shader = Shared };
        private Texture2D? _texture;
        private Rect2 _drawn;
        private Rect2? _region;
        private IReadOnlyList<Texture2D> _over = [];

        /// <summary>The socket's shift of the part this node draws, in units (zero for a part that stands in no socket).</summary>
        internal Vector2 SocketShift;

        internal PartNode(bool shadow)
        {
            _shadow = shadow;
            MouseFilter = MouseFilterEnum.Ignore;
            Material = _material;
        }

        /// <summary>The rectangle the node draws, in the layer's coordinates.</summary>
        internal Rect2 Drawn => new(Position + _drawn.Position, _drawn.Size);

        internal void Place(AreaKitRoundParts.Part part, Texture2D? texture, Rect2 rect, bool kit, Rect2? region = null, IReadOnlyList<Texture2D>? over = null)
        {
            Visible = true;
            _texture = texture;
            _region = region;
            _over = over ?? [];
            // A kit face is a straight-alpha PNG at the master's size (about 3.5 texels to the unit): sampled linearly and premultiplied in the shader; an art's frame is premultiplied already (the view's own filter; a region of a page stands between device pixels, so it is sampled linearly too).
            TextureFilter = kit || region is not null ? TextureFilterEnum.Linear : TextureFilterEnum.ParentNode;
            _material.SetShaderParameter("straight", kit ? 1f : 0f);
            var ratio = new Vector2(rect.Size.X / part.Width, rect.Size.Y / part.Height);
            // An uncut part (art 808) keeps its whole face: the cut circle reaches past the art, while its shadow keeps the real circle.
            _material.SetShaderParameter("disc", new Vector3(part.Cx, part.Cy, part.Uncut && !_shadow ? 1e4f : part.CutRadius));
            if (_shadow)
            {
                var reach = part.ShadowReach;
                Cover(new Rect2(rect.Position - new Vector2(reach, reach) * ratio, rect.Size + new Vector2(reach, reach) * ratio * 2));
                _material.SetShaderParameter("mode", 1f);
                _material.SetShaderParameter("unit_size", new Vector2(part.Width + 2 * reach, part.Height + 2 * reach));
                _material.SetShaderParameter("origin", new Vector2(reach, reach));
                _material.SetShaderParameter("shadow", new Vector2(part.ShadowOffset, part.ShadowOffset));
                _material.SetShaderParameter("shadow_shape", new Vector2(part.ShadowSigma, AreaKitRoundParts.ShadowStrength));
            }
            else
            {
                Cover(rect);
                _material.SetShaderParameter("mode", 0f);
                _material.SetShaderParameter("unit_size", new Vector2(part.Width, part.Height));
                _material.SetShaderParameter("origin", Vector2.Zero);
            }
            QueueRedraw();
        }

        // ARC-UI-3347: the engine rounds a canvas item's origin to whole units (the project snaps 2D transforms, and a Control its position), so a node stands on the whole unit at or before its rectangle and draws it at the rest: a socket dome stands between units.
        private void Cover(Rect2 rect)
        {
            Position = rect.Position.Floor();
            _drawn = new Rect2(rect.Position - Position, rect.Size);
            Size = _drawn.End;
        }

        public override void _Draw()
        {
            if (_shadow) DrawRect(_drawn, Colors.White);
            else if (_texture is not null && _region is { } region)
            {
                // The shader reads the texture's own coordinates, so the circle is in the whole picture's units.
                DrawTextureRectRegion(_texture, _drawn, region);
            }
            else if (_texture is not null)
            {
                DrawTextureRect(_texture, _drawn, false);
                foreach (var layer in _over) DrawTextureRect(layer, _drawn, false);
                if (AreaSourceProbe.On) { AreaSourceProbe.Texture(this, _drawn, _texture); AreaSourceProbe.Socket(this, SocketShift); }
            }
        }
    }
}
