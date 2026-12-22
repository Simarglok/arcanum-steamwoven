using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaInventoryPanel"/>; kept out of the player's game.</summary>
internal static class AreaInventoryPanelProbes
{
    internal static IReadOnlyList<Button> QuantityButtonsForSelfTest(this AreaInventoryPanel self) => self._quantityButtons;

    internal static string QuantityTextForSelfTest(this AreaInventoryPanel self) => self._quantityLabel.Text;

    internal static Control QuantityRowForSelfTest(this AreaInventoryPanel self) => self._quantity;

    internal static IReadOnlyList<Button> TakeButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._buttons;

    internal static IReadOnlyList<Button> UseButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._useButtons;

    internal static IReadOnlyList<Button> PickButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._pickButtons;

    internal static IReadOnlyList<Button> RepairButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._repairButtons;

    internal static IReadOnlyList<Button> DropButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._dropButtons;

    internal static IReadOnlyList<Button> WearButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._wearButtons;

    internal static IReadOnlyList<Button> TakeOffButtonsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._takeOffButtons;

    internal static IReadOnlyList<(string Entity, EquipmentSlot Slot)> WearTargetsForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._wearTargets;

    internal static string DollTextForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._doll.Text;

    internal static string HeaderForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._header.Text;

    internal static string MessageForSelfTest(this AreaInventoryPanel self) => self._message.Text;

    internal static string PcTextForSelfTest(this AreaInventoryPanel self) => self.Diagnostic()._pc.Text;

    // ARC-UI-3422: the diagnostic texts and buttons of a window in the original look are built when read.
    private static AreaInventoryPanel Diagnostic(this AreaInventoryPanel self) { self.EnsureDiagnosticForSelfTest(); return self; }

    internal static Rect2 WindowRectForSelfTest(this AreaInventoryPanel self) => self._panel.GetGlobalRect();
}
