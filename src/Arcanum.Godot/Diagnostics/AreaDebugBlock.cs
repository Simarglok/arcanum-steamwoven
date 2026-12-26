using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What a window's debug block knows of its window: whether the diagnostic view is on, the window's message and where the window starts (screen px).</summary>
internal sealed record AreaDebugNote(bool Diagnostic, string? Message, float WindowLeft);

/// <summary>
/// ARC-UI-2615: the debug mode's block of the inventory, loot, barter and item service windows, and the owner of its key (Ctrl+Shift+J, between the original look and the diagnostic view). The block shows only
/// while the diagnostic view is on, so the original look is the player's own: the window's message and, in a test run alone, the key's note. It stands in the margin beside the window, on the bottom strip's top
/// edge; where there is no margin (4:3) it takes the screen's top left under the top strip and the diagnostic window stays below it (<see cref="TopReserve"/>). It never takes the pointer. Text is the message
/// window's size at least, in the original's units at the interface's scale.
/// </summary>
public partial class AreaDebugBlock : VBoxContainer
{
    /// <summary>The key that changes the look, with Ctrl and Shift.</summary>
    internal const Key ToggleKey = Key.J;
    internal const string KeyName = "Ctrl+Shift+J";

    /// <summary>The key's note is for a test run (an automated host, a self-test, a smoke), never the player; the app sets it.</summary>
    internal static bool KeyHint { get; set; }

    /// <summary>The text size in original units: the message window's fallback title size, no smaller than its 12-unit text.</summary>
    private const int TextFontSize = 13;
    private const int OutlineUnits = 4;
    /// <summary>The narrowest margin the block keeps to (units); with less it takes <see cref="TopWidth"/> at the top left.</summary>
    internal const float MarginWidth = 96;
    private const float TopWidth = 400, Inset = 4;

    private Func<AreaDebugNote?> _describe = null!;
    private Action _toggle = null!;
    internal Label _key = null!;
    internal Label _message = null!;

    /// <summary>How far down from the screen's top the block reaches where it stands at the top left (the window starts below it); 0 otherwise.</summary>
    internal float TopReserve { get; private set; }

    // ARC-UI-3353: while a debug-mode diagnostic window shows, the test-mode diagnostic panel (palette button, status lines) yields to it: windows and block stand over it, so it would run
    // through them. Counted per block; the panel hides its layer when the count is above 0 and the event fires only when it changes between 0 and more.
    private static int _diagnosticOpen;
    internal static event Action<bool>? DiagnosticOpenChanged;
    internal static bool DiagnosticOpen => _diagnosticOpen > 0;
    private bool _diagnosticShown;
    private void SetDiagnosticShown(bool shown)
    {
        if (_diagnosticShown == shown) return;
        _diagnosticShown = shown;
        _diagnosticOpen += shown ? 1 : -1;
        if (shown ? _diagnosticOpen == 1 : _diagnosticOpen == 0) DiagnosticOpenChanged?.Invoke(shown);
    }
    public override void _ExitTree() => SetDiagnosticShown(false);

    /// <summary>ARC-UI-3353: places a diagnostic window between <paramref name="top"/> and <paramref name="bottom"/> (the strips and the debug block): the list gives way (it scrolls) and
    /// the window never runs past <paramref name="bottom"/> while the rest of it fits; it stands at the top (<paramref name="atTop"/>) or centred.</summary>
    internal static void PlaceDiagnostic(PanelContainer panel, ScrollContainer scroll, float listWanted, float width, float left, float top, float bottom, bool atTop)
    {
        const float listLeast = 60, gap = 4;
        scroll.CustomMinimumSize = new(0, listLeast);
        panel.Size = new(width, 0);
        var others = Math.Max(0, panel.GetCombinedMinimumSize().Y - listLeast);
        var room = Math.Max(1, bottom - top - 2 * gap);
        scroll.CustomMinimumSize = new(0, Math.Max(listLeast, Math.Min(listWanted, room - others)));
        panel.Size = new(width, 0);
        var height = Math.Min(panel.GetCombinedMinimumSize().Y, room);
        panel.Size = new(width, height);
        panel.Position = new(left, top + gap + (atTop ? 0 : Math.Max(0, (room - height) / 2)));
    }

    internal static AreaDebugBlock For(Func<AreaDebugNote?> describe, Action toggle)
    {
        var block = new AreaDebugBlock { Name = "DebugBlock", MouseFilter = MouseFilterEnum.Ignore, Visible = false, _describe = describe, _toggle = toggle };
        block._key = block.Line(Colors.White);
        block._message = block.Line(new Color(.6f, .8f, .65f));
        return block;
    }

    private Label Line(Color colour)
    {
        var label = new Label { MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = colour };
        label.AddThemeFontSizeOverride("font_size", TextFontSize);
        label.AddThemeConstantOverride("outline_size", OutlineUnits);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        AddChild(label);
        return label;
    }

    public override void _Process(double delta)
    {
        var note = _describe() is { Diagnostic: true } shown ? shown : null;
        SetDiagnosticShown(note is not null);
        _key.Text = $"{KeyName}: original look";
        _key.Visible = KeyHint;
        _message.Text = note?.Message ?? string.Empty;
        _message.Visible = _message.Text.Length > 0;
        Visible = note is not null && (_key.Visible || _message.Visible);
        if (!Visible) { TopReserve = 0; return; }
        var view = GetViewport().GetVisibleRect().Size;
        var scale = AreaGameBarPanel.ZoneWindow(view, (int)Arcanum.World.AreaInventoryDrag.FrameWidth, (int)Arcanum.World.AreaInventoryDrag.FrameHeight) is { } zone
            ? (float)zone.Scale : AreaGameBarPanel.ScreenFactor(view);
        var margin = note!.WindowLeft / scale;
        var beside = margin >= MarginWidth;
        var width = beside ? margin - 2 * Inset : Math.Min(TopWidth, view.X / scale - 2 * Inset);
        Scale = new(scale, scale);
        // The width first: the wrapped lines give the height from it.
        Size = new(width, 0);
        Size = new(width, GetCombinedMinimumSize().Y);
        Position = new(Inset * scale, beside ? view.Y - AreaGameBarPanel.BottomInset - (Size.Y + Inset) * scale : AreaGameBarPanel.TopInset + Inset * scale);
        TopReserve = beside ? 0 : Position.Y + (Size.Y + Inset) * scale;
    }

    public override void _Input(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: true, ShiftPressed: true, Keycode: ToggleKey } || _describe() is null) return;
        // Not while a text field is typed in (a bug report over the window).
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        GetViewport().SetInputAsHandled();
        _toggle();
    }
}
