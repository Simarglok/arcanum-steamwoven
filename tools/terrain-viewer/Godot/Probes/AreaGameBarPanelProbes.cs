using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaGameBarPanel"/>; kept out of the player's game.</summary>
internal static class AreaGameBarPanelProbes
{
    /// <summary>ARC-UI-1111: the clock window's last draw: its slices, whether the needle was drawn and the moon art in use.</summary>
    internal static (IReadOnlyList<AreaClockSlice> Slices, bool Needle, int? MoonArt) ClockForSelfTest(this AreaGameBarPanel self) => (self._clock.SlicesForSelfTest, self._clock.NeedleForSelfTest, self._clock.MoonArtForSelfTest());

    /// <summary>The clock window's centre on the screen (its hit area), for the self-test.</summary>
    internal static Vector2 ClockCentreForSelfTest(this AreaGameBarPanel self) => self._clock.GetGlobalRect().GetCenter();

    internal static Rect2 ClockRectForSelfTest(this AreaGameBarPanel self) => self._clock.GetGlobalRect();

    /// <summary>Hides the clock window to see the strip's art under it (the graphics report's "before"); a hidden window takes no pointer.</summary>
    internal static bool ClockShownForSelfTest(this AreaGameBarPanel self) => self._clock.Visible;

    internal static void SetClockShownForSelfTest(this AreaGameBarPanel self, bool value) => self._clock.Visible = value;

    internal static string HoverTextForSelfTest(this AreaGameBarPanel self) => self._messageLog.HoverTextForSelfTest();

    /// <summary>The pointer has rested for <paramref name="milliseconds"/> since the motion just pushed (one poll finds the motion, the next one the rest), counted from the motion's own time and not from the clock (#6671), with no frame between (a frame can take the hover away). False when that is no rest yet, or none is waited for.</summary>
    internal static bool RestForSelfTest(this AreaGameBarPanel self, long milliseconds = Arcanum.Presentation.Hud.PointerRest.RestMilliseconds)
    {
        if (self._pointerRest.MovedAt is not { } moved) return false;
        var told = false;
        void Tell(int x, int y) => told = true;
        self.PointerRested += Tell;
        try { self.TellRest(moved); self.TellRest(moved + milliseconds); }
        finally { self.PointerRested -= Tell; }
        return told;
    }

    /// <summary>The message window's hovered portrait (its texture, null none).</summary>
    internal static (Texture2D? Image, Rect2 Rect) HoverPortraitForSelfTest(this AreaGameBarPanel self) => (self._hoverImage.Visible ? self._hoverImage.Texture : null, self._hoverImage.GetGlobalRect());

    /// <summary>ARC-UI-1364: the art number a button was last drawn with (its lit or map-face art included), -1 when it drew none.</summary>
    internal static int ArtForSelfTest(this AreaGameBarPanel self, AreaBarButton button) => self._buttons.TryGetValue(button, out var rect) && rect.HasMeta(AreaGameBarPanel.ArtMeta) ? (int)rect.GetMeta(AreaGameBarPanel.ArtMeta) : -1;

    internal static int FrameForSelfTest(this AreaGameBarPanel self, AreaBarButton button) => self._buttons.TryGetValue(button, out var rect) && rect.HasMeta(AreaGameBarPanel.FrameMeta) ? (int)rect.GetMeta(AreaGameBarPanel.FrameMeta) : -1;

    internal static Vector2 ButtonCentreForSelfTest(this AreaGameBarPanel self, AreaBarButton button) => self._buttons[button].GetGlobalRect().GetCenter();

    internal static Rect2 StripRectForSelfTest(this AreaGameBarPanel self, AreaBarStrip strip) => self._strips[strip].GetGlobalRect();

    /// <summary>ARC-UI-2461: the kit layers a button draws now (the face, the glyph and the look's overlay), for the self-test; empty for a button the pack draws.</summary>
    internal static IReadOnlyList<Texture2D> KitButtonForSelfTest(this AreaGameBarPanel self, AreaBarButton button) =>
        self._buttons.TryGetValue(button, out var rect) && rect.HasMeta(AreaGameBarPanel.KitMeta)
            ? [.. new[] { rect.Texture, AreaGameBarPanel.KitLayerTexture(rect, "KitGlyph"), AreaGameBarPanel.KitLayerTexture(rect, "KitOverlay") }.Where(texture => texture is not null).Select(texture => texture!)]
            : [];

