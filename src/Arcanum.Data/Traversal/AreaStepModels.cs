using Arcanum.Data.Area;

namespace Arcanum.Data.Traversal;

/// <summary>World cell of the admitted area profile (map coordinates, not sector-local).</summary>
public readonly record struct AreaStepCell(long X, long Y);
public enum AreaStepInputKind { Structural = 0, AuthenticatedOriginal = 1 }
public enum AreaStepTerrainSource { SerializedMask = 0, FacadeBit = 1, TileName = 2 }
public enum AreaStepObjectRole { Destination = 0, CounterClockwiseShoulder = 1, ClockwiseShoulder = 2 }
public enum AreaStepInvocationCode { InputUnavailable = 0, FingerprintMismatch = 1, InvalidSelection = 2, MalformedSource = 3, LimitExceeded = 4 }
public enum AreaStepInvocationStage { Selection = 0, Terrain = 1, Rules = 2, Objects = 3, Fingerprint = 4 }

/// <summary>A construction failure, never successful Unknown evidence. No private inner exception is retained.</summary>
public sealed class AreaStepInvocationException : Exception
{
    internal AreaStepInvocationException(AreaStepInvocationCode code, AreaStepInvocationStage stage) : base("AREA_STEP_INVOCATION_FAILED")
    { Code = code; Stage = stage; }
    public AreaStepInvocationCode Code { get; }
    public AreaStepInvocationStage Stage { get; }
}

/// <summary>Content identity of one consumed source: a whole input file or one selected resource payload.</summary>
public sealed class AreaStepSourceIdentity
{
    internal AreaStepSourceIdentity(string role, long length, string sha256) { Role = role; Length = length; Sha256 = sha256; }
    public string Role { get; }
    public long Length { get; }
    public string Sha256 { get; }
}

/// <summary>Owned value identity of the selected evidence. A digest is not authentication or movement permission.</summary>
public sealed class AreaStepInputIdentity
{
    internal AreaStepInputIdentity(AreaStepInputKind kind, string areaProfile, IEnumerable<AreaStepSourceIdentity> sources, string evidenceSha256)
    { Kind = kind; AreaProfile = areaProfile; Sources = Array.AsReadOnly(sources.ToArray()); EvidenceSha256 = evidenceSha256; }
    public AreaStepInputKind Kind { get; }
    public string AreaProfile { get; }
    public IReadOnlyList<AreaStepSourceIdentity> Sources { get; }
    public string EvidenceSha256 { get; }
}

public sealed class AreaStepRequest
{
    public AreaStepRequest(string profileId, string evidenceSha256, long evidenceEpoch, AreaStepCell from, AreaStepCell to,
        CardinalTraversalDirection direction, CardinalTraversalContext context)
    {
        CardinalTraversalRules.ValidateId(profileId, nameof(profileId));
        ArgumentException.ThrowIfNullOrEmpty(evidenceSha256); ArgumentNullException.ThrowIfNull(context);
        if (evidenceEpoch < 0) throw new ArgumentOutOfRangeException(nameof(evidenceEpoch));
        ProfileId = profileId; EvidenceSha256 = evidenceSha256; EvidenceEpoch = evidenceEpoch;
        From = from; To = to; Direction = direction; Context = context;
    }
    public string ProfileId { get; }
    public string EvidenceSha256 { get; }
    public long EvidenceEpoch { get; }
    public AreaStepCell From { get; }
    public AreaStepCell To { get; }
    public CardinalTraversalDirection Direction { get; }
    public CardinalTraversalContext Context { get; }
}

/// <summary>Destination tile component at T0. Coverage is Supported only with a disposition.</summary>
public sealed class AreaStepTerrainEvidence
{
    internal AreaStepTerrainEvidence(AreaStepCell cell, uint rawArt, CardinalTraversalCoverage coverage, CardinalTraversalDisposition? disposition,
        AreaStepTerrainSource? source, string reason)
    {
        if ((coverage == CardinalTraversalCoverage.Supported) != (disposition.HasValue && source.HasValue))
            throw new ArgumentException("Only supported terrain carries a disposition and source.");
        Cell = cell; RawArt = rawArt; Coverage = coverage; Disposition = disposition; Source = source; ReasonCode = reason;
    }
    public AreaStepCell Cell { get; }
    public uint RawArt { get; }
    public CardinalTraversalCoverage Coverage { get; }
    public CardinalTraversalDisposition? Disposition { get; }
    public AreaStepTerrainSource? Source { get; }
    public string ReasonCode { get; }
}

