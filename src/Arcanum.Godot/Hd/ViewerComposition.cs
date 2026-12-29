using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;
using GamepadLab.Core;

namespace Arcanum.TerrainViewer;

/// <summary>What the game shows now, as the composition of the window asks for it.</summary>
/// <param name="Plain">The window keeps its own pixels whatever the settings say: the launcher is open, or an automated run reads them.</param>
/// <param name="Whole">The pad's interface is in force: the game takes the whole window in every look.</param>
/// <param name="Actor">Where the camera's hero stands; null without a shown world.</param>
/// <param name="Changed">Another composition stands: the strips are laid out again. It is told how far the picture's own pixels moved where only the device in hand changed it, else null: a place noted before means nothing now.</param>
internal readonly record struct CompositionNow(Window Window, bool Plain, bool Whole, bool Hd, HdScreen Screen, int ZoomSetting, TerrainCameraController? Camera, Vec2? Actor, Vector2 Viewport, Action<Vector2?> Changed);

/// <summary>
/// Which part of the window the game is drawn in. Two looks stand in the centred 4:3 composition with black around it, by the window's content scale (viewport mode, aspect keep), which also maps the pointer:
/// the Original look on a virtual screen of 800 n × 600 n pixels that the engine reduces to the window (<see cref="OriginalComposition"/>), and HD with the screen "Original 4:3" at the composition's own
/// pixels (<see cref="HdScreenComposition"/>). HD at full width and the launcher keep the window as it is.
/// With the pad in hand there is no 4:3: HD stands at full width whatever its screen setting says, and the Original look keeps its scale and the hero's place and runs on to the window's edges. (ARC-UI-2936, ARC-UI-6535, ARC-GPAD-6646)
/// </summary>
internal sealed class ViewerComposition
{
    /// <summary>Set by a smoke stage: whether the Original look's composition, or that of HD, stands; null: the settings decide.</summary>
    internal bool? _forced, _hdForced;

    /// <summary>A smoke stage's window size: a window cannot have the size of a 4K screen everywhere.</summary>
    internal Vector2I? _target;

    private Vector2I _size;
    private bool _whole;
    private double? _zoomBefore; // the zoom setting the 4:3 picture had when the wide one took its place

    /// <summary>The Original look's whole factor, 0 while it does not stand.</summary>
    internal int Factor { get; private set; }

    /// <summary>The Original look runs on to the window's edges beside its 800 × 600 screen.</summary>
    internal bool Wide { get; private set; }

    /// <summary>What the rules of the original take for its fixed 800 × 400 view: the Original look in its 4:3 picture. A wider view counts as it is shown.</summary>
    internal bool FixedSight => Factor > 0 && !Wide;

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
        var hd = factor == 0 && !now.Whole && (_hdForced ?? (now.Hd && now.Screen == HdScreen.Original && !now.Plain)) ? HdScreenComposition.Of(size.X, size.Y) : null;
        var original = new Vector2I(OriginalComposition.ScreenWidth, OriginalComposition.ScreenHeight) * factor;
        var screen = hd is not null ? new Vector2I(hd.Width, hd.Height) : original;
        if (now.Whole && factor > 0) (screen.X, screen.Y) = OriginalComposition.WholeWindow(size.X, size.Y);
        var wide = factor > 0 && screen != original;
        // The wide screen has the window's own ratio but for the rounding to whole pixels, so it is laid over the window as it is.
        var aspect = wide ? Window.ContentScaleAspectEnum.Ignore : Window.ContentScaleAspectEnum.Keep;
        var stands = screen != Vector2I.Zero;
        var changed = factor != Factor || hd != Hd || screen != _size;
        var kept = window.ContentScaleMode == Window.ContentScaleModeEnum.Viewport && window.ContentScaleAspect == aspect && window.ContentScaleSize == screen;
        if (wide && !Wide) _zoomBefore = now.Camera?.State.Zoom; // before the new size, which reaches the camera at once
        if (changed || stands && !kept)
        {
            window.ContentScaleMode = stands ? Window.ContentScaleModeEnum.Viewport : Window.ContentScaleModeEnum.Disabled;
            window.ContentScaleAspect = aspect;
            window.ContentScaleFactor = 1;
            window.ContentScaleSize = screen;
        }
        if (changed)
        {
            // What is left of the window is its clear colour.
            RenderingServer.SetDefaultClearColor(stands ? Colors.Black : (Color)ProjectSettings.GetSetting("rendering/environment/defaults/default_clear_color", new Color(0.3f, 0.3f, 0.3f)));
            // The two pictures have one middle and one scale, so a place in the one is the same place in the other but for the border.
            Vector2? moved = now.Whole != _whole && factor == Factor ? (Vector2)(Shown(screen, size) - Shown(_size, size)) / 2 : null;
            var (left, wideSize) = (Wide && !wide, _size);
            (Factor, Hd, Wide, _size) = (factor, hd, wide, screen);
            if (left) ZoomBack(now, wideSize);
            now.Changed(moved);
            GD.Print($"ARC-UI-2936 original composition factor={factor} window={size.X}x{size.Y}" + (hd is null ? "" : $" hd={hd.Width}x{hd.Height}") + (wide ? $" whole={screen.X}x{screen.Y}" : ""));
        }
        _whole = now.Whole;
        Aim(now);
    }

    // A wide picture may not be zoomed out as far as the 4:3 one at the edge of what is loaded: a zoom that only this limit raised goes back.
    private void ZoomBack(in CompositionNow now, Vector2I wide)
    {
        if (_zoomBefore is { } before && now is { Camera: { } camera, Actor: { } actor } && before < camera.State.Zoom && Math.Abs(camera.State.Zoom - camera.ZoomFloor(wide) / camera.ZoomScale) < 1e-9)
            camera.SetWorldZoom(before, actor, Shown(_size, now.Viewport));
        _zoomBefore = null;

        static Vector2 Shown(Vector2I size, Vector2 viewport) => size == Vector2I.Zero ? viewport : size;
    }

    private static Vector2I Shown(Vector2I screen, Vector2I window) => screen == Vector2I.Zero ? window : screen;

    /// <summary>How far above the middle of the picture the middle of the play view stands, in the picture's pixels.</summary>
    internal double ViewShift => Hd?.ViewShift ?? (Factor > 0 ? OriginalComposition.ViewShift(Factor) : 0);

    /// <summary>The camera after the window: what the new content scale gives is not read until the next frame, so the camera is told the size.</summary>
    private void Aim(in CompositionNow now)
    {
        if (now.Camera is not { } camera) return;
        var (zoomScale, viewShift, playHeight) = Hd is { } hd ? (hd.ZoomScale(now.ZoomSetting), ViewShift, hd.PlayHeight)
            : Factor > 0 ? (OriginalComposition.ZoomScale(Factor), ViewShift, OriginalComposition.PlayHeight(_size.Y, Factor)) : (1.0, 0.0, 0.0);
        if (camera.ZoomScale == zoomScale && camera.ViewShift == viewShift && camera.PlayHeight == playHeight) return;
        (camera.ZoomScale, camera.ViewShift, camera.PlayHeight) = (zoomScale, viewShift, playHeight);
        if (now.Actor is { } actor) camera.ResizeWorld(actor, PlayViewCentred ? _size : now.Viewport);
        else camera.ReapplyZoom();
    }
}
