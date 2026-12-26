using Arcanum.World;

namespace Arcanum.Presentation.Hud;

/// <summary>
/// What the bottom message window shows while a menu window lies over it: one rule for load, save, pick character, new character, the
/// character editor and the opening shop, as the original tests no window number (ledger MW32). The pointer entering a button with a hint
/// posts it, leaving that button blanks the text area, and a button without a hint does neither (0x546EE0, 0x550720). A stored message
/// (a refusal of the editor) holds hints back for three seconds; the refusal of the name is written text that knows no pause (MW27).
/// The original keeps the last text when a menu window opens or closes, so an old hint shows again in the next one: a display defect,
/// fixed in both rule modes. Godot-free, caller-serialized (ARC-UI-6132).
/// </summary>
public sealed class AreaMenuMessages
{
    private object? _window;
    private int? _over;

    public AreaMessageLog Log { get; } = new();

    /// <summary>Another menu window stands over the message window (null: one that hides it): the text goes, the history of the log stays.
    /// The same window again changes nothing.</summary>
    public void Show(object? window)
    {
        if (Equals(window, _window)) return;
        (_window, _over) = (window, null);
        Log.Blank();
    }

    /// <summary>The menu ends or begins: the text and the history go.</summary>
    public void Reset()
    {
        (_window, _over) = (null, null);
        Log.Clear();
    }

    /// <summary>The pointer is over a button with the hint number <paramref name="hint"/> of <c>MainMenu.mes</c>, or over none with a hint
    /// (null). Only a change does something, so a view may tell every move: false when nothing was done. A text the game lacks is not posted.</summary>
    public bool Point(AreaMainMenuTexts texts, int? hint, long nowMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (hint == _over) return false;
        if (_over is not null) Log.Blank();
        _over = hint;
        if (hint is { } number && texts.Original(AreaMainMenuTexts.ButtonHintTitle) is { } title && texts.Original(number) is { } body)
            Log.Post(AreaMessageEntry.Text(AreaMessageKind.Hover, title + "\n" + body), nowMilliseconds);
        return true;
    }

    /// <summary>The refusal of a missing name: its text alone in the middle of the area, without icon, sound or a place in the history
    /// (0x545780, 0x550770).</summary>
    public void Write(string text) => Log.ShowItem(AreaMessageEntry.Written(text));
}
