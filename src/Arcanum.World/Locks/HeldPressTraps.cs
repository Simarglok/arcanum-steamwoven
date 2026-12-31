namespace Arcanum.World;

/// <summary>
/// The doors and containers whose trap the hero, or a companion of his, noticed while a mouse button is held. The player has decided nothing since the notice, so the repeats of the held button
/// (every 250 ms, <see cref="Arcanum.Simulation.Goals.HeroInputRules.HeldRepeatMs"/>) use none of them (<c>NavigationRuleProfile.HeldPressSpringsNoticedTrap</c>); a new press does.
/// </summary>
public sealed class HeldPressTraps
{
    private readonly HashSet<string> _noticed = new(StringComparer.Ordinal);

    /// <summary>The last walk the player asked for came from a repeat of a held input.</summary>
    public bool WalkRepeats { get; private set; }

    /// <summary>A new press: what was noticed before it is the player's to decide.</summary>
    public void NewPress() => _noticed.Clear();

    /// <summary>A walk was asked for, by a repeat or by a new decision, which a gamepad or a key makes without a press.</summary>
    public void WalkAsked(bool repeat)
    {
        WalkRepeats = repeat;
        if (!repeat) NewPress();
    }

    /// <summary>The trap of the thing was noticed.</summary>
    public void Notice(string entity) => _noticed.Add(entity);

    /// <summary>Whether its trap was noticed since the last press.</summary>
    public bool Noticed(string entity) => _noticed.Contains(entity);
}
