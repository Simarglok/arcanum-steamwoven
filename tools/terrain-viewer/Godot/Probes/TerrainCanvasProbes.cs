using Arcanum.Data.Area;
using Arcanum.Data.Hd;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="TerrainCanvas"/>; kept out of the player's game.</summary>
internal static class TerrainCanvasProbes
{
    /// <summary>The highlight command drawn by the current submission (smoke seam), or null.</summary>
    internal static AreaDrawCommand? AreaHighlightDrawnForSelfTest(this TerrainCanvas self) => self.Current(ref self._areaHighlightDrawn);

    /// <summary>ARC-RENDER-5610: how the current submission draws the hero: its command and the light its colours are multiplied by (null: not drawn).</summary>
    internal static (AreaDrawCommand Command, Color Light)? HeroDrawnForSelfTest(this TerrainCanvas self)
    {
        self.EnsureAreaView();
        return self._areaItems.Take(self._areaActive).FirstOrDefault(item => item.Visible && item.Actor is not null) is { Command: { } command } hero ? (command, hero.Ambient) : null;
    }

    /// <summary>The ring commands drawn by the current submission (smoke seam), or null for a ring not drawn.</summary>
    internal static (AreaDrawCommand? Under, AreaDrawCommand? Over) AreaRingDrawnForSelfTest(this TerrainCanvas self) => self.Current(ref self._areaRingDrawn);

    /// <summary>The hover rings the current submission draws by rule, the under one first: command, picture and tint; none with HD off (ARC-UI-6872).</summary>
    internal static IReadOnlyList<(AreaDrawCommand Command, int Picture, Color Tint)> AreaRingsByRuleForSelfTest(this TerrainCanvas self)
    {
        self.EnsureAreaView();
        var pictures = self._ringPictures._textures ?? [];
        return [.. self._areaItems.Take(self._areaActive).Where(item => item is { Visible: true, HdScale: AreaHoverRingDrawn.Scale, Command: { Additive: true, Unlit: true, Identity: null } }
            && Array.IndexOf(pictures, item.FrameTexture) >= 0).Select(item => (item.Command!, Array.IndexOf(pictures, item.FrameTexture), item.Ambient))];
    }

    /// <summary>ARC-DEV-335 smoke seams: the lighting with the hero's carried light of the last submission (null: none) and the hero's placement.</summary>
    internal static AreaLocalLighting? AreaCarriedForSelfTest(this TerrainCanvas self) => self.Current(ref self._areaCarriedNow);

    /// <summary>ARC-RENDER-3427 smoke seam: the carried lattice's lighter texture of the last submission and its size (null: none).</summary>
    internal static (ImageTexture Lighter, Vector2I Size)? AreaCarriedTextureForSelfTest(this TerrainCanvas self)
    {
            self.EnsureAreaView();
            return self._areaCarriedBinding is { } shown && self._areaCarriedLattice is { } held ? (shown.Lighter, held.Size) : null;
        }

    /// <summary>The world destinations of the drawn character and object items, in draw order, as
    /// a count and a SHA-256 prefix (ARC-UI-006 invariance: equal under Legacy and HD).</summary>
    internal static string DrawnDestinationsForSelfTest(this TerrainCanvas self)
    {
        self.EnsureAreaView();
        var items = self.ChildList().OfType<AreaDrawItem>().Where(item => item.Visible && item.Command?.Identity is not null).ToArray();
        var text = string.Join(";", items.Select(item => $"{item.Command!.Identity}@{item.Command.Destination.X},{item.Command.Destination.Y},{item.Command.Destination.Width},{item.Command.Destination.Height}"));
        return $"{items.Length} items {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16]}";
    }
}
