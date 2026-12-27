using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-GPAD-1374 (epic #1371, concept docs/input/controller-schemes.md §0.1-§0.4): the controller foundation in the viewer. The scheme choice
// (pad scheme, touch scheme, prompt style) is the Controls line and the Prompt style line (both the Video page's since ARC-UI-1737) of the game's Options window, saved with the game settings (AreaGameSettings, the
// lines "pad scheme", "touch scheme", "prompt style"); a change applies at once. Every input event, from any pad (never assumed to be device 0),
// the mouse, the keyboard and the touch screen, goes to the foundation's active-device tracker ("last meaningful input wins", 250 ms hysteresis);
// the prompt line at the bottom of the screen names the device in hand and, once a scheme has prompts, its buttons with the glyphs of the
// pad's family. While the mouse or keyboard is active the line is empty, so the original controls are unchanged (KM-01). No scheme has behaviour
// here: the strip says which device and scheme are live, never a button that does nothing. Nothing in this file touches a window or focus.
public partial class TerrainViewerApp
{
    private protected ControllerFoundation? _controllers;
    private protected CanvasLayer? _promptLayer;
    private protected PanelContainer? _promptPanel;
    // ARC-UI-2968: the strip's text is drawn in the original's text font (art 229) like the hover text; without the font (no game folder) it draws nothing.
    private protected AreaArtTextBlock? _promptArt;
    private static readonly (byte R, byte G, byte B) PromptColour = (232, 232, 232);
    private protected string _promptShown = string.Empty;
    private protected AreaTextFonts? _promptFonts;
    /// <summary>A test's clock in seconds (the hysteresis and the pointer-from-pad windows need time to pass).</summary>
    private protected Func<double>? _controllerClockForSelfTest;
    private protected Func<int, PadIdentity>? _padIdentityForSelfTest;

    /// <summary>The Deck runs the Windows package under Proton with its own Steam Input pad, so a host flag decides its glyphs (concept §0.3).</summary>
    private static bool HostIsSteamDeck => OS.GetEnvironment("SteamDeck") == "1";

    private double ControllerNow => _controllerClockForSelfTest?.Invoke() ?? Time.GetTicksMsec() / 1000.0;

    /// <summary>The foundation, made at first use (a start, a launcher test or a self-test with no start all reach it) from the settings the host holds.</summary>
    private protected ControllerFoundation Controllers
    {
        get
        {
            if (_controllers is not null) return _controllers;
            _controllers = new ControllerFoundation(PadIdentityOf, HostIsSteamDeck, _gameSettings.Controls);
            GD.Print($"ARC-GPAD-1374 controllers pad={_controllers.Settings.Pad} touch={_controllers.Settings.Touch} prompts={_controllers.Settings.Prompts} steamDeckHost={HostIsSteamDeck}");
            return _controllers;
        }
    }

    /// <summary>Applies the settings the host holds (a start, a read of the settings file, a run-time switch).</summary>
    private void ConfigureControllers() => Controllers.Apply(_gameSettings.Controls);

    /// <summary>The player's stick settings while a scheme is chosen; null leaves the sticks as they are without one.</summary>
    private PadPreferences? PadSticks => Controllers.Settings.Choice == ControlChoice.Original ? null : Controllers.Settings.Preferences;

    /// <summary>What is open for the pause rules of a pad scheme. A rest and a journey are the passing of time itself, so their windows do not count while
    /// they run; the death screen, a movie and the diagnostic panels are no windows of the game.</summary>
    private PadPauseSurface PadPauseSurfaces => _restFlow?.Run is { Pending: true } || WorldMapTravelling || HeroDeathCovering ? PadPauseSurface.None
        : (AnyWindowOpen || MainMenuOpen || FateOpen ? PadPauseSurface.Window : PadPauseSurface.None)
            | (_interfaceWindows.Stack.Current is InterfaceMode.SpellTarget or InterfaceMode.SkillTarget or InterfaceMode.ItemTarget or InterfaceMode.FollowerOrder
                ? PadPauseSurface.TargetPick : PadPauseSurface.None);

    private protected bool PadPauseHeld => Controllers.HoldsPause(PadPauseSurfaces, InTurnBasedRound);
    private bool _padPauseShown;

    /// <summary>A test's stand-in for the pads connected to the machine.</summary>
    private protected int[]? _hostPadsForSelfTest;

    /// <summary>The pads connected to the machine.</summary>
    private IEnumerable<int> HostPads() => _hostPadsForSelfTest ?? global::Godot.Input.GetConnectedJoypads().Select(id => (int)id);

    /// <summary>ARC-DEV-3487: the pads the world reads. An automated run reads none of the machine's: its pads are the simulated ones its test
    /// selects. A connected pad otherwise becomes the reducer's active device, a test frame (simulated sticks only) is then incomplete and the
    /// safety gate never opens.</summary>
    private IEnumerable<int> LivePads() => AutomatedVisualRun ? [] : HostPads();

    /// <summary>ARC-DEV-3487: an event of a pad of the machine, in an automated run. ARC-DEV-3675: told by the id's range, not by the pads
    /// connected now, so a late event of an unplugged pad is dropped too; a test's events carry the simulated ids above the range.</summary>
    private protected bool IgnoredHostPadEvent(InputEvent input)
        => AutomatedVisualRun && input is InputEventJoypadButton or InputEventJoypadMotion && input.Device < MachinePadIdCount;

    /// <summary>ARC-DEV-3675: the engine's notification that a pad of the machine came or went; an automated run reads none of them. A test
    /// tells the world of its simulated pads through <c>WorldConnectionChanged</c> itself.</summary>
    private void MachinePadConnectionChanged(long id, bool connected)
    {
        if (!AutomatedVisualRun) WorldConnectionChanged(id, connected);
    }

    private PadIdentity PadIdentityOf(int device)
        => _padIdentityForSelfTest?.Invoke(device) ?? new PadIdentity(global::Godot.Input.GetJoyName(device), global::Godot.Input.GetJoyGuid(device));

    /// <summary>One event of any device to the tracker. Only meaningful input counts: a pad button press, a pad axis (the tracker drops drift), a
    /// key press, a mouse click or motion, a touch.</summary>
    private protected void ObserveControllerInput(InputEvent input)
    {
        var controllers = Controllers;
        var now = ControllerNow;
        switch (input)
        {
            case InputEventJoypadButton { Pressed: true } button: controllers.Observe(DeviceSignal.PadButton(now, button.Device)); break;
            case InputEventJoypadMotion motion: controllers.Observe(DeviceSignal.PadAxis(now, motion.AxisValue, motion.Device)); break;
            case InputEventKey { Pressed: true, Echo: false }: controllers.Observe(DeviceSignal.Key(now)); break;
            case InputEventMouseMotion motion: controllers.Observe(DeviceSignal.MouseMotion(now, new Vec2(motion.Position.X, motion.Position.Y), new Vec2(motion.Relative.X, motion.Relative.Y))); break;
            case InputEventMouseButton { Pressed: true } click: controllers.Observe(DeviceSignal.MouseClick(now, new Vec2(click.Position.X, click.Position.Y))); break;
            case InputEventScreenTouch { Pressed: true } touch: controllers.Observe(DeviceSignal.Touch(now, new Vec2(touch.Position.X, touch.Position.Y))); break;
            case InputEventScreenDrag drag: controllers.Observe(DeviceSignal.Touch(now, new Vec2(drag.Position.X, drag.Position.Y))); break;
        }
    }

    /// <summary>Once a frame: a device change that stood for the hysteresis shows, and the prompt line follows the device in hand.</summary>
    private protected void SyncControllerPrompts()
    {
        var controllers = Controllers;
        controllers.Update(ControllerNow);
        if (PadPauseHeld != _padPauseShown) RecordPadPause(_padPauseShown = !_padPauseShown);
        // The bottom line of every open window, else the plain play line; the near-target prompt waits for a scheme's target highlight.
        var context = !IsWorld || WorldModal ? PromptContext.Modal : PromptContext.Play;
        var text = controllers.Strip(context);
        PlacePromptStrip();
        // The fonts are read once a module and only when a strip shows (a start with the mouse in hand reads nothing).
        var fonts = text.Length == 0 ? null : TextFonts();
        if (text == _promptShown && ReferenceEquals(fonts, _promptFonts)) return;
        (_promptShown, _promptFonts) = (text, fonts);
        if (text.Length == 0) { if (_promptPanel is not null) _promptPanel.Visible = false; return; }
        EnsurePromptStrip();
        if (fonts is null) { _promptArt!.Set([]); _promptPanel!.Visible = false; return; }
        var (placed, _, _) = AreaTextFontLayout.Block(fonts.Text.Font, fonts.TextLineHeight, text);
        _promptArt!.Set([new(fonts.Text, fonts.TextLineHeight, placed.Lines, 0, 0, PromptColour)]);
        _promptPanel!.Visible = true;
        PlacePromptStrip();
    }

    /// <summary>ARC-UI-2615: while the bars show, the line lies inside the bottom strip's message window, along its lower edge (not across the window's frame), and is unseen while the quantity window asks
    /// there; without the bars it stands at the screen's bottom.</summary>
    private void PlacePromptStrip()
    {
        if (_promptPanel is null) return;
        var inStrip = _gameBarPanel is { Visible: true };
        var (shift, bottom) = (0f, -6f);
        if (inStrip)
        {
            var view = GetViewport().GetVisibleRect().Size;
            var (origin, scale) = _gameBarPanel!.ScreenFrame(view);
            var (x, y, width, height) = AreaMessageLayout.Window;
            (shift, bottom) = (origin.X + (x + width / 2f) * scale - view.X / 2, origin.Y + (y + height - 1) * scale - view.Y);
        }
        _promptPanel.OffsetLeft = _promptPanel.OffsetRight = shift;
        _promptPanel.OffsetTop = _promptPanel.OffsetBottom = bottom;
        _promptPanel.Modulate = inStrip && AskingQuantityHost is { Quantity: not null } ? new Color(1, 1, 1, 0)
            : new Color(1, 1, 1, 1 - RestCover); // ARC-UI-5434: the line stands on layer 90, above the rest's cover
    }

    private protected void EnsurePromptStrip()
    {
        if (_promptLayer is not null) return;
        _promptLayer = new CanvasLayer { Name = "ControllerPrompts", Layer = 90 };
        _promptPanel = new PanelContainer { Name = "PromptStrip", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _promptPanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _promptPanel.GrowHorizontal = Control.GrowDirection.Both;
        _promptPanel.GrowVertical = Control.GrowDirection.Begin;
        _promptPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(14 / 255f, 16 / 255f, 22 / 255f, .82f),
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 3, ContentMarginBottom = 3,
        });
        _promptArt = new AreaArtTextBlock { Name = "PromptText", FitContent = true };
        _promptPanel.AddChild(_promptArt); _promptLayer.AddChild(_promptPanel); AddChild(_promptLayer);
    }
}
