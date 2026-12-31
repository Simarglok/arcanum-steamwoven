using System.Collections;
using System.Security.Cryptography;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

public enum AreaFallenStatus
{
    Ready,
    /// <summary>The body is not a critter, monster or unique NPC art (class 2, 12, 13), or it is drawn from bad art.</summary>
    NotACritterArt,
    /// <summary>The body's art comes from no archive the viewer holds (a loose file or an unknown source).</summary>
    SourceUnavailable,
    /// <summary>The archive's entry for the body is not the one the published snapshot read.</summary>
    EntryMismatch,
    /// <summary>Neither the pose's ART nor the fall-down ART exists next to the body's ART.</summary>
    PoseMissing,
    /// <summary>The pose's ART could not be read or decoded, or has no such group.</summary>
    PoseUnreadable,
}

/// <summary>One frame of a fallen pose's animation: its frame key, the decoded frame and its geometry (the hotspot it is placed by, mirrored for a mirrored facing), and the animation it shows.</summary>
public sealed record AreaFallenFrame(AreaFrameKey Key, DecodedAreaFrame Frame, int HotX, int HotY, int Animation)
{
    /// <summary>Whether the facing draws the frame mirrored, as a walking body's (<see cref="AreaBodyArt.Pose"/>).</summary>
    public bool FlipX { get; init; }
}

/// <summary>A pose read: <see cref="Pose"/> is the last frame the critter keeps; ARC-RENDER-040: <see cref="Frames"/> holds every frame of
/// the animation for the body's facing, frame 0 first, and <see cref="FramesPerSecond"/> the ART's rate, so the fall can be played.</summary>
public sealed record AreaFallenLoad(AreaFallenStatus Status, AreaFallenFrame? Pose, string Detail)
{
    public IReadOnlyList<AreaFallenFrame> Frames { get; init; } = [];
    public int FramesPerSecond { get; init; }
    /// <summary>The facing the frames were read for.</summary>
    public NeighborDirection Facing { get; init; }
}

/// <summary>
/// ARC-COMBAT-005: the pose a critter ends in when it dies or falls unconscious, read on demand from the archive its standing art
/// came from (ARC-RENDER-040: every frame of it, so the view can play it). The original sets the dying animation (7 the fall for a death of at most 20 damage or a kill, 17 decapitation for a
/// head hit, 19 severed leg for a leg hit, 18 otherwise; ledger FA10) or the fall-down animation (7) for a knockdown, plays it and
/// keeps its last frame. A critter's ART name ends in the shield, weapon and animation letters, and an animation from 6 to 19
/// drops shield and weapon, so the pose's file is the body's name with <c>x</c>, <c>a</c> and the animation letter; a bloody death
/// without its file falls back to the fall (the original's missing-art repair, ledger MA1). The archive entry the body was drawn
/// from must be the one the published snapshot names (ordinal, flags, sizes, offset, name digest), so a changed archive is
/// refused. Godot-free; a typed status, never an exception for data.
/// </summary>
public static class AreaFallenPoses
{
    public const int FallDown = 7, GetUp = 8, Decapitation = 17, BlownOutChunk = 18, SeveredLeg = 19;
    /// <summary>ARC-COMBAT-1741: the stunned animation (23, goal 57); its file is the body's name with shield <c>x</c>, weapon <c>b</c> (unarmed) and the animation letter <c>x</c> (N1: animation 23 forces weapon 1 and no shield), and a missing file is a typed refusal here (no fall repair): the repair is the stand, <see cref="StandsIn"/>.</summary>
    public const int Stunned = 23;
    public const string Policy = "steamwoven-fallen-pose-v1";

    /// <summary>
    /// ARC-COMBAT-5605 (ledger MA1): whether a stun of this body plays its stand: the missing-art repair turns the stunned animation of a body with no stunned ART into the stand before the file name is
    /// built, so the stand of the weapon and shield the critter shows now times and draws it (the ART its fidget plays, <see cref="AreaBodyMoveArt.FidgetStand"/>). An ART that is there and does not read is not repaired.
    /// </summary>
    public static bool StandsIn(int animation, AreaFallenLoad load)
    {
        ArgumentNullException.ThrowIfNull(load);
        return animation == Stunned && load.Status == AreaFallenStatus.PoseMissing;
    }

    /// <summary>The animation the original keeps a critter in: the dying animation of a death, the fall of a knockout.</summary>
    public static int Animation(DeathAnimation death) => AiExecutorRules.DyingAnimationOf(death);

