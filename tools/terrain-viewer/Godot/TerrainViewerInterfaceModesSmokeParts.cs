using Arcanum.Input;
using Arcanum.Input.Godot;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerInterfaceModes.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>Self-test: each window panel is shown exactly when its mode is on the stack (the stack opens and closes the panels, and no
    /// other code does, so a difference is a window that the stack and its panel disagree on).</summary>
    internal bool WindowPanelsMatchStack =>
        (_conversationPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Dialog)
        && (_barterPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Barter)
        && (_servicePanel?.IsOpen ?? false) == ItemServiceOpen
        && (_worldMapPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.WorldMap)
        && (_logbookPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Logbook)
        && (_inventoryPanel?.IsOpen ?? false) == InventoryOpen
        && (_sheetPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Character)
        && (_schematicsPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Schematic)
        && (_readingPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Book)
        && (_sleepPanel?.IsOpen ?? false) == WindowOpen(InterfaceMode.Sleep);

    /// <summary>Self-test: each target state of the viewer is set exactly when its mode is on the stack (the stack opens and closes them,
    /// and no other code does, so a difference is a cursor the stack and the viewer disagree on).</summary>
    internal bool TargetsMatchStack =>
        (_spellTargeting is not null) == TargetModeOpen(InterfaceMode.SpellTarget)
        && ItemTargetOpen == TargetModeOpen(InterfaceMode.ItemTarget)
        && (_quantityMove is not null) == TargetModeOpen(InterfaceMode.QuantityPicker)
        && (_pendingOrder is not null) == TargetModeOpen(InterfaceMode.FollowerOrder);
}
