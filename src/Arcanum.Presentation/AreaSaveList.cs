using System.Globalization;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation;

public enum AreaSaveListMode { Save, Load }

/// <summary>The question the save window is asking, if any.</summary>
public enum AreaSavePrompt { None, ConfirmOverwrite, ConfirmDelete }

public enum AreaSaveCommandKind
{
    /// <summary>Nothing to do (no row, or a question was just asked or answered no).</summary>
    None,
    /// <summary>Write a new numbered save with <see cref="AreaSaveCommand.Description"/>.</summary>
    SaveNew,
    /// <summary>Overwrite <see cref="AreaSaveCommand.Name"/> (asked and confirmed).</summary>
    Overwrite,
    Load,
    /// <summary>Delete <see cref="AreaSaveCommand.Name"/> (asked and confirmed).</summary>
    Delete,
}

public readonly record struct AreaSaveCommand(AreaSaveCommandKind Kind, string? Name, string Description)
{
    public static AreaSaveCommand Nothing => new(AreaSaveCommandKind.None, null, "");
}

/// <summary>One row of the window: in save mode row 0 is the new save (no entry).</summary>
public sealed record AreaSaveRow(GameSaveEntry? Entry, string Title, string Detail);

/// <summary>
/// ARC-UI-010 save and load window state, Godot-free. Save mode lists a "new save" row first and then the saves; load mode lists the
/// saves only; both in the library's order (auto slot first, then newest first). As the original's save window (ledger SL3–SL7):
/// saving onto an existing row asks before overwriting it and keeps that save's description; a delete asks first, for the auto slot too, whose yes
/// then deletes nothing; after another delete the selection is cleared; nothing of this is told in words; an empty or blank description saves under the slot name. Unlike the original, which selects nothing in
/// an empty save window, the new-save row is selected there so Return saves. Up and Down move the selection, Return confirms, Delete or Backspace asks to delete
/// (outside the description field), Escape answers a question with no or closes. The host runs the returned command and calls
/// <see cref="Refresh"/> with the new list. Caller-serialized.
/// </summary>
public sealed class AreaSaveList
{
    public AreaSaveList(AreaSaveListMode mode, IReadOnlyList<GameSaveEntry> entries)
    {
        Mode = mode;
        Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        // The original selects the first save on opening; with none, the new-save row (save) or nothing (load).
        Selected = mode == AreaSaveListMode.Save ? Entries.Count > 0 ? 1 : 0 : Entries.Count > 0 ? 0 : -1;
    }

    public AreaSaveListMode Mode { get; }
    public IReadOnlyList<GameSaveEntry> Entries { get; private set; }
    public int Selected { get; private set; }
    public AreaSavePrompt Prompt { get; private set; }
    /// <summary>The description typed for a save (save mode).</summary>
    public string Description { get; set; } = "";
    /// <summary>The most characters a description takes.</summary>
    public static int DescriptionLength => GameSaveLimits.Default.MaxDescriptionLength;
    /// <summary>Whether a description keeps this character: any but a control character or half of a pair.</summary>
    public static bool Takes(char letter) => !char.IsControl(letter) && !char.IsSurrogate(letter);
    /// <summary>The row of the new save is chosen, the only one whose description is typed.</summary>
    public bool TypesDescription => Mode == AreaSaveListMode.Save && Selected == 0 && Prompt == AreaSavePrompt.None;
    /// <summary>The question alone, without the keys that answer it; null when none is asked.</summary>
    public string? Question => SelectedEntry is not { } entry ? null : Prompt switch
    {
        AreaSavePrompt.ConfirmOverwrite => $"Overwrite \"{Quoted(entry.DisplayDescription)}\"?",
        AreaSavePrompt.ConfirmDelete => $"Delete \"{Quoted(entry.DisplayDescription)}\"?",
        _ => null,
    };
    /// <summary>The question being asked; the window says nothing else of its own (the original's results are <see cref="AreaSaveMessages"/>).</summary>
    public string? Notice { get; private set; }

    /// <summary>The description a new save takes: as typed, or empty (shown as the slot name) when it is empty or only spaces (SL5).</summary>
    private string TypedDescription => string.IsNullOrWhiteSpace(Description) ? "" : Description;

    public int RowCount => Mode == AreaSaveListMode.Save ? Entries.Count + 1 : Entries.Count;
    private int Offset => Mode == AreaSaveListMode.Save ? 1 : 0;

