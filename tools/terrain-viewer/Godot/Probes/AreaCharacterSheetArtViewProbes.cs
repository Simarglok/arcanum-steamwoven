using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCharacterSheetArtView"/>; kept out of the player's game.</summary>
internal static class AreaCharacterSheetArtViewProbes
{
    /// <summary>ARC-UI-3341: the kit faces the sheet's own buttons show now (the native smoke).</summary>
    internal static IReadOnlyList<AreaKitFaceLayer.Item> KitFacesForSelfTest(this AreaCharacterSheetArtView self) => self._kitFaces.ShownForSelfTest();

    /// <summary>ARC-UI-4488: the arts of the tabs (34, 35, 36) the last draw painted from the kit's dome and ring parts, not the pack's frames (the native smoke).</summary>
    internal static IReadOnlyList<int> KitTabsForSelfTest(this AreaCharacterSheetArtView self) => self._kitTabArts;

    /// <summary>ARC-UI-3341: the arts the kit could draw a face for (<see cref="SteamwovenKitTable.WindowFaces"/>) that the last draw painted from their own frames (the native smoke).</summary>
    internal static IReadOnlyList<int> OwnFaceArtsForSelfTest(this AreaCharacterSheetArtView self) => self._ownFaceArts;

    internal static AreaCharacterSheetView? ViewForSelfTest(this AreaCharacterSheetArtView self) => self.Visible ? self._view : null;

    internal static bool PortraitForSelfTest(this AreaCharacterSheetArtView self) => self.Visible && self._portrait is not null;

    /// <summary>ARC-UI-1791: whether the icon art of the view is held (the slot then shows it).</summary>
    internal static bool IconForSelfTest(this AreaCharacterSheetArtView self) => self.Visible && self._portrait is null && self._view?.IconArt is { } icon && self.Art(icon) is not null;

    internal static IReadOnlyList<AreaSheetText> TextsForSelfTest(this AreaCharacterSheetArtView self) => self._view is { } view && self._fonts is { } fonts
        ? AreaCharacterSheetArtLayout.Texts(view, self._texts, (font, text) => fonts.For(font).Font.Measure(text).Width) : [];

    /// <summary>The window position of a window-relative point of the sheet.</summary>
    internal static Vector2 PointForSelfTest(this AreaCharacterSheetArtView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    /// <summary>ARC-UI-2924: the button the pointer lights now (its kind and index), or null.</summary>
    internal static (string Kind, int Index)? HoveredForSelfTest(this AreaCharacterSheetArtView self) => self._hovered is { } hit ? (hit.Kind.ToString(), hit.Index) : null;

    /// <summary>ARC-DEV-3749: the arts of the buttons the pointer lights and holds now (the native smoke).</summary>
    internal static (int? Hovered, int? Held) PointerArtsForSelfTest(this AreaCharacterSheetArtView self) => (self._hovered is { } hit ? self.Place(hit).Art : null, self._press.Held is { } held ? self.Place(held).Art : null);

    /// <summary>ARC-UI-1195: the textures of the given art numbers that the sheet holds, every frame, with the art number of each (the native smoke).</summary>
    internal static IReadOnlyList<(int Art, HdInterfaceTexture Texture)> TexturesForSelfTest(this AreaCharacterSheetArtView self, IEnumerable<int> arts) =>
        [.. arts.Where(self._art.ContainsKey).SelectMany(number => self._art[number].OfType<HdInterfaceTexture>().Select(texture => (number, texture)))];
}
