using System.Globalization;
using System.Text.Json;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Input;
using Arcanum.Presentation.Display;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The original's cyclic control types (OP3): a slider bar, a list of a value file's texts, the module list.</summary>
public enum AreaOptionKind { Slider, List, Modules }

/// <summary>The original's option controls, page by page in slot order (OP2), then the project's (ARC-UI-014: the rule mode).</summary>
public enum AreaOption
{
    Module, Difficulty, ViolenceFilter, DefaultCombatMode, AutoAttack, AutoSwitchWeapons, AlwaysRun, FollowerSkills,
    Brightness, TextDuration, Floats, FloatSpeed, CombatTaunts,
    Effects, Voice, Music,
    Rules, ControlScheme, PromptStyle, EvidenceLog,
    PadPause, PadHolds, LeftDeadzone, LeftSensitivity, RightDeadzone, RightSensitivity, PadGait, AnswersWait, NearSlots, PadText, PadMargin, EmptySlots, StickWay, PadTheme, PadAnswers,
}

/// <param name="Max">The original's highest value (a slider's 10 unless its record says otherwise, a list's last message number; a
/// project list's last index).</param>
/// <param name="Limit">Steamwoven's highest value: <see cref="Max"/>, or lower where the higher values are not built.</param>
/// <param name="ValueTable">The list's value file (its message numbers are the values, OP3); null for a slider.</param>
/// <param name="Setting">The original's <c>arcanum.cfg</c> setting name.</param>
/// <param name="Default">The value the original registers.</param>
/// <param name="Unavailable">Why Steamwoven hides the control; null when it is shown.</param>
/// <param name="LimitNote">What the values above <see cref="Limit"/> are, for the window's note.</param>
/// <param name="Project">A control the original's table does not have (ARC-UI-014): its label and values are the project's texts only,
/// never a message of the game's files, and <see cref="Setting"/> names the project's setting, not an <c>arcanum.cfg</c> one.</param>
public sealed record AreaOptionControl(AreaOption Option, AreaOptionsPage Page, int Slot, AreaOptionKind Kind, int Max, int Limit, string? ValueTable,
    string Setting, int Default, string? Unavailable, string? LimitNote = null, bool Project = false)
{
    /// <summary>The label's message in <c>mes\options_ui.mes</c>: 100 + 100 × page + slot (OP2); none for a project control.</summary>
    public int? LabelMessage => Project ? null : 100 + 100 * (int)Page + Slot;
    public bool Shown => Unavailable is null;

    /// <summary>The value after an arrow (OP3): a list wraps around at either end, a slider stops there (null: no change).</summary>
    public int? Step(int value, int direction)
    {
        if (direction == 0 || value < 0 || value > Limit) return null;
        var next = value + Math.Sign(direction);
        if (next >= 0 && next <= Limit) return next;
        return Kind == AreaOptionKind.Slider ? null : next < 0 ? Limit : 0;
    }
}

/// <summary>
/// ARC-UI-013: the original's options window (window 6, ledger OP1–OP8) as Steamwoven offers it. The table is the original's: 16
/// controls on three pages, each with its <c>arcanum.cfg</c> setting and registered default. Steamwoven shows the controls whose
/// function it has (difficulty, the default combat mode, auto attack, Always Run, ARC-UI-021's floating text
/// level and speed, the three volumes) and hides the rest with the reason (FR-UI-001: only what the profile supports); a page all of
/// whose controls are hidden is hidden too.
/// </summary>
public static class AreaOptionTable
{
    public const string NoModules = "one module is offered; choosing a module is not built";
    public const string NoVideoPage = "no video control is built";
    public const string OffOn = "mes/OptionsOffOn.mes";
    public const string Difficulties = "mes/OptionsDifficulty.mes";
    public const string CombatModes = "mes/OptionsCombatMode.mes";
    public const string FloatLevels = "mes/OptionsFloats.mes";
    /// <summary>The rule mode control's values (a project list, no game file): <see cref="RuleMode"/> in its order.</summary>
    public const string RuleModes = "project:rule modes";
    /// <summary>The evidence log control's values since ARC-UI-1797: Off, On (a session without a task), then the test script's tasks 1 to 8 (each starts
    /// the session if it is off); ARC-GPAD-1376's two lines (the log and its task marker) are this one line.</summary>
    public const string EvidenceLogValues = "project:evidence log";
    public const int TestTaskCount = 8;
    /// <summary>ARC-UI-1797: the original registers "text duration" 6 (OP5); the Video page shows it and the settings file keeps it.</summary>
    public const int TextDurationDefault = 6, TextDurationMax = 10;
    /// <summary>ARC-GPAD-1374, ARC-GPAD-1463: the pad controls' values (project lists, no game file): <see cref="ControlChoice"/> (the
    /// Controls line) and <see cref="Arcanum.Input.PromptStyle"/> in their order, the pad pause off and on, and <see cref="PadHoldMode"/> in its order.</summary>
    public const string ControlSchemes = "project:control scheme", PromptStyles = "project:prompt style",
        PadPauses = "project:pad pause", PadHoldModes = "project:pad holds", PadGaits = "project:pad gait", AnswersWaits = "project:answers wait", AnswersShown = "project:answers", NearSlotsShown = "project:near slots", EmptySlotsShown = "project:empty slots", PadTexts = "project:pad text", PadMargins = "project:pad margin", StickWays = "project:stick way", PadThemesOffered = "project:pad theme";

