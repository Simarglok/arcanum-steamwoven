namespace Arcanum.Input;

/// <summary>ARC-GPAD-1374, concept §0.4: where a prompt stands and its row acts. <see cref="Modal"/> is every window that is open;
/// <see cref="Target"/> is the world target in reach ("A Talk · X Examine"); <see cref="Play"/> is neither.</summary>
public enum PromptContext { Play, Modal, Target }

/// <summary>An analogue trigger as a prompt input (triggers are not <see cref="ControllerButtons"/>).</summary>
public enum PromptTrigger { None, Left, Right }

/// <summary>One prompt: <paramref name="Id"/> names the semantic action, <paramref name="Text"/> says what it does
/// ("Talk"), and the input is a pad button or trigger. <paramref name="Hold"/> marks an action that lasts while the
/// input is held, or between two presses (<see cref="PadHoldMode"/>). <paramref name="HeldId"/> names another action of the same button, which starts when it
/// is held for <see cref="HeldAfter"/>; the row's own action then waits for the release.</summary>
public sealed record PromptEntry(string Id, PromptContext Context, string Text, ControllerButtons Button = ControllerButtons.None,
    PromptTrigger Trigger = PromptTrigger.None, bool Hold = false, string? HeldId = null, string? HeldText = null)
{
    /// <summary>The seconds after which the held action starts. The rules bound it (docs/ui/console-interface/rules.md, holds).</summary>
    public double HeldAfter { get; init; } = PadActions.HeldAfter;
    /// <summary>The action starts when the button is let go, also without a held action. With <see cref="PadHoldMode.Toggle"/> it starts at the press.</summary>
    public bool AtRelease { get; init; }
    /// <summary>The row acts but no prompt names it, such as a press of a stick in the world.</summary>
    public bool Quiet { get; init; }
    /// <summary>The row has nothing but its held action, and with <see cref="PadHoldMode.Toggle"/> one press starts its time and a second one stops it. Without this mark
    /// the held action needs another row there.</summary>
    public bool HeldToggles { get; init; }
    /// <summary>A finger on the sign has to stay there as long as the button has to be held. Without this mark a tap gives the held action.</summary>
    public bool FingerHolds { get; init; }
    /// <summary>It stands before the others in the line of prompts and is not one of the five: what is always there and has nothing to do with the focus.</summary>
    public bool Leads { get; init; }
    public bool HasPadInput => Button != ControllerButtons.None || Trigger != PromptTrigger.None;
    public bool SameInput(PromptEntry other) => Button == other.Button && Trigger == other.Trigger;
}

/// <summary>A table of prompts, immutable: the rows of a layer of the pad. A row with two inputs at once is refused: no action needs a chord (concept §0.7).</summary>
public sealed class PromptBindings
{
    public const int MaximumEntries = 64;
    public static PromptBindings Empty { get; } = new([]);

    public IReadOnlyList<PromptEntry> Entries { get; }

    public PromptBindings(IEnumerable<PromptEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        Entries = Array.AsReadOnly(entries.Take(MaximumEntries).ToArray());
        foreach (var entry in Entries)
            if ((entry.Button != ControllerButtons.None && !IsSingle(entry.Button)) || (entry.Button != ControllerButtons.None && entry.Trigger != PromptTrigger.None))
                throw new ArgumentException($"the prompt '{entry.Id}' needs a chord", nameof(entries));
            else if (entry.HeldId is not null && entry.Hold) throw new ArgumentException($"the prompt '{entry.Id}' is held in two ways", nameof(entries));
    }

    private static bool IsSingle(ControllerButtons button) => button != ControllerButtons.None && (button & (button - 1)) == 0;
}

/// <summary>The sign of a prompt's input.</summary>
public static class PromptStrip
{
    /// <summary>The sign of a row's button or trigger on the pad of <paramref name="family"/>.</summary>
    public static string PadInputLabel(GlyphFamily family, PromptEntry entry) => entry.Trigger != PromptTrigger.None
        ? ControllerGlyphs.Trigger(family, entry.Trigger == PromptTrigger.Right)
        : ControllerGlyphs.Label(family, entry.Button);
}
