using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>How a row of the launcher is made: a line of the list, Play, a value or a press beside the list, a step of an installation (which takes no focus), a page's tab, an answer of a question, the way out of a page for mouse and finger.</summary>
internal enum LauncherRowKind { Line, Play, Choice, Step, Tab, Answer, Leave }

/// <summary>What a row says now.</summary>
/// <param name="Marked">The line whose details show, the value that is taken, the page that is open.</param>
/// <param name="Off">It cannot be used now.</param>
/// <param name="Before">Left changes the value: the sign stands before it.</param>
/// <param name="After">Right changes the value, or a press opens something: the sign stands after it.</param>
internal readonly record struct LauncherRowText(string Name, string Value = "", bool Marked = false, bool Off = false, bool Problem = false, bool Before = false, bool After = false, bool ValueWraps = true);

/// <summary>
/// One row of the launcher: the engine's button with a name at the left and a value at the right that wrap instead of being cut, so the row is as high as they need. With the focus it is light with dark text, inside a
/// frame that stands off. With the kit its ground, frame and mark are parts, and the focus is told by heavy letters beside them. (ARC-UI-6744, ARC-UI-6420)
/// </summary>
public partial class LauncherRow : PanelContainer
{
    private static readonly StyleBoxEmpty Nothing = new();
    internal readonly Button _button;
    private readonly Panel _frame, _dot;
    private readonly Label _name, _value, _after;
    private readonly MarginContainer _margins;
    private readonly HBoxContainer _parts;
    private readonly LauncherRowKind _kind;
    private LauncherLook? _look;
    private LauncherRowText _text;

    internal LauncherFocus Key { get; }

    internal LauncherRow(LauncherFocus key, LauncherRowKind kind, Action<LauncherFocus>? pressed = null, Action<LauncherFocus>? focused = null)
    {
        (Key, _kind, MouseFilter) = (key, kind, MouseFilterEnum.Ignore);
        SizeFlagsHorizontal = kind is LauncherRowKind.Tab or LauncherRowKind.Leave ? SizeFlags.ShrinkBegin : SizeFlags.ExpandFill;
        AddThemeStyleboxOverride("panel", Nothing);
        AddChild(_button = new Button { Name = "Button", FocusMode = kind is LauncherRowKind.Step or LauncherRowKind.Leave ? FocusModeEnum.None : FocusModeEnum.All });
        _button.Pressed += () => pressed?.Invoke(Key);
        _button.FocusEntered += () => { Dress(); focused?.Invoke(Key); };
        _button.FocusExited += Dress;
        AddChild(_frame = new Panel { Name = "Frame", MouseFilter = MouseFilterEnum.Ignore, Visible = false });
        _parts = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Label Part(string name, HorizontalAlignment side) => new() { Name = name, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.Fill };
        _dot = new Panel { Name = "Dot", MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter, Visible = kind == LauncherRowKind.Choice };
        _name = Part("Name", kind is LauncherRowKind.Tab or LauncherRowKind.Answer or LauncherRowKind.Leave ? HorizontalAlignment.Center : HorizontalAlignment.Left);
        _value = Part("Value", HorizontalAlignment.Right);
        _after = Part("After", HorizontalAlignment.Right);
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        if (kind is not (LauncherRowKind.Tab or LauncherRowKind.Leave)) _name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        foreach (var part in new Control[] { _dot, _name, _value, _after }) _parts.AddChild(part);
        AddChild(_margins = LauncherLook.Margins(0, 0, _parts));
    }

    public LauncherRow() : this(default, LauncherRowKind.Line) { }

    internal LauncherRowText Text => _text;
    internal bool Focused => _button.HasFocus();
    /// <summary>The dot of a value; a press that is no value has none.</summary>
    internal bool Dotted { get => _dot.Visible; init => _dot.Visible = value; }

    internal void Set(LauncherLook look, LauncherRowText text)
    {
        if (ReferenceEquals(look, _look) && text == _text) return;
        (_look, _text) = (look, text);
        // One and the same place for the sign after the value in every line of the list, so the values stand in one column.
        (_name.Text, _value.Text) = (Breaking(text.Name), (text.Before ? "‹  " : "") + Breaking(text.Value));
        _value.Visible = text.Value.Length > 0;
        _after.Text = _kind == LauncherRowKind.Line ? text.After ? "›" : " " : "";
        _after.Visible = _kind == LauncherRowKind.Line;
        _after.CustomMinimumSize = new Vector2(look.Font(LauncherLook.Label) * .5f, 0);
        _value.AutowrapMode = text.ValueWraps ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        _value.SizeFlagsHorizontal = text.ValueWraps ? SizeFlags.ExpandFill : SizeFlags.ShrinkEnd;
        (_name.SizeFlagsStretchRatio, _value.SizeFlagsStretchRatio) = (4, 5);
        _parts.AddThemeConstantOverride("separation", (int)look.Px(LauncherLook.Gap));
        LauncherLook.Margins(_margins, look.Px(22), look.Px(_kind == LauncherRowKind.Leave ? 4 : 10));
        var (width, height) = _kind switch { LauncherRowKind.Tab => (150, 64), LauncherRowKind.Leave => (200, 56), LauncherRowKind.Play => (0, 120), LauncherRowKind.Choice => (0, 72), LauncherRowKind.Step => (0, 60), LauncherRowKind.Answer => (0, 88), _ => (0, 76) };
        CustomMinimumSize = new Vector2(look.Px(width), look.Px(height));
        _dot.CustomMinimumSize = Vector2.One * look.Px(24);
        Dress();
    }

