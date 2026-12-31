namespace Arcanum.World;

/// <summary>
/// The doors, containers and trap objects on the ground whose trap the hero, or a companion of his, noticed while a mouse button is held. The player has decided nothing since the notice, so the repeats of the held button
/// (every 250 ms, <see cref="Arcanum.Simulation.Goals.HeroInputRules.HeldRepeatMs"/>) use none of them and step onto none (<c>NavigationRuleProfile.HeldPressSpringsNoticedTrap</c>); a new press does.
/// </summary>
public sealed class HeldPressTraps
{
    private readonly HashSet<string> _noticed = new(StringComparer.Ordinal);

    /// <summary>The last order of the hero came from a repeat of the held button.</summary>
    public bool Repeats { get; private set; }

    /// <summary>A new decision of the player: what was noticed before it is his to weigh.</summary>
    public void NewPress() => Ordered(repeat: false);

    /// <summary>An order was given, by a repeat or by a new decision, which a gamepad or a key makes without a press of the button.</summary>
    public void Ordered(bool repeat)
    {
        Repeats = repeat;
        if (!repeat) _noticed.Clear();
    }

    /// <summary>The trap of the thing was noticed.</summary>
    public void Notice(string entity) => _noticed.Add(entity);

    /// <summary>Whether its trap was noticed since the last press.</summary>
    public bool Noticed(string entity) => _noticed.Contains(entity);
}
