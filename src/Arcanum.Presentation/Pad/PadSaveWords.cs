using System.Globalization;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The running game as a save of it would say it.</summary>
public sealed record PadSaveNow(string Hero, int Level, string Place, string Time, string Date)
{
    public static PadSaveNow Of(GameSaveSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var time = AreaSaveList.GameTime(summary.GameTime);
        return new(summary.HeroName, summary.Level, summary.Location, time, time.Split(' ')[0]);
    }

    // Two lines of a plate over the keys.
    private const int Longest = 48;

    /// <summary>Names for a new save that are ready to take; one that is longer than its plate is left out.</summary>
    public IReadOnlyList<string> Names => [.. new[] { string.Create(CultureInfo.InvariantCulture, $"{Hero}, level {Level}"), $"{Hero}, {Date}", Place }.Where(name => name.Length <= Longest).Distinct()];
}

/// <summary>What the pages of the pad tell of a save: its picture and its facts.</summary>
public static class PadSaveWords
{
    public const double TextSize = 24, Line = TextSize * PadPicture.LinePitch + 2;
    private const string PictureName = "save picture ";

    /// <summary>The name of a save's picture for the canvas.</summary>
    public static string PictureOf(GameSaveEntry save) => PictureName + save.Name;
    /// <summary>The save whose picture this is; null when it is another one.</summary>
    public static string? SaveOf(string picture) => picture.StartsWith(PictureName, StringComparison.Ordinal) ? picture[PictureName.Length..] : null;

    /// <summary>The picture of the save in a box of that size; a save without one leaves it dark.</summary>
    public static PadElement Picture(GameSaveEntry save, double x, double y, double height) =>
        new("picture", PadElementKind.Face, new(x, y, Math.Round(height * 468 / 300), height)) { Picture = save.HasThumbnail ? PictureOf(save) : null, Colour = PadPicture.Border, Role = "picture frame" };

    public static IEnumerable<PadElement> Facts(GameSaveEntry save, double x, double y, double width)
    {
        List<(string, string, string)> rows = save.Summary is { } told
            ? [("hero", "Hero", string.Create(CultureInfo.InvariantCulture, $"{told.HeroName}, level {told.Level}")), ("where", "Where", told.Location), ("time", "Time of the game", AreaSaveList.GameTime(told.GameTime))] : [];
        rows.Add(("saved", "Saved", save.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
        if (save.Details != GameSaveDetails.Present) rows.Add(("details", "Details", save.Details switch { GameSaveDetails.Stale => "may be out of date", GameSaveDetails.Damaged => "damaged", _ => "none" }));
        return Rows(rows, x, y, width);
    }

    public static IEnumerable<PadElement> Facts(PadSaveNow now, double x, double y, double width) =>
        Rows([("hero", "Hero", string.Create(CultureInfo.InvariantCulture, $"{now.Hero}, level {now.Level}")), ("where", "Where", now.Place), ("time", "Time of the game", now.Time)], x, y, width);

    private static IEnumerable<PadElement> Rows(IReadOnlyList<(string Id, string Name, string Value)> rows, double x, double y, double width) =>
        rows.SelectMany((row, i) => PadFacts.Row(row.Id, row.Name, row.Value, x, y + i * Line, width, TextSize));
}
