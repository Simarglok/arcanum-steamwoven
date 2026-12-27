using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Simulation;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-5131 (ledger BA6, WA8): the original's file-exists test of a critter, monster or unique NPC art id (0x502220): the file the id names by the critter name rules
/// (<see cref="AreaDataOwner.CritterArtPath"/>, N1) is in the game's content, a missing stand without a weapon answered by the armed stand as the missing-art repair does (MA1). An id
/// that names no file (a number without a table row) is missing. Each art id is looked up once and kept. The action and attack ARTs of a body (<see cref="Armed"/>) are read here too, their headers alone, and the way its walk, run and stealth walk cover (<see cref="Timing"/>). Caller-serialized.
/// </summary>
public sealed class AreaCritterArtFiles
{
    private readonly Func<AreaMappingRole, int, string?> _name;
    private readonly Func<string, bool> _holds;
    private readonly Func<string, int, byte[]?>? _start;
    private readonly Dictionary<uint, bool> _known = [];
    private readonly Dictionary<(uint Body, AreaAiAttackArtRequest Wanted), AreaAiAttackArt?> _armed = [];
    private readonly Dictionary<string, ArtHeader?> _headers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(uint Body, int Weapon, int Shield), GaitTiming?> _timings = [];
    private readonly Dictionary<string, (bool Reads, GaitStride? Stride)> _strides = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="name">The name tables of the monster and unique NPC art ids (null when a row is missing).</param>
    /// <param name="holds">Whether the game's content holds a file of that path.</param>
    /// <param name="start">The first bytes of a held file, as many as asked or the whole file when it is shorter, or null when it does not read; without it no ART times a body.</param>
    public AreaCritterArtFiles(Func<AreaMappingRole, int, string?> name, Func<string, bool> holds, Func<string, int, byte[]?>? start = null)
    {
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _holds = holds ?? throw new ArgumentNullException(nameof(holds));
        _start = start;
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
        var body = Body(art);
        if (_armed.TryGetValue((body, wanted), out var known)) return known;
        return _armed[(body, wanted)] = ReadArmed(body, wanted);
    }

    // Facing, frame and palette name no file; the animation, weapon and shield are the request's.
    private static uint Body(uint art) => art & ~((7u << 11) | (31u << 14) | (3u << 4) | (31u << 6) | 15u | (1u << 19));

    /// <summary>
    /// The step timing of the body <paramref name="art"/> showing this weapon part and shield (ledger WP1, WP5, HB2; the original's frame step adds the offsets of the file the critter's art id names, whether or not the critter is
    /// seen): the strides of its walk, run and stealth walk, and 4 more frames a second for a dwarf or halfling body (a critter art, class 2, of body 1 or 2; monster and unique NPC arts have no such bonus). The walk has no shield, the
    /// run neither shield nor weapon (MA2). A walk with the weapon that does not read is the walk without it, a stealth walk the one without the shield, then without the weapon; a run or stealth walk the body lacks is its walk at the gait's own rate (MA1); an ART without a stride keeps the
    /// human's for its gait. The window jump takes the time and the action frame of the body's own vault ART (ledger R5777-3, R5777-4), the human's without one. Null when no walk reads or the id is no critter's (the human timing whole). A file is read once and an answer kept.
    /// </summary>
    public GaitTiming? Timing(uint art, int weapon, int shield)
    {
        if (art >> 28 is not (2 or 12 or 13) || !AreaBodyMoveArt.NamesArmed(AreaBodyMoveArt.Walk, weapon, shield)) return null;
        var key = (Body(art), weapon, shield);
        if (_timings.TryGetValue(key, out var known)) return known;
        return _timings[key] = ReadTiming(key);
    }

    // One timing per set of strides and rate bonus, shared by every body that has them: a timing keeps its paces, so a step builds nothing.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(GaitStride Walk, GaitStride Run, GaitStride Sneak, (int Frames, int Fps, int Action) Vault, int RateBonus), GaitTiming> Timings = new();

    private GaitTiming? ReadTiming((uint Body, int Weapon, int Shield) key)
    {
        var human = GaitTiming.HumanFixed;
        var (reads, stride) = Stride(key.Body, AreaBodyMoveArt.Walk, key.Weapon, 0);
        if (!reads) (reads, stride) = Stride(key.Body, AreaBodyMoveArt.Walk, 0, 0);
        if (!reads) return null;
        var walk = stride ?? human.Walk;
        var run = Stride(key.Body, AreaBodyMoveArt.Run, 0, 0) is { Reads: true } ran ? ran.Stride ?? human.Run : walk;
        var sneaked = Stride(key.Body, AreaBodyMoveArt.Sneak, key.Weapon, key.Shield);
        if (!sneaked.Reads) sneaked = Stride(key.Body, AreaBodyMoveArt.Sneak, key.Weapon, 0);
        if (!sneaked.Reads) sneaked = Stride(key.Body, AreaBodyMoveArt.Sneak, 0, 0);
        var sneak = sneaked.Reads ? sneaked.Stride ?? human.Sneak : walk;
        return Timings.GetOrAdd((walk, run, sneak, VaultOf(key.Body), HeroBody.RateBonusOf(key.Body)),
            static key => new(key.Walk, key.Run, GaitTiming.BaseSpeed, key.Vault.Frames, key.Vault.Fps, key.RateBonus, key.Sneak, key.Vault.Action));
    }

    // The frames, rate and action frame of the body's vault ART, which clears weapon and shield as every animation 6 to 19 (MA2); the human's for a body that jumps no window or has none that reads.
    private (int Frames, int Fps, int Action) VaultOf(uint body)
    {
        var human = ActorDiagnosticProfile.HumanFixedArea.Vault!;
        var fallback = (human.FramesPerGroup, human.RawFramesPerSecond, human.ActionFrame);
        if (!WindowJumpRules.MayJump(body)) return fallback;
        string path;
        try { path = AreaDataOwner.CritterArtPath(body | ((uint)AreaBodyMoveArt.Vault << 6), _name); }
        catch (AreaException) { return fallback; }
        return _holds(path) && Header(path) is { FramesPerGroup: > 1, FramesPerSecond: > 0 and <= 1000 } own ? (own.FramesPerGroup, own.FramesPerSecond, own.ActionFrame) : fallback;
    }

    // Whether the ART file reads, and the way one cycle of it covers (research L7): null when its frames carry no offsets on an axis or a diagonal, or it has no such rotation.
    private (bool Reads, GaitStride? Stride) Stride(uint body, int animation, int weapon, int shield)
    {
        string path;
        try { path = AreaDataOwner.CritterArtPath(body | ((uint)animation << 6) | (uint)weapon | ((uint)shield << 19), _name); }
        catch (AreaException) { return default; }
        if (_strides.TryGetValue(path, out var known)) return known;
        return _strides[path] = ReadStride(path);
    }

    private (bool Reads, GaitStride? Stride) ReadStride(string path)
    {
        if (!_holds(path) || Header(path) is not { } header) return default;
        try
        {
            if (_start!(path, ArtDecoder.FrameTableEnd(header)) is not { } start) return default;
            return (true, header.PhysicalGroupCount > 2 && GaitStride.Of(ArtDecoder.InspectFrameTable(start)) is { IsValid: true } stride ? stride : null);
        }
        catch (ArtException) { return default; }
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
        try { return _headers[path] = _start?.Invoke(path, ArtDecoder.HeaderBytes) is { } start ? ArtDecoder.InspectHeader(start) : null; }
        catch (ArtException) { return _headers[path] = null; }
    }
}
