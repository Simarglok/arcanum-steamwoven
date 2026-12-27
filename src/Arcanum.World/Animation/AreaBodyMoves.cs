using System.Security.Cryptography;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

public enum AreaBodyMoveStatus
{
    Ready,
    /// <summary>The body is not a critter, monster or unique NPC art (class 2, 12, 13), or it is drawn from bad art.</summary>
    NotACritterArt,
    /// <summary>The body's art comes from no archive the viewer holds (a loose file or an unknown source).</summary>
    SourceUnavailable,
    /// <summary>The archive's entry for the body is not the one the published snapshot read.</summary>
    EntryMismatch,
    /// <summary>No walk ART exists next to the body's ART.</summary>
    WalkMissing,
    /// <summary>ARC-COMBAT-1932: no ART file exists for an armed animation after the missing-art repair and the viewer's fallbacks (none was unreadable): the attack's start fails.</summary>
    ArtMissing,
    /// <summary>An ART could not be read or decoded.</summary>
    Unreadable,
}

/// <summary>One frame of a body's move ART for one facing: its frame key, the decoded frame, the hotspot it is placed by (mirrored
/// for a mirrored facing) and whether it is drawn mirrored.</summary>
public sealed record AreaBodyPose(AreaFrameKey Key, DecodedAreaFrame Frame, int HotX, int HotY, bool FlipX);

/// <summary>
/// ARC-WORLD-111: one animation ART of a critter's move set (stand, walk or run), read once from the body's archive; its frames are
/// decoded on first use. Facing octant = ART rotation; rotations 1..3 draw groups 7..5 mirrored, the hotspot X then
/// <c>width − hotX − 1</c> (the ART frame lookup, research actor placement AP-006); a one-rotation ART serves every facing from its
/// group 0, mirrored for rotations 1..3 as the T0 body is. Bytes after the last frame are no part of the ART (its own extent, as the
/// T0 loader reads it).
/// </summary>
public sealed class AreaBodyArt
{
    private static readonly ArtDecoderOptions Options = new() { MaxInputBytes = AreaArtArchives.MaxArtBytes, MaxFrameCount = 8 * 64, AllowTrailingBytes = true };
    private readonly byte[] _bytes;
    private readonly AreaEntryIdentity _identity;
    private readonly string _digest;
    private readonly int _palette, _groups, _view;
    private readonly Dictionary<(int Group, int Frame), AreaBodyPose> _poses = [];

    internal AreaBodyArt(int animation, string name, byte[] bytes, AreaEntryIdentity identity, int palette)
    {
        var metadata = ArtDecoder.Inspect(bytes, Options);
        var header = metadata.Header;
        if (header.FramesPerGroup < 1 || header.PhysicalGroupCount < 1) throw new ArgumentException("AREA_BODY_ART_EMPTY");
        Animation = animation; Name = name; _bytes = bytes; _identity = identity; _palette = palette; _groups = header.PhysicalGroupCount;
        _view = bytes.Length - metadata.TrailingBytes;
        FramesPerGroup = header.FramesPerGroup; FramesPerSecond = header.FramesPerSecond; ActionFrame = header.ActionFrame;
        // ARC-WORLD-5468: read once with the ART, so a step sums no offsets. The original adds only the offsets the frames have (0x43F7F0, 0x5031C0), so an ART without any walks on the spot there.
        Stride = header.PhysicalGroupCount > 2 && GaitStride.Of(metadata) is { IsValid: true } stride ? stride : null;
        _digest = Digest(bytes);
    }

    /// <summary>The animation number (0 stand, 1 walk, 6 run; ARC-RENDER-038 also 14 throw, 20 attack, 21 low attack).</summary>
    public int Animation { get; }
    public string Name { get; }
    public int FramesPerGroup { get; }
    /// <summary>The ART's own frame rate. A walk, run or stealth walk does not play at it but at its walker's pace (<see cref="GaitTiming"/>, ARC-WORLD-5458).</summary>
    public int FramesPerSecond { get; }
    /// <summary>ARC-RENDER-038: the ART's action frame (an attack's hit).</summary>
    public int ActionFrame { get; }
    /// <summary>ARC-WORLD-5468: the way one cycle of this ART covers (research L7); null when its frames carry no offsets on an axis or a diagonal, or it has no such rotation.</summary>
    public GaitStride? Stride { get; }

