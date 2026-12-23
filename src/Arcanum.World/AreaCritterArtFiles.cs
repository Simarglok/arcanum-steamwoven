using Arcanum.Data.Area;
using Arcanum.Simulation;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-5131 (ledger BA6, WA8): the original's file-exists test of a critter, monster or unique NPC art id (0x502220): the file the id names by the critter name rules
/// (<see cref="AreaDataOwner.CritterArtPath"/>, N1) is in the game's content, a missing stand without a weapon answered by the armed stand as the missing-art repair does (MA1). An id
/// that names no file (a number without a table row) is missing. Each art id is looked up once and kept; no file is read. Caller-serialized.
/// </summary>
public sealed class AreaCritterArtFiles
{
    private const uint AnimationBits = 31u << 6;

    private readonly Func<AreaMappingRole, int, string?> _name;
    private readonly Func<string, bool> _holds;
    private readonly Dictionary<uint, bool> _known = [];

    /// <param name="name">The name tables of the monster and unique NPC art ids (null when a row is missing).</param>
    /// <param name="holds">Whether the game's content holds a file of that path.</param>
    public AreaCritterArtFiles(Func<AreaMappingRole, int, string?> name, Func<string, bool> holds)
    {
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _holds = holds ?? throw new ArgumentNullException(nameof(holds));
    }

    /// <summary>Whether the file <paramref name="art"/> names exists. Only the repair of the stand (0) is applied: the wear check asks for the stand and the attack (20), and the attack has none.</summary>
    [OriginalFunction(0x502220, OriginalFunctionScope.Partial)]
    public bool Exists(uint art)
    {
        // Facing, frame and palette name no file.
        art &= ~((7u << 11) | (31u << 14) | (3u << 4));
        if (_known.TryGetValue(art, out var known)) return known;
        var exists = Held(art);
        // MA1: the mask of the pair (stand, no weapon) is the body's without armour; when that file is missing the stand reads weapon part 1.
        if (!exists && (art & AnimationBits) == 0 && WeaponArtRules.Weapon(art) == 0)
        {
            var bare = (art >> 28) is BodyArmorArtRules.UniqueNpcArt ? art : BodyArmorArtRules.WithArmor(art, 0);
            exists = !Held(WeaponArtRules.WithShield(bare, 0)) && Held(WeaponArtRules.WithWeapon(art, WeaponArtRules.Unarmed));
        }
        return _known[art] = exists;
    }

    private bool Held(uint art)
    {
        try { return _holds(AreaDataOwner.CritterArtPath(art, _name)); }
        catch (AreaException) { return false; }
    }
}
