using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Lighting;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Tells the canvas how to draw the critters' shadows (ledger R6237-1 to R6237-6, <see cref="AreaObjectShadows"/>): their pictures, read once a game folder, what the data says of each critter, who is concealed, and what the rule mode asks for.
/// </summary>
internal sealed class ViewerObjectShadows(ViewerScene scene, IHoverRingPort map, IBodiesPort bodies)
{
    // The fields of an object row: its flags and its shadow ART (the original's field 5).
    private const int FlagsSlot = 18, ShadowSlot = 4, CritterType = 16;

    private readonly ViewerScene _scene = scene;
    private readonly IHoverRingPort _map = map;
    private readonly IBodiesPort _bodies = bodies;
    private ObjectShadowArt? _art;
    private string? _artModule;
    private AreaHoverIndex? _index;
    private object? _stamp;
    private Dictionary<AreaObjectKey, AreaShadowSubject?> _known = [];

    /// <summary>What a grey past the original's table is drawn as; a picture for the owner compares other values.</summary>
    internal int GreyPastTableForSelfTest { get; set; } = AreaShadowRules.GreyPastTable;

    /// <summary>No shadow is drawn: the view to compare with.</summary>
    internal bool OffForSelfTest { get; set; }

    /// <summary>Per frame: the canvas gets new settings when the map, the rules or who is concealed changed.</summary>
    internal void Sync()
    {
        if (_map.Canvas is not { } canvas) return;
        if (OffForSelfTest || _scene.Mode != TerrainViewerMode.Area || _scene.Session is not { } session || _map.HoverIndex is not { } index || Art() is not { } art) { canvas.AreaShadows = null; _stamp = null; _index = null; _known = []; return; }
        var rules = _scene.ActiveRules.Scene;
        // Another map: its critters are asked anew.
        if (!ReferenceEquals(_index, index)) { _index = index; _known = []; _stamp = null; }
        var stamp = (ObjectMark.Of(session), session.Version.Revision, rules, GreyPastTableForSelfTest);
        if (Equals(stamp, _stamp)) return;
        _stamp = stamp;
        var concealed = Concealed(session);
        if (canvas.AreaShadows is { } shown && _shownKnown == _known && _concealed.SetEquals(concealed)
            && (shown.LightsCast, shown.ConcealedKeeps, shown.GreyPastTable, shown.FixedAmount) == (!rules.LightsCastNoShadows, rules.ConcealedCritterKeepsShadow, GreyPastTableForSelfTest, rules.ShadowTakesFixedAmount)) return;
        (_concealed, _shownKnown) = (concealed, _known);
        var known = _known;
        canvas.AreaShadows = new(art, key => Subject(index, known, key) is { } subject ? subject with { Concealed = concealed.Contains(key) } : null, !rules.LightsCastNoShadows, rules.ConcealedCritterKeepsShadow, GreyPastTableForSelfTest, rules.ShadowTakesFixedAmount);
    }

    private HashSet<AreaObjectKey> _concealed = [];
    private Dictionary<AreaObjectKey, AreaShadowSubject?>? _shownKnown;

    private HashSet<AreaObjectKey> Concealed(GameSessionOwner session)
    {
        var keys = new HashSet<AreaObjectKey>();
        if (session.IsConcealed(SessionCombatant.Hero)) keys.Add(TerrainCanvas.ActorSentinel);
        if (session.ConcealedCritters.Count > 0 && _scene.Area is { } area && _bodies.InventoryHost is { } inventory && inventory.Covers(area.Snapshot.RuntimeMap))
        {
            var known = inventory.Known(session, _scene.CurrentMap);
            foreach (var entity in session.ConcealedCritters) if (known.Critter(entity) is { } row) keys.Add(row.Key);
        }
        return keys;
    }

    private static AreaShadowSubject? Subject(AreaHoverIndex index, Dictionary<AreaObjectKey, AreaShadowSubject?> known, AreaObjectKey key)
    {
        // The hero has no row; every PC prototype has the critters' shadow, and his body is drawn at 100 %.
        if (key == TerrainCanvas.ActorSentinel) return new(ObjectShadowArt.CritterNumber, 100, false, false);
        if (known.TryGetValue(key, out var subject)) return subject;
        // A critter made or come here later is admitted to the index later, so a miss is not kept.
        if (!index.Contains(key)) return null;
        var row = index.Row(key);
        long Field(int slot, long without) => row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? without;
        var art = unchecked((uint)Field(ShadowSlot, -1));
        return known[key] = row.Type != CritterType || art == uint.MaxValue ? null : new((int)(art >> 19 & 511), AreaScenePlan.ScaleOf(row), (Field(FlagsSlot, 0) & AreaBodyStyleRules.Shrunk) != 0, false);
    }

    private ObjectShadowArt? Art()
    {
        if (_map.ModulePath is not { } module) return null;
        if (_artModule == module) return _art;
        (_artModule, _art) = (module, null);
        var detail = "the game folder was not read";
        if (AreaContentRoot.Discover(module) is { Status: AreaContentRootStatus.Ready, Plan: { } plan } && ContentStack.OpenShared(plan) is { Status: ContentStackStatus.Ready, Stack: { } opened })
        {
            using var stack = opened;
            var read = ObjectShadowArt.Load(stack);
            (_art, detail) = (read.Art, read.Failure.ToString());
        }
        GD.Print($"ARC-RENDER-6237 object-shadows art={(_art is null ? "none" : "read")} detail={detail}");
        return _art;
    }
}
