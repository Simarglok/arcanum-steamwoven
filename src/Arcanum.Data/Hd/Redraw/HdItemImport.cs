using System.Text.Json;

namespace Arcanum.Data.Hd;

/// <summary>One line of an item plan: the original's file in <c>art/item/</c>, the palette slot it is drawn with and the local image that redraws it (path relative to the plan file).</summary>
public sealed record HdItemPlanItem(string Art, int Palette, string Image);

/// <summary>
/// The local plan of an item picture import (kind <c>arcanum-steamwoven-hd-item-plan</c>, schema 1): the pack id, the scale and the items. <c>hd_pack.py items-plan</c> writes it from a
/// folder of masters; the plan names no original pixel. (ARC-UI-6180)
/// </summary>
public sealed record HdItemPlan(string PackId, int Scale, IReadOnlyList<HdItemPlanItem> Items)
{
    public const string Kind = "arcanum-steamwoven-hd-item-plan";

    public static HdItemPlan Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.GetProperty("kind").GetString() != Kind || root.GetProperty("schema").GetInt32() != 1)
                throw new FormatException("not an item plan (kind, schema 1)");
            var packId = root.GetProperty("packId").GetString() ?? throw new FormatException("packId");
            var scale = root.GetProperty("scale").GetInt32();
            var items = root.GetProperty("items").EnumerateArray()
                .Select(item => new HdItemPlanItem(item.GetProperty("art").GetString() ?? throw new FormatException("art"), item.GetProperty("palette").GetInt32(),
                    item.GetProperty("image").GetString() ?? throw new FormatException("image"))).ToArray();
            if (items.Length == 0) throw new FormatException("no items");
            return new(packId, scale, items);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException) { throw new FormatException(error.Message, error); }
    }
}

/// <summary>The original's frame of an item picture as the game draws it: its file's identity (<see cref="HdInterfaceKey.Identity"/> of <c>art/item/&lt;file&gt;</c>), the palette slot in effect and the decoded pixels.</summary>
public sealed record HdItemLegacy(HdInterfaceArtIdentity Identity, int Palette, int Width, int Height, byte[] Rgba);

/// <summary>One item picture ready to write: <paramref name="Path"/> is <c>art/item/&lt;file&gt;</c>, <paramref name="Rgba"/> the redraw at exactly the pack's scale times the original's size,
/// <paramref name="Cut"/> how many of its pixels lay farther from the original's outline than the pack allows and were cleared.</summary>
public sealed record HdBuiltItem(string Path, HdItemLegacy Legacy, byte[] Rgba, int Cut);

/// <param name="Notes">Lines that are no failure: a file whose bytes another file of the plan has already brought.</param>
public sealed record HdItemBuild(IReadOnlyList<HdBuiltItem> Items, IReadOnlyList<string> Problems, IReadOnlyList<string> Notes)
{
    public bool Ok => Problems.Count == 0 && Items.Count > 0;
}

/// <summary>
/// Checks the redraws of item pictures against the originals the game holds and makes them ready for the pack. A picture is taken as it is, with its own alpha (the entry is <c>masked</c>);
/// only what the masked rule refuses (ink farther than one original pixel from the original's outline) is cleared. Refused is a picture that loses more than <see cref="MostCut"/> of its ink that way, and one where the clearing would show as a step (<see cref="LongestStep"/>, ARC-UI-6635).
/// </summary>
public static class HdItemImport
{
    public const double MostCut = 0.01;

