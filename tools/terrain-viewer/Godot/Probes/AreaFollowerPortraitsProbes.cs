using Arcanum.Presentation.Hud;
using Arcanum.Presentation;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaFollowerPortraits"/>; kept out of the player's game.</summary>
internal static class AreaFollowerPortraitsProbes
{
    /// <summary>The screen centre of a follower's frame, or of an item of the open menu, for the native smoke's mouse presses.</summary>
    internal static Vector2? PortraitCentreForSelfTest(this AreaFollowerPortraits self, string entity) =>
        self._entries.TryGetValue(entity, out var entry) ? AreaFollowerPortraits.CentreOf(entry.Button) : null;

    /// <summary>A follower frame's bar fills (in the original's pixels), whether its health bar is the poisoned one, and its red tint.</summary>
    internal static (int Health, int Fatigue, bool Poisoned, bool Tinted)? BarsForSelfTest(this AreaFollowerPortraits self, string entity) =>
        self._entries.TryGetValue(entity, out var entry)
            ? (entry.Health.Filled, entry.Fatigue.Filled, entry.Health.FillColor == AreaLifeBar.PoisonedHealthColor, entry.Tint.Visible)
            : null;

    /// <summary>ARC-UI-3060: how many rectangles each of a follower frame's two bars made by code in its last draw (<see cref="AreaThinBarCode"/>, under the HD option); 0 when it drew its art or nothing.</summary>
    internal static (int Health, int Fatigue)? BarCodeRectsForSelfTest(this AreaFollowerPortraits self, string entity) =>
        self._entries.TryGetValue(entity, out var entry) ? (entry.Health.CodeRectsForSelfTest, entry.Fatigue.CodeRectsForSelfTest) : null;

    /// <summary>A follower frame's art: the frame art drawn, the portrait texture (null none), the bars' art numbers, and its and
    /// the portrait's window rectangles.</summary>
    internal static (bool Frame, Texture2D? Portrait, int? HealthArt, int? FatigueArt, Rect2 Rect, Rect2 PortraitRect)? FrameForSelfTest(this AreaFollowerPortraits self, string entity) =>
        self._entries.TryGetValue(entity, out var entry)
            ? (entry.Frame.Texture is not null, entry.Portrait.Visible ? entry.Portrait.Texture : null, entry.Health.Art, entry.Fatigue.Art,
                entry.Button.GetGlobalRect(), entry.Portrait.GetGlobalRect())
            : null;

    /// <summary>Whether a follower's frame shows the letters that stand in without the frame's art.</summary>
    internal static bool InitialsShownForSelfTest(this AreaFollowerPortraits self, string entity) => self._entries.TryGetValue(entity, out var entry) && entry.Initials.Visible;

    internal static Vector2? MenuItemCentreForSelfTest(this AreaFollowerPortraits self, FollowerMenuItem item) =>
        self._menuRows.Where(row => row.Item == item).Select(row => (Vector2?)AreaFollowerPortraits.CentreOf(row.Row)).FirstOrDefault();

    /// <summary>ARC-UI-1736: a row of the open menu is greyed (FP8), null when no menu is open.</summary>
    internal static FollowerMenuRowState? MenuRowStateForSelfTest(this AreaFollowerPortraits self, FollowerMenuItem item) =>
        self._menuRows.Where(row => row.Item == item).Select(row => (FollowerMenuRowState?)(row.Greyed ? FollowerMenuRowState.Greyed : FollowerMenuRowState.Normal)).FirstOrDefault();

    /// <summary>ARC-UI-1786: the word an open menu's row draws, null when the row is not drawn (its message is missing).</summary>
    internal static string? MenuRowTextForSelfTest(this AreaFollowerPortraits self, FollowerMenuItem item) =>
        self._menuRows.Where(row => row.Item == item).Select(row => row.Row.GetChildren().OfType<AreaArtLabel>().FirstOrDefault()?.Text).FirstOrDefault();

    /// <summary>ARC-UI-1736: a menu row's size in the menu's own pixels (FP8: 118 × 15).</summary>
    internal static Vector2? MenuRowSizeForSelfTest(this AreaFollowerPortraits self, FollowerMenuItem item) => self._menuRows.Where(row => row.Item == item).Select(row => (Vector2?)row.Row.Size).FirstOrDefault();

