namespace Arcanum.Presentation.Steamwoven;

/// <summary>
/// The gauges the viewer lays out by a value, by the original art each stands for: the kit part and its master size (3.6 master px a unit of the 800 × 600 screen, rounded to the kit's grid). A part is stretched over the art's own rectangle,
/// so the place, the size and the steps of the value stay the original's. The parts of one picture (<see cref="Groups"/>) come from the kit together or not at all. (ARC-UI-6768)
/// </summary>
public static class KitGauges
{
    /// <summary>The scroll thumb's cap, one-unit middle and foot.</summary>
    public static IReadOnlyList<int> Thumb { get; } = [AreaCharacterSheetSchemesLayout.ThumbTopArt, AreaCharacterSheetSchemesLayout.ThumbMiddleArt, AreaCharacterSheetSchemesLayout.ThumbBottomArt];

    /// <summary>The liquids of the health and fatigue vials and the empty glass over them.</summary>
    public static IReadOnlyList<int> Vials { get; } = [AreaGameBarLayout.HealthVialArt, AreaGameBarLayout.PoisonedVialArt, AreaGameBarLayout.FatigueVialArt, AreaGameBarLayout.EmptyVialArt];

    /// <summary>The bars of the hovered critter in the message window, full and empty: health, fatigue, poisoned health.</summary>
    public const int HealthFull = 463, HealthEmpty = 464, FatigueFull = 465, FatigueEmpty = 466, PoisonedFull = 665, PoisonedEmpty = 666;

    /// <summary>The six arts of those bars.</summary>
    public static IReadOnlyList<int> HoverBars { get; } = [HealthFull, HealthEmpty, FatigueFull, FatigueEmpty, PoisonedFull, PoisonedEmpty];

    /// <summary>The size of a hover bar's art.</summary>
    public const int HoverBarWidth = 235, HoverBarHeight = 11;

    /// <summary>The load screen's watch: all frames of its art in one part, so many in a row. (Owner decision 2026-12-31)</summary>
    public const int WatchArt = AreaTransitionScreen.IndicatorArt, WatchFrames = 30, WatchColumns = 6;

    public static IReadOnlyDictionary<int, SteamwovenKitFlatSpec> Parts { get; } = new Dictionary<int, SteamwovenKitFlatSpec>
    {
        [AreaClockLayout.NeedleArt] = new("gauge.timepnts", 18, 102),
        [AreaCharacterSheetSchemesLayout.ThumbTopArt] = new("gauge.scrllslidet", 42, 18),
        [AreaCharacterSheetSchemesLayout.ThumbMiddleArt] = new("gauge.scrllslidem1", 42, 6),
        [AreaCharacterSheetSchemesLayout.ThumbBottomArt] = new("gauge.scrllslideb", 42, 24),
        [AreaCharacterSheetArtLayout.AptitudeArt] = new("gauge.mt_apt", 48, 24),
        [AreaMenuArtLayout.BarArt] = new("gauge.skilgauge", 432, 96),
        [AreaGameBarLayout.HealthVialArt] = new("gauge.redvial", 102, 348),
        [AreaGameBarLayout.PoisonedVialArt] = new("gauge.yelovial", 102, 348),
        [AreaGameBarLayout.FatigueVialArt] = new("gauge.bluvial", 102, 348),
        [AreaGameBarLayout.EmptyVialArt] = new("gauge.clrvial", 120, 324),
        [WatchArt] = new("hardware.loadwatch", 864, 900),
        [HealthFull] = new("gauge.meshealthbar_full", 846, 42),
        [HealthEmpty] = new("gauge.meshealthbar_empty", 846, 42),
        [FatigueFull] = new("gauge.mesfatiguebar_full", 846, 42),
        [FatigueEmpty] = new("gauge.mesfatiguebar_empty", 846, 42),
        [PoisonedFull] = new("gauge.mespoisonedbar_full", 846, 42),
        [PoisonedEmpty] = new("gauge.mespoisonedbar_empty", 846, 42),
    };

    public static IReadOnlyList<IReadOnlyList<int>> Groups { get; } = [Thumb, Vials, HoverBars];

    /// <summary>The set's part for <paramref name="art"/>, or null when the art is no gauge or the set lacks it, or one of its group, at the table's size.</summary>
    public static SteamwovenKitPart? Of(SteamwovenKitSet set, int art)
    {
        if (!Parts.ContainsKey(art)) return null;
        if (Groups.FirstOrDefault(group => group.Contains(art)) is { } together && together.Any(other => Held(set, other) is null)) return null;
        return Held(set, art);
    }

    private static SteamwovenKitPart? Held(SteamwovenKitSet set, int art)
    {
        var spec = Parts[art];
        if (!set.TryGet(spec.Part, out var part)) { set.Skips?.Report(spec.Part, set.Step, "not in the set"); return null; }
        if (part.Width == SteamwovenGrid.BakedLength(spec.MasterWidth, set.Step) && part.Height == SteamwovenGrid.BakedLength(spec.MasterHeight, set.Step)) return part;
        set.Skips?.Report(spec.Part, set.Step, "wrong size");
        return null;
    }
}
