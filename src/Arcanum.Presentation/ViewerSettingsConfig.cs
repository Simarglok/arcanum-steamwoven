using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Arcanum.Input;
using Arcanum.Presentation.Audio;
using Arcanum.Presentation.Display;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session.Launcher;
using Arcanum.Session.Settings;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-1130: the viewer's player settings as lines of the one settings file (<c>arcanum.cfg</c>, <see cref="ArcanumConfig"/>), Godot-free.
/// The settings the original registers keep the original's names and value shape (OP5, <see cref="AreaOptionTable"/>): <c>difficulty</c> 0–2,
/// <c>turn-based</c> and <c>auto attack</c> and <c>always run</c> and <c>violence filter</c> (ARC-UI-1737) 0 or 1, <c>brightness</c> 0–9 (ARC-UI-1737), <c>text floaters</c> 0–2, <c>float speed</c> 0–10 and the three
/// volumes <c>effects volume</c>, <c>voice volume</c> and <c>music volume</c> 0–10. The project's own settings have project names:
/// <c>controls</c> (<c>gamepad</c>, <c>original</c>), <c>combat mode chosen</c> (0 or 1) and <c>prompt style</c> (<c>auto</c>, <c>xbox</c>,
/// <c>playstation</c>, <c>nintendo</c>, <c>steamdeck</c>; ARC-GPAD-1374, the pad's settings of <see cref="ControlSchemeSettings"/>),
/// <c>hd</c> (0 or 1, ARC-UI-2174: the one HD setting: the HD interface art and fonts and the relit lighting together; ARC-UI-3142: HD On is the Steamwoven interface, and an old <c>generated interface</c> line is not read and is kept), <c>hd pack</c> (<c>auto</c>, <c>game</c>, <c>custom</c>), <c>hd pack path</c>, and <c>launcher</c> (the launcher object, <see cref="LauncherSettingsFile"/>). A line that is
/// absent or has a value outside its range reads as that setting's default and no other setting changes (the old files lost a whole group
/// to one bad value). A group is saved at once; a save writes only its own lines. The earlier <c>hd interface</c> and <c>visual profile</c> lines
/// are never written again and are left in place: a file with no <c>hd</c> line reads <c>hd</c> as On exactly when <c>hd interface</c> was 1
/// (<c>visual profile</c> alone does not turn it on; <see cref="ReadHd"/>).
/// </summary>
public static class ViewerSettingsConfig
{
    public const string Difficulty = "difficulty";
    public const string TurnBased = "turn-based";
    /// <summary>ARC-COMBAT-5427: the original's second line of the default combat mode; a file without it reads as off.</summary>
    public const string FastTurnBased = "fast turn-based";
    public const string AutoAttack = "auto attack";
    public const string AlwaysRun = "always run";
    public const string TextFloaters = "text floaters";
    public const string FloatSpeed = "float speed";
    public const string CombatTaunts = "combat taunts";
    public const string ViolenceFilter = "violence filter";
    public const string Brightness = "brightness";
    public const string TextDuration = "text duration";
    public const string AutoSwitch = "auto switch";
    public const string FollowerSkills = "follower skills";
    public const string EffectsVolume = "effects volume";
    public const string VoiceVolume = "voice volume";
    public const string MusicVolume = "music volume";
    public const string Hd = "hd";
    /// <summary>ARC-UI-3501: the original's own line: where the rotation of the start-up loading picture stands.</summary>
    public const string StartupPicture = Arcanum.World.AreaStartupPicture.CounterName;
    /// <summary>The line the HD setting had before ARC-UI-2174; read only when <see cref="Hd"/> is absent, never written.</summary>
    public const string HdInterface = "hd interface";
    /// <summary>The line of the removed generated-interface choice (ARC-UI-140, removed by ARC-UI-3142: HD On is the Steamwoven interface): no longer read or written; an old file keeps it.</summary>
    public const string GeneratedInterfaceLine = "generated interface";
    /// <summary>The line of the removed interface layout choice (ARC-UI-2890, removed by ARC-UI-2926: the column is the only layout): no longer read or written; an old file keeps it.</summary>
    public const string InterfaceLayoutLine = "interface layout";
    /// <summary>ARC-UI-3059: the Steamwoven world zoom: <c>auto</c> or a whole step 1 to 4 (a missing or unknown value reads as <c>auto</c>).</summary>
    public const string WorldZoom = "world zoom";
    /// <summary>The part of the window the game takes with HD On: <c>full</c>, or <c>original</c> for the original's 4:3; any other value reads as <c>full</c>. (ARC-UI-6535)</summary>
    public const string HdScreenLine = "hd screen";
    /// <summary>The glow of the bottom strip, 0 or 1. (ARC-UI-5807)</summary>
    public const string StripGlow = "strip glow";
    /// <summary>The other settings of the glow: <c>weak</c>, <c>medium</c> or <c>strong</c>, the parts that give light and the smooth change of the levels 0 or 1; and the light of the world in its three groups, <c>a</c>, <c>b</c> or <c>c</c>. (ARC-UI-6538)</summary>
    public const string GlowStrength = "strip glow strength", GlowLamps = "strip glow lamps", GlowHealth = "strip glow health", GlowFatigue = "strip glow fatigue", GlowSmooth = "strip glow smooth",
        GroundLight = "hd light ground", ObjectLight = "hd light objects", PeopleLight = "hd light people";
    /// <summary>The moving strip, 0 or 1, and its four strengths, 0 to 150 in steps of 25. A file without <see cref="StripAnimation"/> is older than the glow that is on by default: every save wrote its <see cref="StripGlow"/>, so a 0
    /// there tells no choice and the glow is on once; the next save writes both lines. (ARC-UI-6780)</summary>
    public const string StripAnimation = "strip animation", StripLiquid = "strip liquid", StripBoiling = "strip boiling", StripLampFlicker = "strip lamp flicker", StripCurrent = "strip line current";
    public const string HdPack = "hd pack";
    public const string HdPackPath = "hd pack path";
    /// <summary>The line of the old HD graphics setting (ARC-UI-2174: no longer read or written; an old file keeps it).</summary>
    public const string VisualProfileLine = "visual profile";
    /// <summary>What a pad in hand plays with: <c>gamepad</c>, its own interface, also when the line is absent or has another word, or <c>original</c>.</summary>
    public const string ControlsLine = "controls";
    /// <summary>The lines of the three schemes the line <see cref="ControlsLine"/> replaced: no longer read or written; an old file keeps them. Every save wrote them, so their <c>off</c> tells no choice.</summary>
    public const string PadSchemeLine = "pad scheme", TouchSchemeLine = "touch scheme";
    /// <summary>The player chose the combat mode, 0 or 1. A file with a <see cref="TurnBased"/> line and without this one is older than the mark and counts as chosen.</summary>
    public const string CombatModeChosen = "combat mode chosen";
    public const string PromptStyleLine = "prompt style";
    /// <summary>The pad's switches: the pause 0 or 1, the holds <c>hold</c> or <c>toggle</c>, the gait by <c>tilt</c> or <c>switch</c>, the wait of the answers <c>off</c>, <c>quarter</c> or <c>half</c> (of a second), the near slots <c>always</c> or in a <c>fight</c>, the empty ones <c>briefly</c>, <c>always</c> or <c>never</c>, the text <c>normal</c>, <c>larger</c> or <c>largest</c> (100, 125, 150 %), the margin of a <c>screen</c> or a <c>television</c>, the way of the stick 0 (eight directions) or 1 (any angle), the theme <c>wood</c>, <c>glass</c> or <c>auto</c>, the sticks 0 to 10 with 5 as the normal value.</summary>
    public const string PadPauseLine = "pad pause", PadHoldsLine = "pad holds", PadGaitLine = "pad gait", AnswersWaitLine = "answers wait", AnswersLine = "answers", NearSlotsLine = "near slots", EmptySlotsLine = "empty slots", PadTextLine = "pad text", PadMarginLine = "pad margin", StickWayLine = "stick way", StickGlideLine = "stick glide", PadThemeLine = "pad theme", LeftDeadzoneLine = "left stick deadzone", LeftSensitivityLine = "left stick sensitivity",
        RightDeadzoneLine = "right stick deadzone", RightSensitivityLine = "right stick sensitivity";

