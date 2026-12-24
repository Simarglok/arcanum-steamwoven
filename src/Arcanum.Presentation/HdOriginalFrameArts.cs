using Arcanum.Data.Hd;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-5252 (SWI-RUN-3): the interface arts whose HD pack frame redraws the symbol with shapes the original does not show. With no kit part such an art falls back straight to its
/// original frame: <see cref="AreaInterfaceArt"/> gives its frames no HD pack question, so no drawing path can bind the pack's redraw. Nothing draws these arts
/// today (census status <c>unused</c>); the rule waits for a future reader. Godot-free.
/// </summary>
public static class HdOriginalFrameArts
{
    /// <summary>The arts by their <c>interface.mes</c> number and file name: the two 16 × 16 emblems, whose redraws turn the original's few cells into a toothed gear with a
    /// wrench (129) and a detailed key (130).</summary>
    public static IReadOnlyDictionary<int, string> Arts { get; } = new Dictionary<int, string> { [129] = "tech_sk_small.art", [130] = "comm_sk_small.art" };

    private static readonly HashSet<string> Paths = [.. Arts.Values.Select(HdInterfaceKey.Path)];

    /// <summary>True when the interface art of this file name (any case) draws its original frame instead of the HD pack's.</summary>
    public static bool Contains(string fileName) => Paths.Contains(HdInterfaceKey.Path(fileName));
}