    /// <summary>Every control of the original's table (0x5CCD78, three pages of eight slots; OP2).</summary>
    public static IReadOnlyList<AreaOptionControl> All { get; } = Array.AsReadOnly(new AreaOptionControl[]
    {
        new(AreaOption.Module, AreaOptionsPage.Game, 0, AreaOptionKind.Modules, 0, 0, null, "module", 0, NoModules),
        new(AreaOption.Difficulty, AreaOptionsPage.Game, 1, AreaOptionKind.List, 2, 2, Difficulties, "difficulty", 1, null),
        new(AreaOption.ViolenceFilter, AreaOptionsPage.Game, 2, AreaOptionKind.List, 1, 1, OffOn, "violence filter", 0, null),
        new(AreaOption.DefaultCombatMode, AreaOptionsPage.Game, 3, AreaOptionKind.List, 2, 2, CombatModes, "turn-based", 0, null),
        new(AreaOption.AutoAttack, AreaOptionsPage.Game, 4, AreaOptionKind.List, 1, 1, OffOn, "auto attack", 1, null),
        new(AreaOption.AutoSwitchWeapons, AreaOptionsPage.Game, 5, AreaOptionKind.List, 1, 1, OffOn, "auto switch", 0, null),
        new(AreaOption.AlwaysRun, AreaOptionsPage.Game, 6, AreaOptionKind.List, 1, 1, OffOn, "always run", 0, null),
        new(AreaOption.FollowerSkills, AreaOptionsPage.Game, 7, AreaOptionKind.List, 1, 1, OffOn, "follower skills", 1, null),
        new(AreaOption.Brightness, AreaOptionsPage.Video, 0, AreaOptionKind.Slider, 9, 9, null, "brightness", 0, null),
        new(AreaOption.TextDuration, AreaOptionsPage.Video, 1, AreaOptionKind.Slider, TextDurationMax, TextDurationMax, null, "text duration", TextDurationDefault, null),
        // ARC-UI-021: the floating text (CH10).
        new(AreaOption.Floats, AreaOptionsPage.Video, 2, AreaOptionKind.List, 2, 2, FloatLevels, "text floaters", FloaterRules.DefaultLevel, null),
        new(AreaOption.FloatSpeed, AreaOptionsPage.Video, 3, AreaOptionKind.Slider, 10, 10, null, "float speed", FloaterRules.DefaultSpeed, null),
        new(AreaOption.CombatTaunts, AreaOptionsPage.Video, 4, AreaOptionKind.List, 1, 1, OffOn, "combat taunts", 1, null),
        new(AreaOption.Effects, AreaOptionsPage.Sound, 0, AreaOptionKind.Slider, 10, 10, null, "effects volume", 5, null),
        new(AreaOption.Voice, AreaOptionsPage.Sound, 1, AreaOptionKind.Slider, 10, 10, null, "voice volume", 5, null),
        new(AreaOption.Music, AreaOptionsPage.Sound, 2, AreaOptionKind.Slider, 10, 10, null, "music volume", 5, null),
        // ARC-UI-014: the rule mode (owner decision D8: the settings menu may switch it in play), after the original's eight Game slots.
        new(AreaOption.Rules, AreaOptionsPage.Game, 8, AreaOptionKind.List, 1, 1, RuleModes, "rules", (int)RuleMode.Steamwoven, null, Project: true),
        // ARC-GPAD-1463 (concept docs/input/controller-schemes.md §0.1, owner request 2026-11-12): one Controls line: what a pad in hand plays
        // with, switching at run time and saved with the game settings. The original mouse and keyboard are live in every value.
        // ARC-GPAD-1374: the prompt style (the glyph family override) sits beside it. ARC-UI-1737: the Game page holds the original's eight slots (the
        // seven original lines it shows or will show, and Rules), so the two lines left it; they are the first of the page Controls.
        new(AreaOption.ControlScheme, AreaOptionsPage.Controls, 0, AreaOptionKind.List, 1, 1, ControlSchemes, "controls", (int)ControlChoice.Gamepad, null, Project: true),
        new(AreaOption.PromptStyle, AreaOptionsPage.Controls, 1, AreaOptionKind.List, 4, 4, PromptStyles, "prompt style", (int)Arcanum.Input.PromptStyle.Auto, null, Project: true),
        // ARC-GPAD-1376: the opt-in evidence log of the controller test (concept §0.8) and the marker of the test script's task (concept §5: the log's task
        // start and end lines, so the summariser can time it); off at every start, never saved. ARC-UI-1737: the original's Violence Filter needs a Game page
        // slot and the page holds eight lines, so the two test lines moved to the Video page; ARC-UI-1797: Text Duration needs the Video page's second slot,
        // so the two lines became one: Off, On, then Task 1 to 8 (the log and the task marker at once). It left the full Video page to a line the player needs.
        new(AreaOption.EvidenceLog, AreaOptionsPage.Sound, 3, AreaOptionKind.List, 1 + TestTaskCount, 1 + TestTaskCount, EvidenceLogValues, "evidence log", 0, null, Project: true),
        // ARC-UI-146: the HD graphics, HD interface and HD pack lines (ARC-UI-089, ARC-UI-095, ARC-DEV-350) moved to the launcher screen (ARC-UI-143).
        // The switches of the pad; a stick's slider in the middle is the normal value.
        new(AreaOption.PadPause, AreaOptionsPage.Controls, 2, AreaOptionKind.List, 1, 1, PadPauses, "pad pause", 1, null, Project: true),
        new(AreaOption.PadHolds, AreaOptionsPage.Controls, 3, AreaOptionKind.List, 1, 1, PadHoldModes, "pad holds", (int)PadHoldMode.Hold, null, Project: true),
        new(AreaOption.LeftDeadzone, AreaOptionsPage.Controls, 4, AreaOptionKind.Slider, StickTuning.Max, StickTuning.Max, null, "left stick deadzone", StickTuning.Middle, null, Project: true),
        new(AreaOption.LeftSensitivity, AreaOptionsPage.Controls, 5, AreaOptionKind.Slider, StickTuning.Max, StickTuning.Max, null, "left stick sensitivity", StickTuning.Middle, null, Project: true),
        new(AreaOption.RightDeadzone, AreaOptionsPage.Controls, 6, AreaOptionKind.Slider, StickTuning.Max, StickTuning.Max, null, "right stick deadzone", StickTuning.Middle, null, Project: true),
        new(AreaOption.RightSensitivity, AreaOptionsPage.Controls, 7, AreaOptionKind.Slider, StickTuning.Max, StickTuning.Max, null, "right stick sensitivity", StickTuning.Middle, null, Project: true),
        // The page Controls is full: what the gamepad interface looks like and how it waits has a page of its own.
        new(AreaOption.PadGait, AreaOptionsPage.Gamepad, 1, AreaOptionKind.List, 1, 1, PadGaits, "pad gait", (int)PadGaitChoice.Tilt, null, Project: true),
        new(AreaOption.AnswersWait, AreaOptionsPage.Gamepad, 2, AreaOptionKind.List, 2, 2, AnswersWaits, "answers wait", (int)PadAnswersWait.Quarter, null, Project: true),
        new(AreaOption.NearSlots, AreaOptionsPage.Gamepad, 4, AreaOptionKind.List, 1, 1, NearSlotsShown, "near slots", (int)PadNearSlots.Always, null, Project: true),
        new(AreaOption.PadText, AreaOptionsPage.Gamepad, 0, AreaOptionKind.List, 2, 2, PadTexts, "pad text", (int)PadTextSize.Normal, null, Project: true),
        // The page Gamepad has its eight lines, as many as the background has places; the margin is a matter of the screen.
        new(AreaOption.PadMargin, AreaOptionsPage.Video, 5, AreaOptionKind.List, 1, 1, PadMargins, "pad margin", (int)Arcanum.Input.PadMargin.Screen, null, Project: true),
        new(AreaOption.EmptySlots, AreaOptionsPage.Gamepad, 5, AreaOptionKind.List, 2, 2, EmptySlotsShown, "empty slots", (int)PadEmptySlots.Briefly, null, Project: true),
        new(AreaOption.StickWay, AreaOptionsPage.Gamepad, 6, AreaOptionKind.List, 3, 3, StickWays, "stick way", 0, null, Project: true),
        // The last of the eight places.
        new(AreaOption.PadTheme, AreaOptionsPage.Gamepad, 7, AreaOptionKind.List, 2, 2, PadThemesOffered, "pad theme", (int)Arcanum.Input.PadTheme.Wood, null, Project: true),
        new(AreaOption.PadAnswers, AreaOptionsPage.Gamepad, 3, AreaOptionKind.List, 1, 1, AnswersShown, "answers", (int)Arcanum.Input.PadAnswers.Words, null, Project: true),
    });

