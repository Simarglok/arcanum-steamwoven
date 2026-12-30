using GamepadLab.Core;

namespace Arcanum.Input;

/// <summary>The name and GUID a pad reports (Godot <c>Input.GetJoyName/GetJoyGuid</c>); either may be missing.</summary>
public readonly record struct PadIdentity(string? Name, string? Guid);

/// <summary>ARC-GPAD-1374 (concept §0.1 to §0.4), Godot-free: the host's one controller foundation. It owns the scheme choice, the
/// <see cref="ActiveDeviceTracker"/> ("last meaningful input wins"), the glyph family of the pad in hand and the prompt line. Every pad is
/// live: the pad of the latest signal is named by its device id, never assumed to be device 0. The tracker and the strip hold no window or
/// focus state, so a change of device or of settings never resets an open window.</summary>
public sealed class ControllerFoundation
{
    private readonly Func<int, PadIdentity> _padIdentity;
    private readonly bool _hostIsSteamDeck;
    private PromptBindings _pad;
    private PromptBindings _touch;
    private IReadOnlyDictionary<string, ControllerButtons>? _remap;

    public ControllerFoundation(Func<int, PadIdentity> padIdentity, bool hostIsSteamDeck = false, ControlSchemeSettings? settings = null,
        ActiveDeviceOptions? options = null)
    {
        _padIdentity = padIdentity ?? throw new ArgumentNullException(nameof(padIdentity));
        _hostIsSteamDeck = hostIsSteamDeck;
        Settings = (settings ?? ControlSchemeSettings.Default).Validated();
        // Only the Deck under Proton sends its touch screen as mouse clicks; elsewhere the click that focuses a window must stay the mouse.
        Tracker = new ActiveDeviceTracker(options ?? new ActiveDeviceOptions(EmulatedTouchClicks: hostIsSteamDeck));
        _pad = PromptBindings.ForPad(Settings.Pad);
        _touch = PromptBindings.ForTouch(Settings.Touch);
    }

    public ActiveDeviceTracker Tracker { get; }
    public ControlSchemeSettings Settings { get; private set; }

    /// <summary>The pad rows of the chosen scheme, remapped: the table for <see cref="PadActions"/>.</summary>
    public PromptBindings PadBindings => _pad;

    /// <summary>The held and pressed actions of the pad in hand; the scheme's host feeds it.</summary>
    public PadActions Actions { get; } = new();

    /// <summary>The device whose prompts show (after the tracker's hysteresis).</summary>
    public ActiveDevice Device => Tracker.Active;

    /// <summary>The pad of the latest pad signal, or -1.</summary>
    public int PadDeviceId => Tracker.LastPadDeviceId;

    /// <summary>The glyph family the prompts use: <see cref="GlyphFamily.KeyboardMouse"/> while the mouse or keyboard is active, else the pad's (or the
    /// manual override's).</summary>
    public GlyphFamily Family => Device == ActiveDevice.KeyboardMouse ? GlyphFamily.KeyboardMouse : PadFamily;

    /// <summary>The family of the pad in hand, whichever device is active (the override wins; an unknown or absent pad reads as Xbox).</summary>
    public GlyphFamily PadFamily
    {
        get
        {
            var identity = Tracker.LastPadDeviceId >= 0 ? _padIdentity(Tracker.LastPadDeviceId) : default;
            return GlyphFamilyDetector.Resolve(Settings.Prompts, identity.Name, identity.Guid, _hostIsSteamDeck);
        }
    }

    /// <summary>Raised after the active device changed or a setting was applied.</summary>
    public event Action? Changed;

    /// <summary>A run-time switch of the scheme choice; nothing needs a restart and no window is touched.</summary>
    public void Apply(ControlSchemeSettings settings)
    {
        var next = (settings ?? throw new ArgumentNullException(nameof(settings))).Validated();
        if (next == Settings) return;
        Settings = next;
        _pad = PromptBindings.ForPad(next.Pad).Remapped(_remap);
        _touch = PromptBindings.ForTouch(next.Touch).Remapped(_remap);
        Actions.Reset();
        Changed?.Invoke();
    }

    /// <summary>Whether the pause rules of the scheme stop real time now (<see cref="PadPauseRules"/>).</summary>
    public bool HoldsPause(PadPauseSurface open, bool inRound) => PadPauseRules.Holds(Settings, Device, RadialOpen ? open | PadPauseSurface.Radial : open, inRound);

    private bool _pauseSeen;

    /// <summary>The pause of the rules began (true) or ended (false) since the last call; null when nothing changed.</summary>
    public bool? PauseChanged(bool held) => held == _pauseSeen ? null : _pauseSeen = held;

    /// <summary>The gamepad interface has the pad: "A Direct" is chosen and a pad is in hand.</summary>
    public bool PadInterfacePlays => Device == ActiveDevice.Pad && Settings.Pad == PadScheme.Direct;

    /// <summary>The world's stick context with the player's deadzone and sensitivity of each stick while a scheme is chosen; without one it stays as it is.</summary>
    public InputContext Tune(InputContext context) => Settings.Choice == ControlChoice.Original ? context : context with
    {
        ActorDeadzone = Settings.Preferences.LeftStick.DeadzoneRadius, CameraDeadzone = Settings.Preferences.RightStick.DeadzoneRadius,
        LeftStickFactor = Settings.Preferences.LeftStick.SensitivityFactor, RightStickFactor = Settings.Preferences.RightStick.SensitivityFactor,
        TriggersZoom = !PadInterfacePlays
    };

    /// <summary>Set by the radial's host while a radial is on screen.</summary>
    public bool RadialOpen { get; set; }

    /// <summary>The user's remaps of pad buttons by prompt id (none yet is the default); the prompts and <see cref="PadBindings"/> follow. Test seam: a remap
    /// setting needs rows to remap, which the first scheme brings.</summary>
    internal void SetRemap(IReadOnlyDictionary<string, ControllerButtons>? remap)
    {
        _remap = remap;
        _pad = PromptBindings.ForPad(Settings.Pad).Remapped(_remap);
        _touch = PromptBindings.ForTouch(Settings.Touch).Remapped(_remap);
        Actions.Reset();
        Changed?.Invoke();
    }

    /// <summary>Feeds the tracker; <see cref="Changed"/> is raised when the active device changes.</summary>
    public void Observe(in DeviceSignal signal)
    {
        var before = Tracker.Active;
        Tracker.Observe(signal);
        if (Tracker.Active != before) DeviceChanged();
    }

    /// <summary>A finger that changes no device (<see cref="ActiveDeviceTracker.Touched"/>).</summary>
    public void Touched(double time, Vec2 position)
    {
        var before = Tracker.Active;
        Tracker.Touched(time, position);
        if (Tracker.Active != before) DeviceChanged();
    }

    /// <summary>Applies a device change that has stood for the hysteresis; call with the frame time when no signal arrives.</summary>
    public void Update(double now)
    {
        var before = Tracker.Active;
        Tracker.Update(now);
        if (Tracker.Active != before) DeviceChanged();
    }

    private void DeviceChanged() { Actions.Reset(); Changed?.Invoke(); }

    /// <summary>The prompt line for <paramref name="context"/>; empty while the mouse or keyboard is active.</summary>
    public string Strip(PromptContext context) => PromptStrip.Compose(Device, Family, Settings, context, _pad, _touch);

    public bool CursorVisible(double now) => Tracker.CursorVisible(now);
}
