using Arcanum.Input;
using Arcanum.Presentation.Pad;
using GamepadLab.Core;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>A pad that a test presses: it moves the layers as the client does, sixty frames a second, without Godot.</summary>
internal sealed class PadDriver(PadStack stack, PadHoldMode holds = PadHoldMode.Hold)
{
    private const double Frame = 1d / 60;
    private PadFrame _now;

    public PadStack Stack { get; } = stack;
    /// <summary>The seconds that passed.</summary>
    public double Seconds { get; private set; }
    public string Top => Stack.Top.Layer.Id;

    /// <summary>The prompts as a line: "A Use, B Back".</summary>
    public string Prompts => string.Join(", ", Stack.Prompts(GlyphFamily.Xbox, holds).Select(prompt => $"{prompt.Sign} {prompt.Text}"));

    /// <summary>Presses the buttons one after the other and lets each go. A waits until it counts again (<see cref="PadStack.QuietAfterA"/>); <see cref="Quick"/> does not.</summary>
    public PadDriver Press(params ControllerButtons[] buttons)
    {
        foreach (var button in buttons)
        {
            while (button == ControllerButtons.A && Stack.RefusesA) Wait(Frame);
            Quick(button);
        }
        return this;
    }

    /// <summary>One press, however soon after the last.</summary>
    public PadDriver Quick(ControllerButtons button) => Down(button).Wait(Frame).Up(button).Wait(Frame);

    public PadDriver Down(ControllerButtons button) => Set(_now with { Buttons = _now.Buttons | button });
    public PadDriver Up(ControllerButtons button) => Set(_now with { Buttons = _now.Buttons & ~button });
    public PadDriver Hold(ControllerButtons button, double seconds) => Down(button).Wait(seconds).Up(button).Wait(Frame);
    public PadDriver Stick(double x, double y) => Set(_now with { LeftStick = new Vec2(x, y) });
    public PadDriver Triggers(double left, double right) => Set(_now with { LeftTrigger = left, RightTrigger = right });

    public PadDriver Wait(double seconds)
    {
        for (var i = 0; i < Math.Max(1, (int)Math.Round(seconds / Frame)); i++) { Seconds += Frame; Stack.Step(_now, holds, Frame); }
        return this;
    }

    // A change of the pad reaches the layers at once, before the time of the next frame.
    private PadDriver Set(PadFrame frame) { _now = frame; Stack.Step(_now, holds, 0); return this; }
}

/// <summary>A page as a test opened it, for the rule of two quick presses (<see cref="PadTwiceTests"/>).</summary>
/// <param name="Orders">What the game was told so far.</param>
/// <param name="Follow">What the client does after each frame.</param>
internal sealed record PadScene(string Name, PadDriver Pad, Func<string> Orders, Action Follow);

/// <summary>A page made of what a test gives it; it writes down what its buttons did.</summary>
internal sealed class TestPage(PadLayer layer, params PadElement[] elements) : IPadPage
{
    public List<PadElement> Shown { get; } = [.. elements];
    public List<string> Done { get; } = [];
    public HashSet<string> Cannot { get; } = [];
    public Action<string>? OnDo { get; set; }
    public Func<bool>? OnBack { get; set; }

    public PadLayer Layer { get; } = layer;
    public IReadOnlyList<PadElement> Elements() => Shown;
    public bool Can(string action, string? focus) => !Cannot.Contains(action);
    public void Do(string action, string? focus) { Done.Add(focus is null ? action : action + " " + focus); OnDo?.Invoke(action); }
    public bool GoBack() => OnBack?.Invoke() ?? false;
}
