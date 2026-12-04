using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>ARC-UI-4004, a part of the bar toggle smoke, entered with the bar shown: a hovered trap's name (a project name; the smoke's
    /// map need not hold a trap), drawn right after a stored message as the hover window draws it, takes the message window at once, centred
    /// in its text area without an icon, and the compact popup the same way while F10 hides the bar. <paramref name="capture"/> prefixes the
    /// readbacks. The log and the bar are restored.</summary>
    private async Task RunAreaTrapNameSmokeAsync(Func<int, Task> frames, Func<Key, Task> toggle, string capture)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-4004 trap name smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-4004 trap name smoke: " + why); } }
        Require(!_interfaceWindows.Bar.Hidden && _gameBarPanel is { Visible: true } && !_messageLog.PaneMode, "the bar shows in the message mode");
        var kept = _messageLog.Keep();
        const string name = "Spear Trap";
        var hidden = false;
        try
        {
            PostMessage(AreaMessageEntry.Text(AreaMessageKind.Message, "A message just before the hover"), "trap name smoke");
            var entry = AreaMessageEntry.TrapName(name)!;
            void Drawn(AreaMessageLogView view, string where) => Require(view.ShownKindForSelfTest == AreaMessageKind.Name && view.ShownTextForSelfTest == name
                && view.DrawnTextsForSelfTest == 1 && view.IconForSelfTest is null, $"{where}: {view.ShownKindForSelfTest} '{view.ShownTextForSelfTest}' icon {view.IconForSelfTest}");
            Require(_messageLog.ShowItem(entry), "the log takes the name at once");
            _gameBarPanel!.MessageLog.Render();
            Drawn(_gameBarPanel.MessageLog, "the shown bar");
            await CaptureHudAsync($"{capture}-shown", frames);
            await toggle(Key.F10); hidden = true;
            Require(_messageLog.ShowItem(entry), "the log takes the name over a hidden bar");
            DrawMessagePopup(entry);
            await frames(2);
            Require(_messagePopup.Up && _messagePopupView is { Visible: true }, "the popup is up");
            Drawn(_messagePopupView!.MessageForSelfTest, "the popup");
            await CaptureHudAsync($"{capture}-popup", frames);
        }
        finally
        {
            kept();
            if (hidden) await toggle(Key.F10);
            _gameBarPanel?.MessageLog.Render();
            SyncMessagePopup();
        }
        GD.Print($"ARC-UI-4004 native-smoke trap-name PASS capture={capture}");
    }
}
