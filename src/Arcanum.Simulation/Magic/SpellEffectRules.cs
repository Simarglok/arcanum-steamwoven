namespace Arcanum.Simulation.Magic;

/// <summary>How often an Effect component adds or removes its effect: the one count of the cast and of what is told before it.</summary>
public static class SpellEffectRules
{
    /// <summary><c>Count:</c>, and for a <c>Scaled:</c> above 0 and a PC or NPC parent <c>Scaled × the parent's aptitude / 100</c> more (toward zero, ledger EF9). 0 or less does nothing.</summary>
    public static int Count(int count, int scaled, SpellRunObject? parent) =>
        scaled > 0 && parent is { IsCritter: true } ? unchecked(count + scaled * parent.Aptitude / 100) : count;
}