    /// <summary>Reads the frames of <paramref name="animation"/> for <paramref name="facing"/> (none: the one the visual itself is drawn in) from the archive at
    /// <paramref name="archivePath"/> (the source of the visual's entry); the pose is the last. A facing gives the group and the mirror as it does for a walking body (<see cref="AreaBodyArt.GroupOf"/>).</summary>
    /// <remarks>ARC-RENDER-5117: with <paramref name="archives"/> the archive is the held one (its directory parsed once, the pose names looked up
    /// in a table); without it the archive is opened and parsed for this call. The probe times the call (<c>fallen.load</c>).</remarks>
    public static AreaFallenLoad Load(AreaVisualRecord visual, string? archivePath, int animation, AreaArtArchives? archives = null, NeighborDirection? facing = null)
    {
        using (PerfProbe.Span("fallen.load")) return LoadCore(visual, archivePath, animation, archives, facing) with { Facing = facing ?? (NeighborDirection)visual.NominalFacing };
    }

    /// <summary><paramref name="command"/> (the body of <paramref name="body"/> drawn from <paramref name="visual"/>, moved where it lies) with a frame of a fallen pose, placed as <see cref="AreaBodyMoveArt.Animate"/> places a
    /// move frame: at the same anchor, mirrored by the frame's facing and not the body's first one; the object's own flip stays.</summary>
    public static AreaDrawCommand Place(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaFallenFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return AreaBodyMoveArt.Place(command, body, visual, new(frame.Key, frame.Frame, frame.HotX, frame.HotY, frame.FlipX)).Command;
    }

    private static AreaFallenLoad LoadCore(AreaVisualRecord visual, string? archivePath, int animation, AreaArtArchives? archives, NeighborDirection? facing)
    {
        ArgumentNullException.ThrowIfNull(visual);
        if (visual.RawArt >> 28 is not (2 or 12 or 13) || visual.Policy.Contains("badart", StringComparison.Ordinal))
            return Refused(AreaFallenStatus.NotACritterArt, $"art class {visual.RawArt >> 28}");
        if (animation is not (FallDown or GetUp or Decapitation or BlownOutChunk or SeveredLeg or Stunned)) throw new ArgumentOutOfRangeException(nameof(animation));
        if (archivePath is null || !File.Exists(archivePath)) return Refused(AreaFallenStatus.SourceUnavailable, visual.Entry.Source.ToString());
        try
        {
            using var own = archives is null ? new AreaArtArchives() : null;
            var held = (archives ?? own!).Get(archivePath);
            var (archive, named) = (held.Archive, held.NamedAll);
            if (StandingEntry(archive, visual) is not { } standing) return Refused(AreaFallenStatus.EntryMismatch, $"ordinal {visual.Entry.Ordinal}");
            var name = Name(standing);
            var dot = name.LastIndexOf('.');
            if (dot < 4) return Refused(AreaFallenStatus.PoseMissing, "name");
            DatEntry? Find(int anim)
            {
                // An animation from 6 to 19 drops shield and weapon ("xa" + letter); the stunned animation 23 keeps weapon 1 and no shield ("xb" + letter), N1.
                var wanted = string.Concat(name.AsSpan(0, dot - 3), anim == Stunned ? "xb" : "xa", ((char)('a' + anim)).ToString(), name.AsSpan(dot));
                // Any record counts, as the scan did; a name held twice is ambiguous and never chosen (null in the table).
                return named.TryGetValue(wanted, out var found) ? found : null;
            }
            var used = animation;
            var entry = Find(animation);
            if (entry is null && animation is not (FallDown or GetUp or Stunned)) { used = FallDown; entry = Find(FallDown); }
            if (entry is null) return Refused(AreaFallenStatus.PoseMissing, $"animation {animation}");
            var bytes = archive.ReadEntry(entry);
            var options = new ArtDecoderOptions { MaxInputBytes = AreaArtArchives.MaxArtBytes, MaxFrameCount = 8 * 64 };
            var metadata = ArtDecoder.Inspect(bytes, options);
            // A pose ART with a single rotation serves every facing (the original's rotation rule for one-group art).
            var (turned, mirror) = facing is { } way ? AreaBodyArt.GroupOf((int)way) : (visual.PhysicalGroup, visual.Mirrored);
            var group = metadata.Header.PhysicalGroupCount == 1 ? 0 : turned;
            if (group >= metadata.Header.PhysicalGroupCount || metadata.Header.FramesPerGroup < 1)
                return Refused(AreaFallenStatus.PoseUnreadable, $"group {turned}");
            var last = metadata.Header.FramesPerGroup - 1;
            var identity = new AreaEntryIdentity(visual.Entry.Source, entry.Ordinal, entry.Flags, entry.StoredSize, entry.DeclaredOutputSize, entry.Offset,
                Digest(entry.RawNameBytes.ToArray()));
            var artDigest = Digest(bytes);
            var frames = new AreaFallenFrame[last + 1];
            for (var index = 0; index <= last; index++)
            {
                var decoded = ArtDecoder.Decode(bytes, new ArtFrameSelection(group, index, visual.RequestedPalette), options);
                var rgba = decoded.Rgba.ToArray();
                var key = new AreaFrameKey(identity, decoded.EffectivePaletteSlot, group, index, Policy, artDigest, bytes.Length, Digest(rgba));
                frames[index] = new(key, new(decoded.Width, decoded.Height, rgba), mirror ? decoded.Width - decoded.Frame.HotX - 1 : decoded.Frame.HotX, decoded.Frame.HotY, used) { FlipX = mirror };
            }
            return new(AreaFallenStatus.Ready, frames[last], $"{Name(entry)} frame {last}")
                { Frames = frames, FramesPerSecond = metadata.Header.FramesPerSecond };
        }
        catch (Exception error) when (error is DatException or ArtException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (error is IOException) archives?.Forget(archivePath);
            return Refused(AreaFallenStatus.PoseUnreadable, error.GetType().Name + " " + error.Message);
        }
    }