    public static HdItemBuild Build(HdItemPlan plan, Func<string, int, HdItemLegacy?> legacy, Func<string, HdPngImage?> image)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(legacy); ArgumentNullException.ThrowIfNull(image);
        var built = new List<HdBuiltItem>(); var problems = new List<string>(); var notes = new List<string>();
        var named = new HashSet<(string, int)>(); var keys = new Dictionary<(string, int), HdBuiltItem>();
        foreach (var item in plan.Items)
        {
            var label = $"{item.Art} palette {item.Palette}";
            if (!HdItemKey.TryPath(item.Art, out var path) || item.Palette is < 0 or > 3) { problems.Add($"{label}: not an item picture (a file name in art/item/ and a palette 0..3)"); continue; }
            if (!named.Add((path, item.Palette))) { problems.Add($"{label}: listed twice"); continue; }
            if (legacy(path, item.Palette) is not { } original) { problems.Add($"{label}: the original is not in the game or does not read"); continue; }
            if (original.Palette != item.Palette) { problems.Add($"{label}: the original has no such palette (it is drawn with {original.Palette})"); continue; }
            if (image(item.Image) is not { } picture) { problems.Add($"{label}: image {Path.GetFileName(item.Image)} not read"); continue; }
            var (width, height) = (original.Width * plan.Scale, original.Height * plan.Scale);
            if (picture.Width != width || picture.Height != height) { problems.Add($"{label}: image is {picture.Width}x{picture.Height}, expected {width}x{height}"); continue; }
            var rgba = (byte[])picture.Rgba.Clone();
            var (ink, cut) = HdAlphaCheck.CutToMasked(rgba, original.Rgba, original.Width, original.Height, plan.Scale);
            if (ink == 0) { problems.Add($"{label}: the picture is empty"); continue; }
            if (cut > ink * MostCut) { problems.Add($"{label}: {cut} of {ink} pixels lie outside the original's outline: another picture, or badly registered"); continue; }
            var step = LongestStep(picture.Rgba, rgba, width, height);
            if (step.Length >= plan.Scale)
            {
                problems.Add($"{label}: the cut at the original's outline would leave a step of {step.Length} picture pixels at original pixel {step.X / plan.Scale},{step.Y / plan.Scale}; bring the edge inside (item_batch.py edge)");
                continue;
            }
            var made = new HdBuiltItem(path, original, rgba, cut);
            // Two names of one file are one entry: the pack's key is the file's content.
            if (keys.TryGetValue((original.Identity.PayloadSha256, original.Palette), out var first))
            {
                if (first.Rgba.AsSpan().SequenceEqual(rgba)) notes.Add($"{label}: the same file as {first.Path}, written once");
                else problems.Add($"{label}: the same file as {first.Path}, with another picture");
                continue;
            }
            keys.Add((original.Identity.PayloadSha256, original.Palette), made);
            built.Add(made);
        }
        return new(built, problems, notes);
    }

    /// <summary>The longest patch of cleared ink the eye can miss: connected pixels (8 neighbours) at least half opaque in <paramref name="before"/> and gone in <paramref name="after"/>. The length is the
    /// longer side of its bounding box in picture pixels, 0 without such a patch; the place is the middle of the box. The clearing follows the original's pixels, so a patch one of them long is a stair in a
    /// slanted edge or a blunt end on a thin tip; fainter ink and single pixels go unseen. (ARC-UI-6635)</summary>
    internal static (int Length, int X, int Y) LongestStep(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, int width, int height)
    {
        var gone = new bool[width * height];
        for (var i = 0; i < gone.Length; i++) gone[i] = before[i * 4 + 3] >= 128 && after[i * 4 + 3] == 0;
        var longest = (Length: 0, X: 0, Y: 0);
        var open = new Stack<int>();
        for (var start = 0; start < gone.Length; start++)
        {
            if (!gone[start]) continue;
            gone[start] = false;
            open.Push(start);
            int left = width, right = -1, top = height, bottom = -1;
            while (open.TryPop(out var at))
            {
                int x = at % width, y = at / width;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                for (var ny = Math.Max(y - 1, 0); ny <= Math.Min(y + 1, height - 1); ny++)
                for (var nx = Math.Max(x - 1, 0); nx <= Math.Min(x + 1, width - 1); nx++)
                {
                    if (!gone[ny * width + nx]) continue;
                    gone[ny * width + nx] = false;
                    open.Push(ny * width + nx);
                }
            }
            var length = Math.Max(right - left, bottom - top) + 1;
            if (length > longest.Length) longest = (length, (left + right) / 2, (top + bottom) / 2);
        }
        return longest;
    }
}