/// <summary>One registered occurrence at a role cell. Exclusions are retained as NotApplicable, never dropped.</summary>
public sealed class AreaStepObjectEvidence
{
    internal AreaStepObjectEvidence(AreaStepObjectEvaluation evaluation, AreaStepObjectRole role)
    {
        Role = role; Cell = evaluation.Cell; Key = evaluation.Key; ObjectType = evaluation.ObjectType;
        Coverage = evaluation.Coverage; Applicability = evaluation.Applicability; Disposition = evaluation.Disposition;
        ReasonCode = evaluation.Reason; CurrentHpMinimum = evaluation.HpMinimum; CurrentHpMaximum = evaluation.HpMaximum;
    }
    public AreaStepObjectRole Role { get; }
    public AreaStepCell Cell { get; }
    public AreaObjectKey Key { get; }
    public int ObjectType { get; }
    public CardinalTraversalCoverage Coverage { get; }
    public CardinalTraversalApplicability Applicability { get; }
    public CardinalTraversalDisposition? Disposition { get; }
    public string ReasonCode { get; }
    public long? CurrentHpMinimum { get; }
    public long? CurrentHpMaximum { get; }
}

public sealed class AreaStepGap
{
    internal AreaStepGap(string code, AreaStepCell? cell = null, AreaObjectKey? key = null, AreaStepObjectRole? role = null)
    { ReasonCode = code; Cell = cell; Object = key; Role = role; }
    public string ReasonCode { get; }
    public AreaStepCell? Cell { get; }
    public AreaObjectKey? Object { get; }
    public AreaStepObjectRole? Role { get; }
}

/// <summary>Immutable directed step result, not a permit. Supported carries a disposition; Blocked keeps unrelated gaps. The one exception
/// is the assessment an <see cref="AreaStepScratch"/> owns (ARC-AI-4687): it is refilled by the scratch's next step and is never handed out
/// past the caller that owns the scratch.</summary>
public sealed class AreaStepAssessment
{
    internal AreaStepAssessment(AreaStepRequest request, AreaStepInputIdentity identity, long epoch, CardinalTraversalCoverage coverage,
        CardinalTraversalDisposition? disposition, string reason, AreaStepTerrainEvidence? terrain,
        IEnumerable<AreaStepObjectEvidence> objects, IEnumerable<AreaStepGap> gaps, AreaObjectKey? wallBlocker = null, AreaObjectKey? windowJump = null,
        IEnumerable<AreaObjectKey>? portals = null)
        : this(request, identity, epoch, coverage, disposition, reason, terrain, objects.ToList(), gaps.ToList(), wallBlocker, windowJump,
            (portals ?? []).Distinct().ToList(), owned: true)
    { }

    /// <summary>ARC-AI-4625: the assessment over lists the caller hands over and never touches again (null: none), wrapped read-only
    /// without a copy in a view that offers no way back to them (no <c>SyncRoot</c>, no <c>IList</c>); an empty one is the shared empty
    /// view. <paramref name="portals"/> holds no key twice.</summary>
    internal AreaStepAssessment(AreaStepRequest request, AreaStepInputIdentity identity, long epoch, CardinalTraversalCoverage coverage,
        CardinalTraversalDisposition? disposition, string reason, AreaStepTerrainEvidence? terrain,
        List<AreaStepObjectEvidence>? objects, List<AreaStepGap>? gaps, AreaObjectKey? wallBlocker, AreaObjectKey? windowJump,
        List<AreaObjectKey>? portals, bool owned)
    {
        _ = owned;
        _request = request;
        Fill(identity, epoch, request.From, request.To, request.Direction, coverage, disposition, reason, terrain, ReadOnly(objects), ReadOnly(gaps),
            wallBlocker, windowJump, ReadOnly(portals));
    }

    // ARC-AI-4687: the scratch's own assessment, filled by its first step.
    private AreaStepAssessment(AreaStepSnapshot snapshot)
    {
        _snapshot = snapshot; InputIdentity = snapshot.InputIdentity; ReasonCode = "";
        DestinationTerrain = null; Objects = OwnedView<AreaStepObjectEvidence>.Empty; Gaps = OwnedView<AreaStepGap>.Empty; Portals = OwnedView<AreaObjectKey>.Empty;
    }

