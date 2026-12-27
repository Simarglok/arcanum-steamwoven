using Arcanum.Input;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The pad's way through the open window: it reads the steps from the pad's input and stands on one place of the window (<see cref="IFocusSurface"/>), which shows it as under the pointer. It draws
/// nothing itself; <see cref="Place"/> says where the pad stands. Without a pad in hand it touches nothing, so the original mouse and keyboard stay as they are (KM-01).
/// </summary>
internal sealed class ViewerFocus
{
    private readonly FocusInput _input = new();
    // The quantity question covers the window it was asked from: that window keeps its place meanwhile.
    private readonly Dictionary<IFocusSurface, (FocusNavigator Navigator, object? Scene)> _places = [];
    private IFocusSurface? _shown;
    private string? _stoodOn;

    /// <summary>The place the pad stands on, in screen pixels; null while the pad stands nowhere.</summary>
    public Rect2? Place { get; private set; }

    internal FocusTarget? CurrentForSelfTest => _shown is { } surface && _places.TryGetValue(surface, out var place) ? place.Navigator.Current : null;

    /// <summary>Once a frame: the pad follows the window's places; <paramref name="surface"/> is null while no window with places is on top.</summary>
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
        else Place = null;
    }

    /// <summary>One reduced frame or event of the pad; true when the window took it. A pad that is not in hand yet acts on nothing here: its first press only takes it in hand.</summary>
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
        if (navigator.Current is not { } target) { Place = null; return; }
        Place = surface.FocusToScreen * new Rect2((float)target.Rect.X, (float)target.Rect.Y, (float)target.Rect.Width, (float)target.Rect.Height);
    }
}
