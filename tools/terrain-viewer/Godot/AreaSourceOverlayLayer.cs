using Arcanum.Presentation.Steamwoven;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-4215: the interface source overlay (Ctrl+U): a thin outline round every drawn interface element, coloured by where it comes from, a small label with the kit part id or the art, and at the top a line for each open window
/// (its kit background, or why not, and how many of its elements are kit, stand-in, HD pack or Legacy). Every few frames it clears <see cref="AreaSourceProbe"/>, asks the whole tree to draw again and reads the notes back.
/// The layer lives only while the overlay is on; it takes no pointer and keeps no list of its own: the windows and parts are those the runtime composes.
/// </summary>
internal sealed partial class AreaSourceOverlayLayer : CanvasLayer
{
    private const int Cycle = 10;
    private const string BackdropLayerName = "MenuBackdrop", Hud = "HUD";
    private readonly Func<AreaGameBarPanel?> _bar;
    private readonly Action _hdOff;
    private readonly Painter _painter = new();
    private int _frame;

    internal AreaSourceOverlayLayer(Func<AreaGameBarPanel?> bar, Action hdOff)
    {
        (_bar, _hdOff) = (bar, hdOff);
        Name = "SourceOverlay";
        Layer = 127;
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_painter);
    }

    internal static Color ColourOf(UiElementSource source) => source switch
    {
        UiElementSource.Kit => new Color(0f, 1f, 0f),
        UiElementSource.StandIn => new Color(1f, 0f, 1f),
        UiElementSource.Pack => new Color(0f, .8f, 1f),
        _ => new Color(1f, .5f, 0f),
    };

    /// <summary>The elements and the summary of the last reading, for the self-test.</summary>
    internal IReadOnlyList<UiSourceElement> ElementsForSelfTest => _painter.Elements;
    internal IReadOnlyList<string> SummaryForSelfTest => _painter.Lines;

    /// <summary>ARC-DEV-4216: every noted element of the last reading with its rectangle unrounded (viewport pixels) and its socket's shift in original units, for the centring capture.</summary>
    internal IReadOnlyList<(UiElementSource Source, string Label, Rect2 Rect, Vector2 Shift)> UnroundedForSelfTest => _unrounded;
    private readonly List<(UiElementSource, string, Rect2, Vector2)> _unrounded = [];

    /// <summary>How many readings have been taken, so a test can wait for one made after a change.</summary>
    internal int ReadingsForSelfTest { get; private set; }

    public override void _Process(double delta)
    {
        if (!InterfaceHd.Enabled) { _hdOff(); return; }
        var step = _frame++ % Cycle;
        if (step == 0) { AreaSourceProbe.Clear(); InterfaceHd.RedrawAll(GetTree().Root); }
        else if (step == 2) Read();
    }

    private void Read()
    {
        var viewport = GetViewport().GetVisibleRect();
        var drawn = new List<(UiSourceElement Element, bool Backdrop, bool InHud)>();
        var screens = new List<UiSourceWindow>();
        _unrounded.Clear();
        Walk(GetTree().Root, viewport, null, false, false, drawn, screens);

        var windows = new List<UiSourceWindow>();
        UiSourceWindow? menu = null;
        PixelRect? zone = null;
        PixelRect[] strips = [];
        if (_bar()?.SourceState is { Plan: { } plan } state)
        {
            var set = SteamwovenKitStore.SetFor(plan.Layout.Step);
            strips = [plan.Column.TopStrip, plan.Column.BottomStrip];
            windows.Add(UiSourceReport.Strip(plan, set, AreaBarStrip.Top, state.Top));
            windows.Add(UiSourceReport.Strip(plan, set, AreaBarStrip.Bottom, state.Bottom));
            if (state.Window is { } window)
            {
                windows.Add(menu = UiSourceReport.Window(plan, set, window, state.WindowShown, SteamwovenKitStore.SkipReason));
                zone = SteamwovenWindowZone.ZoneOf(plan);
            }
        }
        windows.AddRange(screens.Distinct());

        // A window's elements: the HUD's stay the HUD's (the bar panel's, and what other layers draw over the strips, such as the gauges); the open menu window takes its background and what lies in the window zone; a full screen takes the rest; anything else is its panel's.
        var elements = UiSourceReport.Merge(drawn.Select(item =>
        {
            var element = item.Element;
            var (x, y) = (element.X + element.Width / 2, element.Y + element.Height / 2);
            bool In(PixelRect area) => x >= area.X && x < area.Right && y >= area.Y && y < area.Bottom;
            if (menu is not null && (item.Backdrop || (!item.InHud && zone is { } window && In(window)))) return element with { Window = menu.Name };
            if (item.InHud || item.Backdrop || strips.Any(In)) return element with { Window = Hud };
            return screens.Count > 0 ? element with { Window = screens[^1].Name } : element;
        }));
        foreach (var group in elements.Select(element => element.Window).Distinct().Where(group => group != Hud && windows.All(window => window.Name != group)).Order(StringComparer.Ordinal).ToList())
            windows.Add(new(group, null));

        _painter.Set(elements, UiSourceReport.Summary(windows, elements), viewport.Size);
        ReadingsForSelfTest++;
    }

    private void Walk(Node node, Rect2 viewport, string? panel, bool inHud, bool backdrop, List<(UiSourceElement, bool, bool)> drawn, List<UiSourceWindow> screens)
    {
        if (node == this || (node is Viewport && node != GetTree().Root)) return;
        if (node is CanvasLayer layer)
        {
            if (!layer.Visible) return;
            if (node is AreaGameBarPanel) inHud = true;
            else if (layer.Name == BackdropLayerName) backdrop = true;
            else panel = PanelName(layer);
        }
        if (node is CanvasItem item)
        {
            if (!item.Visible || item.Modulate.A <= 0) return;
            if (item.IsVisibleInTree())
            {
                var rid = item.GetCanvasItem();
                if (AreaSourceProbe.ScreenOf(rid) is { } screen) screens.Add(new(screen.Name, screen.Present, screen.Reason));
                if (item.SelfModulate.A > 0)
                {
                    var transform = item.GetGlobalTransformWithCanvas();
                    void Add(UiElementSource source, string label, Rect2 local)
                    {
                        var rect = (transform * local).Abs();
                        if (rect.Size.X < 1 || rect.Size.Y < 1 || !rect.Intersects(viewport)) return;
                        _unrounded.Add((source, label, rect, AreaSourceProbe.SocketOf(rid)));
                        drawn.Add((new(source, label, panel ?? "World overlay", Mathf.Round(rect.Position.X), Mathf.Round(rect.Position.Y), Mathf.Round(rect.Size.X), Mathf.Round(rect.Size.Y)), backdrop, inHud && !backdrop));
                    }
                    foreach (var note in AreaSourceProbe.Of(rid) ?? []) Add(note.Source, note.Label, note.Rect);
                    // A TextureRect over a plain texture draws it by itself: a kit part (the backdrop pieces, the bar buttons' faces, the page sheets) or a frame with no HD question (an item's icon).
                    if (item is TextureRect { Texture: { } texture } rectangle)
                    {
                        var all = new Rect2(Vector2.Zero, rectangle.Size);
                        if (SteamwovenKitStore.PartOf(texture) is { } part) Add(UiElementSource.Kit, part, all);
                        else if (InterfaceHd.PlainArtOf(texture) is { } name) Add(UiElementSource.Legacy, name, all);
                    }
                }
            }
        }
        foreach (var child in node.GetChildren()) Walk(child, viewport, panel, inHud, backdrop, drawn, screens);
    }

    // A panel is named by its class: AreaInventoryPanel is "Inventory", AreaDialogBoxView's layer likewise.
    private static string PanelName(CanvasLayer layer)
    {
        var name = layer.GetType().Name;
        if (name == nameof(CanvasLayer)) return layer.Name;
        if (name.StartsWith("Area", StringComparison.Ordinal)) name = name[4..];
        foreach (var suffix in new[] { "Panel", "Layer", "Popup" })
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal)) return name[..^suffix.Length];
        return name;
    }

    private sealed partial class Painter : Control
    {
        private Vector2 _area;

        internal Painter()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            Name = "SourceOverlayPainter";
        }

        internal IReadOnlyList<UiSourceElement> Elements { get; private set; } = [];
        internal IReadOnlyList<string> Lines { get; private set; } = [];

        internal void Set(IReadOnlyList<UiSourceElement> elements, IReadOnlyList<string> lines, Vector2 area)
        {
            (Elements, Lines, _area) = (elements, lines, area);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_area.Y <= 0) return;
            var font = ThemeDB.FallbackFont;
            // 13 px at 2560 x 1440, 11 px at 1920 x 1080.
            var size = Math.Max(11, (int)Math.Round(_area.Y / 110f));
            var line = (float)Math.Ceiling(font.GetHeight(size));
            var thick = _area.Y >= 1200 ? 2 : 1;
            // Large outlines first, so a small element's outline is not covered by the window's.
            var ordered = Elements.OrderByDescending(element => element.Width * element.Height).ToList();
            foreach (var element in ordered)
            {
                var colour = ColourOf(element.Source);
                var (x, y, w, h) = (element.X, element.Y, element.Width, element.Height);
                DrawRect(new Rect2(x, y, w, thick), colour);
                DrawRect(new Rect2(x, y + h - thick, w, thick), colour);
                DrawRect(new Rect2(x, y, thick, h), colour);
                DrawRect(new Rect2(x + w - thick, y, thick, h), colour);
            }

            var header = new[] { "Interface sources (Ctrl+U): green = kit part, magenta = stand-in, cyan = HD pack, orange = Legacy" }.Concat(Lines).ToList();
            // The summary stands under the top strip at the left, wrapped to the free side of the 4:3 composition (at least 200 px), so on a wide window it covers world, not interface.
            var side = (_area.X - _area.Y * 4f / 3f) / 2f;
            var wrap = Math.Max(200f, side - 18f);
            var heights = header.Select(text => (float)Math.Ceiling(font.GetMultilineStringSize(text, HorizontalAlignment.Left, wrap, size).Y)).ToList();
            var box = new Rect2(6, AreaGameBarPanel.TopInset + 6, wrap + 12, heights.Sum() + 8);
            var taken = new List<Rect2> { box };

            // Small elements' labels first: they have the fewest places to go. A label with no free place is left out (the outline stays).
            for (var i = ordered.Count - 1; i >= 0; i--)
            {
                var element = ordered[i];
                var text = new Vector2(font.GetStringSize(element.Label, HorizontalAlignment.Left, -1, size).X + 4, line);
                var places = new[]
                {
                    new Vector2(element.X + thick, element.Y + thick),
                    new Vector2(element.X + thick, element.Y + element.Height - line - thick),
                    new Vector2(element.X + element.Width - text.X - thick, element.Y + thick),
                    new Vector2(element.X, element.Y - line),
                    new Vector2(element.X, element.Y + element.Height),
                };
                foreach (var place in places)
                {
                    var at = new Rect2(new Vector2(Math.Clamp(place.X, 0, Math.Max(0, _area.X - text.X)), Math.Clamp(place.Y, 0, Math.Max(0, _area.Y - line))).Round(), text);
                    if (taken.Any(other => other.Intersects(at))) continue;
                    taken.Add(at);
                    DrawRect(at, new Color(0, 0, 0, .75f));
                    DrawString(font, at.Position + new Vector2(2, font.GetAscent(size)), element.Label, HorizontalAlignment.Left, -1, size, ColourOf(element.Source));
                    break;
                }
            }

            DrawRect(box, new Color(0, 0, 0, .82f));
            var y0 = box.Position.Y + 4;
            for (var i = 0; i < header.Count; i++)
            {
                DrawMultilineString(font, new Vector2(box.Position.X + 6, y0 + font.GetAscent(size)), header[i], HorizontalAlignment.Left, wrap, size, -1, Colors.White);
                y0 += heights[i];
            }
        }
    }
}
