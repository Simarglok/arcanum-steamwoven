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
            case AreaOption.DefaultCombatMode: return new(AreaOptionRoute.CombatMode);
            case AreaOption.AutoAttack: return Save(current with { AutoAttack = value == 1 });
            // ARC-UI-021: the floating text's level and speed (CH10).
            case AreaOption.Floats or AreaOption.FloatSpeed:
                if (value < 0 || value > AreaOptionTable.Of(option).Limit) return OutOfRange;
                return Save(option == AreaOption.Floats ? current with { Floats = value } : current with { FloatSpeed = value });
            case AreaOption.CombatTaunts: return Switch(value, () => current with { CombatTaunts = value == 1 });
            case AreaOption.ViolenceFilter: return Switch(value, () => current with { ViolenceFilter = value == 1 });
            case AreaOption.AutoSwitchWeapons: return Switch(value, () => current with { AutoSwitchWeapons = value == 1 });
            case AreaOption.FollowerSkills: return Switch(value, () => current with { FollowerSkills = value == 1 });
            case AreaOption.Brightness:
                return value < 0 || value > BrightnessRules.Max ? OutOfRange : Save(current with { Brightness = value });
            case AreaOption.TextDuration:
                return value < 0 || value > AreaOptionTable.TextDurationMax ? OutOfRange : Save(current with { TextDuration = value });
            case AreaOption.AlwaysRun: return new(AreaOptionRoute.AlwaysRun);
            case AreaOption.Effects or AreaOption.Voice or AreaOption.Music: return new(AreaOptionRoute.Volume);
            case AreaOption.Rules:
                return Enum.IsDefined((RuleMode)value) ? new(AreaOptionRoute.Rules) : Refused("no such rule mode");
            // ARC-UI-1797: one line: 0 off, 1 on without a task, 2 to 9 on with Task 1 to 8.
            case AreaOption.EvidenceLog:
                return value < 0 || value > 1 + AreaOptionTable.TestTaskCount ? OutOfRange : new(AreaOptionRoute.EvidenceLog);
            case AreaOption.ControlScheme:
                if (!Enum.IsDefined((ControlChoice)value)) return Refused("no such control scheme");
                var chosen = current.Controls.WithChoice((ControlChoice)value);
                return Save(current with { Pad = chosen.Pad, Touch = chosen.Touch });
            case AreaOption.PromptStyle:
                return Enum.IsDefined((PromptStyle)value) ? Save(current with { Prompts = (PromptStyle)value }) : Refused("no such prompt style");
            default: return Refused(option + " is not offered");
        }
    }

    private static AreaOptionPlan OutOfRange => Refused("out of range");
    private static AreaOptionPlan Refused(string why) => new(AreaOptionRoute.Refused, why);
    private static AreaOptionPlan Save(AreaGameSettings settings) => new(AreaOptionRoute.Settings, Settings: settings);
    private static AreaOptionPlan Switch(int value, Func<AreaGameSettings> changed) => value is 0 or 1 ? Save(changed()) : OutOfRange;
}
