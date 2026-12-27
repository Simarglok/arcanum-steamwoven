using Arcanum.Input;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>A window the pad can walk through. It says where its places are now and does with one what the mouse does there; <see cref="ViewerFocus"/> steps between them and draws the ring.</summary>
internal interface IFocusSurface
{
    /// <summary>What is shown: another value starts at the first place again (another holder, the next replies).</summary>
    object? FocusScene { get; }

    /// <summary>The places now, in the window's own frame. Asked for each frame while the pad is in hand.</summary>
    FocusMap FocusPlaces();

    /// <summary>From the window's own frame to the screen.</summary>
    Transform2D FocusToScreen { get; }

    /// <summary>The pad stands on the place: the window shows it as under the pointer.</summary>
    void FocusOn(FocusTarget target);

    /// <summary>The pad is no longer the device in hand.</summary>
    void FocusLeft();

    /// <summary>A place a step reaches that is not on the map yet (the window scrolls to it), by its name; null: the step goes by the map.</summary>
    string? FocusBeyond(FocusTarget from, FocusDirection direction) => null;

    /// <summary>The left click on the place.</summary>
    void FocusPress(FocusTarget target);

    /// <summary>The right click on the place.</summary>
    void FocusSecondary(FocusTarget target) { }

    /// <summary>B, before it closes the window; true when it had something else to take back.</summary>
    bool FocusBack() => false;
}
