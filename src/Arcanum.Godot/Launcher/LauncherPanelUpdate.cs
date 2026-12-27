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
    private LauncherUpdateScreen? _update;

    public event Action<bool>? LookForUpdatesRequested;
    /// <summary>The update's one button was pressed; what it means follows the state of <see cref="Update"/>.</summary>
    public event Action? UpdateActionRequested;
    public event Action? UpdatePageRequested;

    /// <summary>The update to show; set again after every change of it.</summary>
    public LauncherUpdateScreen? Update { get => _update; set { _update = value; RenderUpdate(); } }

    /// <summary>The row of the quit choice and the look for updates.</summary>
    private HBoxContainer MakeQuitRow(Color dark)
    {
        _lookForUpdates = new CheckBox { Name = "LookForUpdates", Text = "Look for a new build when this screen opens", Modulate = dark };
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
        _updateProgress = new ProgressBar { Name = "UpdateProgress", MaxValue = 1, Step = .001, ShowPercentage = false, CustomMinimumSize = new Vector2(120, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        _updatePage = MakeButton("UpdatePage", "Open its page", () => UpdatePageRequested?.Invoke());
        _updateAction = MakeButton("UpdateAction", "", () => UpdateActionRequested?.Invoke());
        foreach (var control in new Control[] { _updateLine, _updateProgress, _updatePage, _updateAction }) actions.AddChild(control);
        _updateMessage = new Label { Name = "UpdateMessage", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    }

    /// <summary>Puts the focus on Play, or on the choice of a folder while there is nothing to play, unless a control of the screen has it.</summary>
    private void FocusFirst()
    {
        if (_scroll.IsVisibleInTree() && GetViewport().GuiGetFocusOwner() is null) (_play.Disabled ? _choose : _play).GrabFocus();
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
        // An installation under way would be cut off by the restart.
        _updateAction.Disabled = _busy && _update is { State: LauncherUpdateState.Ready };
        _updateMessage.Text = _update?.Message ?? "";
        _updateMessage.Visible = _updateMessage.Text.Length > 0;
        _updateMessage.Modulate = _update is { MessageIsProblem: true } ? SteamRefused : SteamMarked;
        if (focused && !_updateAction.Visible && !_updatePage.Visible) _play.GrabFocus();
        ResizePanel();
    }

    internal void LookForUpdatesForSelfTest(bool on) => LookForUpdatesRequested?.Invoke(on);
}
