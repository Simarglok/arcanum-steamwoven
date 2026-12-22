using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCombatHud"/>; kept out of the player's game.</summary>
internal static class AreaCombatHudProbes
{
    internal static ActionPointLamp[]? LampsForSelfTest(this AreaCombatHud self) => self._view?.Lamps;

    /// <summary>Whether the last <see cref="Show"/> drew the original's art panel.</summary>
    internal static bool ArtShownForSelfTest(this AreaCombatHud self) => self._artShown && self._panelArt.Visible;

    /// <summary>The art number a lamp's picture shows (-1: the lamp is not drawn lit), for the art panel.</summary>
    internal static int LampArtNumberForSelfTest(this AreaCombatHud self, int lamp) => self._lampArt[lamp].Visible && self._lampArt[lamp].HasMeta("art") ? (int)self._lampArt[lamp].GetMeta("art") : -1;

    internal static Rect2 LampArtRectForSelfTest(this AreaCombatHud self, int lamp) => self._lampArt[lamp].GetGlobalRect();

    /// <summary>The first lamp's rectangle in window pixels, whichever look draws.</summary>
    internal static Rect2 FirstLampRectForSelfTest(this AreaCombatHud self) => self._artShown ? self._lampArt[0].GetGlobalRect() : self._lamps[0].GetGlobalRect();

    internal static Rect2 PanelArtRectForSelfTest(this AreaCombatHud self) => self._panelArt.GetGlobalRect();

    internal static Rect2 EndTurnRectForSelfTest(this AreaCombatHud self) => self._endTurn.GetGlobalRect();

    internal static bool EndTurnShownForSelfTest(this AreaCombatHud self) => self._artShown && self._endTurn.Visible;

    /// <summary>A left press and release at the middle of the button (its own input path).</summary>
    internal static void EndTurnClickForSelfTest(this AreaCombatHud self)
    {
        var local = self._endTurn.Size / 2;
        self.EndTurnInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = local });
        self.EndTurnInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = local });
    }

    internal static int EndTurnFrameForSelfTest(this AreaCombatHud self) => self._endTurn.HasMeta("frame") ? (int)self._endTurn.GetMeta("frame") : -1;

    internal static bool ListShownForSelfTest(this AreaCombatHud self) => self._list.Visible;

    internal static IReadOnlyList<string> RowTextsForSelfTest(this AreaCombatHud self) => self._rows.GetChildren().OfType<AreaArtLabel>().Select(l => l.Text).ToArray();

    internal static bool ShownForSelfTest(this AreaCombatHud self) => self.Visible;

    /// <summary>ARC-UI-3928: the compact gauge when it draws (null while the lamp panel does), and whether the lamp panel draws.</summary>
    internal static AreaActionPointGaugeView? GaugeForSelfTest(this AreaCombatHud self) => self._gauge.Visible ? self._gauge : null;

    internal static bool LampPanelShownForSelfTest(this AreaCombatHud self) => self._panel.Visible;

    /// <summary>The panel's and the list's rectangles in window pixels.</summary>
    internal static (Rect2 Panel, Rect2 List) PlacementForSelfTest(this AreaCombatHud self) => (self._panel.GetGlobalRect(), self._list.GetGlobalRect());

    internal static Color LampColorForSelfTest(this AreaCombatHud self, int lamp) => self._lamps[lamp].Color;

    /// <summary>ARC-UI-5230: the kit face the end-turn button shows (none: the art's own frame).</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> KitFacesForSelfTest(this AreaCombatHud self) => self._kitFaces._items;

    /// <summary>ARC-UI-5230: the middle of the end-turn button in window pixels (its rectangle's size is unscaled, its transform is not).</summary>
    internal static Vector2 EndTurnCentreForSelfTest(this AreaCombatHud self) => self._endTurn.GetGlobalTransform() * (self._endTurn.Size / 2);
}