    /// <summary>ARC-AI-4687: <paramref name="scratch"/>'s assessment refilled for the step <paramref name="snapshot"/> assessed (the scratch's lists,
    /// null: none); its request is made only when asked for.</summary>
    internal static AreaStepAssessment Refill(AreaStepScratch scratch, AreaStepSnapshot snapshot, AreaStepCell from, AreaStepCell to, CardinalTraversalDirection direction,
        CardinalTraversalCoverage coverage, CardinalTraversalDisposition? disposition, string reason, AreaStepTerrainEvidence? terrain,
        List<AreaStepObjectEvidence>? objects, List<AreaStepGap>? gaps, AreaObjectKey? wallBlocker, AreaObjectKey? windowJump, List<AreaObjectKey>? portals)
    {
        var assessment = scratch.Assessment ??= new(snapshot);
        assessment._snapshot = snapshot; assessment._request = null;
        assessment.Fill(snapshot.InputIdentity, snapshot.EvidenceEpoch, from, to, direction, coverage, disposition, reason, terrain,
            objects is null || objects.Count == 0 ? OwnedView<AreaStepObjectEvidence>.Empty : scratch.ObjectsView,
            gaps is null || gaps.Count == 0 ? OwnedView<AreaStepGap>.Empty : scratch.GapsView,
            wallBlocker, windowJump, portals is null || portals.Count == 0 ? OwnedView<AreaObjectKey>.Empty : scratch.PortalsView);
        return assessment;
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Portals), nameof(InputIdentity), nameof(ReasonCode), nameof(Objects), nameof(Gaps))]
    private void Fill(AreaStepInputIdentity identity, long epoch, AreaStepCell from, AreaStepCell to, CardinalTraversalDirection direction,
        CardinalTraversalCoverage coverage, CardinalTraversalDisposition? disposition, string reason, AreaStepTerrainEvidence? terrain,
        IReadOnlyList<AreaStepObjectEvidence> objects, IReadOnlyList<AreaStepGap> gaps, AreaObjectKey? wallBlocker, AreaObjectKey? windowJump,
        IReadOnlyList<AreaObjectKey> portals)
    {
        if ((coverage == CardinalTraversalCoverage.Supported) != disposition.HasValue) throw new ArgumentException("Whole Supported requires disposition.");
        WallBlocker = wallBlocker; WindowJump = windowJump; Portals = portals;
        InputIdentity = identity; EvidenceEpoch = epoch; From = from; To = to; Direction = direction;
        Coverage = coverage; Disposition = disposition; ReasonCode = reason;
        DestinationTerrain = terrain; Objects = objects; Gaps = gaps;
    }

    private static IReadOnlyList<T> ReadOnly<T>(List<T>? owned) => owned is null || owned.Count == 0 ? OwnedView<T>.Empty : new OwnedView<T>(owned);

    /// <summary>A read-only view of a list only it holds: <see cref="IReadOnlyList{T}"/> and nothing else, so no cast reaches the list.</summary>
    internal sealed class OwnedView<T>(List<T> owned) : IReadOnlyList<T>
    {
        internal static readonly OwnedView<T> Empty = new([]);
        public T this[int index] => owned[index];
        public int Count => owned.Count;
        // An empty view enumerates through the runtime's shared empty enumerator, so it allocates nothing.
        public IEnumerator<T> GetEnumerator() => owned.Count == 0 ? ((IEnumerable<T>)Array.Empty<T>()).GetEnumerator() : owned.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private AreaStepRequest? _request;
    private AreaStepSnapshot? _snapshot;

    /// <summary>The step's request; a scratch's assessment makes it (with the snapshot's declared context) only when asked.</summary>
    public AreaStepRequest Request => _request ??= _snapshot!.Request(From, To, Direction);
    /// <summary>ARC-WORLD-051: the doors and windows on the step's legs (whole maps), in leg order; a closed one the step
    /// passes is the one the walker opens.</summary>
    public IReadOnlyList<AreaObjectKey> Portals { get; private set; }
    public AreaStepInputIdentity InputIdentity { get; private set; }
    public string EvidenceSha256 => InputIdentity.EvidenceSha256;
    public long EvidenceEpoch { get; private set; }
    public string ContextFingerprint => Request.Context.Fingerprint;
    public AreaStepCell From { get; private set; }
    public AreaStepCell To { get; private set; }
    public CardinalTraversalDirection Direction { get; private set; }
    public CardinalTraversalCoverage Coverage { get; private set; }
    public CardinalTraversalDisposition? Disposition { get; private set; }
    public string ReasonCode { get; private set; }
    public bool CompleteCoverage => Coverage == CardinalTraversalCoverage.Supported && Gaps.Count == 0;
    public AreaStepTerrainEvidence? DestinationTerrain { get; private set; }
    public IReadOnlyList<AreaStepObjectEvidence> Objects { get; private set; }
    public IReadOnlyList<AreaStepGap> Gaps { get; private set; }
    /// <summary>The first solid wall whose edge the step crosses, when that decided the result.</summary>
    public AreaObjectKey? WallBlocker { get; private set; }
    /// <summary>ARC-WORLD-021: the window wall piece this cardinal step crosses (a walker vaults it, research
    /// ARC-RES-047 W1–W4), whatever the verdict except a wall that blocks the edge; the step is a jump only when it is
    /// Open. Null when the step crosses no window.</summary>
    public AreaObjectKey? WindowJump { get; private set; }
}