    /// <summary>How the player looks at the logbook with the pad: the orders <c>newest</c>, <c>oldest</c> or <c>name</c>, whether the quests stand in groups, 0 or 1, and the groups that are folded and left out, each a sum of 1 active, 2 heard of, 4 completed and 8 failed.</summary>
    public const string LogbookRumorsLine = "logbook rumors order", LogbookQuestsLine = "logbook quests order", LogbookMessagesLine = "logbook messages order", LogbookGroupsLine = "logbook groups", LogbookFoldedLine = "logbook groups folded",
        LogbookLeftOutLine = "logbook groups left out";

    private static readonly string[] GameLines = [Difficulty, TurnBased, FastTurnBased, CombatModeChosen, AutoAttack, TextFloaters, FloatSpeed, CombatTaunts, ViolenceFilter, Brightness, TextDuration, AutoSwitch, FollowerSkills, Hd, HdInterface, HdScreenLine, WorldZoom, StripGlow, GlowStrength, GlowLamps, GlowHealth, GlowFatigue, GlowSmooth, StripAnimation, StripLiquid, StripBoiling, StripLampFlicker, StripCurrent, GroundLight, ObjectLight, PeopleLight, HdPack, HdPackPath, ControlsLine, PromptStyleLine,
        PadPauseLine, PadHoldsLine, PadGaitLine, AnswersWaitLine, AnswersLine, NearSlotsLine, EmptySlotsLine, PadTextLine, PadMarginLine, StickWayLine, StickGlideLine, PadThemeLine, LogbookRumorsLine, LogbookQuestsLine, LogbookMessagesLine, LogbookGroupsLine, LogbookFoldedLine, LogbookLeftOutLine, LeftDeadzoneLine, LeftSensitivityLine, RightDeadzoneLine, RightSensitivityLine];
    private static readonly string[] AudioLines = [EffectsVolume, VoiceVolume, MusicVolume];

