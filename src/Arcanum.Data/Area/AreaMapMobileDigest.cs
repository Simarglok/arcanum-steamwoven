using System.Globalization;
using Arcanum.Data.Maps;

namespace Arcanum.Data.Area;

/// <summary>ARC-WORLD-4984: what a map plan takes from the map's mobile objects (<see cref="WorldCatalog.ReadMobiles(WorldMap)"/>): their count and
/// source, and for each object its location, type, prototype number, own identity and the identity its parent slot names, the two identities as
/// numbers that are equal exactly when the identities are, and for an NPC the head of its identity, by which a recorded place names it. Nothing else of the parsed objects is kept.</summary>
internal sealed class AreaMapMobileDigest
{
    /// <summary>One mobile object: <see cref="Parent"/> is the number of the identity its parent slot's fingerprint names when another object of the
    /// file has that identity, else -1 (then no object of the file is its parent).</summary>
    internal readonly record struct Fact(WorldLocation? Location, int Type, int? Prototype, int Id, int Parent, ulong NpcHead = 0);

    /// <summary>The first 64 bits of an identity (SHA-256 in hexadecimal digits); 0 for a string that is none.</summary>
    internal static ulong Head(string sha256) => sha256.Length >= 16 && ulong.TryParse(sha256.AsSpan(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var head) ? head : 0;

    private AreaMapMobileDigest(WorldMobileSource source, Fact[] facts) { Source = source; Facts = facts; }

    public WorldMobileSource Source { get; }
    public IReadOnlyList<Fact> Facts { get; }
    public int Count => Facts.Count;

    internal static AreaMapMobileDigest Of(WorldMobileResult mobiles)
    {
        var ids = new Dictionary<string, int>(mobiles.Objects.Count, StringComparer.Ordinal);
        foreach (var item in mobiles.Objects) ids.TryAdd(item.OwnIdSha256, ids.Count);
        var facts = new Fact[mobiles.Objects.Count];
        for (var index = 0; index < facts.Length; index++)
        {
            var item = mobiles.Objects[index];
            var parent = item.Fields.TryGetValue(AreaDataOwner.ItemParentSlot, out var slot) && slot.Fingerprint is { } parentId && ids.TryGetValue(parentId, out var number) ? number : -1;
            facts[index] = new(item.Location, item.Type, item.PrototypeNumber, ids[item.OwnIdSha256], parent, item.Type == AreaNpcRouteReader.NpcType ? Head(item.OwnIdSha256) : 0);
        }
        return new(mobiles.Source, facts);
    }
}

/// <summary>
/// ARC-WORLD-4984: the process's digests of the map-wide mobile files the map plans read (every main-map window move plans again and parsed the
/// whole file, about 55 MiB allocated a window). A digest is keyed by the loose file's path, length and SHA-256 (<see cref="VerifiedFileMemo"/>,
/// the identity the plan records for that input), and is kept only when the file's identity is the same before and after the read it was made
/// from; a file written, replaced or renamed over has another identity and is read again. Only a catalogue under the default options and a
/// loose aggregate are memoized; an aggregate in an archive and the editor's <c>.mob</c> files are read every time, as before.
/// <para>Retained memory: one <see cref="AreaMapMobileDigest.Fact"/> (56 bytes) per mobile object, at most <see cref="MaxEntries"/> files, held
/// by this static table for the life of the process, the least recently used dropped first; <see cref="AreaMapPlans.ForgetMobileDigests"/>
/// empties it. Thread-safe: the load worker and any other planner share it under one lock; a digest is immutable.</para>
/// </summary>
internal static class AreaMapMobileMemo
{
    internal const int MaxEntries = 4;
    private static readonly object Gate = new();
    private static readonly List<(string Path, long Length, string Sha256, AreaMapMobileDigest Digest)> Held = [];

    /// <summary>The digest of <paramref name="map"/>'s mobile objects as <paramref name="catalog"/> reads them; the aggregate is resolved in the
    /// catalogue's own stack, the one its read goes through, so the identity keyed is the file parsed.</summary>
    internal static AreaMapMobileDigest Read(WorldCatalog catalog, WorldMap map)
    {
        if (!catalog.DefaultOptions || map.AggregatePath is not { } aggregate || catalog.Stack.Resolve(aggregate).Winner is not { Entry: null, FilePath: { } file })
            return Parse(catalog, map);
        (long Length, string Sha256) before;
        try { before = VerifiedFileMemo.Identity(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return Parse(catalog, map); }
        lock (Gate)
        {
            var at = Held.FindIndex(h => h.Path == file && h.Length == before.Length && h.Sha256 == before.Sha256);
            if (at >= 0) { var hit = Held[at]; Held.RemoveAt(at); Held.Add(hit); return hit.Digest; }
        }
        var digest = Parse(catalog, map);
        (long Length, string Sha256) after;
        try { after = VerifiedFileMemo.Identity(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return digest; }
        if (after != before) return digest;
        lock (Gate)
        {
            Held.RemoveAll(h => h.Path == file);
            if (Held.Count >= MaxEntries) Held.RemoveAt(0);
            Held.Add((file, before.Length, before.Sha256, digest));
        }
        return digest;
    }

    private static AreaMapMobileDigest Parse(WorldCatalog catalog, WorldMap map) => AreaMapMobileDigest.Of(catalog.ReadMobiles(map));

    internal static void Forget() { lock (Gate) Held.Clear(); }
}
