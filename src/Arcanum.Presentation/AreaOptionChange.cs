using Arcanum.Input;
using Arcanum.Presentation.Display;
using Arcanum.Session;

namespace Arcanum.Presentation;

/// <summary>ARC-DEV-4737: which of the host's setters a change of the options window goes to.</summary>
public enum AreaOptionRoute
{
    Refused,
    /// <summary>The plan's settings are saved; nothing else.</summary>
    Settings,
    /// <summary>The plan's settings are saved and the session takes the difficulty.</summary>
    Difficulty,
    /// <summary>The hero's turn-based switch, then the setting when the switch took.</summary>
    CombatMode,
    AlwaysRun,
    Volume,
    /// <summary>The rule mode: the launcher settings and the session.</summary>
    Rules,
    EvidenceLog,
}

/// <param name="Refusal">Why the setting stays; null unless <see cref="Route"/> is <see cref="AreaOptionRoute.Refused"/>.</param>
/// <param name="Settings">The settings to save, for the routes that save them.</param>
public sealed record AreaOptionPlan(AreaOptionRoute Route, string? Refusal = null, AreaGameSettings? Settings = null);

/// <summary>ARC-UI-013, ARC-DEV-4737: what a change the options window asks for does: the range check and the new settings, or the
/// setter it goes to. Godot-free.</summary>
public static class AreaOptionChange
{
    public static AreaOptionPlan Plan(AreaGameSettings current, AreaOption option, int value)
    {
        ArgumentNullException.ThrowIfNull(current);
        switch (option)
        {
            case AreaOption.Difficulty: return new(AreaOptionRoute.Difficulty, Settings: current with { Difficulty = value });
            case AreaOption.DefaultCombatMode: return value < 0 || value > AreaOptionTable.Of(option).Limit ? OutOfRange : new(AreaOptionRoute.CombatMode);
            case AreaOption.AutoAttack: return Save(current with { AutoAttack = value == 1 });
            // ARC-UI-021: the floating text's level and speed (CH10); lines in flight keep moving at the new speed.
            case AreaOption.Floats or AreaOption.FloatSpeed:
                if (value < 0 || value > AreaOptionTable.Of(option).Limit) return OutOfRange;
                return Save(option == AreaOption.Floats ? current with { Floats = value } : current with { FloatSpeed = value });
            // ARC-AI-1527: the combat taunts setting (OH5): the end of a hit asks the followers' comment (the host reads the saved setting at each hit).
            case AreaOption.CombatTaunts: return Switch(value, () => current with { CombatTaunts = value == 1 });
            // ARC-UI-1737: the violence filter (OH2: the dying goal's art node, the pool of blood and the hit's blood effect read it when they run).
            case AreaOption.ViolenceFilter: return Switch(value, () => current with { ViolenceFilter = value == 1 });
            // ARC-COMBAT-1738: the auto switch setting (OH3): the hero's attack and a strike read the saved setting when its weapon is lost.
            case AreaOption.AutoSwitchWeapons: return Switch(value, () => current with { AutoSwitchWeapons = value == 1 });
            // ARC-COMBAT-1777: the follower skills setting (OH4): the lockpick press and the Disarm Traps press read the saved setting when
            // they choose who acts.
            case AreaOption.FollowerSkills: return Switch(value, () => current with { FollowerSkills = value == 1 });
            // ARC-UI-1737: the brightness (OH1: the final colour multiply, applied at once).
            case AreaOption.Brightness:
                return value < 0 || value > BrightnessRules.Max ? OutOfRange : Save(current with { Brightness = value });
            // ARC-UI-1797: the text duration setting: saved in the settings file; no text bubble reads it yet (the bubbles are not built).
            case AreaOption.TextDuration:
                return value < 0 || value > AreaOptionTable.TextDurationMax ? OutOfRange : Save(current with { TextDuration = value });
            case AreaOption.AlwaysRun: return new(AreaOptionRoute.AlwaysRun);
            case AreaOption.Effects or AreaOption.Voice or AreaOption.Music: return new(AreaOptionRoute.Volume);
            case AreaOption.Rules:
                return Enum.IsDefined((RuleMode)value) ? new(AreaOptionRoute.Rules) : Refused("no such rule mode");
            // ARC-UI-1797: one line: 0 off, 1 on without a task, 2 to 9 on with Task 1 to 8.
            case AreaOption.EvidenceLog:
                return value < 0 || value > 1 + AreaOptionTable.TestTaskCount ? OutOfRange : new(AreaOptionRoute.EvidenceLog);
            // The Controls line and the prompt style change at run time with no restart; the original mouse and keyboard stay live.
            case AreaOption.ControlScheme:
                return Enum.IsDefined((ControlChoice)value) ? Save(current with { Control = (ControlChoice)value }) : Refused("no such choice of the controls");
            case AreaOption.PromptStyle:
                return Enum.IsDefined((PromptStyle)value) ? Save(current with { Prompts = (PromptStyle)value }) : Refused("no such prompt style");
            case AreaOption.PadPause: return Switch(value, () => Pads(current, pads => pads with { PauseRealTime = value == 1 }));
            case AreaOption.StickWay: return value is >= 0 and <= 3 ? Save(Pads(current, pads => pads with { AnyAngle = (value & 1) != 0, Glides = (value & 2) != 0 })) : Refused("no such way of the stick");
            case AreaOption.PadGait:
                return Enum.IsDefined((PadGaitChoice)value) ? Save(Pads(current, pads => pads with { Gait = (PadGaitChoice)value })) : Refused("no such choice of the gait");
            case AreaOption.PadHolds:
                return Enum.IsDefined((PadHoldMode)value) ? Save(Pads(current, pads => pads with { Holds = (PadHoldMode)value })) : Refused("no such way to hold");
            case AreaOption.AnswersWait:
                return Enum.IsDefined((PadAnswersWait)value) ? Save(Pads(current, pads => pads with { AnswersWait = (PadAnswersWait)value })) : Refused("no such wait");
            case AreaOption.PadAnswers:
                return Enum.IsDefined((PadAnswers)value) ? Save(Pads(current, pads => pads with { Answers = (PadAnswers)value })) : Refused("no such look of the answers");
            case AreaOption.NearSlots:
                return Enum.IsDefined((PadNearSlots)value) ? Save(Pads(current, pads => pads with { NearSlots = (PadNearSlots)value })) : Refused("no such choice of the near slots");
            case AreaOption.EmptySlots:
                return Enum.IsDefined((PadEmptySlots)value) ? Save(Pads(current, pads => pads with { EmptySlots = (PadEmptySlots)value })) : Refused("no such choice of the empty slots");
            case AreaOption.PadText:
                return Enum.IsDefined((PadTextSize)value) ? Save(Pads(current, pads => pads with { TextSize = (PadTextSize)value })) : Refused("no such size of the text");
            case AreaOption.PadMargin:
                return Enum.IsDefined((PadMargin)value) ? Save(Pads(current, pads => pads with { Margin = (PadMargin)value })) : Refused("no such margin");
            case AreaOption.PadTheme:
                return Enum.IsDefined((PadTheme)value) ? Save(Pads(current, pads => pads with { Theme = (PadTheme)value })) : Refused("no such theme");
            case AreaOption.LeftDeadzone or AreaOption.LeftSensitivity or AreaOption.RightDeadzone or AreaOption.RightSensitivity:
                if (value < 0 || value > StickTuning.Max) return OutOfRange;
                return Save(Pads(current, pads => option switch
                {
                    AreaOption.LeftDeadzone => pads with { LeftStick = pads.LeftStick with { Deadzone = value } },
                    AreaOption.LeftSensitivity => pads with { LeftStick = pads.LeftStick with { Sensitivity = value } },
                    AreaOption.RightDeadzone => pads with { RightStick = pads.RightStick with { Deadzone = value } },
                    _ => pads with { RightStick = pads.RightStick with { Sensitivity = value } },
                }));
            default: return Refused(option + " is not offered");
        }
    }

    private static AreaGameSettings Pads(AreaGameSettings current, Func<PadPreferences, PadPreferences> changed) => current with { PadPreferences = changed(current.PadPreferences) };
    private static AreaOptionPlan OutOfRange => Refused("out of range");
    private static AreaOptionPlan Refused(string why) => new(AreaOptionRoute.Refused, why);
    private static AreaOptionPlan Save(AreaGameSettings settings) => new(AreaOptionRoute.Settings, Settings: settings);
    private static AreaOptionPlan Switch(int value, Func<AreaGameSettings> changed) => value is 0 or 1 ? Save(changed()) : OutOfRange;
}