    /// <summary>The selected save, or null for the new-save row or no selection.</summary>
    public GameSaveEntry? SelectedEntry => Selected - Offset is var i && i >= 0 && i < Entries.Count ? Entries[i] : null;

    public IReadOnlyList<AreaSaveRow> Rows()
    {
        var rows = new List<AreaSaveRow>(RowCount);
        if (Mode == AreaSaveListMode.Save) rows.Add(new(null, "<new save>", "a new numbered save"));
        rows.AddRange(Entries.Select(e => new AreaSaveRow(e, Title(e), Detail(e))));
        return rows;
    }

    public static string Title(GameSaveEntry entry) => (entry.IsAuto ? "[auto] " : "") + entry.DisplayDescription;

    public static string Detail(GameSaveEntry entry)
    {
        var saved = entry.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var details = entry.Summary is { } s
            ? $"{s.HeroName}, level {s.Level} | {s.Location} | {GameTime(s.GameTime)} | saved {saved}"
            : $"saved {saved} | no details";
        return entry.Details switch
        {
            GameSaveDetails.Stale => details + " | details may be out of date",
            GameSaveDetails.Damaged => details + " (details file damaged)",
            _ => details,
        } + $" | {entry.Name}";
    }

    public static string GameTime(GameSaveTime time) =>
        string.Create(CultureInfo.InvariantCulture, $"{time.Day:D2}.{time.Month:D2}.{time.Year} {time.Hour:D2}:{time.Minute:D2}");

    public void Select(int row)
    {
        if (Prompt != AreaSavePrompt.None || RowCount == 0) return;
        Selected = Math.Clamp(row, 0, RowCount - 1);
        Notice = null;
    }

    public void Move(int delta) => Select(Selected < 0 ? 0 : Selected + delta);

    /// <summary>A double click on a row: selects it and confirms; while a question is open it does nothing (a click on another row
    /// must not answer it).</summary>
    public AreaSaveCommand Activate(int row)
    {
        if (Prompt != AreaSavePrompt.None) return AreaSaveCommand.Nothing;
        Select(row);
        return Confirm();
    }

    /// <summary>Return or the Save/Load button: saves, loads or asks before overwriting; a pending question is answered yes.</summary>
    public AreaSaveCommand Confirm()
    {
        if (Prompt != AreaSavePrompt.None) return Answer(true);
        if (Selected < 0) return AreaSaveCommand.Nothing; // silent, as the original (0x5422C0, 0x5435D0)
        if (Mode == AreaSaveListMode.Load)
            return SelectedEntry is { } load ? new(AreaSaveCommandKind.Load, load.Name, "") : AreaSaveCommand.Nothing;
        if (SelectedEntry is null) return new(AreaSaveCommandKind.SaveNew, null, TypedDescription);
        Prompt = AreaSavePrompt.ConfirmOverwrite;
        Notice = $"{Question} Return or Yes overwrites, Escape or No keeps it";
        return AreaSaveCommand.Nothing;
    }

    /// <summary>ARC-UI-3137: most characters of a description quoted in a question; the dialog box shows four lines, so a longer one is cut
    /// (with "...") to keep the question mark and the key hint in view.</summary>
    public const int QuotedLimit = 36;

    internal static string Quoted(string description) => description.Length <= QuotedLimit ? description : description[..(QuotedLimit - 3)].TrimEnd() + "...";

    /// <summary>Delete or Backspace (outside the description field) or the Delete button: asks first, for the auto slot too.</summary>
    public AreaSaveCommand RequestDelete()
    {
        if (Prompt != AreaSavePrompt.None || SelectedEntry is not { } entry) return AreaSaveCommand.Nothing;
        Prompt = AreaSavePrompt.ConfirmDelete;
        Notice = $"{Question} Return or Yes deletes, Escape or No keeps it";
        return AreaSaveCommand.Nothing;
    }

    public AreaSaveCommand Answer(bool yes)
    {
        var prompt = Prompt;
        Prompt = AreaSavePrompt.None;
        Notice = null;
        if (!yes || SelectedEntry is not { } entry) return AreaSaveCommand.Nothing;
        return prompt switch
        {
            // The original puts the listed save's own description in the field before it asks, so an overwrite keeps it (SL5).
            AreaSavePrompt.ConfirmOverwrite => new(AreaSaveCommandKind.Overwrite, entry.Name,
                entry.Summary?.Description ?? (entry.IsAuto ? GameSaveLibrary.AutoDescription : "")),
            // Yes for the auto slot deletes nothing and says nothing (the file delete 0x403790 refuses its name).
            AreaSavePrompt.ConfirmDelete when !entry.IsAuto => new(AreaSaveCommandKind.Delete, entry.Name, ""),
            _ => AreaSaveCommand.Nothing,
        };
    }

