using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-AI-1622: an NPC of the shown map that has no dialog script and that the hero leads (a Dominate Will target: SessionSpellCasterSocial.MindControlled -> ForceJoinParty) is a
// follower of the party like any other (the original's follower array holds any critter, GT/FO notes of ARC-RES-076). The viewer builds companions from the dialog NPCs' templates
// and the AI scene leaves every led NPC out of the host's own rows, so without a body template of its own such an NPC was neither the host's NPC nor a companion: the host counted it as
// gone and it never followed, fought or caught up. Its template is built from its map row (AreaCompanionTemplate.ForLedMapNpcs) as a created critter's is, and the group is rebuilt
// when the set of such NPCs changes (a Dominate cast, a leave, a death, a load).
public partial class TerrainViewerApp
{
    // The set of led map NPCs the last rebuild of the companions looked at (entities in order).
    private (ObjectMark Session, int Map, string Entities)? _ledMapNpcLooked;

    // ARC-DEV-4527: the set and the templates are Arcanum.World's AreaLedMapNpcBodies (the quest kit builds through it too).
    private readonly AreaLedMapNpcBodies _ledMapNpcBodies = new();

    /// <summary>The NPCs of the shown map's rows that the hero leads or has led and that no dialog template of the map covers.</summary>
    private IReadOnlySet<string> LedMapNpcEntities(GameSessionOwner session)
    {
        // ARC-WORLD-2177: a dialog speaker the plan draws nothing for is not a led map NPC (its body is its own, and the destination's home read leaves speakers out too): it stays on the body-less path.
        var covered = _ownCompanionTemplates.Select(t => t.Entity);
        if (_readyArea is { } shown) covered = covered.Concat((PreparedFor(shown)?.Speakers ?? AreaConversationHost.FindSpeakers(shown.Snapshot)).Select(s => AreaConversationState.EntityId(s.Row)));
        return _ledMapNpcBodies.Entities(session, CurrentAreaMap, _inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap), covered);
    }

    private static string LedMapNpcSignature(IReadOnlySet<string> entities) => string.Join(",", entities.Order(StringComparer.Ordinal));

    /// <summary>The body templates of the shown map's led NPCs without a dialog (empty until the module's companion data reads); the set they were built for is recorded as looked at.</summary>
    private IReadOnlyList<AreaCompanionTemplate> LedMapNpcTemplates(GameSessionOwner session)
    {
        var entities = LedMapNpcEntities(session);
        if (_readyArea is not { } area || _companionData?.Data is null) return [];
        _ledMapNpcLooked = (ObjectMark.Of(session), CurrentAreaMap, LedMapNpcSignature(entities));
        return AreaLedMapNpcBodies.Templates(session, area, entities, MapCompanionFacts, line => GD.Print(line));
    }

    /// <summary>Rebuilds the companions when the led map NPCs are not the ones the group was last built for (a Dominate Will cast, one that left, a death). The group's own walk state is recorded first.</summary>
    private void SyncLedMapNpcCompanions(GameSessionOwner session)
    {
        if (_readyMapName is null || _readyArea is null || _areaCompanions is null || _companionData?.Data is null) return;
        var wanted = LedMapNpcSignature(LedMapNpcEntities(session));
        var before = _ledMapNpcLooked is { } looked && ReferenceEquals(looked.Session, ObjectMark.Of(session)) && looked.Map == CurrentAreaMap ? looked.Entities : string.Empty;
        if (before == wanted) return;
        _ledMapNpcLooked = (ObjectMark.Of(session), CurrentAreaMap, wanted);
        RecordAreaCompanions("led map NPCs changed");
        BindAreaCompanions();
    }
}
