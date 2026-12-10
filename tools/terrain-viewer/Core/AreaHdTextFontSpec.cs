using Arcanum.Session.Launcher;

namespace Arcanum.TerrainViewer.Core;

/// <summary>ARC-UI-4332: one face of the HD text font choice: where its file is in the repository (<see cref="Folder"/>, <see cref="FileName"/>) and in a package (<see cref="PackagedName"/>, a .bin so Godot
/// does not import it), its weight axis (null for a static face) and its size, the em in original pixels at which the face sets the pilot's sample texts as wide as the original does
/// (<c>docs/ui/hd-text-fonts-pilot.md</c>, #4246).</summary>
public sealed record AreaHdTextFontSpec(HdTextFontChoice Choice, string Folder, string FileName, string PackagedName, int? Weight, double Em)
{
    /// <summary>The faces, in the order of the launcher row; <see cref="HdTextFontChoice.OldHdFont"/> has none (the pack's redrawn bitmap font draws).</summary>
    public static readonly IReadOnlyList<AreaHdTextFontSpec> All =
    [
        new(HdTextFontChoice.Alegreya, "alegreya", "Alegreya[wght].ttf", "alegreya-wght.bin", 600, 12.4),
        new(HdTextFontChoice.CantoraOne, "cantora", "CantoraOne-Regular.ttf", "cantora-regular.bin", null, 12.3),
        new(HdTextFontChoice.YrsaSemiBold, "yrsa", "Yrsa[wght].ttf", "yrsa-wght.bin", 600, 12.8),
        new(HdTextFontChoice.GentiumBookPlusBold, "gentium", "GentiumBookPlus-Bold.ttf", "gentium-bold.bin", null, 11.4),
        new(HdTextFontChoice.GrenzeSemiBold, "grenze", "Grenze[wght].ttf", "grenze-wght.bin", 600, 13.6),
    ];

    /// <summary>The face of <paramref name="choice"/>; null for the old HD font.</summary>
    public static AreaHdTextFontSpec? For(HdTextFontChoice choice) => All.FirstOrDefault(spec => spec.Choice == choice);

    /// <summary>The package folder the files are copied into and the res:// folder the viewer reads them from.</summary>
    public const string PackageFolder = "hd-text";
}
