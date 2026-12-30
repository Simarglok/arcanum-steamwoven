using Arcanum.Presentation.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// A question over the launcher with two answers. The focus begins on the one that keeps everything as it is, and Esc and B give the same answer. For a moment after the box came or went no press counts, whatever it comes from,
/// so a double press neither answers the question nor lands on what lay under it. When there is nothing left to ask about the box goes by itself. (ARC-UI-6743)
/// </summary>
public partial class LauncherQuestionBox : Control
{
    private readonly Label _title, _text;
    internal readonly Button _keep, _do;
    private readonly LauncherSecondPress _quiet;
    private Action? _yes;
    private Func<bool>? _still;
    private Control? _from;

    /// <summary>The question on the screen; null without one.</summary>
    public LauncherQuestion? Asked { get; private set; }
    /// <summary>The focus is on the answer that does something.</summary>
    public bool OnDo => _do.HasFocus();

    public LauncherQuestionBox(StyleBox paper, Theme? focus, TimeProvider clock)
    {
        (Name, Visible, Theme, MouseFilter, _quiet) = ("Question", false, focus, MouseFilterEnum.Stop, new(clock, LauncherQuestion.Quiet));
        SetAnchorsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0, 0, 0, .6f), MouseFilter = MouseFilterEnum.Ignore };
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (var whole in new Control[] { dim, centre }) { whole.SetAnchorsPreset(LayoutPreset.FullRect); AddChild(whole); }
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", paper);
        centre.AddChild(panel);
        var lines = new VBoxContainer();
        lines.AddThemeConstantOverride("separation", 12);
        panel.AddChild(lines);
        lines.AddChild(_title = new Label { Name = "Title", Modulate = new Color(.15f, .1f, .05f), ThemeTypeVariation = "HeaderSmall" });
        lines.AddChild(_text = new Label { Name = "Text", Modulate = new Color(.15f, .1f, .05f), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 0) });
        var answers = new HBoxContainer { Name = "Answers" };
        answers.AddThemeConstantOverride("separation", 16);
        lines.AddChild(answers);
        answers.AddChild(_keep = LauncherPanel.MakeButton("Keep", "", Close));
        answers.AddChild(_do = LauncherPanel.MakeButton("Do", "", () => { var yes = _yes; Close(); yes?.Invoke(); }));
        foreach (var button in new[] { _keep, _do }) button.CustomMinimumSize = new Vector2(160, 48);
    }

    public LauncherQuestionBox() : this(new StyleBoxEmpty(), null, TimeProvider.System) { }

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
        (_title.Text, _text.Text, _keep.Text, _do.Text) = (question.Title, question.Text, question.Keep, question.Do);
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
