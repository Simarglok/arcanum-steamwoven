using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// A question over the launcher with two answers. The focus begins on the one that keeps everything as it is, and Esc and B give the same answer. For a moment after the box came or went no press counts, whatever it comes from,
/// so a double press neither answers the question nor lands on what lay under it. When there is nothing left to ask about the box goes by itself. (ARC-UI-6743)
/// </summary>
public partial class LauncherQuestionBox : Control
{
    private readonly ColorRect _dim;
    private readonly CenterContainer _centre;
    private readonly PanelContainer _panel;
    private readonly MarginContainer _margins;
    private readonly VBoxContainer _lines = new();
    private readonly HBoxContainer _answers = new() { Name = "Answers" };
    private readonly LauncherRow _keepRow, _doRow;
    private readonly Label _title, _text;
    private LauncherLook _look = new(1, 1);
    internal readonly Button _keep, _do;
    private readonly LauncherSecondPress _quiet;
    private Action? _yes;
    private Func<bool>? _still;
    private Control? _from;

    /// <summary>The question on the screen; null without one.</summary>
    public LauncherQuestion? Asked { get; private set; }
    /// <summary>The focus is on the answer that does something.</summary>
    public bool OnDo => _do.HasFocus();

    public LauncherQuestionBox(TimeProvider clock)
    {
        (Name, Visible, MouseFilter, _quiet) = ("Question", false, MouseFilterEnum.Stop, new(clock, LauncherQuestion.Quiet));
        TextureFilter = TextureFilterEnum.Linear;
        SetAnchorsPreset(LayoutPreset.FullRect);
        // The prompts stay in sight under it.
        _dim = new ColorRect { Color = new Color(0, 0, 0, .73f), MouseFilter = MouseFilterEnum.Ignore };
        _centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var whole in new Control[] { _dim, _centre }) { whole.SetAnchorsPreset(LayoutPreset.FullRect); AddChild(whole); }
        _centre.AddChild(_panel = new PanelContainer());
        _panel.AddChild(_margins = LauncherLook.Margins(0, 0, _lines));
        foreach (var label in new[] { _title = new Label { Name = "Title" }, _text = new Label { Name = "Text" } }) { label.AutowrapMode = TextServer.AutowrapMode.WordSmart; _lines.AddChild(label); }
        _lines.AddChild(_answers);
        _answers.AddChild(_keepRow = new LauncherRow(new(LauncherSpot.Keep), LauncherRowKind.Answer, _ => Close()));
        _answers.AddChild(_doRow = new LauncherRow(new(LauncherSpot.Do), LauncherRowKind.Answer, _ => { var yes = _yes; Close(); yes?.Invoke(); }));
        (_keep, _do) = (_keepRow._button, _doRow._button);
    }

    public LauncherQuestionBox() : this(TimeProvider.System) { }

    /// <summary>Sizes and colours for the window as it is.</summary>
    internal void Dress(LauncherLook look)
    {
        _look = look;
        _dim.OffsetBottom = _centre.OffsetBottom = -look.Px(look.Foot);
        var line = look.Box(LauncherLook.Plate, LauncherLook.Dim);
        _panel.AddThemeStyleboxOverride("panel", look.Part("question box", margin: line.BorderWidthTop) ?? line);
        _panel.CustomMinimumSize = new Vector2(look.Px(960), 0);
        LauncherLook.Margins(_margins, look.Px(36), look.Px(32));
        _lines.AddThemeConstantOverride("separation", (int)look.Px(24));
        _answers.AddThemeConstantOverride("separation", (int)look.Px(28));
        look.Dress(_title, LauncherLook.Title, LauncherLook.Light, true, "heading");
        look.Dress(_text, LauncherLook.Label, LauncherLook.Light);
        if (Asked is { } asked) { _keepRow.Set(look, new(asked.Keep)); _doRow.Set(look, new(asked.Do)); }
    }

    public override void _Ready()
    {
        // The focus stays between the two answers, by the arrows, the cross and Tab.
        foreach (var (button, other) in new[] { (_keep, _do), (_do, _keep) })
        {
            var (self, next) = (button.GetPathTo(button), button.GetPathTo(other));
            (button.FocusNeighborTop, button.FocusNeighborBottom, button.FocusNext, button.FocusPrevious) = (self, self, next, next);
            (button.FocusNeighborLeft, button.FocusNeighborRight) = button == _keep ? (self, next) : (next, self);
        }
    }

    /// <param name="still">Whether there is still something to ask about.</param>
    public void Ask(LauncherQuestion question, Action yes, Func<bool> still)
    {
        if (Asked is not null) return;
        (Asked, _yes, _still, _from) = (question, yes, still, GetViewport().GuiGetFocusOwner());
        (_title.Text, _text.Text) = (question.Title, question.Text);
        Dress(_look);
        Show();
        _keep.GrabFocus();
        _quiet.Turned();
    }

    /// <summary>Takes the question away and gives the focus back; nothing is done.</summary>
    public void Close()
    {
        if (Asked is null) return;
        var from = _from;
        (Asked, _yes, _still, _from) = (null, null, null, null);
        Hide();
        if (from is not null && IsInstanceValid(from) && from.IsVisibleInTree()) from.GrabFocus();
        _quiet.Turned();
    }

    /// <summary>In every frame: the box goes with what it asks about, and keeps the focus while it stands.</summary>
    public void Follow()
    {
        if (Asked is null) return;
        if (_still?.Invoke() != true) Close();
        else if (!_keep.HasFocus() && !_do.HasFocus()) _keep.GrabFocus();
    }

    /// <summary>A press before anything else sees it: true when it is dropped or was the way back.</summary>
    public bool Takes(InputEvent press)
    {
        if (_quiet.IsNow) return true;
        if (Asked is null || press is not (InputEventJoypadButton { ButtonIndex: JoyButton.B } or InputEventKey { Keycode: Key.Escape })) return false;
        Close();
        return true;
    }
}
