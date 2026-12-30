using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

// The update line of the launcher screen: at the end of the row of Play, so the screen stays as high as it was, with a longer explanation under
// that row only when there is one. The choice to look for updates stands beside the quit choice. (ARC-DEV-6399)
public partial class LauncherPanel
{
    internal CheckBox _lookForUpdates = null!;
    internal HBoxContainer _quitRow = null!;
    internal Label _updateLine = null!;
    internal ProgressBar _updateProgress = null!;
    internal Button _updateAction = null!;
    internal Button _updatePage = null!;
    internal Label _updateMessage = null!;
    internal const int UpdateLineGap = 8;
    private LauncherUpdateScreen? _update;
    private bool _canPlay;
    /// <summary>What the installs measure a second press by; a test sets one it moves by hand.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    public event Action<bool>? LookForUpdatesRequested;
    /// <summary>The update's one button was pressed; what it means follows the state of <see cref="Update"/>.</summary>
    public event Action? UpdateActionRequested;
    public event Action? UpdatePageRequested;

    /// <summary>The update to show; set again after every change of it.</summary>
    public LauncherUpdateScreen? Update { get => _update; set { _update = value; RenderUpdate(); } }

    private static readonly Color FocusRed = new(.45f, .1f, .05f), FocusDark = new(.05f, .03f, .02f);
    private readonly StyleBoxFlat _focusFrame = MakeFocusFrame(ofPad: false);

    /// <summary>The frame inside the control that has the focus: a thin one for the keys, and for the pad a thick one that stands out from the buttons and the paper on a small screen.</summary>
    private static StyleBoxFlat MakeFocusFrame(bool ofPad)
    {
        var frame = new StyleBoxFlat { DrawCenter = false };
        frame.SetCornerRadiusAll(3);
        DressFocus(frame, ofPad);
        return frame;
    }

    private static void DressFocus(StyleBoxFlat frame, bool ofPad)
    {
        var width = ofPad ? 4 : 2;
        if (frame.BorderWidthTop == width) return;
        frame.BorderColor = ofPad ? FocusDark : FocusRed;
        frame.SetBorderWidthAll(width);
    }

    /// <summary>The pad's frame around a fill of its own, for the rows of the list of folders.</summary>
    internal static Theme FilledFocusTheme()
    {
        var frame = MakeFocusFrame(ofPad: true);
        (frame.DrawCenter, frame.BgColor) = (true, FocusRed);
        return FocusTheme(frame);
    }

    private static Theme FocusTheme(StyleBoxFlat frame)
    {
        var theme = new Theme();
        foreach (var type in new[] { nameof(Button), nameof(CheckBox), nameof(OptionButton) }) theme.SetStylebox("focus", type, frame);
        return theme;
    }

    /// <summary>The row of the quit choice and the look for updates.</summary>
    private HBoxContainer MakeQuitRow(Color dark)
    {
        _lookForUpdates = new CheckBox { Name = "LookForUpdates", Text = "Look for a new build at every start", Modulate = dark };
        _lookForUpdates.Toggled += on => { if (!_rendering) LookForUpdatesRequested?.Invoke(on); };
        _quitRow = new HBoxContainer { Name = "QuitRow" };
        _quitRow.AddThemeConstantOverride("separation", 32);
        _quitRow.AddChild(_holdToQuit); _quitRow.AddChild(_lookForUpdates);
        return _quitRow;
    }

    private void AddUpdateLine(HBoxContainer actions, Color dark)
    {
        _updateLine = new Label
        {
            Name = "UpdateLine", Modulate = dark, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(0, 30), ClipText = true,
        };
        _updateLine.AddThemeStyleboxOverride("normal", new StyleBoxEmpty { ContentMarginRight = UpdateLineGap });
        _updateProgress = MakeProgress("UpdateProgress", 120);
        _updatePage = MakeButton("UpdatePage", "Open its page", () => UpdatePageRequested?.Invoke());
        _updateAction = MakeButton("UpdateAction", "", () => UpdateActionRequested?.Invoke());
        foreach (var control in new Control[] { _updateLine, _updateProgress, _updatePage, _updateAction }) actions.AddChild(control);
        _updateMessage = new Label { Name = "UpdateMessage", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    }

    private static readonly StringName Accept = "ui_accept", Cancel = "ui_cancel";
    private readonly InputEventJoypadButton _padAccept = new() { ButtonIndex = JoyButton.A, Device = -1 };
    private readonly InputEventJoypadButton _padCancel = new() { ButtonIndex = JoyButton.B, Device = -1 };
    private bool _padAccepts;

    /// <summary>While the screen is open the gamepad's lower button (of any pad) presses what has the focus, in an open list too, and the right one closes the list; the engine gives it only to the
    /// keys, and the game's own windows read the pad themselves.</summary>
    private void PadAccepts(bool on)
    {
        if (on == _padAccepts || on && InputMap.ActionHasEvent(Accept, _padAccept)) return;
        _padAccepts = on;
        if (on) { InputMap.ActionAddEvent(Accept, _padAccept); InputMap.ActionAddEvent(Cancel, _padCancel); }
        else { InputMap.ActionEraseEvent(Accept, _padAccept); InputMap.ActionEraseEvent(Cancel, _padCancel); }
    }

    /// <summary>Puts the focus on Play, or on the choice of a folder while there is nothing to play, unless a control of the screen has it.</summary>
    private void FocusFirst()
    {
        if (_scroll.IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is null) (_play.Disabled ? _choose : _play).GrabFocus();
    }

    /// <summary>Left and right go along the row of Play from button to button; the engine's own search would leave it for a wider line above.</summary>
    private void LinkActions()
    {
        LinkRow(_updateAction.GetParent().GetChildren().OfType<Button>().Where(button => button.Visible).ToArray());
    }

    private static void LinkRow(Button[] row)
    {
        for (var at = 0; at < row.Length; at++)
        {
            row[at].FocusNeighborLeft = row[at].GetPathTo(row[Math.Max(at - 1, 0)]);
            row[at].FocusNeighborRight = row[at].GetPathTo(row[Math.Min(at + 1, row.Length - 1)]);
        }
    }

    private void RenderUpdate()
    {
        if (_updateLine is null) return;
        var focused = _updateAction.HasFocus() || _updatePage.HasFocus();
        _updateLine.Text = _update?.Line ?? "";
        _updateProgress.Visible = _update?.Progress is not null;
        _updateProgress.Value = _update?.Progress ?? 0;
        _updatePage.Visible = _update is { OffersPage: true };
        _updateAction.Visible = _update?.Action is not null;
        _updateAction.Text = _update?.Action ?? "";
        // A game started now would be closed, or its files or its HD exchanged under it.
        _play.Disabled = !_canPlay || HdArchiveWorks || _update is { State: LauncherUpdateState.Restarting };
        // An installation under way would be cut off by the restart.
        _updateAction.Disabled = (_busy || HdArchiveWorks) && _update is { State: LauncherUpdateState.Ready };
        _updateMessage.Text = _update?.Message ?? "";
        _updateMessage.Visible = _updateMessage.Text.Length > 0;
        _updateMessage.Modulate = _update is { MessageIsProblem: true } ? SteamRefused : SteamMarked;
        LinkActions();
        if (focused && !_updateAction.Visible && !_updatePage.Visible) _play.GrabFocus();
        ResizePanel();
    }

    internal void LookForUpdatesForSelfTest(bool on) => LookForUpdatesRequested?.Invoke(on);
}
