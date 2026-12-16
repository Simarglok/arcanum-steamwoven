using Arcanum.Input;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>ARC-DEV-3675: a connected pad gets a device id below this (Godot's <c>Input::JOYPADS_MAX</c>, 16: the ids end where the keyboard's
    /// starts; the mouse's is 32), so no connected pad ever takes a simulated id.</summary>
    internal const int MachinePadIdCount = (int)InputEvent.DeviceIdKeyboard;
}
