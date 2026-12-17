using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaWorldMapArtView"/>; kept out of the player's game.</summary>
internal static class AreaWorldMapArtViewProbes
{
    /// <summary>A check forces the picture scale (null gives the window's own); the view keeps its centre and redraws.</summary>
    internal static void SetPixelsPerUnitForSelfTest(this AreaWorldMapArtView self, double? value)
    { self._pixelsPerUnitForSelfTest = value; self.FitPicture(); self.Redraw(); }

    internal static AreaTownMapPlan? TownPlanForSelfTest(this AreaWorldMapArtView self) => self._town?.Plan;

    internal static int TownTexturesForSelfTest(this AreaWorldMapArtView self) => self._townTextures.Count(pair => pair.Value is not null);

    /// <summary>Swaps the town's reveal (a whole map or the set of revealed tile bits) for a check of the fog's drawing; the view redraws.</summary>
    internal static void TownRevealForSelfTest(this AreaWorldMapArtView self, bool whole, Func<int, bool> revealed)
    {
        if (self._town is not { } town) return;
        self._town = town with { Plan = town.Plan with { Entry = town.Plan.Entry with { Whole = whole } }, CellRevealed = revealed };
        self.Redraw();
    }

    internal static (string West, string South)? ReadoutForSelfTest(this AreaWorldMapArtView self) => self._readoutPixel is { } pixel && self._map is { } map
        ? AreaWorldMapArtLayout.Readouts(pixel.X, pixel.Y, map.Data.Width, self._look!.Content.Offsets.Longitude, self._look.Content.Offsets.Latitude) : null;

    internal static IReadOnlyList<int> MarkersForSelfTest(this AreaWorldMapArtView self) => self._markers;

    /// <summary>The pointer at a window point of the 800 × 400 window, as a mouse move gives it (the readouts and the hover text follow).</summary>
    internal static void PointerForSelfTest(this AreaWorldMapArtView self, Vector2 windowPoint)
    { self._pointer = windowPoint; self.SetHovered(self.ButtonAt(windowPoint)); self.PointerOverView(windowPoint); }

    internal static AreaTownNotes? TownNotesForSelfTest(this AreaWorldMapArtView self) => self._town?.Notes;

    internal static AreaTownNotes? NotesForSelfTest(this AreaWorldMapArtView self, AreaWorldMapKind kind) => kind == AreaWorldMapKind.Map ? self._mapNotes : kind == AreaWorldMapKind.Continent ? self._continentNotes : self._town?.Notes;

    internal static void RedrawForSelfTest(this AreaWorldMapArtView self) => self._canvas?.QueueRedraw();

    internal static string NoteEditTextForSelfTest(this AreaWorldMapArtView self) => self._editText;

    internal static void SetNoteEditTextForSelfTest(this AreaWorldMapArtView self, string value) => self._editText = value;

    internal static int HoverNoteForSelfTest(this AreaWorldMapArtView self) => self._kind == AreaWorldMapKind.Town ? self._hoverArea : -1;

    /// <summary>A left press or release at a window point, as the mouse gives it.</summary>
    internal static void LeftForSelfTest(this AreaWorldMapArtView self, Vector2 windowPoint, bool pressed) =>
        self.MouseLeft(new InputEventMouseButton { Position = windowPoint, GlobalPosition = windowPoint, Pressed = pressed, ButtonIndex = MouseButton.Left });

    internal static void RightReleaseForSelfTest(this AreaWorldMapArtView self) => self.RightRelease();

    /// <summary>The screen point of a point of the 800 × 400 window, as the pointer gives it (the window is scaled and placed between the bars).</summary>
    internal static Vector2 WindowPointForSelfTest(this AreaWorldMapArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    /// <summary>A mouse move inside the view during a drag (the edge scroll of WM99).</summary>
    internal static void DragForSelfTest(this AreaWorldMapArtView self, Vector2 windowPoint)
    { self._pointer = windowPoint; if (self._dragging) self.DragEdgeScroll(windowPoint); }

    internal static void SetOffsetForSelfTest(this AreaWorldMapArtView self, (int X, int Y) offset)
    { self.FitPicture(); self._offset = AreaWorldMapArtLayout.Clamp(offset, self.MapMax); self.Redraw(); }

    /// <summary>ARC-UI-1197: the textures of the given art numbers that the window holds, every frame, with the art number of each (the native smoke).</summary>
    internal static IReadOnlyList<(int Art, HdInterfaceTexture Texture)> TexturesForSelfTest(this AreaWorldMapArtView self, IEnumerable<int> arts) =>
        self._look is null ? [] : [.. arts.Where(self._look.Art.ContainsKey).SelectMany(number => self._look.Art[number].OfType<HdInterfaceTexture>().Select(texture => (number, texture)))];

    internal static bool TravelButtonShownForSelfTest(this AreaWorldMapArtView self) => self.Shown(AreaWorldMapArtButton.Travel);
}
