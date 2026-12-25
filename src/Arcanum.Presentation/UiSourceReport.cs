using System.Runtime.CompilerServices;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>ARC-UI-4215: where a drawn interface element comes from: a part of the baked kit, a plain stand-in for a kit part the set lacks, the HD pack's frame of an original art, or the Legacy frame.</summary>
public enum UiElementSource { Kit, StandIn, Pack, Legacy }

/// <summary>One drawn element: its source, the kit part id or the art it stands for, the window it is counted in and its rectangle in viewport pixels.</summary>
public sealed record UiSourceElement(UiElementSource Source, string Label, string Window, float X, float Y, float Width, float Height);

/// <summary>One open window of the summary: <paramref name="KitBackground"/> is null where the kit's tables define none for it; <paramref name="Reason"/> says why one that is defined does not show.</summary>
public sealed record UiSourceWindow(string Name, bool? KitBackground, string? Reason = null);

/// <summary>
/// ARC-UI-4215: the names of the art frames the viewer read, filled by the loaders themselves (<see cref="AreaInterfaceArt"/> and the portrait, world map and town map redraws), so the source overlay can label a drawn
/// frame with the original's art number. Weak: a frame nobody holds drops out.
/// </summary>
public static class UiSourceArtNames
{
    private static readonly ConditionalWeakTable<AreaInterfaceFrame, string> Names = new();

    public static AreaInterfaceFrame Note(AreaInterfaceFrame frame, string name)
    {
        Names.AddOrUpdate(frame, name);
        return frame;
    }

    /// <summary>The label of one frame of an interface art: <c>art 221</c>, or its file name where it has no number; <c>#i</c> names a frame after the first.</summary>
    public static string ArtLabel(int number, string fileName, int index) => (number > 0 ? $"art {number}" : fileName) + (index > 0 ? $" #{index}" : "");

    public static string Of(AreaInterfaceFrame frame) => Names.TryGetValue(frame, out var name) ? name : $"frame {frame.Width}x{frame.Height}";
}

/// <summary>
/// ARC-UI-4215: the Godot-free rules of the source overlay. It keeps no list of its own: the kit's parts and windows are those of <see cref="SteamwovenKitTable"/>, the set read from the baked manifests and
/// the skip reasons of ARC-DEV-3475 (<see cref="SteamwovenKitSkips"/>).
/// </summary>
public static class UiSourceReport
{
    /// <summary>The source of a drawn element from what the draw path knows: a kit part id, a stand-in's name, else an art frame the HD pack draws or not.</summary>
    public static UiElementSource Source(string? kitPart, string? standIn, bool packDraws) =>
        kitPart is not null ? UiElementSource.Kit : standIn is not null ? UiElementSource.StandIn : packDraws ? UiElementSource.Pack : UiElementSource.Legacy;

    public static string Name(UiElementSource source) => source switch
    {
        UiElementSource.Kit => "kit",
        UiElementSource.StandIn => "stand-in",
        UiElementSource.Pack => "HD pack",
        _ => "Legacy",
    };

    /// <summary>
    /// A covered window's background: shown or not, and why not. <paramref name="shown"/> is what the viewer draws now; the reason is the composer's list of the pieces the set lacks or holds at another size, the character
    /// window's missing fixtures (it is drawn from the kit whole or not at all), the paper <paramref name="sheet"/> (its background art) the reading window needs, and else the reason the runtime logged for a piece that did not load.
    /// </summary>
    public static UiSourceWindow Window(SteamwovenHudPlan plan, SteamwovenKitSet? set, SteamwovenKitWindow window, bool shown, Func<string, SteamwovenStep, string?>? skipReason = null, int? sheet = null)
    {
        var name = $"{window} window";
        if (shown) return new(name, true);
        if (set is null) return new(name, false, "no kit set at this step");
        var missing = SteamwovenKitComposer.Background(plan, set, window).Missing.ToList();
        if (missing.Count == 0 && SteamwovenKitTable.NeedsEveryPart(window))
            missing = [.. SteamwovenKitTable.PartsOf(window).Where(id => SteamwovenKitComposer.Fixture(set, id) is null)];
        // ARC-UI-3034: the paper the reading window needs with its background.
        var paper = sheet is { } art ? SteamwovenKitTable.SheetsOf(window).GetValueOrDefault(art)?.Part : null;
        if (missing.Count == 0 && paper is not null && SteamwovenKitComposer.Sheet(set, sheet!.Value) is null) missing = [paper];
        if (missing.Count == 0 && skipReason is not null)
            missing = [.. SteamwovenKitTable.Windows[window].Pieces.Select(piece => piece.Part).Concat(paper is null ? [] : new[] { paper }).Where(part => skipReason(part, set.Step) is not null).Select(part => $"{part} ({skipReason(part, set.Step)})")];
        return new(name, false, Reasons(set, missing));
    }

