using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3038, ARC-UI-3039, ARC-UI-3041: the kit's parts of a two-strip screen (<see cref="SteamwovenKitScreen"/>: the top strip, the body background and the bottom strip) on the screen's plate, loaded and drawn by the view that owns the
/// layer. One layer per view: it holds the composed draws, the sampled copies of the parts and the set whose body part it keeps resident (the body only while the screen shows it, SWI-RUN-5). A part the set lacks, holds at another
/// size or does not load gives no kit screen (the view then draws its own arts whole, SWI-RUN-3).
/// </summary>
internal sealed class AreaKitTwoStripLayer(SteamwovenKitScreen screen, string owner)
{
    internal List<(Texture2D Texture, SteamwovenKitDraw Draw)>? _parts;
    private SteamwovenKitSet? _held;
    private AreaKitBackdrop? _backdrop;
    private string? _missing; // ARC-UI-4215: why the last composition gave no kit screen
    internal readonly Dictionary<(Texture2D Texture, bool Exact, bool Premultiplied), CanvasTexture> _sampled = [];

    /// <summary>True while the kit's parts are the screen's backdrop.</summary>
    internal bool Active => _parts is not null;

    /// <summary>ARC-UI-3041: the overlays of the body window's content (the opening shop's barter window: the merchant's doll view and the hero's doll cover) that the set holds and that loaded, for the window frame drawn over the body; null while the
    /// kit is not the screen's backdrop or the body window has no overlays (a screen with a body part of its own).</summary>
    internal AreaKitBackdrop? Backdrop => _parts is not null ? _backdrop : null;

    /// <summary>ARC-UI-3182: the sheets, faces and fixtures of the body's window that the set holds and that loaded (<see cref="AreaKitWindowParts"/>), for the view to publish to the window frame over the body; null while the kit is not the screen's backdrop.</summary>
    internal AreaKitWindowParts? WindowParts => _parts is not null ? _windowParts : null;
    private AreaKitWindowParts? _windowParts;

    /// <summary>ARC-UI-3296: the lens ring of the body's window while the kit is the screen's backdrop and the set holds it, else null.</summary>
    internal Texture2D? LensRing { get; private set; }

    /// <summary>The centre of the lens on the drawn body piece, in canvas coordinates, with <see cref="LensRing"/>.</summary>
    internal Vector2? LensCentre { get; private set; }

    /// <summary>The screen is closed or draws its own art: the body part is no longer held. <paramref name="loaded"/> is the set a failed composition had already loaded parts of (a part that did not load after the body did leaves the body
    /// unowned unless it is released here).</summary>
    internal void Release(SteamwovenKitSet? loaded = null)
    {
        _parts = null; _backdrop = null; _windowParts = null; LensRing = null; LensCentre = null;
        _sampled.Clear();
        if ((loaded ?? _held) is { } held) SteamwovenKitStore.Retain(owner, held, []);
        _held = null;
    }

