namespace Arcanum.Presentation.Hud;

/// <summary>The way of an experience line to a new value, as the light that runs along it needs it.</summary>
public interface IStripRun
{
    /// <summary>How far the line reaches now, in percent of its length.</summary>
    double Line { get; }

    /// <summary>The line has not reached its place yet.</summary>
    bool Growing { get; }

    /// <summary>Something still moves: the line, a new lamp or the sparks at the end.</summary>
    bool Moving { get; }

    /// <summary>The seconds since the line last reached the right end on a gain, or infinity.</summary>
    double SinceEnd { get; }
}
