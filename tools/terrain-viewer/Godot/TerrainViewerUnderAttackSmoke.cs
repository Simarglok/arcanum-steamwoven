using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The exit of combat mode refused under attack (0x54EBF0, ledger VC59): line 24 of mes/intgame.mes in the message window for the key R, the Combat button and the right release, silent for a dialog start and told once beside the pad's prompts.
// ARC_UNDER_ATTACK_CAPTURE=PREFIX (needs a window) saves PREFIX-LOOK-before.png and PREFIX-LOOK-after.png, the look being legacy and, with ARC_HD_PACK, hd.
public partial class ViewerToolsApp
{
    /// <summary>The hero is in combat mode and under attack; <paramref name="pressR"/> and <paramref name="rightRelease"/> are the player's inputs.</summary>
    private async Task RunUnderAttackLineSmokeAsync(Action pressR, Action rightRelease)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-6701 under-attack smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_UNDER_ATTACK_SMOKE_FAILED");
        }
        var line = UnderAttackLine();
        Require(line.Length > 0 && !_messageLog.PaneMode, "the line is there and no pane owns the message window");
        // The message window after an input: quiet before it, nothing stored by it, the hero still in combat mode.
        AreaMessageEntry? After(string what, Action input)
        {
            _messageLog.Blank();
            var (posts, posted) = (_messageLog.Posts, _messageLog.LastPosted);
            _combatModeNotice = "";
            input();
            Require(HeroInCombatMode && _messageLog.Posts == posts, $"{what} keeps combat mode and stores nothing");
            return ReferenceEquals(_messageLog.LastPosted, posted) ? null : _messageLog.Shown;
        }
        void Told(string what, Action input)
        {
            var shown = After(what, input);
            Require(shown is { Kind: AreaMessageKind.Hover } && shown.Title == line, $"{what} writes the game's line into the message window: {shown?.Kind} '{shown?.Title}'");
            Require(_combatModeNotice.Length == 0, $"{what} writes no words of the project: {_combatModeNotice}");
        }
        var shift = _messageClockShiftForSelfTest;
        try
        {
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            Told("R", pressR);
            Told("the Combat button", () => ((IViewerPadPagesHost)this).PressButton(AreaBarButton.Combat));
            Told("the right release", rightRelease);
            Require(After("a dialog start", () => Require(!LeaveCombatModeForDialog(), "a dialog start under attack opens no dialog")) is null, "a dialog start posts nothing");
            Require(After("the pad", ((IPadWorldHost)this).TurnWeapon) is null, "the pad is told beside its prompts, not in the message window too");
            if (System.Environment.GetEnvironmentVariable("ARC_UNDER_ATTACK_CAPTURE") is { Length: > 0 } prefix) await CaptureUnderAttackAsync(prefix, pressR, Require);
        }
        finally { _messageClockShiftForSelfTest = shift; _messageLog.ClearHover(); }
        GD.Print($"ARC-COMBAT-6701 native-smoke under-attack PASS length={line.Length}");
    }

    private async Task CaptureUnderAttackAsync(string prefix, Action pressR, Action<bool, string> require)
    {
        var (settings, hud) = (_gameSettings, _hud?.Visible ?? false);
        try
        {
            if (_hud is not null) _hud.Visible = false;
            foreach (var hd in _canvas!.HdSource?.Pack is null ? [false] : new[] { false, true })
            {
                _gameSettings = _gameSettings with { HdInterface = hd };
                SyncInterfaceHd();
                RequestVisualProfile(hd ? VisualProfile.Hd : VisualProfile.Legacy, "under attack");
                await SettleVisualAsync();
                var look = hd ? "hd" : "legacy";
                _messageLog.Blank();
                await CaptureWorldMapRefusalAsync($"{prefix}-{look}-before.png");
                pressR();
                require(HeroInCombatMode, "the capture's R keeps combat mode");
                await CaptureWorldMapRefusalAsync($"{prefix}-{look}-after.png");
            }
        }
        finally
        {
            _gameSettings = settings; SyncInterfaceHd();
            if (_hud is not null) _hud.Visible = hud;
        }
    }
}
