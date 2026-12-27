using Arcanum.Input;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The pad's way through the open window: it reads the steps from the pad's input, stands on one place of the window (<see cref="IFocusSurface"/>) and draws the ring round it. Without a pad in hand it
/// draws nothing and touches nothing, so the original mouse and keyboard stay as they are (KM-01).
/// </summary>
internal sealed class ViewerFocus(Action<CanvasLayer> addLayer)
{
    // Over the windows and the bars (the quantity question lies in the bottom strip), under the covers of death and of a change of place.
    internal const int RingLayer = 6;
    private readonly Action<CanvasLayer> _addLayer = addLayer;
    private readonly FocusInput _input = new();
    // The quantity question covers the window it was asked from: that window keeps its place meanwhile.
    private readonly Dictionary<IFocusSurface, (FocusNavigator Navigator, object? Scene)> _places = [];
    private IFocusSurface? _shown;
    private string? _stoodOn;
    private FocusRing? _ring;

    internal Rect2? RingForSelfTest => _ring is { Visible: true } ring ? ring.Place : null;
    internal FocusTarget? CurrentForSelfTest => _shown is { } surface && _places.TryGetValue(surface, out var place) ? place.Navigator.Current : null;

    /// <summary>Once a frame: the ring follows the window's places; <paramref name="surface"/> is null while no window with places is on top.</summary>
    public void Sync(IFocusSurface? surface, bool padInHand)
    {
        if (surface is null) _places.Clear();
        var next = padInHand ? surface : null;
        if (!ReferenceEquals(next, _shown))
        {
            _shown?.FocusLeft();
            (_shown, _stoodOn) = (next, null);
            _input.Reset();
        }
        if (_shown is not null) Stand(NavigatorOf(_shown));
        else if (_ring is not null) _ring.Visible = false;
    }

    /// <summary>One reduced frame or event of the pad; true when the window took it. While the ring is not shown the pad acts on nothing here: its first press only brings the ring.</summary>
    public bool Pulse(IFocusSurface? on, IntentFrame intent, double now, bool stick)
    {
        if (_shown is not { } surface || !ReferenceEquals(on, surface)) return false;
        var taken = false;
        foreach (var command in _input.Read(intent, now, stick))
        {
            var navigator = NavigatorOf(surface);
            if (command == FocusCommand.Back) return surface.FocusBack();
            taken = true;
            switch (command)
            {
                case FocusCommand.PreviousSection: navigator.ChangeSection(-1); break;
                case FocusCommand.NextSection: navigator.ChangeSection(1); break;
                case FocusCommand.Press: if (navigator.Current is { } pressed) surface.FocusPress(pressed); break;
                case FocusCommand.Secondary: if (navigator.Current is { } second) surface.FocusSecondary(second); break;
                default: Step(surface, navigator, DirectionOf(command)); break;
            }
            Stand(navigator);
        }
        return taken;
    }

    private static FocusDirection DirectionOf(FocusCommand command) => command switch
    {
        FocusCommand.Up => FocusDirection.Up,
        FocusCommand.Down => FocusDirection.Down,
        FocusCommand.Left => FocusDirection.Left,
        FocusCommand.Right => FocusDirection.Right,
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    private static void Step(IFocusSurface surface, FocusNavigator navigator, FocusDirection direction)
    {
        if (navigator.Current is not { } from) return;
        if (surface.FocusBeyond(from, direction) is { } beyond)
        {
            navigator.Show(surface.FocusPlaces());
            navigator.Focus(beyond);
        }
        else navigator.Move(direction);
    }

    // The window's places as they are now; another scene starts at its first one.
    private FocusNavigator NavigatorOf(IFocusSurface surface)
    {
        var scene = surface.FocusScene;
        if (!_places.TryGetValue(surface, out var place) || !Equals(place.Scene, scene)) { _places[surface] = place = (new(), scene); _stoodOn = null; }
        place.Navigator.Show(surface.FocusPlaces());
        return place.Navigator;
    }

    private void Stand(FocusNavigator navigator)
    {
        if (_shown is not { } surface) return;
        if (navigator.Current?.Id != _stoodOn)
        {
            _stoodOn = navigator.Current?.Id;
            if (navigator.Current is { } reached) { surface.FocusOn(reached); navigator.Show(surface.FocusPlaces()); }
        }
        if (navigator.Current is not { } target) { if (_ring is not null) _ring.Visible = false; return; }
        if (_ring is null)
        {
            var layer = new CanvasLayer { Name = "PadFocus", Layer = RingLayer };
            layer.AddChild(_ring = new FocusRing { Name = "Ring" });
            _addLayer(layer);
        }
        var toScreen = surface.FocusToScreen;
        _ring.Show(toScreen * new Rect2((float)target.Rect.X, (float)target.Rect.Y, (float)target.Rect.Width, (float)target.Rect.Height));
    }
}

/// <summary>The ring round the pad's place: a gold line between two dark ones, so it reads on parchment, wood and black alike. It is drawn in screen pixels and takes no input.</summary>
internal sealed partial class FocusRing : Control
{
    private static readonly Color Gold = new(1f, .82f, .36f), Dark = new(.09f, .06f, .03f, .9f);

    internal Rect2 Place { get; private set; }

    public FocusRing() => (MouseFilter, Visible) = (MouseFilterEnum.Ignore, false);

    public void Show(Rect2 place)
    {
        Visible = true;
        if (Place == place) return;
        Place = place;
        QueueRedraw();
    }

    /// <summary>The gold line's width: 2 px on a screen 800 px high, 3 px on one of 1080.</summary>
    internal static float LineWidth(float screenHeight) => Mathf.Max(2, Mathf.Round(screenHeight / 400));

    public override void _Draw()
    {
        var line = LineWidth(GetViewportRect().Size.Y);
        var inner = new Rect2(Place.Position.Round(), Place.Size.Round());
        Frame(inner.Grow(line + 1), line + 2, Dark);
        Frame(inner.Grow(line), line, Gold);
    }

    // A frame of whole pixels: its outer edge is the rectangle, its lines go inwards.
    private void Frame(Rect2 outer, float width, Color colour)
    {
        DrawRect(new(outer.Position, new(outer.Size.X, width)), colour);
        DrawRect(new(outer.Position.X, outer.End.Y - width, outer.Size.X, width), colour);
        DrawRect(new(outer.Position.X, outer.Position.Y + width, width, outer.Size.Y - 2 * width), colour);
        DrawRect(new(outer.End.X - width, outer.Position.Y + width, width, outer.Size.Y - 2 * width), colour);
    }
}