    /// <summary>
    /// The kit's parts (the three of the plate and the hardware layers over its strips, ARC-UI-3260) in their rectangles, loaded: <paramref name="zoned"/> is true while the view is placed by the column plan (<c>AreaGameBarPanel.ColumnMenuPlan(<paramref name="viewport"/>)</c>); false when the layout is off, the set
    /// does not read, or any part is missing, the wrong size or does not load. The body part stays resident while the screen shows it. Returns whether the kit is the screen's backdrop. <paramref name="bodyWindow"/> (ARC-UI-3041) picks the variant
    /// of a window-bodied screen's body (the barter window of a follower merchant); the body's pieces and the window content's overlays stay resident with it.
    /// </summary>
    internal bool Compose(bool zoned, Vector2 viewport, SteamwovenKitWindow? bodyWindow = null)
    {
        _missing = null;
        if (!zoned || AreaGameBarPanel.ColumnMenuPlan(viewport) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set) { _missing = "no layout or no kit set"; Release(); return false; }
        var result = SteamwovenKitComposer.Screen(plan, set, screen, null, bodyWindow);
        if (result.Value is not { } composed) { _missing = UiSourceReport.Reasons(set, result.Missing); Release(); return false; }
        // The background has bare sockets: without one of the parts that stand on it the screen keeps its own arts whole.
        if (SteamwovenMenuParts.Missing(set, screen) is { } bare) { _missing = $"{bare}: {SteamwovenKitStore.SkipReason(bare, set.Step) ?? "not in the set"}"; Release(); return false; }
        foreach (var part in SteamwovenMenuParts.Required(screen))
            if (SteamwovenKitStore.Texture(set, part.Part) is null) { _missing = $"{part.Part}: {SteamwovenKitStore.SkipReason(part.Part, set.Step) ?? "did not load"}"; Release(set); return false; }
        var loaded = new List<(Texture2D, SteamwovenKitDraw)>(composed.AllDraws.Count);
        foreach (var draw in composed.AllDraws)
        {
            if (SteamwovenKitStore.Texture(set, draw.PartId) is not { } texture) { _missing = $"{draw.PartId}: {SteamwovenKitStore.SkipReason(draw.PartId, set.Step) ?? "did not load"}"; Release(set); return false; }
            loaded.Add((texture, draw));
        }
        // ARC-UI-3041: a window body's content draws overlays over it (the doll view, the doll cover); one the set lacks or that does not load is left out and the frame keeps its own art for it.
        var held = composed.BodyPieces.Select(piece => piece.PartId).Concat(SteamwovenMenuParts.Required(screen).Select(part => part.Part)).ToList();
        AreaKitBackdrop? backdrop = null;
        if (SteamwovenKitTable.Screens[screen].BodyWindow is { } window && SteamwovenKitTable.OverlaysOf(bodyWindow ?? window) is { Count: > 0 } overlays)
        {
            var loadedOverlays = new Dictionary<string, AreaKitOverlay>();
            foreach (var overlay in overlays)
                if (SteamwovenKitComposer.Overlay(set, overlay) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { loadedOverlays[overlay.Part] = new(texture, overlay.UnitWidth, overlay.UnitHeight); held.Add(part.Id); }
            backdrop = new(loadedOverlays.GetValueOrDefault(SteamwovenKitTable.BarterDoll.Part), loadedOverlays.GetValueOrDefault(SteamwovenKitTable.HeroDollCover.Part));
        }
        // ARC-UI-3182: the body window's sheets, faces and fixtures stay resident with the body (the bar panel is hidden here and loads none).
        AreaKitWindowParts? windowParts = null;
        if (SteamwovenKitTable.Screens[screen].BodyWindow is { } partsWindow) windowParts = AreaKitWindowParts.Load(set, bodyWindow ?? partsWindow, held);
        // ARC-UI-3296: a body that is a composed window surface with a lens (the creation editor's sheet) carries no ring: the window over it takes the kit's ring part.
        // The ring stands on the lens of the body piece as drawn (whole device pixels), which at a fractional scale is not where the window over it stands.
        Texture2D? ring = null;
        Vector2? centre = null;
        if (AreaKitLens.CornerOf(SteamwovenKitTable.Screens[screen].BodyWindow is { } own ? bodyWindow ?? own : null) is { } corner &&
            SteamwovenKitComposer.LensRing(set, AreaKitLens.RingPart) is { } ringPart && SteamwovenKitStore.Texture(set, ringPart.Id) is { } ringTexture)
        {
            ring = ringTexture;
            held.Add(ringPart.Id);
            var body = composed.BodyPieces[0].Rect;
            var half = AreaLensPlace.Side / 2f;
            centre = new Vector2(body.X + (corner.X + half) * body.Width / (float)AreaShopArtLayout.Window.Width, body.Y + (corner.Y + half) * body.Height / (float)AreaShopArtLayout.Window.Height);
        }
        SteamwovenKitStore.Retain(owner, set, held);
        _held = set; _backdrop = backdrop; _windowParts = windowParts; LensRing = ring; LensCentre = centre;
        // The sampled copies follow the textures drawn now (a rebaked set or another step gives new ones).
        foreach (var stale in _sampled.Keys.Where(key => loaded.All(item => !ReferenceEquals(item.Item1, key.Texture))).ToList()) _sampled.Remove(stale);
        _parts = loaded;
        return true;
    }

    /// <summary>ARC-UI-4287: true while a look capture shows the buttons where the layout alone put them (the picture of before the seat).</summary>
    internal static bool UnseatedForSelfTest;

    /// <summary>ARC-UI-4287: the round part <paramref name="item"/> of the view (its corner at <paramref name="position"/>, <paramref name="scale"/> px a unit) moved into its socket as the kit's parts draw it (<see cref="SteamwovenKitSeat"/>), with its shadow;
    /// as it is where the kit is not the backdrop or draws no socket there.</summary>
    internal AreaKitRoundPartsLayer.Item Seat(AreaKitRoundPartsLayer.Item item, Vector2 position, Vector2 scale)
    {
        if (UnseatedForSelfTest || _parts is not { } parts || AreaKitRoundParts.Of(item.Art) is not { } part) return item;
        var centre = item.Rect.Position + new Vector2(part.Cx, part.Cy);
        // The socket is looked up by the button's place of the layout; a socket dome's own shift is part of it.
        if (SteamwovenKitSeat.Centre([.. parts.Select(entry => entry.Draw)], centre.X, centre.Y) is not { } socket) return item;
        var move = (new Vector2((float)socket.X, (float)socket.Y) - position) / scale - centre;
        return item with { Rect = new Rect2(item.Rect.Position + move, item.Rect.Size), Shift = item.Shift + move };
    }

    /// <summary>
    /// The items of <paramref name="wanted"/> for the face layer of the view (its corner at <paramref name="position"/>, <paramref name="scale"/> px a unit), standing for <paramref name="art"/>: each part stands where the body as drawn has its place, not on
    /// whole pixels, so a ring, its dome and the painted socket keep one middle. Empty while the kit is not the screen's backdrop: the view then draws the art. With the kit every part is loaded (<see cref="Compose"/>).
    /// </summary>
    internal IReadOnlyList<AreaKitFaceLayer.Item> OnBody(int art, IReadOnlyList<SteamwovenMenuPart> wanted, Vector2 position, Vector2 scale)
    {
        if (_parts is not { } parts || _held is not { } set) return [];
        var draws = parts.Select(entry => entry.Draw).ToList();
        var items = new List<AreaKitFaceLayer.Item>(wanted.Count);
        foreach (var part in wanted)
        {
            if (SteamwovenKitStore.Texture(set, part.Part) is not { } texture || SteamwovenKitSeat.OnBody(draws, part) is not { } place) return [];
            items.Add(new(art, texture, new Rect2(((float)place.X - position.X) / scale.X, ((float)place.Y - position.Y) / scale.Y, (float)place.Width / scale.X, (float)place.Height / scale.Y)));
        }
        return items;
    }

    /// <summary>Draws the parts (the strips, the body, then the hardware layers), each into its device rectangle: the view is placed at the plate's corner and scale, so the rectangle is taken back into the view's own units; a part is sampled nearest only where its draw is exact (the
    /// baked pixels are the device pixels, SWI-LAY-5), else linear.</summary>
    internal void Draw(CanvasItem canvas, Vector2 position, Vector2 scale)
    {
        if (AreaSourceProbe.On) AreaSourceProbe.Screen(canvas, $"{screen} screen", Active, _missing);
        if (_parts is not { } parts) return;
        var premultiplied = AreaKitFixtures.BlendsPremultiplied(canvas);
        foreach (var (texture, draw) in parts)
        {
            // The hardware has soft edges in straight alpha; on a canvas that blends premultiplied they would add up to a bright broken line. The boards and the bodies are opaque and stay as they are (ARC-UI-5998).
            var soft = premultiplied && draw.PartId.StartsWith("hardware.", StringComparison.Ordinal);
            // One sampled copy per texture and filter: a part laid several times (the rivet, the ring) may be exact at one place and scaled at another.
            if (!_sampled.TryGetValue((texture, draw.Exact, soft), out var sampled))
            {
                sampled = new CanvasTexture { DiffuseTexture = soft ? AreaKitFixtures.PremultipliedCopy(texture) ?? texture : texture, TextureFilter = draw.Exact ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear };
                _sampled[(texture, draw.Exact, soft)] = sampled;
            }
            // A rivet stands between device pixels, on the original's place.
            var at = draw.Place ?? new(draw.Rect.X, draw.Rect.Y, draw.Rect.Width, draw.Rect.Height);
            var rect = new Rect2((float)(at.X - position.X) / scale.X, (float)(at.Y - position.Y) / scale.Y, (float)at.Width / scale.X, (float)at.Height / scale.Y);
            canvas.DrawTextureRect(sampled, rect, false);
            if (AreaSourceProbe.On) AreaSourceProbe.Kit(canvas, rect, draw.PartId);
        }
    }
}
