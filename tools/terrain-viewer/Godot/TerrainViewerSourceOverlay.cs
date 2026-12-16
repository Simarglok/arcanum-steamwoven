using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-4215: the interface source overlay. Ctrl+U (U has no binding in the original's play and a Ctrl letter is silenced, ARC-INPUT-004) shows or hides it in the AREA and WORLD modes, in play, in the main menu
// and over the game's windows, only while the HD option is on (turning the option off hides it). It is off at every start and is not saved. The game's own screenshots (Ctrl+B, the owner checks, a save's
// preview) leave it out; a screenshot of the system or a smoke's capture shows what the window shows.
public partial class TerrainViewerApp
{
    // The chord rule of Ctrl+F (Ctrl alone; the consumed press owns its echoes and release), for U.
    private readonly PerfOverlayChord _sourceChord = new();
    private protected AreaSourceOverlayLayer? _sourceOverlay;

    /// <summary>After the other diagnostic keys in the WORLD input route. True when the event is the overlay's.</summary>
    private bool RouteSourceOverlayInput(InputEvent input)
    {
        if (input is not InputEventKey key) return false;
        var route = _sourceChord.Route(key.Keycode == Key.U || key.PhysicalKeycode == Key.U, key.Pressed, key.Echo, key.CtrlPressed, key.ShiftPressed, key.AltPressed, key.MetaPressed);
        if (route == PerfOverlayRoute.PassThrough) return false;
        GetViewport().SetInputAsHandled();
        if (route == PerfOverlayRoute.Toggle) ShowSourceOverlay(_sourceOverlay is null);
        return true;
    }

    private protected void ShowSourceOverlay(bool on)
    {
        if (on && !InterfaceHd.Enabled) { GD.Print("ARC-UI-4215 source overlay not shown: it needs the HD option"); return; }
        if (on == (_sourceOverlay is not null)) return;
        AreaSourceProbe.On = on;
        AreaSourceProbe.Clear();
        if (on)
        {
            _sourceOverlay = new AreaSourceOverlayLayer(() => _gameBarPanel, () => ShowSourceOverlay(false));
            AddChild(_sourceOverlay);
        }
        else
        {
            _sourceOverlay!.Visible = false;
            _sourceOverlay.QueueFree();
            _sourceOverlay = null;
        }
        GD.Print($"ARC-UI-4215 source overlay {(on ? "on" : "off")}");
    }

    /// <summary>Takes the overlay out of the frame on screen until the result is disposed (a capture the game takes of itself); null while it is off.</summary>
    private IDisposable? HideSourceOverlayForCapture()
    {
        if (_sourceOverlay is not { Visible: true } layer) return null;
        layer.Visible = false;
        RenderingServer.ForceDraw(false);
        return new ShownAgain(layer);
    }

    private sealed class ShownAgain(AreaSourceOverlayLayer layer) : IDisposable
    {
        public void Dispose() { if (GodotObject.IsInstanceValid(layer) && !layer.IsQueuedForDeletion()) layer.Visible = true; }
    }
}
