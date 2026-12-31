using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the ring round the hovered object asks the client: what the pointer or the pad is on, the hero's fight, the canvas and its frames. An answer is asked anew each time and never kept.</summary>
internal interface IHoverRingPort
{
    /// <summary>The module of the game folder; null before the program knows one.</summary>
    string? ModulePath { get; }
    /// <summary>The object the pointer is on; null for none.</summary>
    AreaObjectKey? HoveredKeyNow { get; }
    /// <summary>The pad plays: its target is marked and nothing else, also while a pointer that moved a little is seen for a moment.</summary>
    bool PadMarks { get; }
    /// <summary>The object that is the target of the pad; null for none.</summary>
    AreaObjectKey? PadTarget { get; }
    /// <summary>What is drawn over the target of the pad hides it, the hero too, or did a moment ago. Asked once a frame.</summary>
    bool PadTargetCovered { get; }
    /// <summary>What the pointer can be on in the shown map; null without one.</summary>
    AreaHoverIndex? HoverIndex { get; }
    /// <summary>Whether the hero is in combat mode.</summary>
    bool HeroInCombatMode { get; }
    /// <summary>How the critter stands to the hero; null for one the game does not know.</summary>
    int? ReactionToHero(AreaObjectKey key);
    /// <summary>The frames of the shown map.</summary>
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> AreaFrames();
    /// <summary>The canvas, which draws the rings; null before it is made.</summary>
    TerrainCanvas? Canvas { get; }
}

// The rings' decision and clock. The client's old names stand in TerrainViewerCursorPort.cs.
// ARC-UI-1117 (ledger OH2, OH4): the coloured rings under and over the hovered critter or trap. The original's hovered-object setter (0x43C270)
// decides them once, when the hovered object changes: the arts (467 and 468, both 555 while the local PC is in combat mode) and the colour
// (white; an NPC's reaction category's from rules\reaction_colors.mes). With the pad in hand its target takes the pointer's place, and the decision follows the moment (AreaHoverRingDecision). The two rings then step through their art's frames at the art's own rate while the object stays hovered. The canvas draws them
// (TerrainCanvasArea.AreaRing); this file owns the decision and the clock.
internal sealed class ViewerHoverRing(ViewerScene scene, IHoverRingPort client)
{
    private readonly ViewerScene _scene = scene;
    private readonly IHoverRingPort _client = client;

    private AreaHoverRingContent? _ringContent;
    private string? _ringModule;
    private AreaLoadResult? _ringArea;
    private readonly AreaHoverRingDecision _ring = new();
    internal (int Under, int Over) _ringArts => _ring.Arts;
    private readonly AreaHoverRingClock _ringClock = new();
    private AreaFrameOverlay? _ringOverlay;
    private readonly HashSet<AreaFrameKey> _ringAdded = [];
    private readonly HashSet<string> _ringSaid = new(StringComparer.Ordinal);

    /// <summary>The ring colour table and arts of the module the area was read from, read once (a failure is kept and said once).</summary>
    internal AreaHoverRingContent? HoverRingContent()
    {
        var module = _client.ModulePath;
        if (module is null) return null;
        if (_ringModule == module) return _ringContent;
        _ringModule = module;
        var found = AreaContentRoot.Discover(module);
        if (found.Status != AreaContentRootStatus.Ready) _ringContent = AreaHoverRingContent.Empty($"not read ({found.Status})");
        else if (ContentStack.OpenShared(found.Plan!) is { Status: ContentStackStatus.Ready, Stack: { } opened })
        {
            using var stack = opened;
            _ringContent = AreaHoverRingContent.Load(stack);
        }
        else _ringContent = AreaHoverRingContent.Empty("content stack did not open");
        GD.Print($"ARC-UI-1117 hover-ring content {_ringContent.Detail}");
        return _ringContent;
    }

    /// <summary>ARC-BUG-1345: the scene is cleared. The ring's overlay wraps the retired map's whole frame repository and the ring's area is its load result, so neither may outlive the map: the overlay stayed in
    /// its field until a later hovered critter replaced it and kept the retired generation alive (the resources smoke stage's RETIRED_GENERATION_ALIVE after any earlier stage had hovered a critter).</summary>
    internal void RetireHoverRing()
    {
        _ringOverlay = null; _ringArea = null; _ring.Clear(); _ringAdded.Clear();
        if (_client.Canvas is { } canvas) (canvas.AreaRing, canvas.AreaHighlight) = (null, null);
    }