    /// <summary>ARC-UI-3096: two points of a button in window pixels through its transform, for the kit smoke's pixel readback: its middle (where a glyph stands) and one near its top-left corner (the plate only).</summary>
    internal static (Vector2 Middle, Vector2 Corner) KitButtonProbesForSelfTest(this AreaGameBarPanel self, AreaBarButton button)
    {
        var rect = self._buttons[button];
        return (rect.GetGlobalTransform() * (rect.Size * 0.5f), rect.GetGlobalTransform() * (rect.Size * 0.12f));
    }

    internal static IReadOnlyList<(AreaExperiencePiece Piece, int Width)> ExperienceForSelfTest(this AreaGameBarPanel self) => self._experience.DrawnForSelfTest;

    /// <summary>ARC-UI-3060: the rectangles the last experience draw made by code for the remainder piece (under the HD option).</summary>
    internal static int ExperienceCodeRectsForSelfTest(this AreaGameBarPanel self) => self._experience.CodeRectsForSelfTest;

    internal static bool ExperienceShownForSelfTest(this AreaGameBarPanel self) => self._experience.Visible;

    internal static void SetExperienceShownForSelfTest(this AreaGameBarPanel self, bool value) => self._experience.Visible = value;

    /// <summary>ARC-UI-2576: the family the backdrop is for (null: none asked) and the views of its kit pieces that show now, with the pixel size of each one's texture.</summary>
    internal static (SteamwovenBackdropFamily? Family, IReadOnlyList<(Vector2 Position, Vector2I Pixels)> Shown) BackdropForSelfTest(this AreaGameBarPanel self) =>
        (self._backdropFamily, [.. self._backdrops.Where(backdrop => backdrop.Visible).Select(backdrop => (backdrop.Position, backdrop.PixelSizeForSelfTest()))]);

    /// <summary>ARC-UI-3143: the bar rectangles of the Steamwoven layout (the self-test reads their places).</summary>
    internal static IReadOnlyList<ColorRect> BarsForSelfTest(this AreaGameBarPanel self) => self._barRects;

    /// <summary>ARC-UI-3143: true while the bars that leave the world out of the frame are shown (the Steamwoven layout draws them).</summary>
    internal static bool BarsShownForSelfTest(this AreaGameBarPanel self) => self._bars.Visible;

    /// <summary>ARC-UI-3143: true while the open menu window's layer (the dim of the world and the kit background) is shown.</summary>
    internal static bool BackdropShownForSelfTest(this AreaGameBarPanel self) => self._backdropLayer.Visible;

    /// <summary>ARC-UI-2461: the backdrop nodes now shown: visible, position, size and the pixel size of the texture (a kit piece is its baked size), for the self-test.</summary>
    internal static IReadOnlyList<(bool Visible, Vector2 Position, Vector2 Size, Vector2I Pixels, CanvasItem.TextureFilterEnum Filter)> BackdropsForSelfTest(this AreaGameBarPanel self) =>
        [.. self._backdrops.Select(backdrop => (backdrop.Visible, backdrop.Position, backdrop.Size, backdrop.PixelSizeForSelfTest(), backdrop.TextureFilter))];

    /// <summary>ARC-UI-2461: the kit parts drawn for the strips and the open window's background now, for the self-test (empty: the pack's art).</summary>
    internal static (SteamwovenKitStripPlan? Top, SteamwovenKitStripPlan? Bottom, IReadOnlyList<SteamwovenKitDraw> Background, SteamwovenKitView Boards) KitForSelfTest(this AreaGameBarPanel self) =>
        (self._kitStrips[AreaBarStrip.Top], self._kitStrips[AreaBarStrip.Bottom], self._kitBackground, self._kitBoards);

    /// <summary>ARC-UI-5347: the view of the soft shadows outside the strips' ends, for the self-test.</summary>
    internal static SteamwovenKitView KitShadowsForSelfTest(this AreaGameBarPanel self) => self._kitShadows;

    /// <summary>ARC-UI-2890: the rectangles of the world dimmed now (empty with no menu open), for the self-test.</summary>
    internal static IReadOnlyList<Rect2> DimmedWorldForSelfTest(this AreaGameBarPanel self) => [.. self._dim.Where(dim => dim.Visible).Select(dim => new Rect2(dim.Position, dim.Size))];
}
