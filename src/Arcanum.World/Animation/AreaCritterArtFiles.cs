using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-5131 (ledger BA6, WA8): the original's file-exists test of a critter, monster or unique NPC art id (0x502220): the file the id names by the critter name rules
/// (<see cref="AreaDataOwner.CritterArtPath"/>, N1) is in the game's content, a missing stand without a weapon answered by the armed stand as the missing-art repair does (MA1). An id
/// that names no file (a number without a table row) is missing. Each art id is looked up once and kept. The action and attack ARTs of a body (<see cref="Armed"/>) are read here too, their headers alone. Caller-serialized.
/// </summary>
public sealed class AreaCritterArtFiles
{
    private readonly Func<AreaMappingRole, int, string?> _name;
    private readonly Func<string, bool> _holds;
    private readonly Func<string, byte[]?>? _header;
    private readonly Dictionary<uint, bool> _known = [];
    private readonly Dictionary<(uint Body, AreaAiAttackArtRequest Wanted), AreaAiAttackArt?> _armed = [];
    private readonly Dictionary<string, ArtHeader?> _headers = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="name">The name tables of the monster and unique NPC art ids (null when a row is missing).</param>
    /// <param name="holds">Whether the game's content holds a file of that path.</param>
    /// <param name="header">The first <see cref="ArtDecoder.HeaderBytes"/> bytes of a held file, or null when it does not read; without it no ART times a body.</param>
    public AreaCritterArtFiles(Func<AreaMappingRole, int, string?> name, Func<string, bool> holds, Func<string, byte[]?>? header = null)
    {
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _holds = holds ?? throw new ArgumentNullException(nameof(holds));
        _header = header;
    }

    /// <summary>Whether the file <paramref name="art"/> names exists, after the missing-art repair (<see cref="AreaDataOwner.RepairedCritterArt"/>). The wear check asks for the stand, which may be repaired, and the attack (20), which has no repair.</summary>
    [OriginalFunction(0x502220, OriginalFunctionScope.Partial)]
    public bool Exists(uint art)
    {
        // Facing, frame and palette name no file.
        art &= ~((7u << 11) | (31u << 14) | (3u << 4));
        if (_known.TryGetValue(art, out var known)) return known;
        return _known[art] = Held(art);
    }

    private bool Held(uint art)
    {
        try { return _holds(AreaDataOwner.CritterArtPath(AreaDataOwner.RepairedCritterArt(art, _name, _holds), _name)); }
        catch (AreaException) { return false; }
    }

    /// <summary>
    /// The ART that times an attack, a skill or a throw of the body <paramref name="art"/> (<see cref="AreaAiScene.AttackArt"/>): the original's animation nodes (0x42B9C0, 0x42BD40) read the file the critter's art id
    /// names whether or not the critter is seen, so nothing here asks what is drawn. The files are those the drawing takes in the same order (<see cref="AreaBodyMoveArt.LoadArmed"/>). <see cref="AreaAiAttackArt.NoFile"/>
    /// when none of them exists or the id names none; null when one is there and none reads, or the id is no critter's. A header is read once per file and an answer kept.
    /// </summary>
    public AreaAiAttackArt? Armed(uint art, AreaAiAttackArtRequest wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        if (art >> 28 is not (2 or 12 or 13) || !AreaBodyMoveArt.NamesArmed(wanted.Animation, wanted.Weapon, wanted.Shield)) return null;
        // Facing, frame and palette name no file; the animation, weapon and shield are the request's.
        var body = art & ~((7u << 11) | (31u << 14) | (3u << 4) | (31u << 6) | 15u | (1u << 19));
        if (_armed.TryGetValue((body, wanted), out var known)) return known;
        return _armed[(body, wanted)] = ReadArmed(body, wanted);
    }

    private AreaAiAttackArt? ReadArmed(uint body, AreaAiAttackArtRequest wanted)
    {
        var held = false;
        foreach (var (animation, weapon, shield) in AreaBodyMoveArt.ArmedTries(wanted.Animation, wanted.Weapon, wanted.Shield))
        {
            string path;
            try { path = AreaDataOwner.CritterArtPath(body | ((uint)animation << 6) | (uint)weapon | ((uint)shield << 19), _name); }
            catch (AreaException) { break; }
            if (!_holds(path)) continue;
            held = true;
            if (Header(path) is { } header) return new(animation, weapon, shield, header.FramesPerGroup, header.ActionFrame, header.FramesPerSecond);
        }
        return held ? null : AreaAiAttackArt.NoFile(wanted);
    }

    private ArtHeader? Header(string path)
    {
        if (_headers.TryGetValue(path, out var known)) return known;
        try { return _headers[path] = _header?.Invoke(path) is { } start ? ArtDecoder.InspectHeader(start) : null; }
        catch (ArtException) { return _headers[path] = null; }
    }
}
