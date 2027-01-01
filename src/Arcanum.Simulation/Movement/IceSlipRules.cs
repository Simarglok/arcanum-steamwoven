namespace Arcanum.Simulation.Movement;

/// <summary>
/// Whether a critter that reaches the centre of an icy tile slips (the walk step 0x4305D0, ledger R6965-1): the walk ends on that tile and the knock-down starts. Asked for the hero, a companion and an NPC
/// alike, in and out of a round, and only on a tile whose name has the flag <c>i</c>.
/// </summary>
public static class IceSlipRules
{
    /// <summary>The spell flags of a walker that does not touch the ground: floating (0x2) and Body of Air (0x4).</summary>
    public const int AirborneSpellFlags = 0x6;

    /// <summary>The bit of the critter flags 2 (field 0xDB) of a critter that never slips.</summary>
    public const int NeverSlipsFlag2 = 0x1000;

    /// <summary>From this effective Dexterity on nobody slips and no number is drawn.</summary>
    public const int SureFootedDexterity = 20;

    /// <summary>The highest number of the roll, which starts at 1.</summary>
    public const int RollMaximum = 20;

    /// <summary>A roll above Dexterity plus this is a slip.</summary>
    public const int DexterityBonus = 6;

    /// <summary>Whether the walker slips; <paramref name="roll"/> gives the number from 1 to <see cref="RollMaximum"/> and is asked only when one is drawn.</summary>
    public static bool Slips(int spellFlags, int critterFlags2, int dexterity, Func<int> roll)
    {
        ArgumentNullException.ThrowIfNull(roll);
        return (spellFlags & AirborneSpellFlags) == 0 && (critterFlags2 & NeverSlipsFlag2) == 0 && dexterity < SureFootedDexterity && roll() > dexterity + DexterityBonus;
    }
}