    private static int? Int(ArcanumConfigRead read, string name, int minimum, int maximum)
        => read.Get(name) is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= minimum && value <= maximum ? value : null;

    private static bool? Flag(ArcanumConfigRead read, string name) => read.Get(name) switch { "0" => false, "1" => true, _ => null };

    private static string Flag(bool value) => value ? "1" : "0";

    /// <summary>ARC-GPAD-1374: an enum line is its lower-case name; an unknown word reads as the default of that line alone.</summary>
    private static T Choice<T>(ArcanumConfigRead read, string name, T fallback) where T : struct, Enum
    {
        if (read.Get(name) is not { } text) return fallback;
        foreach (var candidate in Enum.GetValues<T>())
            if (string.Equals(candidate.ToString(), text, StringComparison.OrdinalIgnoreCase)) return candidate;
        return fallback;
    }

    private static string Choice<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether the file holds any line of the game settings group (startup reports "saved setting" only then).</summary>
    public static bool HasGame(ArcanumConfigRead read) => GameLines.Any(read.Has);

    public static bool HasAudio(ArcanumConfigRead read) => AudioLines.Any(read.Has);

    /// <summary>ARC-UI-2174: the one HD value. The <c>hd</c> line when it holds 0 or 1; else the earlier <c>hd interface</c> line (On only if it was 1); else Off.
    /// The earlier <c>visual profile</c> line is ignored.</summary>
    public static bool ReadHd(ArcanumConfigRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Flag(read, Hd) ?? Flag(read, HdInterface) ?? false;
    }