    /// <summary>A HUD strip: drawn from the kit, or why not (the composer's missing parts).</summary>
    public static UiSourceWindow Strip(SteamwovenHudPlan plan, SteamwovenKitSet? set, AreaBarStrip strip, bool shown)
    {
        var name = $"HUD {strip.ToString().ToLowerInvariant()} strip";
        if (shown) return new(name, true);
        return set is null ? new(name, false, "no kit set at this step") : new(name, false, Reasons(set, SteamwovenKitComposer.Strip(plan, set, strip).Missing));
    }

    /// <summary>The composer's missing entries in words: <c>id: missing piece</c>, <c>id: wrong size</c>, or <c>id: left out of the set</c> where the manifest listed it and the read refused it; at most three, then how many more.</summary>
    public static string Reasons(SteamwovenKitSet set, IReadOnlyList<string> missing)
    {
        if (missing.Count == 0) return "not drawn (no part named)";
        var words = missing.Select(entry =>
        {
            var at = entry.IndexOf(" (", StringComparison.Ordinal);
            if (at >= 0) return $"{entry[..at]}: {entry[(at + 2)..^1]}";
            return set.LeftOut.Contains(entry) ? $"{entry}: left out of the set (wrong size or no file)" : $"{entry}: missing piece";
        }).ToList();
        return string.Join(", ", words.Take(3)) + (words.Count > 3 ? $" and {words.Count - 3} more" : "");
    }

    /// <summary>Joins the touching copies of one grid part (a cell grid is drawn well by well) into one element; every other element is kept, exact repeats once.</summary>
    public static IReadOnlyList<UiSourceElement> Merge(IEnumerable<UiSourceElement> elements)
    {
        var result = new List<UiSourceElement>();
        var grids = new List<UiSourceElement>();
        foreach (var element in elements.Distinct())
            (element.Label.StartsWith("grid.", StringComparison.Ordinal) ? grids : result).Add(element);
        for (var merged = true; merged;)
        {
            merged = false;
            for (var i = 0; i < grids.Count; i++)
                for (var j = grids.Count - 1; j > i; j--)
                {
                    var (a, b) = (grids[i], grids[j]);
                    if (a.Source != b.Source || a.Label != b.Label || a.Window != b.Window || !Touch(a, b)) continue;
                    var (x, y) = (Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
                    grids[i] = a with { X = x, Y = y, Width = Math.Max(a.X + a.Width, b.X + b.Width) - x, Height = Math.Max(a.Y + a.Height, b.Y + b.Height) - y };
                    grids.RemoveAt(j);
                    merged = true;
                }
        }
        result.AddRange(grids);
        return result;
    }

    private static bool Touch(UiSourceElement a, UiSourceElement b) =>
        a.X <= b.X + b.Width + 2 && b.X <= a.X + a.Width + 2 && a.Y <= b.Y + b.Height + 2 && b.Y <= a.Y + a.Height + 2;

    /// <summary>
    /// The summary's lines: one per window (its kit background and the counts of the elements counted in it), then a line of counts for every other group that drew something (the HUD, a panel with no kit window).
    /// </summary>
    public static IReadOnlyList<string> Summary(IReadOnlyList<UiSourceWindow> windows, IReadOnlyList<UiSourceElement> elements)
    {
        string Counts(string group)
        {
            int Of(UiElementSource source) => elements.Count(element => element.Window == group && element.Source == source);
            return $"kit {Of(UiElementSource.Kit)}, stand-in {Of(UiElementSource.StandIn)}, pack {Of(UiElementSource.Pack)}, Legacy {Of(UiElementSource.Legacy)}";
        }
        var lines = new List<string>();
        foreach (var window in windows)
        {
            var background = window.KitBackground switch { true => "kit background: yes", false => $"kit background: NO ({window.Reason})", _ => "no kit background defined" };
            // The HUD's two strips share one line of counts, below them.
            lines.Add(window.Name.StartsWith("HUD ", StringComparison.Ordinal) ? $"{window.Name}: {background}" : $"{window.Name}: {background} | {Counts(window.Name)}");
        }
        foreach (var group in elements.Select(element => element.Window).Distinct().Where(group => windows.All(window => window.Name != group)).Order(StringComparer.Ordinal))
            lines.Add($"{group}: {Counts(group)}");
        return lines;
    }
}
