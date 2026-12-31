namespace Arcanum.Simulation.Combat;

/// <summary>What the body spells add to a blow of the bare hand: which one a critter's spell flags give, and how much of which harm it adds.</summary>
public static class UnarmedBodyRules
{
    private const int BodyOfEarth = 0x8, BodyOfFire = 0x10, BodyOfWater = 0x20, HardenedHands = unchecked((int)0x80000000);

    /// <summary>The body spell of these spell flags; with several the first in the order of <see cref="UnarmedBodySpell"/>.</summary>
    public static UnarmedBodySpell Of(int spellFlags) => (spellFlags & BodyOfEarth) != 0 ? UnarmedBodySpell.BodyOfEarth : (spellFlags & BodyOfFire) != 0 ? UnarmedBodySpell.BodyOfFire
        : (spellFlags & BodyOfWater) != 0 ? UnarmedBodySpell.BodyOfWater : (spellFlags & HardenedHands) != 0 ? UnarmedBodySpell.HardenedHands : UnarmedBodySpell.None;

    /// <summary>The kind of harm a body spell adds and its points; null for none.</summary>
    public static (DamageType Type, int Points)? Bonus(UnarmedBodySpell spell) => spell switch
    {
        UnarmedBodySpell.BodyOfEarth => (DamageType.Normal, 5),
        UnarmedBodySpell.BodyOfFire => (DamageType.Fire, 15),
        UnarmedBodySpell.BodyOfWater => (DamageType.Fatigue, 15),
        UnarmedBodySpell.HardenedHands => (DamageType.Normal, 2),
        _ => null,
    };
}