    /// <summary>The frame <paramref name="frame"/> (taken modulo the cycle) of facing <paramref name="octant"/>.</summary>
    public AreaBodyPose Pose(int octant, int frame)
    {
        if (octant is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(octant));
        var mirror = octant is 1 or 2 or 3;
        var group = _groups == 1 ? 0 : mirror ? 8 - octant : octant;
        if (group >= _groups) throw new ArtException($"AREA_BODY_ART_GROUP {group}");
        frame = ((frame % FramesPerGroup) + FramesPerGroup) % FramesPerGroup;
        if (!_poses.TryGetValue((group, frame), out var pose))
        {
            var decoded = ArtDecoder.Decode(_bytes.AsSpan(0, _view), new ArtFrameSelection(group, frame, _palette), Options);
            var rgba = decoded.Rgba.ToArray();
            var key = new AreaFrameKey(_identity, decoded.EffectivePaletteSlot, group, frame, AreaBodyMoveArt.Policy, _digest, _view, Digest(rgba));
            pose = new(key, new(decoded.Width, decoded.Height, rgba), decoded.Frame.HotX, decoded.Frame.HotY, false);
            _poses[(group, frame)] = pose;
        }
        return mirror ? pose with { HotX = pose.Frame.Width - pose.HotX - 1, FlipX = true } : pose;
    }

    internal static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

/// <summary>ARC-RENDER-038: an armed animation ART of a body (<see cref="AreaBodyMoveArt.LoadArmed"/>): the ART read, or null with the
/// reason, and the animation, weapon part and shield bit the read file names (the request's when none was read).</summary>
public sealed record AreaBodyArmedLoad(AreaBodyMoveStatus Status, AreaBodyArt? Art, int Animation, int Weapon, int Shield, string Detail);

/// <summary>A body's move set: the stand, walk and run ARTs found next to its ART (null when absent).</summary>
public sealed record AreaBodyMoves(AreaBodyMoveStatus Status, AreaBodyArt? Stand, AreaBodyArt? Walk, AreaBodyArt? Run, string Detail)
{
    /// <summary>ARC-RENDER-2539: the stealth walk ART (animation 3, which keeps the weapon and shield like the stand) next to the body's ART, or null when the body has none (the walk is drawn, MA1 pair 3 to 1).</summary>
    public AreaBodyArt? Sneak { get; init; }

    /// <summary>The window jump's ART (animation 13) next to the body's ART, or null when the body has none (the walk is drawn).</summary>
    public AreaBodyArt? Vault { get; init; }

    /// <summary>The ART drawn for <paramref name="action"/>: the run ART (the walk without one, the missing-art repair), the walk ART
    /// for a walk, the vault ART for a window jump (the walk without one), the stand ART standing; null when there is none.</summary>
    public AreaBodyArt? For(ActorDiagnosticAction action) => action switch
    {
        ActorDiagnosticAction.Run => Run ?? Walk,
        ActorDiagnosticAction.Sneak => Sneak ?? Walk,
        ActorDiagnosticAction.Vault => Vault ?? Walk,
        ActorDiagnosticAction.Walk => Walk,
        ActorDiagnosticAction.Idle => Stand,
        _ => null,
    };

    // One timing per set of strides and rate bonus, shared by every body that has them: a timing keeps its paces, so a step builds nothing.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(GaitStride Walk, GaitStride Run, GaitStride Sneak, (int Frames, int Fps, int Action) Vault, int RateBonus), GaitTiming> Timings = new();