    public static AreaGameSettings ReadGame(ArcanumConfigRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var defaults = AreaGameSettings.Defaults;
        var hdInterface = ReadHd(read);
        string? folder = read.Get(HdPackPath) is { Length: > 0 and <= AreaGameSettingsCodec.MaxPath } path ? path : null;
        return new AreaGameSettings(Int(read, Difficulty, 0, AreaGameSettings.MaxDifficulty) ?? defaults.Difficulty,
            Flag(read, TurnBased) ?? defaults.TurnBased, Flag(read, AutoAttack) ?? defaults.AutoAttack)
        {
            FastTurnBased = Flag(read, FastTurnBased) ?? defaults.FastTurnBased,
            Floats = Int(read, TextFloaters, 0, FloaterRules.MaxLevel) ?? defaults.Floats,
            FloatSpeed = Int(read, FloatSpeed, 0, FloaterRules.MaxSpeed) ?? defaults.FloatSpeed,
            CombatTaunts = Flag(read, CombatTaunts) ?? defaults.CombatTaunts,
            ViolenceFilter = Flag(read, ViolenceFilter) ?? defaults.ViolenceFilter,
            Brightness = Int(read, Brightness, 0, BrightnessRules.Max) ?? defaults.Brightness,
            TextDuration = Int(read, TextDuration, 0, AreaOptionTable.TextDurationMax) ?? defaults.TextDuration,
            AutoSwitchWeapons = Flag(read, AutoSwitch) ?? defaults.AutoSwitchWeapons,
            FollowerSkills = Flag(read, FollowerSkills) ?? defaults.FollowerSkills,
            HdInterface = hdInterface,
            HdScreen = Choice(read, HdScreenLine, defaults.HdScreen),
            HdEffects = Effects(read),
            WorldZoomStep = read.Get(WorldZoom) is { } zoomText && int.TryParse(zoomText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var zoomStep) && zoomStep is >= 1 and <= SteamwovenWorldZoom.MaxStep ? zoomStep : SteamwovenWorldZoom.Automatic,
            HdPackSource = HdPackSourceResolver.TryParseMode(read.Get(HdPack)?.ToLowerInvariant(), out var mode) ? mode : defaults.HdPackSource,
            HdPackPath = folder,
            CombatModeChosen = Flag(read, CombatModeChosen) ?? read.Has(TurnBased),
            Control = Choice(read, ControlsLine, defaults.Control),
            Prompts = Choice(read, PromptStyleLine, defaults.Prompts),
            PadPreferences = new(Flag(read, PadPauseLine) ?? defaults.PadPreferences.PauseRealTime, Choice(read, PadHoldsLine, defaults.PadPreferences.Holds))
            {
                Gait = Choice(read, PadGaitLine, defaults.PadPreferences.Gait),
                AnswersWait = Choice(read, AnswersWaitLine, defaults.PadPreferences.AnswersWait),
                NearSlots = Choice(read, NearSlotsLine, defaults.PadPreferences.NearSlots),
                Answers = Choice(read, AnswersLine, defaults.PadPreferences.Answers),
                EmptySlots = Choice(read, EmptySlotsLine, defaults.PadPreferences.EmptySlots),
                TextSize = Choice(read, PadTextLine, defaults.PadPreferences.TextSize),
                Margin = Choice(read, PadMarginLine, defaults.PadPreferences.Margin),
                AnyAngle = Flag(read, StickWayLine) ?? defaults.PadPreferences.AnyAngle,
                Glides = Flag(read, StickGlideLine) ?? defaults.PadPreferences.Glides,
                Theme = Choice(read, PadThemeLine, defaults.PadPreferences.Theme),
                Logbook = new()
                {
                    Rumors = Choice(read, LogbookRumorsLine, LogbookLook.Default.Rumors), Quests = Choice(read, LogbookQuestsLine, LogbookLook.Default.Quests), Messages = Choice(read, LogbookMessagesLine, LogbookLook.Default.Messages),
                    Grouped = Flag(read, LogbookGroupsLine) ?? LogbookLook.Default.Grouped,
                    Folded = (LogbookGroups?)Int(read, LogbookFoldedLine, 0, (int)LogbookGroups.All) ?? LogbookLook.Default.Folded, LeftOut = (LogbookGroups?)Int(read, LogbookLeftOutLine, 0, (int)LogbookGroups.All) ?? LogbookLook.Default.LeftOut,
                },
                LeftStick = Stick(read, LeftDeadzoneLine, LeftSensitivityLine),
                RightStick = Stick(read, RightDeadzoneLine, RightSensitivityLine),
            },
        };
    }

    private static readonly string[] LightNames = ["a", "b", "c"];

    private static HdEffects Effects(ArcanumConfigRead read)
    {
        var defaults = HdEffects.Defaults;
        RelitLook Light(string line, RelitLook fallback) => Array.IndexOf(LightNames, read.Get(line)?.ToLowerInvariant()) is var at and >= 0 ? (RelitLook)at : fallback;
        int Power(string line, int fallback) => Int(read, line, 0, 150) is { } power && StripMotionRules.Powers.Contains(power) ? power : fallback;
        return new()
        {
            Glow = Flag(read, StripAnimation) is null || (Flag(read, StripGlow) ?? defaults.Glow), Strength = Choice(read, GlowStrength, defaults.Strength),
            Lamps = Flag(read, GlowLamps) ?? defaults.Lamps, HealthColumn = Flag(read, GlowHealth) ?? defaults.HealthColumn, FatigueColumn = Flag(read, GlowFatigue) ?? defaults.FatigueColumn,
            SmoothLevels = Flag(read, GlowSmooth) ?? defaults.SmoothLevels,
            Animation = Flag(read, StripAnimation) ?? defaults.Animation, Liquid = Power(StripLiquid, defaults.Liquid), Boiling = Power(StripBoiling, defaults.Boiling),
            LampFlicker = Power(StripLampFlicker, defaults.LampFlicker), Current = Power(StripCurrent, defaults.Current),
            GroundLight = Light(GroundLight, defaults.GroundLight), ObjectLight = Light(ObjectLight, defaults.ObjectLight), PeopleLight = Light(PeopleLight, defaults.PeopleLight),
        };
    }