    public static AreaOptionControl Of(AreaOption option) => All[(int)option];

    /// <summary>A page's controls in slot order (hidden ones included).</summary>
    public static IReadOnlyList<AreaOptionControl> Page(AreaOptionsPage page) => All.Where(control => control.Page == page).OrderBy(control => control.Slot).ToArray();

    /// <summary>A page Steamwoven offers: one with a shown control.</summary>
    public static bool Offered(AreaOptionsPage page) => All.Any(control => control.Page == page && control.Shown);
}

/// <summary>The values the window shows, from the host's settings (the original reads each through its getter when the page opens, OP4);
/// <paramref name="Rules"/> is the rule mode the session plays by (ARC-UI-014), <paramref name="Floats"/> and <paramref name="FloatSpeed"/>
/// the floating text's level and speed (ARC-UI-021).</summary>
public sealed record AreaGameOptions(int Difficulty, int CombatMode, bool AutoAttack, bool AlwaysRun, int Effects, int Voice, int Music,
    RuleMode Rules = RuleMode.Steamwoven, int Floats = FloaterRules.DefaultLevel, int FloatSpeed = FloaterRules.DefaultSpeed, bool EvidenceLog = false, int TestTask = 0,
    ControlSchemeSettings? Controls = null, bool CombatTaunts = true, bool ViolenceFilter = false, int Brightness = 0, bool AutoSwitchWeapons = false, bool FollowerSkills = true, int TextDuration = AreaOptionTable.TextDurationDefault)
{
    /// <summary>ARC-GPAD-1374: the pad's settings the page Controls shows (the defaults when the host passes none).</summary>
    public ControlSchemeSettings Schemes => Controls ?? ControlSchemeSettings.Default;

    /// <summary>A shown control's value; null for a hidden one.</summary>
    public int? Value(AreaOption option) => option switch
    {
        AreaOption.Difficulty => Difficulty,
        AreaOption.DefaultCombatMode => CombatMode,
        AreaOption.AutoAttack => AutoAttack ? 1 : 0,
        AreaOption.AlwaysRun => AlwaysRun ? 1 : 0,
        AreaOption.Effects => Effects,
        AreaOption.Voice => Voice,
        AreaOption.Music => Music,
        AreaOption.Rules => (int)Rules,
        AreaOption.EvidenceLog => EvidenceLog ? 1 + TestTask : 0, // ARC-UI-1797: Off, On, Task 1 to 8 (a task runs only while the log is on)
        AreaOption.TextDuration => TextDuration,
        AreaOption.ControlScheme => (int)Schemes.Choice,
        AreaOption.PromptStyle => (int)Schemes.Prompts,
        AreaOption.PadPause => Schemes.Preferences.PauseRealTime ? 1 : 0,
        AreaOption.PadHolds => (int)Schemes.Preferences.Holds,
        AreaOption.PadGait => (int)Schemes.Preferences.Gait,
        AreaOption.LeftDeadzone => Schemes.Preferences.LeftStick.Deadzone,
        AreaOption.LeftSensitivity => Schemes.Preferences.LeftStick.Sensitivity,
        AreaOption.RightDeadzone => Schemes.Preferences.RightStick.Deadzone,
        AreaOption.RightSensitivity => Schemes.Preferences.RightStick.Sensitivity,
        AreaOption.AnswersWait => (int)Schemes.Preferences.AnswersWait,
        AreaOption.PadAnswers => (int)Schemes.Preferences.Answers,
        AreaOption.NearSlots => (int)Schemes.Preferences.NearSlots,
        AreaOption.EmptySlots => (int)Schemes.Preferences.EmptySlots,
        AreaOption.PadText => (int)Schemes.Preferences.TextSize,
        AreaOption.PadMargin => (int)Schemes.Preferences.Margin,
        AreaOption.StickWay => (Schemes.Preferences.AnyAngle ? 1 : 0) + (Schemes.Preferences.Glides ? 2 : 0),
        AreaOption.PadTheme => (int)Schemes.Preferences.Theme,
        AreaOption.Floats => Floats,
        AreaOption.FloatSpeed => FloatSpeed,
        AreaOption.CombatTaunts => CombatTaunts ? 1 : 0,
        AreaOption.ViolenceFilter => ViolenceFilter ? 1 : 0,
        AreaOption.Brightness => Brightness,
        AreaOption.AutoSwitchWeapons => AutoSwitchWeapons ? 1 : 0,
        AreaOption.FollowerSkills => FollowerSkills ? 1 : 0,
        _ => null,
    };
}