    /// <summary>
    /// ARC-WORLD-5468 (ledger WP1, WP5, HB2): the timing of a body drawn with these ARTs: the strides of its own walk, run and stealth walk, and 4 more frames a second for a dwarf or
    /// halfling body (a critter art, class 2, of body 1 or 2; monster and unique NPC arts have no such bonus). A run or stealth ART the body lacks is the walk's at the gait's own rate, as it is drawn (MA1).
    /// ARTs that did not read keep the human timing whole; an ART without a stride keeps the human's stride for its gait. The window jump takes its own ART's time, the human's without one.
    /// </summary>
    /// <param name="rawArt">The art id the body is drawn from (<see cref="AreaVisualRecord.RawArt"/>).</param>
    /// <param name="armedWalk">The walk ART with the weapon the critter shows now, drawn in place of <see cref="Walk"/>; null draws that.</param>
    public GaitTiming Timing(uint rawArt, AreaBodyArt? armedWalk = null)
    {
        var human = GaitTiming.HumanFixed;
        if (Status != AreaBodyMoveStatus.Ready || (armedWalk ?? Walk) is not { } drawn) return human;
        var walk = drawn.Stride ?? human.Walk;
        var run = Run is null ? walk : Run.Stride ?? human.Run;
        var sneak = Sneak is null ? walk : Sneak.Stride ?? human.Sneak;
        var humanVault = ActorDiagnosticProfile.HumanFixedArea.Vault!;
        var vault = Vault is { FramesPerGroup: > 1, FramesPerSecond: > 0 and <= 1000 } own ? (own.FramesPerGroup, own.FramesPerSecond, own.ActionFrame)
            : (humanVault.FramesPerGroup, humanVault.RawFramesPerSecond, humanVault.ActionFrame);
        return Timings.GetOrAdd((walk, run, sneak, vault, HeroBody.RateBonusOf(rawArt)), static key =>
            new(key.Walk, key.Run, GaitTiming.BaseSpeed, key.Vault.Frames, key.Vault.Fps, key.RateBonus, key.Sneak, key.Vault.Action));
    }
}

/// <summary>
/// ARC-WORLD-111: the move ARTs of a critter that walks off its T0 cell (a companion following the PC, an NPC the AI walks), read on
/// demand from the archive its standing art came from. The original draws every walker's step with the step animation (0x42EDC0):
/// walk (animation 1) or run (6) by the gait, and stands it on frame 0 of the stand animation (0) when the move ends (research
/// ARC-RES-047 L5–L7, actor placement). A critter's ART name ends in the shield, weapon and animation letters (ledger MA3); walk clears
/// the shield, animations 6–19 clear shield and weapon (MA2); a missing run is drawn as the walk, a missing walk with the weapon as
/// the walk without it (MA1). The archive entry the body was drawn from must be the one the published snapshot names, so a changed
/// archive is refused. Godot-free; a typed status, never an exception for data.
/// </summary>
public static class AreaBodyMoveArt
{
    public const int Stand = 0, Walk = 1, Sneak = 3, Run = 6, Vault = 13;
    public const string Policy = "steamwoven-body-move-v1";

    /// <summary>
    /// ARC-COMBAT-3979: the stand ART a fidget plays, which times it: the ART of the weapon the critter shows where its stand is drawn with that (<paramref name="weaponDrawn"/>: it walked,
    /// was re-wielded or is in combat mode; a load that keeps another weapon for a bare hand is not taken), else the stand of its body's own ART.
    /// </summary>
    public static AreaBodyArt? FidgetStand(bool weaponDrawn, int weapon, Func<AreaBodyArmedLoad> armed, Func<AreaBodyArt?> own)
    {
        ArgumentNullException.ThrowIfNull(armed);
        ArgumentNullException.ThrowIfNull(own);
        if (weaponDrawn && armed() is { Art: { } art } load && !(weapon == 0 && load.Weapon != 0)) return art;
        return own();
    }