    /// <summary>A path wraps after the stroke behind a folder's name, not inside the name and not before the stroke, as the engine would after a colon or a bracket.</summary>
    internal static string Breaking(string text) => text.Replace("\\", "\u2060\\\u200B").Replace("/", "\u2060/\u200B");

    private void Dress()
    {
        if (_look is not { } look || DressInParts(look)) return;
        var (focus, marked, off) = (Focused, _text.Marked, _text.Off);
        var radius = _kind is LauncherRowKind.Choice or LauncherRowKind.Answer or LauncherRowKind.Leave ? 6 : 0;
        StyleBox plain = _kind == LauncherRowKind.Step ? Nothing : look.Box(marked ? LauncherLook.Marked : off ? Colors.Transparent : LauncherLook.Plate, marked ? LauncherLook.Dim : LauncherLook.Border, radius: radius);
        foreach (var state in new[] { "normal", "disabled", "pressed", "hover_pressed" }) _button.AddThemeStyleboxOverride(state, plain);
        _button.AddThemeStyleboxOverride("hover", _kind == LauncherRowKind.Step || off ? plain : look.Box(marked ? LauncherLook.Marked : LauncherLook.Plate, LauncherLook.Light, radius: radius));
        _button.AddThemeStyleboxOverride("focus", look.Box(LauncherLook.Light, LauncherLook.Light, radius: radius));
        _frame.AddThemeStyleboxOverride("panel", look.Box(Colors.Transparent, LauncherLook.Light, LauncherLook.FocusLine, radius + 6, 2 * LauncherLook.FocusLine));
        _frame.Visible = focus;
        var ink = focus ? LauncherLook.Dark : off ? LauncherLook.Off : LauncherLook.Light;
        var size = _kind == LauncherRowKind.Play ? LauncherLook.Heading : LauncherLook.Label;
        look.Dress(_name, size, ink, _kind == LauncherRowKind.Play || marked && _kind != LauncherRowKind.Line, plain: true);
        look.Dress(_value, size, focus ? LauncherLook.Dark : _text.Problem ? LauncherLook.Red : off ? LauncherLook.Off : LauncherLook.Dim, focus && (_text.Before || _text.After) || !_text.ValueWraps, plain: true);
        look.Dress(_after, size, focus ? LauncherLook.Dark : LauncherLook.Dim, true, plain: true);
        _dot.AddThemeStyleboxOverride("panel", look.Box(marked ? ink : Colors.Transparent, ink, 3, 12));
    }

    /// <summary>The row with the parts of the kit; false when one it needs now is not there, and the row is drawn plainly.</summary>
    private bool DressInParts(LauncherLook look)
    {
        if (look.Parts is not { } parts) return false;
        var (focus, marked, off) = (Focused, _text.Marked, _text.Off);
        var (kind, state) = _kind switch
        {
            LauncherRowKind.Tab => focus ? ("row", ".focus") : marked ? ("tab", ".marked") : ("", ""),
            LauncherRowKind.Step => ("", ""),
            LauncherRowKind.Play or LauncherRowKind.Leave => (_kind == LauncherRowKind.Play ? "play" : "leave", focus ? ".focus" : ""),
            _ => (_kind == LauncherRowKind.Choice ? "choice" : "row", focus ? off ? ".focus.grey" : ".focus" : off ? ".grey" : marked && _kind != LauncherRowKind.Choice ? ".marked" : ""),
        };
        var box = kind.Length == 0 ? Nothing : look.Part(kind, state);
        // Under the mouse: a brighter frame, and the ground of what is held where there is such a frame already. A press looks as the focus, which it takes.
        var hover = focus || off || _kind == LauncherRowKind.Step ? box : kind.Length == 0 ? look.Part("hover") : parts.Kit.Names(kind + ".hover") ? look.Part(kind, ".hover") : look.Part(kind, state, "hover");
        if (box is null || hover is null) return false;
        foreach (var of in new[] { "normal", "disabled" }) _button.AddThemeStyleboxOverride(of, box);
        foreach (var of in new[] { "hover", "pressed", "hover_pressed" }) _button.AddThemeStyleboxOverride(of, hover);
        // The states above show the focus themselves: the engine leaves out its own box after a press of the mouse.
        _button.AddThemeStyleboxOverride("focus", Nothing);
        _frame.Visible = false;
        var ink = focus ? off ? "focus.off" : "focus" : off ? "off" : _kind == LauncherRowKind.Play ? "title" : marked && _kind is (LauncherRowKind.Tab or LauncherRowKind.Choice or LauncherRowKind.Step) ? "marked" : "text";
        var size = _kind == LauncherRowKind.Play ? LauncherLook.Heading : LauncherLook.Label;
        look.Dress(_name, size, default, focus || _kind == LauncherRowKind.Play || marked && _kind != LauncherRowKind.Line, ink);
        look.Dress(_value, size, LauncherLook.Red, focus || !_text.ValueWraps, focus ? ink : _text.Problem ? null : off ? "off" : "dim");
        look.Dress(_after, size, default, true, focus ? ink : "dim");
        var plain = look.Ink(ink, LauncherLook.Light); // a mark that is missing stands out as the text beside it
        _dot.AddThemeStyleboxOverride("panel", look.Part("mark", marked ? ".on" : "") ?? look.Box(marked ? plain : Colors.Transparent, plain, 3, 12));
        return true;
    }
}
