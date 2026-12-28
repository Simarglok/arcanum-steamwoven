using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;
using GamepadLab.Core;

namespace Arcanum.TerrainViewer;

/// <summary>What the game shows now, as the composition of the window asks for it.</summary>
/// <param name="Plain">The window keeps its own pixels whatever the settings say: the launcher is open, or an automated run reads them.</param>
/// <param name="Actor">Where the camera's hero stands; null without a shown world.</param>
/// <param name="Changed">Another composition stands: the strips are laid out again.</param>
internal readonly record struct CompositionNow(Window Window, bool Plain, bool Hd, HdScreen Screen, int ZoomSetting, TerrainCameraController? Camera, Vec2? Actor, Vector2 Viewport, Action Changed);

/// <summary>
/// Which part of the window the game is drawn in. Two looks stand in the centred 4:3 composition with black around it, by the window's content scale (viewport mode, aspect keep), which also maps the pointer:
/// the Original look on a virtual screen of 800 n × 600 n pixels that the engine reduces to the window (<see cref="OriginalComposition"/>), and HD with the screen "Original 4:3" at the composition's own
/// pixels (<see cref="HdScreenComposition"/>). HD at full width and the launcher keep the window as it is. (ARC-UI-2936, ARC-UI-6535)
/// </summary>
internal sealed class ViewerComposition
{
    /// <summary>Set by a smoke stage: whether the Original look's composition, or that of HD, stands; null: the settings decide.</summary>
    internal bool? _forced, _hdForced;

    /// <summary>A smoke stage's window size: a window cannot have the size of a 4K screen everywhere.</summary>
    internal Vector2I? _target;

    private Vector2I _size;

    /// <summary>The Original look's whole factor, 0 while it does not stand.</summary>
    internal int Factor { get; private set; }

    /// <summary>HD's 4:3 composition, null while it does not stand.</summary>
    internal HdScreenComposition? Hd { get; private set; }

    /// <summary>The hero stands in the middle of the play view between the strips, not of the whole screen.</summary>
    internal bool PlayViewCentred => Factor > 0 || Hd is not null;

    // The buttons whose press was on the black: their release belongs to it too.
    private readonly HashSet<MouseButton> _pressedOnBlack = [];

    /// <summary>A click on the black around the game (the window gives it a place outside the picture) belongs to nothing: the press there, and the release that follows it wherever the pointer went. The release of a press inside the
    /// picture passes, also on the black, so a drag ends.</summary>
    internal bool OnBlack(InputEvent input, Viewport viewport)
    {
        if (input is not InputEventMouseButton button) return false;
        if (!button.Pressed) return _pressedOnBlack.Remove(button.ButtonIndex);
        if (PlayViewCentred && !viewport.GetVisibleRect().HasPoint(button.Position))
        {
            _pressedOnBlack.Add(button.ButtonIndex);
            return true;
        }
        _pressedOnBlack.Remove(button.ButtonIndex);
        return false;
    }

    /// <summary>Whether a point is on the black beside HD's composition.</summary>
    internal bool BesideHd(Vector2 at, Viewport viewport) => Hd is not null && !viewport.GetVisibleRect().HasPoint(at);

    /// <summary>The pointer for the scroll at the screen's edge: beside either composition it rests on the nearest border pixel of the picture. (ARC-UI-6535, ARC-UI-6557)</summary>
    internal Vector2 AtEdge(Vector2 at, Vector2 size)
    {
        if (!PlayViewCentred) return at;
        var (x, y) = HdScreenComposition.Held(at.X, at.Y, size.X, size.Y);
        return new((float)x, (float)y);
    }

    /// <summary>Per frame: the window's content scale and the camera follow the look, the settings and the window's size.</summary>
    internal void Sync(in CompositionNow now)
    {
        var window = now.Window;
        var size = _target ?? window.Size;
        var factor = (_forced ?? (!now.Hd && !now.Plain)) && size.X > 0 && size.Y > 0 ? OriginalComposition.WholeFactor(size.X, size.Y) : 0;
        var hd = factor == 0 && (_hdForced ?? (now.Hd && now.Screen == HdScreen.Original && !now.Plain)) ? HdScreenComposition.Of(size.X, size.Y) : null;
        var screen = hd is not null ? new Vector2I(hd.Width, hd.Height) : new Vector2I(OriginalComposition.ScreenWidth, OriginalComposition.ScreenHeight) * factor;
        var stands = screen != Vector2I.Zero;
        var changed = factor != Factor || hd != Hd;
        var kept = window.ContentScaleMode == Window.ContentScaleModeEnum.Viewport && window.ContentScaleAspect == Window.ContentScaleAspectEnum.Keep && window.ContentScaleSize == screen;
        AreaOverWorldScreen.Composed = hd is not null; // before the window's size changes: what stands over the world is placed at that signal
        if (changed || stands && !kept)
        {
            window.ContentScaleMode = stands ? Window.ContentScaleModeEnum.Viewport : Window.ContentScaleModeEnum.Disabled;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
            window.ContentScaleFactor = 1;
            window.ContentScaleSize = screen;
        }
        if (changed)
        {
            // What is left of the window is its clear colour.
            RenderingServer.SetDefaultClearColor(stands ? Colors.Black : (Color)ProjectSettings.GetSetting("rendering/environment/defaults/default_clear_color", new Color(0.3f, 0.3f, 0.3f)));
            (Factor, Hd, _size) = (factor, hd, screen);
            now.Changed();
            GD.Print($"ARC-UI-2936 original composition factor={factor} window={size.X}x{size.Y}" + (hd is null ? "" : $" hd={hd.Width}x{hd.Height}"));
        }
        Aim(now);
    }

    /// <summary>The camera after the window: what the new content scale gives is not read until the next frame, so the camera is told the size.</summary>
    private void Aim(in CompositionNow now)
    {
        if (now.Camera is not { } camera) return;
        var (zoomScale, viewShift, playHeight) = Hd is { } hd ? (hd.ZoomScale(now.ZoomSetting), hd.ViewShift, hd.PlayHeight)
            : Factor > 0 ? (OriginalComposition.ZoomScale(Factor), OriginalComposition.ViewShift(Factor), (double)OriginalComposition.ViewHeight * Factor) : (1.0, 0.0, 0.0);
        if (camera.ZoomScale == zoomScale && camera.ViewShift == viewShift && camera.PlayHeight == playHeight) return;
        (camera.ZoomScale, camera.ViewShift, camera.PlayHeight) = (zoomScale, viewShift, playHeight);
        if (now.Actor is { } actor) camera.ResizeWorld(actor, PlayViewCentred ? _size : now.Viewport);
        else camera.ReapplyZoom();
    }
}