    /// <param name="archives">The caller's open archives, or null to open (and close) the archive for this load.</param>
    public static AreaBodyMoves Load(AreaVisualRecord visual, string? archivePath, AreaArtArchives? archives = null)
    {
        ArgumentNullException.ThrowIfNull(visual);
        if (visual.RawArt >> 28 is not (2 or 12 or 13) || visual.Policy.Contains("badart", StringComparison.Ordinal))
            return Refused(AreaBodyMoveStatus.NotACritterArt, $"art class {visual.RawArt >> 28}");
        if (archivePath is null || !File.Exists(archivePath)) return Refused(AreaBodyMoveStatus.SourceUnavailable, visual.Entry.Source.ToString());
        try
        {
            using var own = archives is null ? new AreaArtArchives() : null;
            var held = (archives ?? own!).Get(archivePath);
            var (archive, named) = (held.Archive, held.Named);
            if (AreaFallenPoses.StandingEntry(archive, visual) is not { } standing) return Refused(AreaBodyMoveStatus.EntryMismatch, $"ordinal {visual.Entry.Ordinal}");
            var name = AreaFallenPoses.Name(standing);
            var dot = name.LastIndexOf('.');
            if (dot < 4) return Refused(AreaBodyMoveStatus.WalkMissing, "name");
            char shield = name[dot - 3], weapon = name[dot - 2];
            var refused = new List<string>();
            AreaBodyArt? Find(int animation, params (char Shield, char Weapon)[] tries)
            {
                foreach (var (s, w) in tries)
                {
                    var wanted = string.Concat(name.AsSpan(0, dot - 3), $"{s}{w}{(char)('a' + animation)}", name.AsSpan(dot));
                    if (!named.TryGetValue(wanted, out var entry) || entry is null) continue;
                    try
                    {
                        var identity = new AreaEntryIdentity(visual.Entry.Source, entry.Ordinal, entry.Flags, entry.StoredSize, entry.DeclaredOutputSize, entry.Offset,
                            AreaBodyArt.Digest(entry.RawNameBytes.ToArray()));
                        return new AreaBodyArt(animation, AreaFallenPoses.Name(entry), archive.ReadEntry(entry), identity, visual.RequestedPalette);
                    }
                    // An unreadable candidate leaves the next one of the repair.
                    catch (Exception error) when (error is DatException or ArtException or ArgumentException) { refused.Add($"{wanted}: {error.GetType().Name}"); }
                }
                return null;
            }
            // MA1: a missing armed walk is the walk without the weapon, a missing run the walk, a missing stand with weapon 0 weapon 1.
            var walk = weapon == 'a' ? Find(Walk, ('x', 'a')) : Find(Walk, ('x', weapon), ('x', 'a'));
            if (walk is null) return Refused(refused.Count == 0 ? AreaBodyMoveStatus.WalkMissing : AreaBodyMoveStatus.Unreadable, string.Join("; ", ["walk", .. refused]));
            var run = Find(Run, ('x', 'a'));
            // ARC-RENDER-2539: the stealth walk (animation 3) is outside the 6..19 range that clears weapon and shield, so it keeps the body's own letters like the stand, except weapon 1 (letter b) becomes weapon 0 (MA2, 0x41D510); missing, the walk is drawn (MA1 pair 3 to 1).
            var sneak = Find(Sneak, (shield, weapon == 'b' ? 'a' : weapon));
            // The window jump's ART clears weapon and shield as every animation 6..19 (MA2).
            var vault = WindowJumpRules.MayJump(visual.RawArt) ? Find(Vault, ('x', 'a')) : null;
            var stand = weapon == 'a' ? Find(Stand, (shield, 'a'), (shield, 'b')) : Find(Stand, (shield, weapon));
            return new(AreaBodyMoveStatus.Ready, stand, walk, run, $"{stand?.Name ?? "no stand"}, {walk.Name}, {run?.Name ?? "no run"}, {sneak?.Name ?? "no sneak"}, {vault?.Name ?? "no vault"}"
                + (refused.Count == 0 ? "" : "; unreadable " + string.Join(", ", refused))) { Sneak = sneak, Vault = vault };
        }
        catch (Exception error) when (error is DatException or ArtException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (error is IOException) archives?.Forget(archivePath);
            return Refused(AreaBodyMoveStatus.Unreadable, error.GetType().Name + " " + error.Message);
        }
    }

    /// <summary>
    /// <paramref name="command"/> (the body of <paramref name="body"/> drawn from <paramref name="visual"/>, moved where it stands)
    /// with the frame of <paramref name="action"/> facing <paramref name="octant"/> on frame <paramref name="frame"/> of the gait's cycle (<see cref="AreaBodyCycle"/>): a
    /// walk or run cycle frame, or frame 0 of the stand ART. A body that has not <paramref name="moved"/> standing with its T0 facing,
    /// or one without the ART, keeps its command (once moved it stands on its stand ART whatever its facing, so a stop never shifts it
    /// to the T0 frame's placement). Placed by <see cref="AreaScenePlan.Repose"/> at the same anchor; the object's own flip stays.
    /// </summary>
    public static (AreaDrawCommand Command, AreaBodyPose? Pose) Animate(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual,
        AreaBodyMoves moves, ActorDiagnosticAction action, int octant, long frame, bool moved = false)
    {
        ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(body); ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(moves);
        if (command.Visual != visual.Key || moves.Status != AreaBodyMoveStatus.Ready) return (command, null);
        if (StandsAtT0(visual, action, octant, moved)) return (command, null);
        if (moves.For(action) is not { } art) return (command, null);
        return Place(command, body, visual, art.Pose(octant, action == ActorDiagnosticAction.Idle ? 0 : (int)(frame % art.FramesPerGroup)));
    }

    /// <summary>Whether a body is its T0 frame: it stands, has not <paramref name="moved"/> and faces as its map data draws it. A companion back on a rebuilt group (another map, a load) in another facing is not (ARC-RENDER-5871).</summary>
    public static bool StandsAtT0(AreaVisualRecord visual, ActorDiagnosticAction action, int octant, bool moved)
    {
        ArgumentNullException.ThrowIfNull(visual);
        return action == ActorDiagnosticAction.Idle && !moved && octant == visual.NominalFacing;
    }

