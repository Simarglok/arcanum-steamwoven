namespace Arcanum.Presentation.Audio;

/// <summary>ARC-DEV-3710: which busy voice may be taken when none is free. A voice is normally freed when the engine says its
/// sound stopped; an output device that takes no samples (a Mac asleep in dark wake) never advances a sound, so the engine
/// reports it playing for ever. A one-shot whose own length and an output margin have passed in wall time is over whatever
/// the device says. A Steamwoven rule of the viewer's voice budget.</summary>
public static class AudioVoiceRules
{
    /// <summary>The margin past a one-shot's length for the output latency.</summary>
    public const double LatencySeconds = 0.1;

    /// <summary>How long past its end a voice's sound is, in seconds, or null while it may still be heard: a loop never ends,
    /// nor does a one-shot within its length and the margin.</summary>
    public static double? Overdue(bool loop, double elapsedSeconds, double lengthSeconds)
    {
        var past = elapsedSeconds - lengthSeconds - LatencySeconds;
        return !loop && past > 0 ? past : null;
    }
}