/// <summary>
/// ARC-UI-013: the original's settings the viewer keeps that no earlier store holds (Always Run and the volumes have their own):
/// <c>difficulty</c> 0–2 (easy, moderate, hard; default 1), <c>turn-based</c> (default off) and <c>auto attack</c> (default on), as
/// the original registers them (OP5); ARC-UI-021: <c>text floaters</c> 0–2 (default 1) and <c>float speed</c> 0–10 (default 2). User
/// preferences, never part of a save (FR-LIFECYCLE-004).
/// </summary>
public sealed record AreaGameSettings
{
    public const int MaxDifficulty = 2;

    private readonly int _difficulty;
    private readonly int _floats = FloaterRules.DefaultLevel;
    private readonly int _floatSpeed = FloaterRules.DefaultSpeed;

    public AreaGameSettings(int difficulty, bool turnBased, bool autoAttack) => (Difficulty, TurnBased, AutoAttack) = (difficulty, turnBased, autoAttack);

    public int Difficulty
    {
        get => _difficulty;
        init => _difficulty = value is < 0 or > MaxDifficulty ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
    }
    public bool TurnBased { get; init; }

    /// <summary>ARC-COMBAT-5427: the "fast turn-based" setting (default off; <see cref="Arcanum.Simulation.Combat.TurnBasedRules.FastTurn"/> reads it). Space's toggle leaves it, so turn-based switched on again is fast again.</summary>
    public bool FastTurnBased { get; init; }