    /// <summary>The animation, weapon part and shield of the files tried in turn for an armed animation (<see cref="LoadArmed"/> names the order); <see cref="AreaCritterArtFiles.Armed"/> times the body by the same ones.</summary>
    internal static IReadOnlyList<(int Animation, int Weapon, int Shield)> ArmedTries(int animation, int weapon, int shield)
    {
        var tries = new List<(int Animation, int Weapon, int Shield)>();
        foreach (var (w, s) in new[] { (weapon, shield), (weapon, 0), (WeaponArtRules.Unarmed, 0) })
        foreach (var a in animation == WeaponArtRules.LowAttackAnimation && HeroBody.LowAttackRepaired(w) ? new[] { animation, WeaponArtRules.AttackAnimation } : [animation])
        {
            // MA2: animations 6..19 clear weapon and shield.
            var named = a is >= 6 and <= 19 ? (a, 0, 0) : (a, w, s);
            if (!tries.Contains(named)) tries.Add(named);
        }
        return tries;
    }

    /// <summary>Whether a critter ART can name this animation, weapon part and shield bit.</summary>
    internal static bool NamesArmed(int animation, int weapon, int shield) => animation is >= 0 and <= 24 && weapon is >= 0 and < WeaponArtRules.WeaponParts && shield is 0 or 1;

    /// <summary>
    /// ARC-RENDER-038: the ART of an armed animation of the body (an NPC in combat mode: its stand, attack, low attack or throw), named as
    /// the original resolves it (MA2, MA3): the stand and the attacks keep weapon and shield, the throw (14, among 6..19) clears both; the
    /// shield letter is <c>S</c> or <c>X</c>, the weapon letter <see cref="HeroBody.WeaponCode"/>'s (a two-handed sword with a shield is
    /// written as the sword). Tried in order: the missing-art repair turns a missing low attack into the attack for bare hands and weapons
    /// 2..8, 10 and 13 (MA1, WA10; another weapon's low attack is not repaired); then, as for the
    /// hero (its wear check does not test the art, WA8; an NPC's does since ARC-RENDER-5131, so this is for a weapon its map data wears before the first wield), without the shield, then bare-handed. The first readable one
    /// is the load's, with the animation, weapon and shield it names.
    /// </summary>
    public static AreaBodyArmedLoad LoadArmed(AreaVisualRecord visual, string? archivePath, int animation, int weapon, int shield, AreaArtArchives? archives = null)
    {
        ArgumentNullException.ThrowIfNull(visual);
        if (!NamesArmed(animation, weapon, shield))
            return new(AreaBodyMoveStatus.WalkMissing, null, animation, weapon, shield, "no critter ART names this animation or weapon");
        if (visual.RawArt >> 28 is not (2 or 12 or 13) || visual.Policy.Contains("badart", StringComparison.Ordinal))
            return new(AreaBodyMoveStatus.NotACritterArt, null, animation, weapon, shield, $"art class {visual.RawArt >> 28}");
        if (archivePath is null || !File.Exists(archivePath)) return new(AreaBodyMoveStatus.SourceUnavailable, null, animation, weapon, shield, visual.Entry.Source.ToString());
        var tries = ArmedTries(animation, weapon, shield);
        try
        {
            using var own = archives is null ? new AreaArtArchives() : null;
            var held = (archives ?? own!).Get(archivePath);
            var (archive, named) = (held.Archive, held.Named);
            if (AreaFallenPoses.StandingEntry(archive, visual) is not { } standing)
                return new(AreaBodyMoveStatus.EntryMismatch, null, animation, weapon, shield, $"ordinal {visual.Entry.Ordinal}");
            var name = AreaFallenPoses.Name(standing);
            var dot = name.LastIndexOf('.');
            if (dot < 4) return new(AreaBodyMoveStatus.WalkMissing, null, animation, weapon, shield, "name");
            var refused = new List<string>();
            foreach (var (a, w, s) in tries)
            {
                var wanted = string.Concat(name.AsSpan(0, dot - 3), $"{(s != 0 ? 's' : 'x')}{char.ToLowerInvariant(HeroBody.WeaponCode(w, s))}{(char)('a' + a)}", name.AsSpan(dot));
                if (!named.TryGetValue(wanted, out var entry) || entry is null) continue;
                try
                {
                    var identity = new AreaEntryIdentity(visual.Entry.Source, entry.Ordinal, entry.Flags, entry.StoredSize, entry.DeclaredOutputSize, entry.Offset,
                        AreaBodyArt.Digest(entry.RawNameBytes.ToArray()));
                    var art = new AreaBodyArt(a, AreaFallenPoses.Name(entry), archive.ReadEntry(entry), identity, visual.RequestedPalette);
                    return new(AreaBodyMoveStatus.Ready, art, a, w, s, art.Name + (refused.Count == 0 ? "" : "; unreadable " + string.Join(", ", refused)));
                }
                // An unreadable candidate leaves the next one.
                catch (Exception error) when (error is DatException or ArtException or ArgumentException) { refused.Add($"{wanted}: {error.GetType().Name}"); }
            }
            return new(refused.Count == 0 ? AreaBodyMoveStatus.ArtMissing : AreaBodyMoveStatus.Unreadable, null, animation, weapon, shield,
                string.Join("; ", [$"animation {animation} weapon {weapon} shield {shield}", .. refused]));
        }
        catch (Exception error) when (error is DatException or ArtException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (error is IOException) archives?.Forget(archivePath);
            return new(AreaBodyMoveStatus.Unreadable, null, animation, weapon, shield, error.GetType().Name + " " + error.Message);
        }
    }