    /// <summary>The rings of the pad's target are drawn at the body, so the pad needs no mark of its own there.</summary>
    internal bool MarksTarget(AreaObjectKey key, bool hasPlace) => hasPlace && _client.HoverIndex is { } index && TypeOf(index, key) is { } type
        && HoverRingContent()?.Art(AreaHoverRingRules.TargetArts(type, _client.HeroInCombatMode).Over) is { Frames.Count: > 0 };

    // The pointer with the mouse, the target with the pad: never both.
    private AreaObjectKey? Marked => _client.PadMarks ? _client.PadTarget : _client.HoveredKeyNow;

    /// <summary>The marked portal, container, scenery or item is drawn once more, additive (0x43C690), whatever its examine script answered.</summary>
    internal void SyncHighlight()
    {
        if (_client.Canvas is { } canvas) canvas.AreaHighlight = Marked is { } lit && _client.HoverIndex is { } rows && rows.Contains(lit) && AreaHoverWindow.Highlighted(rows.Row(lit)) ? lit : null;
    }

    // The hero's body is no row of the map: it is a PC (type 15), hovered only through a maintain slot (MB6).
    private static int? TypeOf(AreaHoverIndex index, AreaObjectKey key) =>
        key == TerrainCanvas.ActorSentinel ? AreaHoverRingRules.FirstRingType : index.Contains(key) ? index.Row(key).Type : null;

    /// <summary>Per frame, after the hover decision and the pad's target: the rings of the hovered critter or trap or of the target, and the second, bright draw of what has none in the original; none otherwise.</summary>
    internal void SyncHoverRing()
    {
        if (_client.Canvas is not { } canvas) return;
        // A new map (or a reloaded one) decides again even for an equal key.
        if (!ReferenceEquals(_ringArea, _scene.Area)) { _ringArea = _scene.Area; _ring.Clear(); }
        var pad = _client.PadMarks;
        SyncHighlight();
        if (Marked is not { } key || _scene.Area is null || _scene.Mode != TerrainViewerMode.Area || _scene.Session is null
            || _client.HoverIndex is not { } index || TypeOf(index, key) is not { } type || !pad && !AreaHoverRingRules.Applies(type)
            || _scene.Session.QueryHero() is null)
        {
            _ring.Clear(); canvas.AreaRing = null;
            return;
        }
        var content = HoverRingContent();
        var now = (long)Time.GetTicksMsec();
        // The setter's decision (0x43C270): PC combat mode and the NPC's reaction.
        if (_ring.Decide(key, type, pad, _client.HeroInCombatMode, now, () => _client.ReactionToHero(key), content?.Colours)) _ringClock.Start(now);
        var under = content?.Art(_ringArts.Under); var over = content?.Art(_ringArts.Over);
        if (content is not null)
            foreach (var number in new[] { _ringArts.Under, _ringArts.Over }.Distinct())
                if (content.Arts.TryGetValue(number, out var load) && load.Art is null && _ringSaid.Add($"{_ringModule}:{number}"))
                    GD.Print($"ARC-UI-1117 hover-ring art {number} {load.Status} {load.Detail}: no ring drawn from it");
        // The periods are the ones 0x43A330 reads from arts 467 and 468 at start; swapping to 555 does not change them (0x43A6D0 never re-reads).
        var (underFrame, overFrame) = _ringClock.Step(now, content?.Art(AreaHoverRingRules.UnderArt)?.FramesPerSecond ?? 0, under?.Frames.Count ?? 0,
            content?.Art(AreaHoverRingRules.OverArt)?.FramesPerSecond ?? 0, over?.Frames.Count ?? 0);
        var frames = (AreaFrameOverlay)_client.AreaFrames();
        if (!ReferenceEquals(_ringOverlay, frames)) { _ringOverlay = frames; _ringAdded.Clear(); }
        AreaHoverRingFrame? Use(AreaHoverRingArt? art, int frame)
        {
            if (art is null || art.Frames.Count == 0) return null;
            var chosen = art.Frames[Math.Min(frame, art.Frames.Count - 1)];
            if (_ringAdded.Add(chosen.Key)) frames.Add(chosen.Key, chosen.Pixels);
            return chosen;
        }
        canvas.AreaRing = new(key, Use(under, underFrame), Use(over, overFrame), _ring.Colour) { OverBodies = pad && _client.PadTargetCovered };
    }
}