    /// <summary>ARC-COMBAT-5427: the Default Combat Mode value the options show: 0 real time, 1 turn-based, 2 fast turn-based (only while <paramref name="turnBased"/> is on).</summary>
    [OriginalFunction(0x589610, OriginalFunctionScope.Partial)]
    public static int CombatMode(bool turnBased, bool fast) => !turnBased ? 0 : fast ? 2 : 1;

    /// <summary>ARC-COMBAT-5427: the two settings a Default Combat Mode value writes: 0 both off, 1 turn-based alone, 2 both.</summary>
    [OriginalFunction(0x5896A0, OriginalFunctionScope.Partial)]
    public AreaGameSettings WithCombatMode(int mode) => mode is < 0 or > 2 ? throw new ArgumentOutOfRangeException(nameof(mode)) : this with { TurnBased = mode >= 1, FastTurnBased = mode == 2 };

    public bool AutoAttack { get; init; }

    /// <summary>ARC-UI-2174: the one HD setting (default off; only the launcher's HD row saves it, H and the palette action change it for their run): the interface art and fonts draw their HD
    /// redraws and the relit lighting is on, together. The name is the earlier interface switch (ARC-UI-095); the saved line is <c>hd</c>.</summary>
    public bool HdInterface { get; init; }

    /// <summary>The settings of the launcher's tab "HD effects": the glow of the bottom strip and the light of the world. (ARC-UI-5807, ARC-UI-6538)</summary>
    public HdEffects HdEffects { get; init; } = HdEffects.Defaults;

    /// <summary>ARC-UI-3059: the world's zoom in the Steamwoven look, in whole steps: 0 = automatic (the highest step the window offers), else 1 to 4 (a step above the window's cap reads as the cap, see <see cref="SteamwovenWorldZoom"/>).
    /// Read only while the Steamwoven look is on; the settings line is <c>world zoom</c>.</summary>
    public int WorldZoomStep { get; init; }

    /// <summary>The part of the window the game takes with HD On: the whole window, or the original's 4:3 with black around it. (ARC-UI-6535)</summary>
    public HdScreen HdScreen { get; init; }

    /// <summary>ARC-DEV-350: where the active HD pack is read from (default Auto); it takes effect at the next start.</summary>
    public HdPackSourceMode HdPackSource { get; init; }

    /// <summary>ARC-DEV-350: the folder the player chose for <see cref="HdPackSourceMode.Custom"/> (a pack or a folder of packs); null until chosen.</summary>
    public string? HdPackPath { get; init; }

    /// <summary>What a pad in hand plays with, the options line Controls.</summary>
    public ControlChoice Control { get; init; }
    public PromptStyle Prompts { get; init; }
    /// <summary>The pause, hold and stick switches of the pad, the options window's page Controls.</summary>
    public PadPreferences PadPreferences { get; init; } = PadPreferences.Default;

    /// <summary>The settings of the pad as the foundation's record; a value outside its enum reads as its default there.</summary>
    public ControlSchemeSettings Controls => new ControlSchemeSettings(Control, Prompts) { Preferences = PadPreferences }.Validated();

    /// <summary>The "text floaters" level (<see cref="FloaterRules.Never"/>, messages, numbers).</summary>
    public int Floats
    {
        get => _floats;
        init => _floats = value is < 0 or > FloaterRules.MaxLevel ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
    }

    /// <summary>ARC-AI-1527: the "combat taunts" setting (OH5, 0x4B82E0; default on, the original registers 1): at the end of a hit the hero's followers may comment (<see cref="Arcanum.Simulation.Ai.FollowerRules.TauntKindOf"/>).</summary>
    public bool CombatTaunts { get; init; } = true;

    /// <summary>ARC-UI-1737: the "violence filter" setting (OH2, the global 0x5DE6A4; default off): on, no pool of blood is left, a dying critter falls down plainly and the hit's blood effect is the clean one.</summary>
    public bool ViolenceFilter { get; init; }

    private readonly int _brightness;
    private readonly int _textDuration = AreaOptionTable.TextDurationDefault;

    /// <summary>ARC-UI-1797: the "text duration" setting (the original's, default 6, whole values 0 to <see cref="AreaOptionTable.TextDurationMax"/>; its text bubbles live this many seconds, 0x4D5EB0). The options line shows it and the settings file keeps it; the text bubbles over objects read it (ARC-UI-1997).</summary>
    public int TextDuration
    {
        get => _textDuration;
        init => _textDuration = value is < 0 or > AreaOptionTable.TextDurationMax ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
    }

    /// <summary>ARC-UI-1737: the "brightness" setting (OH1, whole values 0 to <see cref="BrightnessRules.Max"/>; default 0): the display's gamma factor 1.0 + 0.1 × the value, here the final colour multiply.</summary>
    public int Brightness
    {
        get => _brightness;
        init => _brightness = value is < 0 or > BrightnessRules.Max ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
    }
    /// <summary>ARC-COMBAT-1720: the "auto switch" setting (OH3, getter 0x4B8330; the original never registers it, so it reads 0 until written: default off): the hero's weapon wearing out wields the best remaining weapon for the target (0x4B83E0). The settings file's <c>auto switch</c> line; ARC-COMBAT-1738 shows its options row (Game page, the original's sixth slot).</summary>
    public bool AutoSwitchWeapons { get; init; }

