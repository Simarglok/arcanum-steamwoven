using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>ARC-UI-3740, a part of the bar toggle smoke (the bar hidden by F10): an encumbrance entry with the player's text goes
    /// through the production post and shows the compact popup (container, icon, text, sound 3004) without the bar's background art; it
    /// stays before 3 s and goes after them; a later entry restarts the time; a repeat shows it again; showing the bar takes it away and
    /// hiding the bar again does not bring it back. The log is left as it was. <paramref name="capture"/> names the readback saved with
    /// the popup up. No game text is printed.</summary>
    private async Task RunAreaMessagePopupSmokeAsync(Func<int, Task> frames, Func<Key, Task> toggle, string capture)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-3740 message popup smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-3740 message popup smoke: " + why); } }
        var kept = _messageLog.Keep();
        var shift = _messageClockShiftForSelfTest;
        var texts = LevelTexts(TimeSpan.FromSeconds(60)) ?? AreaLevelTexts.None;
        bool Up() => _messagePopupView is { Visible: true } && _messagePopup.Entry is not null;
        try
        {
            Require(_interfaceWindows.Bar.Hidden && !Up(), "the bar hidden and no popup before a message");
            ClearLevelMessages();
            var played = _interfaceSoundsPlayed;
            PostMessage(AreaLevelMessages.Encumbrance(1, texts), "smoke message");
            await frames(3);
            var view = _messagePopupView?.MessageForSelfTest;
            Require(Up() && view!.ShownTextForSelfTest == texts.Text(AreaLevelTexts.CritterPath, AreaLevelMessages.EncumbranceMessage + 1)
                && view.IconForSelfTest == AreaMessageLayout.Icon(AreaMessageKind.Message) && !view.BackgroundShownForSelfTest && view.ArtFontsForSelfTest,
                $"the popup with the entry's text and icon in the original's font (up {Up()}, icon {view?.IconForSelfTest})");
            Require(_audio is null || _interfaceSoundsPlayed == played + 1, "the entry played its sound: " + _cueNotice);
            var size = GetViewport().GetVisibleRect().Size;
            var factor = AreaGameBarPanel.ScreenFactor(size);
            var at = new Vector2(AreaGameBarPanel.ScreenLeft(size, factor), size.Y - AreaGameBarLayout.ScreenHeight * factor);
            var (x, y, width, height) = AreaMessagePopup.Window;
            var rect = _messagePopupView!.RectForSelfTest;
            Require(rect.Position.DistanceTo(at + new Vector2(x, y) * factor) < 1 && rect.Size.DistanceTo(new Vector2(width, height) * factor) < 1, $"the container's place {rect}");
            await CaptureHudAsync(capture, frames);
            // The capture takes real time: the checks of the 3 s start from a fresh draw, each with 1 s to spare.
            PostMessage(AreaLevelMessages.Encumbrance(1, texts), "smoke message");
            _messageClockShiftForSelfTest += AreaMessagePopup.DurationMilliseconds / 3;
            await frames(2);
            Require(Up(), "still up before 3 s");
            _messageClockShiftForSelfTest += AreaMessagePopup.DurationMilliseconds / 3;
            PostMessage(AreaLevelMessages.Encumbrance(2, texts), "smoke message");
            _messageClockShiftForSelfTest += AreaMessagePopup.DurationMilliseconds * 2 / 3;
            await frames(2);
            Require(Up(), "a later message restarted the time");
            _messageClockShiftForSelfTest += AreaMessagePopup.DurationMilliseconds / 3 + 1;
            await frames(2);
            Require(!Up(), "gone after 3 s");
            PostMessage(AreaLevelMessages.Encumbrance(2, texts), "smoke message");
            await frames(2);
            Require(Up(), "a repeat shows it again");
            await toggle(Key.F10);
            Require(!_interfaceWindows.Bar.Hidden && !Up(), "showing the bar took the popup away");
            PostMessage(AreaLevelMessages.Encumbrance(3, texts), "smoke message");
            await frames(2);
            Require(!Up(), "a shown bar takes no popup");
            await toggle(Key.F10);
            Require(_interfaceWindows.Bar.Hidden && !Up(), "hiding the bar again brought no popup back");
        }
        finally
        {
            _messageClockShiftForSelfTest = shift;
            kept();
            _gameBarPanel?.MessageLog.Render();
            SyncMessagePopup();
        }
        GD.Print($"ARC-UI-3740 native-smoke message-popup PASS capture={capture}");
    }
}
