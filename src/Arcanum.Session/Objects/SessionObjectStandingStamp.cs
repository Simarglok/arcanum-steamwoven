namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-5515 (before it ARC-RENDER-3362, which every recorded change moved): the identity of what decides whether the objects stand, and how (<see cref="GameSessionOwner.ObjectStandingStamp"/>). Equality is all it offers;
/// it names its session's records, so two sessions never give equal stamps.
/// </summary>
public readonly record struct SessionObjectStandingStamp
{
    internal SessionObjectStandingStamp(object changes, long writes, long flagWrites, bool day) => (Changes, Writes, FlagWrites, Day) = (changes, writes, flagWrites, day);

    private object Changes { get; }
    private long Writes { get; }
    private long FlagWrites { get; }
    // Whether it is day for the night scenery, whose off flag is the hour's (ledger R5759-1).
    private bool Day { get; }
}