    private static IEnumerable<ArcanumConfigChange> EffectChanges(HdEffects effects) =>
    [
        new(StripGlow, Flag(effects.Glow)), new(GlowStrength, Choice(effects.Strength)), new(GlowLamps, Flag(effects.Lamps)), new(GlowHealth, Flag(effects.HealthColumn)), new(GlowFatigue, Flag(effects.FatigueColumn)),
        new(GlowSmooth, Flag(effects.SmoothLevels)),
        new(StripAnimation, Flag(effects.Animation)), new(StripLiquid, Number(effects.Liquid)), new(StripBoiling, Number(effects.Boiling)), new(StripLampFlicker, Number(effects.LampFlicker)), new(StripCurrent, Number(effects.Current)),
        new(GroundLight, LightNames[(int)effects.GroundLight]), new(ObjectLight, LightNames[(int)effects.ObjectLight]), new(PeopleLight, LightNames[(int)effects.PeopleLight]),
    ];

    private static StickTuning Stick(ArcanumConfigRead read, string deadzone, string sensitivity)
        => new(Int(read, deadzone, 0, StickTuning.Max) ?? StickTuning.Middle, Int(read, sensitivity, 0, StickTuning.Max) ?? StickTuning.Middle);

    /// <summary>The lines of <paramref name="settings"/>. A folder path the file cannot hold (white space at an end, a control character, over
    /// <see cref="AreaGameSettingsCodec.MaxPath"/>) is not stored: its line is removed.</summary>
    public static IReadOnlyList<ArcanumConfigChange> GameChanges(AreaGameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var pad = settings.PadPreferences.Validated();
        var path = settings.HdPackPath is { Length: <= AreaGameSettingsCodec.MaxPath } folder && ArcanumConfig.ValidValue(folder) ? folder : null;
        return
        [
            new(Difficulty, Number(settings.Difficulty)), new(TurnBased, Flag(settings.TurnBased)), new(FastTurnBased, Flag(settings.FastTurnBased)), new(AutoAttack, Flag(settings.AutoAttack)),
            new(TextFloaters, Number(settings.Floats)), new(FloatSpeed, Number(settings.FloatSpeed)), new(CombatTaunts, Flag(settings.CombatTaunts)), new(AutoSwitch, Flag(settings.AutoSwitchWeapons)), new(FollowerSkills, Flag(settings.FollowerSkills)),
            new(ViolenceFilter, Flag(settings.ViolenceFilter)), new(Brightness, Number(settings.Brightness)), new(TextDuration, Number(settings.TextDuration)),
            new(Hd, Flag(settings.HdInterface)), new(HdScreenLine, Choice(settings.HdScreen)),
            new(WorldZoom, settings.WorldZoomStep is >= 1 and <= SteamwovenWorldZoom.MaxStep ? Number(settings.WorldZoomStep) : "auto"),
            .. EffectChanges(settings.HdEffects),
            new(HdPack, HdPackSourceResolver.ModeName(settings.HdPackSource)), new(HdPackPath, path),
            new(CombatModeChosen, Flag(settings.CombatModeChosen)), new(ControlsLine, Choice(settings.Controls.Choice)), new(PromptStyleLine, Choice(settings.Controls.Prompts)),
            new(PadPauseLine, Flag(pad.PauseRealTime)), new(PadHoldsLine, Choice(pad.Holds)), new(PadGaitLine, Choice(pad.Gait)), new(AnswersWaitLine, Choice(pad.AnswersWait)), new(AnswersLine, Choice(pad.Answers)), new(NearSlotsLine, Choice(pad.NearSlots)), new(EmptySlotsLine, Choice(pad.EmptySlots)), new(PadTextLine, Choice(pad.TextSize)), new(PadMarginLine, Choice(pad.Margin)), new(StickWayLine, Flag(pad.AnyAngle)), new(StickGlideLine, Flag(pad.Glides)), new(PadThemeLine, Choice(pad.Theme)),
            new(LogbookRumorsLine, Choice(pad.Logbook.Rumors)), new(LogbookQuestsLine, Choice(pad.Logbook.Quests)), new(LogbookMessagesLine, Choice(pad.Logbook.Messages)),
            new(LogbookGroupsLine, Flag(pad.Logbook.Grouped)), new(LogbookFoldedLine, Number((int)pad.Logbook.Folded)), new(LogbookLeftOutLine, Number((int)pad.Logbook.LeftOut)),
            new(LeftDeadzoneLine, Number(pad.LeftStick.Deadzone)), new(LeftSensitivityLine, Number(pad.LeftStick.Sensitivity)),
            new(RightDeadzoneLine, Number(pad.RightStick.Deadzone)), new(RightSensitivityLine, Number(pad.RightStick.Sensitivity)),
        ];
    }

