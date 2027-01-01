using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>How large the player wants the text of the pad's interface, and how far it stays from the edge. The usual look is the one the pages are laid out for.</summary>
/// <param name="Text">1, 1.25 or 1.5 times the sizes of docs/ui/console-interface/rules.md.</param>
/// <param name="Television">The outer part of the picture may be hidden: 96 units at the sides and 54 above and below stay free, not 32.</param>
public sealed record PadLook(double Text = 1, bool Television = false)
{
    public static PadLook Usual { get; } = new();

    /// <summary>The free edge at the left and the right.</summary>
    public double Side => Television ? 96 : 32;
    /// <summary>The free edge above and below.</summary>
    public double Edge => Television ? 54 : 32;

    /// <summary>How much higher than usual the prompts and the lower plates stand over the world, so that the strip of the HUD (<see cref="PadHud.Strip"/>) lies under them, as far from them as the plates from each other, and not in the margin.</summary>
    public double Raise => Edge - 18;

    public static PadLook Of(PadPreferences chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        return new(chosen.TextSize switch { PadTextSize.Larger => 1.25, PadTextSize.Largest => 1.5, _ => 1 }, chosen.Margin == PadMargin.Television);
    }

    /// <summary>What the pages measure with: they name the usual size of a text and get the width it has now.</summary>
    public PadMeasure Widths(PadMeasure measure) => Text == 1 ? measure : (text, size, heavy) => measure(text, size * Text, heavy);
}

/// <summary>The part of a page's port that tells the look. A page that lays its text out itself asks it (<see cref="IPadPage.FitsText"/>).</summary>
public interface IPadLookPort
{
    PadLook Look => PadLook.Usual;
}

/// <summary>What the layers lay out larger text with.</summary>
/// <param name="Measure">The width of a text at the size it is drawn.</param>
public sealed record PadType(PadLook Look, PadMeasure Measure, GlyphFamily Family);