    /// <summary>ARC-UI-1736: the open menu's rectangle on the screen and its rows' count (FP7, FP8).</summary>
    internal static (Rect2 Rect, int Rows, bool Art)? MenuForSelfTest(this AreaFollowerPortraits self) => self._menu.Visible ? (AreaFollowerPortraits.RectOf(self._menu), self._menuRows.Count, self._art.ContainsKey(AreaFollowerPanelRules.MenuArt)) : null;

    /// <summary>ARC-UI-1736: whether the panel is shown (the show/hide flag, FP5), the scroll offset, the followers' count and the show/hide button's and the arrows' art.</summary>
    internal static (bool Shown, int Offset, int Count, int? ToggleArt, int? UpArt, int? DownArt) PanelForSelfTest(this AreaFollowerPortraits self) =>
        (self._panelShown, self._offset, self._followers.Count, self._toggle is null ? null : AreaFollowerPanelRules.ToggleArt(self._panelShown),
            self._up is null ? null : AreaFollowerPanelRules.UpArtAt(self._offset), self._down is null ? null : AreaFollowerPanelRules.DownArtAt(self._offset, self._followers.Count));

    /// <summary>ARC-UI-1736: the screen centre of the show/hide button, the up arrow or the down arrow (null when it is not there).</summary>
    internal static Vector2? ButtonCentreForSelfTest(this AreaFollowerPortraits self, string which) =>
        (which switch { "toggle" => self._toggle, "up" => self._up, "down" => self._down, _ => null }) is { } button ? AreaFollowerPortraits.CentreOf(button) : null;

    /// <summary>ARC-UI-1785: the window rectangle (the original's pixels) of the show/hide button, the up arrow or the down arrow (null when it is not there).</summary>
    internal static Rect2? ButtonRectForSelfTest(this AreaFollowerPortraits self, string which) =>
        (which switch { "toggle" => self._toggle, "up" => self._up, "down" => self._down, _ => null }) is { } button ? new Rect2(button.Position, button.Size) : null;

    /// <summary>ARC-UI-2284: the window rectangle (device pixels, under the panel's scale) of the show/hide button, the up arrow or the down arrow (null when it is not there).</summary>
    internal static Rect2? ButtonScreenRectForSelfTest(this AreaFollowerPortraits self, string which) =>
        (which switch { "toggle" => self._toggle, "up" => self._up, "down" => self._down, _ => null }) is { } button ? AreaFollowerPortraits.RectOf(button) : null;

    /// <summary>ARC-UI-2284: gives the panel no art, as a panel that was made after the art was read and missed it (for the smoke).</summary>
    internal static void UnbindArtForSelfTest(this AreaFollowerPortraits self) => self.Bind(new Dictionary<int, Texture2D>());

    /// <summary>ARC-UI-1736: whether a button's art was drawn (the art read), by "toggle", "up", "down".</summary>
    internal static bool? ButtonArtForSelfTest(this AreaFollowerPortraits self, string which) =>
        which switch { "toggle" => self._toggle is null ? null : self._toggleArt?.Texture is not null, "up" => self._up is null ? null : self._upArt?.Texture is not null,
            "down" => self._down is null ? null : self._downArt?.Texture is not null, _ => null };

    /// <summary>The whole factor the panel is drawn at (the interface bars').</summary>
    internal static float ScaleForSelfTest(this AreaFollowerPortraits self) => self._root.Scale.X;

    /// <summary>ARC-UI-2510: the window position of the screen's top left the panel is drawn from (the self-test).</summary>
    internal static Vector2 OriginForSelfTest(this AreaFollowerPortraits self) => self._root.Position;

    /// <summary>ARC-UI-1817: the interface texture of an art number the panel was bound with (null without it), for the native smoke.</summary>
    internal static HdInterfaceTexture? TextureForSelfTest(this AreaFollowerPortraits self, int art) => self._art.GetValueOrDefault(art) as HdInterfaceTexture;
}
