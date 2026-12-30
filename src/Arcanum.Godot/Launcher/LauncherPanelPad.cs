using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

// The gamepad on the launcher screen: the engine moves the focus by the cross and the left stick and A presses (LauncherPanelUpdate); here are B, the tabs on LB and RB,
// a focus that is never lost, and the line that names the buttons, below the panel, only while a pad is in hand.
public partial class LauncherPanel
{
    private Button _quit = null!;
    // The drop-down list that was open in the last frame: the B that closed it, or finds it open still, is for it alone.
    private OptionButton? _openList;
    internal Label _padLine = null!;

    /// <summary>The signs of the pad in hand; null while the mouse or the keyboard is.</summary>
    internal Func<GlyphFamily?> Pad { get; set; } = () => null;

    private void MakePadLine()
    {
        _padLine = new Label { Name = "PadLine", Modulate = new Color(.91f, .87f, .77f), MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center, Visible = false, ZIndex = 1 }; // in sight under a question too
        _backdrop.AddChild(_padLine);
    }

    private bool SystemWindowOpen => DialogOpen && _folderPage.List is null && DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile);

    private LauncherStep PadBack(Control? focus) => LauncherPadWords.Back(_busy || HdArchiveWorks, _steamGuide.Visible, _pages.Shown, focus == (HdArchiveWorks ? _hdArchive : _busy ? _cancelInstall : _quit));

    private void SyncPad()
    {
        _openList = GetViewport().GuiGetFocusOwner() is OptionButton button && button.GetPopup().Visible ? button : null;
        // The window of the system lies over this screen: no press of the pad may act behind it.
        PadAccepts(!SystemWindowOpen);
        var family = Pad();
        _padLine.Visible = family is not null;
        DressFocus(_focusFrame, ofPad: family is not null);
        if (family is not { } signs) return;
        // A button that went away with the focus on it (a folder taken, another page) leaves none, and the engine would then take no direction.
        if (_folderPage.List is not null) _folderPage.HoldFocus(); else FocusFirst();
        var focus = GetViewport().GuiGetFocusOwner();
        _padLine.Text = _question.Asked is { } asked ? LauncherPadWords.QuestionLine(signs, _question.OnDo ? asked.Do : asked.Keep, asked.Keep) : _folderPage.List is { } folders ? LauncherPadWords.FolderLine(signs, folders.Folder is null) : LauncherPadWords.Line(signs, PadBack(focus), _pages.Several, _openList is not null);
        var size = GetViewport().GetVisibleRect().Size;
        _padLine.AddThemeFontSizeOverride("font_size", Math.Max(14, (int)Math.Round(18 * size.Y / 1080)));
        // In the strip under the panel, from its left edge; the build's name has the right corner.
        var line = _padLine.GetCombinedMinimumSize();
        _padLine.Size = line;
        Control above = _folderPage.List is null ? _panel : _folderPage;
        var under = above.Position.Y + above.Size.Y;
        _padLine.Position = new(above.Position.X, under + Math.Max(0, (Math.Min(size.Y - under, 2 * ScreenMargin) - line.Y) / 2));
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_question.Asked is not null)
        {
            // The box has taken what is its own; no other button of the pad reaches what lies under it.
            if (input is InputEventJoypadButton) GetViewport().SetInputAsHandled();
            return;
        }
        if (IsOpen && _folderPage.List is not null)
        {
            if (input is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.LeftShoulder or JoyButton.RightShoulder } leap) _folderPage.Leap(leap.ButtonIndex == JoyButton.LeftShoulder ? -1 : 1);
            else if (input is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B }) _folderPage.Back();
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!IsOpen || SystemWindowOpen || input is not InputEventJoypadButton { Pressed: true } press) return;
        if (press.ButtonIndex is JoyButton.LeftShoulder or JoyButton.RightShoulder && _openList is null) _pages.Step(press.ButtonIndex == JoyButton.LeftShoulder ? -1 : 1);
        else if (press.ButtonIndex == JoyButton.B) StepBack();
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void StepBack()
    {
        if (_openList is { } list) { list.GetPopup().Hide(); _openList = null; return; }
        switch (PadBack(GetViewport().GuiGetFocusOwner()))
        {
            case LauncherStep.CloseSteam: SteamGuideRequested?.Invoke(); _steam.GrabFocus(); break;
            case LauncherStep.FirstPage: _pages.Turn(0); break;
            case LauncherStep.ToCancel: (HdArchiveWorks ? _hdArchive : _cancelInstall).GrabFocus(); break;
            case LauncherStep.ToQuit: _quit.GrabFocus(); break;
        }
    }
}