    /// <summary>ARC-COMBAT-1777: the "follower skills" setting (OH4, getter 0x4C8FA0, the skill module's init registers 1: default on): the PC's lockpick item use and the skill bar's Disarm Traps let the follower with the best effectiveness minus difficulty act instead (the chooser 0x4C9050). The settings file's <c>follower skills</c> line; the options row is the Game page's seventh slot.</summary>
    public bool FollowerSkills { get; init; } = Arcanum.Simulation.Skills.FollowerSkillRules.DefaultOn;

    /// <summary>The "float speed" (a step of speed + 1 px).</summary>
    public int FloatSpeed
    {
        get => _floatSpeed;
        init => _floatSpeed = value is < 0 or > FloaterRules.MaxSpeed ? throw new ArgumentOutOfRangeException(nameof(value)) : value;
    }

    /// <summary>The player chose the combat mode, by Default Combat Mode or by the key of the mode; a value that came with a loaded round or a new game is no choice.</summary>
    public bool CombatModeChosen { get; init; }

    /// <summary>The settings with a combat mode the player chose.</summary>
    public AreaGameSettings ChooseCombatMode(int mode) => WithCombatMode(mode) with { CombatModeChosen = true };

    /// <summary>The settings a new game starts with: turn-based when a pad is in hand and the player never chose the mode (owner, 2026-12-28), else as they are. Not a choice by itself.</summary>
    public AreaGameSettings ForNewGame(bool padInHand) => padInHand && !CombatModeChosen ? WithCombatMode(1) : this;

    public static AreaGameSettings Defaults { get; } = new(1, RealTimeCombatRules.TurnBasedDefault, RealTimeCombatRules.AutoAttackDefault);

    /// <summary>The session's difficulty for the setting (0 easy, 1 normal, 2 hard: the skill and experience readers, SC2/XP1).</summary>
    public GameDifficulty SessionDifficulty => Difficulty switch { 0 => GameDifficulty.Easy, 2 => GameDifficulty.Hard, _ => GameDifficulty.Normal };
}

/// <summary>ARC-UI-013: the preference file's text, <c>{"version":6,"difficulty":D,"turnBased":B,"autoAttack":B,"floats":F,"floatSpeed":S,"hdInterface":B,"hdPack":"auto|game|custom","hdPackPath":null|"FOLDER"}</c>
/// (ARC-UI-021 added the floaters, ARC-UI-095 the HD interface, ARC-DEV-350 the pack source and path, ARC-UI-140 the generated interface);
/// a version 1 file (the first four) reads with the floaters' defaults, a version 2 file (the first six) with the HD interface off, a
/// version 3 file (the first seven) with the HD pack source Auto, a version 4 file (the first nine) as it is, and a version 5 file (those nine and the generated interface of ARC-UI-140) with that value read and ignored (ARC-UI-3142 retired the choice: HD On is the Steamwoven interface). Anything else (another version, a missing, extra or out-of-range value) reads as null; the caller then uses the defaults.</summary>
public static class AreaGameSettingsCodec
{
    public const int Version = 6;
    /// <summary>The longest folder path the file may hold.</summary>
    public const int MaxPath = 1024;

    public static string Serialize(AreaGameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return string.Create(CultureInfo.InvariantCulture,
            $"{{\"version\":{Version},\"difficulty\":{settings.Difficulty},\"turnBased\":{(settings.TurnBased ? "true" : "false")},\"autoAttack\":{(settings.AutoAttack ? "true" : "false")},\"floats\":{settings.Floats},\"floatSpeed\":{settings.FloatSpeed},\"hdInterface\":{(settings.HdInterface ? "true" : "false")},\"hdPack\":\"{HdPackSourceResolver.ModeName(settings.HdPackSource)}\",\"hdPackPath\":{(settings.HdPackPath is null ? "null" : JsonSerializer.Serialize(settings.HdPackPath))}}}");
    }