/// <summary>
/// ARC-AI-4687: the reusable step evidence of one caller that assesses many steps in a row (a route plan's step source): the lists one step
/// fills, the one assessment <see cref="AreaStepSnapshot.Assess(AreaStepCell, AreaStepCell, CardinalTraversalDirection, IReadOnlyDictionary{AreaObjectKey, AreaPortalPassage}?, AreaStepScratch)"/>
/// refills for every step, and the object evidence by object evaluation and role (immutable, so shared by every step that names the same
/// object). The assessment it returns is valid until the scratch's next step: the owner reads it and lets go of it, never stores or hands it
/// out, and uses one scratch on one thread.
/// </summary>
public sealed class AreaStepScratch
{
    // A bound on the object evidence kept: a scratch that outlives many maps starts over instead of growing.
    internal const int EvidenceLimit = 4096;

    public AreaStepScratch()
    {
        ObjectsView = new(Objects); GapsView = new(Gaps); PortalsView = new(Portals);
    }

    internal readonly List<AreaStepObjectEvidence> Objects = [];
    internal readonly List<AreaStepGap> Gaps = [];
    internal readonly List<AreaObjectKey> Portals = [];
    internal readonly AreaStepAssessment.OwnedView<AreaStepObjectEvidence> ObjectsView;
    internal readonly AreaStepAssessment.OwnedView<AreaStepGap> GapsView;
    internal readonly AreaStepAssessment.OwnedView<AreaObjectKey> PortalsView;
    internal AreaStepAssessment? Assessment;
    private readonly Dictionary<AreaStepObjectEvaluation, AreaStepObjectEvidence?[]> _evidence = new(ReferenceEqualityComparer.Instance);

    /// <summary>The scratch's next step: its lists emptied.</summary>
    internal void Begin() { Objects.Clear(); Gaps.Clear(); Portals.Clear(); }

    internal AreaStepObjectEvidence Evidence(AreaStepObjectEvaluation evaluation, AreaStepObjectRole role)
    {
        if (!_evidence.TryGetValue(evaluation, out var roles))
        {
            if (_evidence.Count >= EvidenceLimit) _evidence.Clear();
            _evidence.Add(evaluation, roles = new AreaStepObjectEvidence?[3]);
        }
        return roles[(int)role] ??= new(evaluation, role);
    }
}

/// <summary>How an edge decides a step. <see cref="Legacy"/> is the pinned-profile rule: an opening
/// piece is Unknown, every other wall blocks. Whole-map evidence (ARC-WORLD-018) states its rule;
/// <see cref="WindowJump"/> blocks a diagonal leg; on a cardinal step it lets the walker jump the window
/// (ARC-WORLD-021): the step is Open when nothing else decides it, and names the window.
/// <see cref="Leaving"/> (ARC-RES-049) is a closed locked portal that opens only for a step leaving a
/// building as the original's two open attempts see it; any other step is blocked (a plain lock) or
/// Unknown (a lock that depends on the hour).</summary>
internal enum AreaStepEdgeRule { Legacy, Block, Pass, Unknown, WindowJump, Leaving }

/// <summary>
/// ARC-WORLD-051: a door or window's passage at runtime, which replaces its T0 edge rule: <see cref="Open"/> (open, busted,
/// or opening for the walker), <see cref="LeavingOnly"/> (locked: only a step leaving a building passes, ledger LV5),
/// <see cref="Blocked"/> (jammed, magically held, always locked without a key) or <see cref="Unresolved"/> (an unlock
/// script decides: the T0 rule stays).
/// </summary>
public enum AreaPortalPassage { Open, LeavingOnly, Blocked, Unresolved }

/// <summary>One wall or portal on one tile edge (odd direction 1, 3, 5, 7). A <see cref="AreaStepEdgeRule.Leaving"/>
/// portal keeps its raw ART rotation 0..7, which its leaving test steps by.</summary>
internal sealed record AreaStepWallEdge(AreaObjectKey Key, AreaStepCell Cell, int Edge, bool Opening,
    AreaStepEdgeRule Rule = AreaStepEdgeRule.Legacy, string? Reason = null, int RawRotation = -1);

internal sealed record AreaStepObjectEvaluation(AreaObjectKey Key, AreaStepCell Cell, int ObjectType, CardinalTraversalCoverage Coverage,
    CardinalTraversalApplicability Applicability, CardinalTraversalDisposition? Disposition, string Reason, long? HpMinimum = null, long? HpMaximum = null);
