using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// A show the game plays by itself, a movie or slides: only its prompts are drawn. A goes on to the next part, B leaves the show, where the game tells the two apart.
/// </summary>
/// <param name="next">The word of A.</param>
/// <param name="leave">The word of B; null where B does what A does, and has no prompt.</param>
/// <param name="runs">Whether a press does something now.</param>
/// <param name="go">Goes on (false) or leaves the show (true).</param>
public sealed class PadShowPage(string screen, string next, string? leave, Func<bool> runs, Action<bool> go) : IPadPage
{
    public const string Next = "next";

    public PadLayer Layer { get; } = new(screen, PadLayer.Row(Next, next, ControllerButtons.A), PadLayer.Row(PadLayer.Back, leave ?? next, ControllerButtons.B))
    {
        MenuActs = false, Topmost = true, Unnamed = leave is null ? [PadLayer.Back] : [],
    };

    public IReadOnlyList<PadElement> Elements() => [];
    public bool Can(string action, string? focus) => runs();
    public void Do(string action, string? focus) => go(false);
    public bool GoBack() { go(true); return true; }

    /// <summary>A finger anywhere on the show does what A does.</summary>
    public PadTouched Touch(double x, double y) { if (!runs()) return PadTouched.Nothing; go(false); return PadTouched.Did; }
}