    /// <summary>Escape: a question is answered no (true: the window stays); otherwise false and the host closes the window.</summary>
    public bool Cancel()
    {
        if (Prompt == AreaSavePrompt.None) return false;
        Answer(false);
        return true;
    }

    /// <summary>A new list after a delete: the selection follows <paramref name="select"/> when it is listed,
    /// else stays in range; <paramref name="clearSelection"/> selects nothing, as the original after a delete (SL6).</summary>
    public void Refresh(IReadOnlyList<GameSaveEntry> entries, string? select, bool clearSelection = false)
    {
        Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        Prompt = AreaSavePrompt.None;
        var found = select is null ? -1 : entries.ToList().FindIndex(e => e.Name == select);
        Selected = clearSelection ? -1 : found >= 0 ? found + Offset : RowCount == 0 ? -1 : Math.Clamp(Selected, 0, RowCount - 1);
        Notice = null;
    }

    /// <summary>The details a save records: the hero's name and level (or the diagnostic profile), the location and the game time;
    /// ARC-UI-067: the hero's portrait and the story state, as the original's save info (ledger MW22).</summary>
    public static GameSaveSummary Summary(GameSessionOwner session, string description, string location)
    {
        ArgumentNullException.ThrowIfNull(session);
        var hero = session.QueryHero();
        var level = session.QueryHeroExperience()?.Level ?? hero?.Level ?? 0;
        var clock = session.QueryClockSnapshot();
        var limits = GameSaveLimits.Default;
        // Typed or data text is kept to one line of plain characters within the library's bounds.
        static string Fit(string text, int length)
        {
            var plain = new string(text.Where(Takes).ToArray());
            return plain.Length <= length ? plain : plain[..length];
        }
        return new(Fit(description, limits.MaxDescriptionLength), Fit(hero is null ? "diagnostic PC" : AreaStartingHero.Name(hero), limits.MaxHeroNameLength),
            level, Fit(location, limits.MaxLocationLength), session.QueryActor().Map.RuntimeMap,
            new(clock.Year, clock.Month, clock.DayOfMonth, clock.Hour, clock.Minute, clock.Second), hero?.Portrait ?? 0, session.QueryStoryState());
    }

    /// <summary>
    /// ARC-WORLD-120 (owner decision): the newest save of the hero <paramref name="hero"/> describes (the summary a save of the running
    /// session would record), or null when the list holds none. A save is this hero's when its details name the same hero (ordinal)
    /// and, when both record a portrait, the same portrait (a details file of schema 1 records none). A save without readable
    /// details, or with details written for another snapshot (stale), is no hero's. Newest by file date (ties: the higher name), as <see cref="GameSaveLibrary.Latest"/> orders.
    /// </summary>
    public static GameSaveEntry? HeroSave(IEnumerable<GameSaveEntry> saves, GameSaveSummary hero)
    {
        ArgumentNullException.ThrowIfNull(saves);
        ArgumentNullException.ThrowIfNull(hero);
        return saves.Where(entry => entry.Details == GameSaveDetails.Present && entry.Summary is { } saved && string.Equals(saved.HeroName, hero.HeroName, StringComparison.Ordinal)
                && (saved.Portrait == 0 || hero.Portrait == 0 || saved.Portrait == hero.Portrait))
            .OrderByDescending(entry => entry.SavedAtUtc).ThenByDescending(entry => entry.Name, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>
    /// ARC-DEV-4419: the save the hero's death offers (ARC-WORLD-120), the one decision the viewer's death host and the headless scenario share: the newest save in
    /// <paramref name="library"/> of the session's hero (<see cref="HeroSave"/> over the summary a save of the session would record), null without a session, an unreadable
    /// list or such a save.
    /// </summary>
    public static GameSaveEntry? DeadHeroSave(GameSessionOwner? session, GameSaveLibrary library, out int listed, out GameSaveFailure failure, out GameSaveSummary? hero)
    {
        ArgumentNullException.ThrowIfNull(library);
        listed = 0; failure = GameSaveFailure.None; hero = null;
        if (session is null) return null;
        var list = library.List();
        failure = list.Failure; listed = list.Entries.Count;
        hero = Summary(session, "", "");
        return list.Failure == GameSaveFailure.None ? HeroSave(list.Entries, hero) : null;
    }
}