    public static AudioVolumes ReadAudio(ArcanumConfigRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return new(Int(read, EffectsVolume, 0, AudioVolumes.Max) ?? AudioVolumes.Default, Int(read, VoiceVolume, 0, AudioVolumes.Max) ?? AudioVolumes.Default,
            Int(read, MusicVolume, 0, AudioVolumes.Max) ?? AudioVolumes.Default);
    }

    public static IReadOnlyList<ArcanumConfigChange> AudioChanges(AudioVolumes volumes)
    {
        ArgumentNullException.ThrowIfNull(volumes);
        return [new(EffectsVolume, Number(volumes.Effects)), new(VoiceVolume, Number(volumes.Voice)), new(MusicVolume, Number(volumes.Music))];
    }

    public static bool ReadAlwaysRun(ArcanumConfigRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Flag(read, AlwaysRun) ?? false;
    }

    public static IReadOnlyList<ArcanumConfigChange> AlwaysRunChanges(bool value) => [new(AlwaysRun, Flag(value))];
}

/// <summary>ARC-UI-1130: the texts of the files the viewer kept its settings in before the one settings file (<c>null</c>: no such file).</summary>
public sealed record LegacySettingsTexts(string? Game, string? Audio, string? AlwaysRun, string? VisualProfile, string? Launcher)
{
    public const string GameFile = "game_settings_v1.json";
    public const string AudioFile = "audio_volumes_v1.json";
    public const string AlwaysRunFile = "always_run_v1.json";
    public const string VisualProfileFile = "visual_profile_v1.json";
    public const string LauncherFile = "launcher_v1.json";

    public bool Any => Game is not null || Audio is not null || AlwaysRun is not null || VisualProfile is not null || Launcher is not null;
}

/// <summary>ARC-UI-1130: the one-time move of a player's earlier settings files into the settings file. Each file is read by its own old
/// codec, so a file that was valid keeps every value and an invalid one is skipped (its settings stay at their defaults); the old files are
/// never changed or deleted, and are not read again once the settings file exists.</summary>
public static class ViewerSettingsMigration
{
    public static IReadOnlyList<ArcanumConfigChange> Import(LegacySettingsTexts legacy)
    {
        ArgumentNullException.ThrowIfNull(legacy);
        var changes = new List<ArcanumConfigChange>();
        if (legacy.Game is { } game && AreaGameSettingsCodec.Deserialize(game) is { } settings) changes.AddRange(ViewerSettingsConfig.GameChanges(settings with { CombatModeChosen = true }));
        if (legacy.Audio is { } audio && AudioVolumesCodec.Deserialize(audio) is { } volumes) changes.AddRange(ViewerSettingsConfig.AudioChanges(volumes));
        if (legacy.AlwaysRun?.Trim() is ("on" or "off") and var run) changes.AddRange(ViewerSettingsConfig.AlwaysRunChanges(run == "on"));
        // ARC-UI-2174: the old visual profile file is not imported (HD graphics is no longer a setting; the game file's hdInterface is the HD value).
        if (legacy.Launcher is { } launcher && LauncherLine(launcher) is { } line) changes.Add(new(LauncherSettingsFile.Line, line));
        return changes;
    }

    /// <summary>The launcher line of an old launcher file: a file this build reads is written again with its unknown keys; one of another
    /// schema (a newer build's) is kept as it is, on one line, so it stays refused for overwriting; an invalid one is skipped.</summary>
    private static string? LauncherLine(string text)
    {
        var read = LauncherSettingsCodec.Deserialize(text);
        try
        {
            return read.Status switch
            {
                LauncherSettingsReadStatus.Read => LauncherSettingsCodec.Serialize(read.Settings, read, indented: false),
                LauncherSettingsReadStatus.OtherSchema when JsonNode.Parse(text) is JsonObject root && root.ToJsonString() is { } compact
                    && ArcanumConfig.ValidValue(compact) => compact,
                _ => null,
            };
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException) { return null; }
    }
}
