using GamepadLab.Core;

namespace Arcanum.Input;

/// <summary>How an action that is held works (concept §0.7): on while its input is down, or switched on by one press and off by the next.</summary>
public enum PadHoldMode { Hold, Toggle }

/// <summary>How long after a new line of a talk its answers take no press of the pad, so that a second press meant for the last line gives none.</summary>
public enum PadAnswersWait { Off, Quarter, Half }

/// <summary>What stands beside the answers of a talk: nothing, or what an answer leads to, and what was asked already is quieter.</summary>
public enum PadAnswers { Words, Leads }

/// <summary>How the left stick chooses between walking and running: a light push walks and a full one runs, or a press of the stick changes it.</summary>
public enum PadGaitChoice { Tilt, Switch }

/// <summary>When the slots on X, Y, RB and RT stand in view; their buttons work in both cases.</summary>
public enum PadNearSlots { Always, Fight }

/// <summary>Whether the empty ones of those slots stand in view: for some seconds after they may have changed, always, or only when one of them is pressed. Their buttons work in every case.</summary>
public enum PadEmptySlots { Briefly, Always, Never }

/// <summary>How large the text of the gamepad interface is: 100, 125 or 150 %.</summary>
public enum PadTextSize { Normal, Larger, Largest }

/// <summary>How far the gamepad interface stays from the edge of the picture: as on a screen that shows all of it, or as on a television that may hide its edge.</summary>
public enum PadMargin { Screen, Television }

/// <summary>The look of the gamepad interface: brass and dark wood, thin brass on dark glass, or the one of the two that fits the dark mode of the device.</summary>
public enum PadTheme { Wood, Glass, Auto }

/// <summary>The order of a list of the logbook.</summary>
public enum LogbookOrder { Newest, Oldest, Name }

/// <summary>The groups the quests stand in.</summary>
[Flags]
public enum LogbookGroups { None = 0, Active = 1, Heard = 2, Completed = 4, Failed = 8, All = Active | Heard | Completed | Failed }

/// <summary>How the player looks at the logbook with the pad: the order of the three lists that can be sorted, whether the quests stand in groups, which of these are folded and which are left out.</summary>
public sealed record LogbookLook
{
    public static LogbookLook Default { get; } = new();

    public LogbookOrder Rumors { get; init; }
    public LogbookOrder Quests { get; init; }
    public LogbookOrder Messages { get; init; }
    public bool Grouped { get; init; } = true;
    public LogbookGroups Folded { get; init; } = LogbookGroups.Completed | LogbookGroups.Failed;
    public LogbookGroups LeftOut { get; init; }

    public LogbookLook Validated() => this with
    {
        Rumors = Valid(Rumors), Quests = Valid(Quests), Messages = Valid(Messages), Folded = Folded & LogbookGroups.All, LeftOut = LeftOut & LogbookGroups.All,
    };

    private static LogbookOrder Valid(LogbookOrder order) => Enum.IsDefined(order) ? order : LogbookOrder.Newest;
}

/// <summary>One stick's deadzone and sensitivity as sliders of 0 to 10. The middle is the normal value, each step is 10 %, so an end is half as much or
/// half as much again (concept §0.7: ±50 %).</summary>
public sealed record StickTuning(int Deadzone = StickTuning.Middle, int Sensitivity = StickTuning.Middle)
{
    public const int Middle = 5, Max = 10;
    /// <summary>The deadzone at the middle of the slider, the one the sticks had before the setting.</summary>
    public const double NormalDeadzone = .20;

    public static StickTuning Default { get; } = new();

    public double DeadzoneRadius => NormalDeadzone * Factor(Deadzone);
    public double SensitivityFactor => Factor(Sensitivity);

    /// <summary>What the stick asks for: nothing inside the deadzone, then a length that grows evenly up to the sensitivity at full deflection.</summary>
    public Vec2 Apply(Vec2 raw) => double.IsFinite(raw.X) && double.IsFinite(raw.Y) ? Vec2.CircularDeadzone(raw, DeadzoneRadius) * SensitivityFactor : default;

    public StickTuning Validated() => new(Valid(Deadzone), Valid(Sensitivity));

    private static int Valid(int step) => step is >= 0 and <= Max ? step : Middle;
    private static double Factor(int step) => (Valid(step) + Middle) / (double)Max;
}

/// <summary>The player's switches for playing with a pad (concept §0.6, §0.7). They belong to the player's settings, not to a save, and act only with
/// the gamepad interface.</summary>
/// <param name="PauseRealTime">An open radial, target pick or window, but no talk, stops real time (<see cref="PadPauseRules"/>).</param>
public sealed record PadPreferences(bool PauseRealTime = true, PadHoldMode Holds = PadHoldMode.Hold)
{
    public static PadPreferences Default { get; } = new();

    public PadAnswersWait AnswersWait { get; init; } = PadAnswersWait.Quarter;
    public double AnswersWaitSeconds => AnswersWait switch { PadAnswersWait.Off => 0, PadAnswersWait.Half => .5, _ => .25 };
    public PadAnswers Answers { get; init; } = PadAnswers.Words;
    public PadGaitChoice Gait { get; init; } = PadGaitChoice.Tilt;
    /// <summary>The hero goes where the stick points, by a mix of steps, and not along the nearest of eight directions.</summary>
    public bool AnyAngle { get; init; }
    /// <summary>The hero's body glides along the stick's line and stops where the stick is let go, not in the middle of a tile.</summary>
    public bool Glides { get; init; }
    public PadNearSlots NearSlots { get; init; } = PadNearSlots.Always;
    public PadEmptySlots EmptySlots { get; init; } = PadEmptySlots.Briefly;
    public PadTextSize TextSize { get; init; } = PadTextSize.Normal;
    public PadMargin Margin { get; init; } = PadMargin.Screen;
    public PadTheme Theme { get; init; } = PadTheme.Wood;
    /// <summary>Changed in the logbook itself, by no option.</summary>
    public LogbookLook Logbook { get; init; } = LogbookLook.Default;
    public StickTuning LeftStick { get; init; } = StickTuning.Default;
    public StickTuning RightStick { get; init; } = StickTuning.Default;

    public PadPreferences Validated() => this with
    {
        Holds = Enum.IsDefined(Holds) ? Holds : PadHoldMode.Hold,
        AnswersWait = Enum.IsDefined(AnswersWait) ? AnswersWait : PadAnswersWait.Quarter,
        Answers = Enum.IsDefined(Answers) ? Answers : PadAnswers.Words,
        Gait = Enum.IsDefined(Gait) ? Gait : PadGaitChoice.Tilt,
        NearSlots = Enum.IsDefined(NearSlots) ? NearSlots : PadNearSlots.Always,
        EmptySlots = Enum.IsDefined(EmptySlots) ? EmptySlots : PadEmptySlots.Briefly,
        TextSize = Enum.IsDefined(TextSize) ? TextSize : PadTextSize.Normal,
        Margin = Enum.IsDefined(Margin) ? Margin : PadMargin.Screen,
        Theme = Enum.IsDefined(Theme) ? Theme : PadTheme.Wood,
        Logbook = Logbook.Validated(),
        LeftStick = LeftStick.Validated(),
        RightStick = RightStick.Validated(),
    };
}