    public static AreaGameSettings? Deserialize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var v) || v is not (1 or 2 or 3 or 4 or 5 or Version)) return null;
            var count = v == 1 ? 4 : v == 2 ? 6 : v == 3 ? 7 : v is 4 or Version ? 9 : 10;
            var names = root.EnumerateObject().Select(p => p.Name).ToArray();
            if (names.Length != count || names.Distinct(StringComparer.Ordinal).Count() != count) return null;
            if (!Int(root, "difficulty", 0, AreaGameSettings.MaxDifficulty, out var d)) return null;
            if (!Bool(root, "turnBased", out var turnBased) || !Bool(root, "autoAttack", out var autoAttack)) return null;
            var settings = new AreaGameSettings(d, turnBased, autoAttack);
            if (v == 1) return settings;
            if (!Int(root, "floats", 0, FloaterRules.MaxLevel, out var floats) || !Int(root, "floatSpeed", 0, FloaterRules.MaxSpeed, out var speed)) return null;
            settings = settings with { Floats = floats, FloatSpeed = speed };
            if (v == 2) return settings;
            if (!Bool(root, "hdInterface", out var hdInterface)) return null;
            settings = settings with { HdInterface = hdInterface };
            if (v == 3) return settings;
            if (!root.TryGetProperty("hdPack", out var mode) || mode.ValueKind != JsonValueKind.String || !HdPackSourceResolver.TryParseMode(mode.GetString(), out var source)) return null;
            if (!root.TryGetProperty("hdPackPath", out var path) || path.ValueKind is not (JsonValueKind.Null or JsonValueKind.String)) return null;
            var folder = path.GetString();
            if (folder is not null && (folder.Length == 0 || folder.Length > MaxPath || folder.Contains('\0'))) return null;
            settings = settings with { HdPackSource = source, HdPackPath = folder };
            if (v is 4 or Version) return settings;
            // A version 5 file holds the retired generated-interface value: it must still be a boolean, and it is ignored.
            return Bool(root, "generatedInterface", out _) ? settings : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool Int(JsonElement root, string name, int minimum, int maximum, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value)
            && value >= minimum && value <= maximum;
    }

    private static bool Bool(JsonElement root, string name, out bool value)
    {
        value = false;
        if (!root.TryGetProperty(name, out var element) || element.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        value = element.GetBoolean();
        return true;
    }
}