    /// <summary>The archive's entry <paramref name="visual"/> was drawn from, when it is the one the published snapshot read
    /// (ordinal, flags, sizes, offset, name digest); null otherwise.</summary>
    internal static DatEntry? StandingEntry(DatArchive archive, AreaVisualRecord visual)
    {
        // The records are listed in ordinal order (DatArchive numbers them as it reads the directory).
        if (visual.Entry.Ordinal < 0 || visual.Entry.Ordinal >= archive.Entries.Count) return null;
        var standing = archive.Entries[visual.Entry.Ordinal];
        return standing.Ordinal != visual.Entry.Ordinal || standing.Flags != visual.Entry.Flags || standing.StoredSize != visual.Entry.StoredBytes ||
            standing.DeclaredOutputSize != visual.Entry.DecodedBytes || standing.Offset != visual.Entry.Offset ||
            Digest(standing.RawNameBytes.ToArray()) != visual.Entry.NameSha256 ? null : standing;
    }

    internal static string Name(DatEntry entry) => System.Text.Encoding.ASCII.GetString(entry.RawNameBytes.ToArray()).TrimEnd('\0', ' ').Replace('\\', '/');

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static AreaFallenLoad Refused(AreaFallenStatus status, string detail) => new(status, null, detail);
}

/// <summary>
/// ARC-COMBAT-005: a map's frame repository with the fallen poses added at run time. The canvas and the pick keep one instance
/// per published map, so adding a pose never replaces the repository the texture cache is bound to.
/// </summary>
public sealed class AreaFrameOverlay : IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame>
{
    private readonly Dictionary<AreaFrameKey, DecodedAreaFrame> _added = [];

    public AreaFrameOverlay(IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> map) => Map = map ?? throw new ArgumentNullException(nameof(map));

    public IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> Map { get; }
    /// <summary>The frames added so far and their RGBA bytes.</summary>
    public int AddedCount => _added.Count;
    public long AddedBytes => _added.Values.Sum(frame => (long)frame.Rgba.Length);

    /// <summary>Adds a frame; a key already present must hold the same pixels.</summary>
    public void Add(AreaFrameKey key, DecodedAreaFrame frame)
    {
        ArgumentNullException.ThrowIfNull(key); ArgumentNullException.ThrowIfNull(frame);
        if (TryGetValue(key, out var known))
        {
            if (known.Width != frame.Width || known.Height != frame.Height || !known.Rgba.AsSpan().SequenceEqual(frame.Rgba))
                throw new InvalidOperationException("AREA_FALLEN_FRAME_CONFLICT");
            return;
        }
        _added.Add(key, frame);
    }

    public DecodedAreaFrame this[AreaFrameKey key] => TryGetValue(key, out var frame) ? frame
        : throw new KeyNotFoundException($"AREA_FRAME_NOT_IN_SCENE entry={key.Entry.Ordinal} palette={key.Palette} group={key.Group} frame={key.Frame}"); // A drawn body of another scene
    public IEnumerable<AreaFrameKey> Keys => Map.Keys.Concat(_added.Keys);
    public IEnumerable<DecodedAreaFrame> Values => Map.Values.Concat(_added.Values);
    public int Count => Map.Count + _added.Count;
    public bool ContainsKey(AreaFrameKey key) => Map.ContainsKey(key) || _added.ContainsKey(key);
    public bool TryGetValue(AreaFrameKey key, out DecodedAreaFrame value) => Map.TryGetValue(key, out value!) || _added.TryGetValue(key, out value!);
    public IEnumerator<KeyValuePair<AreaFrameKey, DecodedAreaFrame>> GetEnumerator() => Map.Concat(_added).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
