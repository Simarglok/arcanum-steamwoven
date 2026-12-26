namespace Arcanum.Session;

/// <summary>
/// ARC-MAGIC-040 (magic audit MA-8, the executable read TR1–TR6, ledger spell-runs): the monster body a Trait component of art type put on a critter — the original writes a new current art id
/// (object field 1) built from the monster class (12), the species, the old art's rotation and animation, a weapon-part bit and the palette; the stored art (field 24) stays and a restore
/// builds the body back from it. The session keeps only what the spell chose (<see cref="Species"/>, 0..31, and <see cref="Palette"/>, 0..3); the rotation, animation and frame of the body are
/// the viewer's own and a restore is the removal of this record.
/// </summary>
public readonly record struct SessionTraitArt(int Species, int Palette)
{
    /// <summary>The species the original's art builder accepts (<c>art_monster_id_build</c>, 0x503CD0, tests each against its field width).</summary>
    public const int SpeciesLimit = 32, PaletteLimit = 4;

    /// <summary>Whether the pair fits the monster art id (species 0..31, palette 0..3).</summary>
    public bool IsValid => Species is >= 0 and < SpeciesLimit && Palette is >= 0 and < PaletteLimit;

    /// <summary>The first and last species of the three elemental bodies (fire, water and air, 26 to 28): the original sets the elemental critter and blit flags for them (MG10).</summary>
    public const int FirstElemental = 26, LastElemental = 28;

    /// <summary>Whether the species is one of the three elemental bodies the original marks with the critter flags 2 bit 0x2 and the blit flag 0x10.</summary>
    public bool IsElemental => Species is >= FirstElemental and <= LastElemental;
}

/// <summary>One critter's monster body in a save (the <c>spells</c> section's <c>traitArt</c>, schema 89).</summary>
public sealed record SessionTraitArtRecord(string Entity, SessionTraitArt Art);