/// <summary>
/// ARC-UI-013: the options window's texts: the control labels of <c>mes\options_ui.mes</c> and the value texts of the list controls'
/// files, read from the installed game when they read (the player's language), otherwise the project's English text with the reason
/// in <see cref="Detail"/>. The page and Done buttons' labels are in <c>MainMenu.mes</c> (<see cref="AreaMainMenuTexts"/>). Godot-free.
/// </summary>
public sealed class AreaOptionsTexts
{
    public const string LabelsPath = "mes/options_ui.mes";
    private const int MaxText = 64;
    private static readonly IReadOnlyDictionary<int, string> ProjectLabels = new Dictionary<int, string>
    {
        [100] = "Module", [101] = "Difficulty", [102] = "Violence Filter", [103] = "Default Combat Mode", [104] = "Auto Attack",
        [105] = "Auto Switch Weapons", [106] = "Always Run", [107] = "Follower Skills",
        [200] = "Brightness", [201] = "Text Duration", [202] = "Floats", [203] = "Float Speed", [204] = "Combat Taunts",
        [300] = "Effects", [301] = "Voice", [302] = "Music",
    };
    private static readonly IReadOnlyDictionary<string, string[]> ProjectValues = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [AreaOptionTable.OffOn] = ["Off", "On"],
        [AreaOptionTable.Difficulties] = ["Easy", "Moderate", "Hard"],
        [AreaOptionTable.CombatModes] = ["Real Time", "Turn Based", "Fast Turn Based"],
        [AreaOptionTable.FloatLevels] = ["Never", "Minimal", "Verbose"],
    };
    // ARC-UI-014: the project controls' texts, never looked up in the game's files.
    private static readonly IReadOnlyDictionary<AreaOption, string> ProjectControlLabels = new Dictionary<AreaOption, string>
    {
        [AreaOption.Rules] = "Rules", [AreaOption.EvidenceLog] = "Evidence Log",
        [AreaOption.ControlScheme] = "Controls", [AreaOption.PromptStyle] = "Prompt style",
        [AreaOption.PadPause] = "Pad Pause", [AreaOption.PadHolds] = "Pad Holds",
        [AreaOption.LeftDeadzone] = "Left Deadzone", [AreaOption.LeftSensitivity] = "Left Speed",
        [AreaOption.RightDeadzone] = "Right Deadzone", [AreaOption.RightSensitivity] = "Right Speed",
        [AreaOption.PadGait] = "Walk and Run",
        [AreaOption.AnswersWait] = "Answers Wait", [AreaOption.PadAnswers] = "Answers",
        [AreaOption.NearSlots] = "Near Slots", [AreaOption.EmptySlots] = "Empty Slots",
        [AreaOption.PadText] = "Pad Text", [AreaOption.PadMargin] = "Pad Margin",
        [AreaOption.StickWay] = "Stick Walks", [AreaOption.PadTheme] = "Theme",
    };
    private static readonly IReadOnlyDictionary<string, string[]> ProjectControlValues = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [AreaOptionTable.RuleModes] = ["Steamwoven", "Original"],
        [AreaOptionTable.EvidenceLogValues] = ["Off", "On", "Task 1", "Task 2", "Task 3", "Task 4", "Task 5", "Task 6", "Task 7", "Task 8"],
        [AreaOptionTable.ControlSchemes] = ["Pad Interface", "Original Windows"],
        [AreaOptionTable.PromptStyles] = ["Auto", "Xbox", "PlayStation", "Nintendo", "Steam Deck"],
        [AreaOptionTable.PadPauses] = ["Off", "On"],
        [AreaOptionTable.PadHoldModes] = ["Hold", "Toggle"],
        [AreaOptionTable.PadGaits] = ["By tilt", "By switch"],
        [AreaOptionTable.AnswersWaits] = ["Off", "1/4 second", "1/2 second"],
        [AreaOptionTable.AnswersShown] = ["The words alone", "Where they lead"],
        [AreaOptionTable.NearSlotsShown] = ["Always", "In a fight"],
        [AreaOptionTable.EmptySlotsShown] = ["Briefly", "Always", "Never"],
        [AreaOptionTable.PadTexts] = ["100 %", "125 %", "150 %"],
        [AreaOptionTable.PadMargins] = ["Screen", "Television"],
        [AreaOptionTable.StickWays] = ["8 directions", "Any angle", "8 dir., gliding", "Any, gliding"],
        [AreaOptionTable.PadThemesOffered] = ["Brass and Wood", "Dark Glass", AutoWood],
    };
    private readonly Func<string, int, string?> _original;

    private AreaOptionsTexts(Func<string, int, string?> original, bool fromGame, string detail)
    {
        _original = original; FromGame = fromGame; Detail = detail;
    }

    /// <summary>What the value Auto of the line Theme says, as long as its field holds: the theme it gives now.</summary>
    public const string AutoWood = "Auto (Wood)", AutoGlass = "Auto (Glass)";

    /// <summary>What the window says in its notice on a device that does not tell whether it is in dark mode (<see cref="AreaMainMenu.Told"/>).</summary>
    public const string AutoUntoldNote = "Theme: this device does not tell whether it is in dark mode, so Auto is Brass and Wood";

    /// <summary>The device tells whether it is in dark mode (<see cref="Pad.PadThemeMode.Tells"/>).</summary>
    public bool DeviceTells { get; set; } = true;

    /// <summary>The theme in use, one of <see cref="Pad.PadThemes.All"/>.</summary>
    public string ThemeNow { get; set; } = Pad.PadThemes.Usual;

    public bool FromGame { get; }
    public string Detail { get; }

    public static AreaOptionsTexts Project(string reason) => new((_, _) => null, false, reason ?? throw new ArgumentNullException(nameof(reason)));

    /// <summary>Texts over a lookup by file and message number (tests); what it does not answer takes the project's text.</summary>
    public static AreaOptionsTexts From(Func<string, int, string?> messages, string detail) =>
        new(messages ?? throw new ArgumentNullException(nameof(messages)), true, detail ?? throw new ArgumentNullException(nameof(detail)));

    /// <summary>Reads the label and value files from the game folder of <paramref name="modulePath"/> (game start sources, as the
    /// menu's texts); a file that does not read leaves its texts the project's, named in <see cref="Detail"/>.</summary>
    public static AreaOptionsTexts Load(string modulePath)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) return Project($"{LabelsPath} not read ({found.Status} {found.Detail})");
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return Project($"{LabelsPath} not read (content stack {opened.Status})");
        using var stack = opened.Stack!;
        var kept = new Dictionary<(string, int), string>();
        var missing = new List<string>();
        foreach (var (path, numbers) in ProjectValues.Select(pair => (pair.Key, Enumerable.Range(0, pair.Value.Length)))
            .Prepend((LabelsPath, ProjectLabels.Keys)))
        {
            if (AreaStartingHero.Table(stack, path, ContentLoadPhase.GameStart, required: true, out var detail) is not { } table) { missing.Add(detail ?? path); continue; }
            foreach (var number in numbers)
                if (table.Find(number) is { } message && MesText.Decode(message, AreaHoverIndex.TextProfile) is { Status: MesDecodeStatus.Decoded, Text: { Length: > 0 and <= MaxText } text })
                    kept[(path, number)] = text;
        }
        var total = ProjectLabels.Count + ProjectValues.Values.Sum(values => values.Length);
        return new((path, number) => kept.GetValueOrDefault((path, number)), true,
            $"options texts: {kept.Count} of {total}" + (missing.Count == 0 ? "" : "; not read: " + string.Join(", ", missing)));
    }

    /// <summary>A control's label.</summary>
    public string Label(AreaOptionControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (control.LabelMessage is not { } message) return ProjectControlLabels.GetValueOrDefault(control.Option, $"[{control.Option}]");
        return _original(LabelsPath, message) is { Length: > 0 } text ? text : ProjectLabels.GetValueOrDefault(message, $"[{message}]");
    }

    /// <summary>A value as the control shows it: a list's text (message <paramref name="value"/> of its file), a slider's number.</summary>
    public string Value(AreaOptionControl control, int value)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (control.ValueTable is not { } table) return value.ToString(CultureInfo.InvariantCulture) + "/" + control.Max.ToString(CultureInfo.InvariantCulture);
        if (control.Option == AreaOption.PadTheme && value == (int)Arcanum.Input.PadTheme.Auto) return ThemeNow == Pad.PadThemes.Glass ? AutoGlass : AutoWood;
        if (control.Project)
            return ProjectControlValues.TryGetValue(table, out var own) && value >= 0 && value < own.Length ? own[value] : $"[{value}]";
        if (_original(table, value) is { Length: > 0 } text) return text;
        return ProjectValues.TryGetValue(table, out var values) && value >= 0 && value < values.Length ? values[value] : $"[{value}]";
    }
}
