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
/// only what the masked rule refuses (ink farther than one original pixel from the original's outline) is cleared, and a picture that loses more than <see cref="MostCut"/> of its ink that way is refused.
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
}