    /// <summary>
    /// ARC-RENDER-038: <paramref name="command"/> (the body of <paramref name="body"/> drawn from <paramref name="visual"/>, moved where it
    /// stands) with frame <paramref name="frame"/> of <paramref name="art"/> facing <paramref name="octant"/>, placed as
    /// <see cref="Animate"/> places a move frame. Null when the command is not the visual's.
    /// </summary>
    public static (AreaDrawCommand Command, AreaBodyPose Pose)? Pose(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaBodyArt art,
        int octant, int frame)
    {
        ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(body); ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(art);
        if (command.Visual != visual.Key) return null;
        return Place(command, body, visual, art.Pose(octant, frame));
    }

    private static (AreaDrawCommand Command, AreaBodyPose Pose) Place(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaBodyPose pose)
    {
        var objectFlip = command.FlipX != visual.Mirrored;
        var posed = AreaScenePlan.Repose(command, body, visual, pose.Key, pose.Frame.Width, pose.Frame.Height, pose.HotX, pose.HotY)
            with { FlipX = pose.FlipX != objectFlip };
        return (posed, pose);
    }

    private static AreaBodyMoves Refused(AreaBodyMoveStatus status, string detail) => new(status, null, null, null, detail);
}

/// <summary>
/// ARC-WORLD-111: the gait clock of one walker's drawn cycle, as the PC's: it restarts when the walker starts moving or changes gait
/// and runs on through a walk's steps (a walk, run or vault frame comes from the time since then).
/// </summary>
public sealed class AreaBodyCycle
{
    private long _startMs;
    // ARC-WORLD-5458: the frames run before the pace last changed (at _startMs), and the pause of a frame since.
    private double _frames, _frameMs;

    public ActorDiagnosticAction Action { get; private set; } = ActorDiagnosticAction.Idle;
    /// <summary>Whether the walker has moved or turned in place since the clock began (until then one that stands facing as its map data keeps its T0 frame).</summary>
    public bool Moved { get; private set; }

    /// <summary>The walker turned in place: from now on it stands on its stand ART in whatever facing, so turning back never shifts it to the T0 frame's placement (ARC-RENDER-5871).</summary>
    public void Turn() => Moved = true;

    /// <summary>Observes the walker's action at <paramref name="nowMs"/>, one frame of which takes <paramref name="frameMs"/> (its pace, ARC-WORLD-5458); returns the frames its gait has run.
    /// A changed pace goes on from the frame the cycle is on, as the original's (the frame is not reset, ledger WP6).</summary>
    public long Observe(ActorDiagnosticAction action, long nowMs, double frameMs = 0)
    {
        // A clock set back (a load, a test run) restarts the cycle too.
        if (action != Action || nowMs < _startMs) { Action = action; _startMs = nowMs; _frames = 0; _frameMs = frameMs; }
        if (action == ActorDiagnosticAction.Idle) return 0;
        Moved = true;
        if (frameMs != _frameMs) { _frames = Run(nowMs); _startMs = nowMs; _frameMs = frameMs; }
        return (long)(Run(nowMs) + 1e-6);
    }

    private double Run(long nowMs) => _frames + (_frameMs > 0 ? (nowMs - _startMs) / _frameMs : 0);
}
