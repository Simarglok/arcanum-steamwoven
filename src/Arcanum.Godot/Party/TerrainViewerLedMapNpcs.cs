using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-AI-1622: an NPC of the shown map that has no dialog script and that the hero leads (a Dominate Will target: SessionSpellCasterSocial.MindControlled -> ForceJoinParty) is a
// follower of the party like any other (the original's follower array holds any critter, GT/FO notes of ARC-RES-076). The viewer builds companions from the dialog NPCs' templates
// and the AI scene leaves every led NPC out of the host's own rows, so without a body template of its own such an NPC was neither the host's NPC nor a companion: the host counted it as
// gone and it never followed, fought or caught up. Its template is built from its map row (AreaCompanionTemplate.ForLedMapNpcs) as a created critter's is, and the group is rebuilt
// when the set of such NPCs or the party standing of one changes (a Dominate cast, a leave, a death, a load). A dialog NPC has its template, but its join or leave outside a dialog needs the rebuild too.
public partial class TerrainViewerApp
{
    // ARC-DEV-4527: the set, the check whether the group has to be built again and the templates are Arcanum.World's AreaLedMapNpcBodies (the quest kit builds through it too).
    private readonly AreaLedMapNpcBodies _ledMapNpcBodies = new();

    /// <summary>The NPCs of the shown map's rows that the hero leads or has led and that no dialog template of the map covers.</summary>
    private IReadOnlySet<string> LedMapNpcEntities(GameSessionOwner session)
    {
        // ARC-WORLD-2177: a dialog speaker the plan draws nothing for is not a led map NPC (its body is its own, and the destination's home read leaves speakers out too): it stays on the body-less path.
        var covered = _ownCompanionTemplates.Select(t => t.Entity);
        if (_readyArea is { } shown) covered = covered.Concat((PreparedFor(shown)?.Speakers ?? AreaConversationHost.FindSpeakers(shown.Snapshot)).Select(s => AreaConversationState.EntityId(s.Row)));
        return _ledMapNpcBodies.Entities(session, CurrentAreaMap, CurrentMapRows(), covered);
    }

    private AreaInventoryMap? CurrentMapRows() => _inventoryHost?.Map(CurrentAreaMap);

    /// <summary>The body templates of the shown map's led NPCs without a dialog (empty until the module's companion data reads); the set they were built for is recorded as looked at.</summary>
    private IReadOnlyList<AreaCompanionTemplate> LedMapNpcTemplates(GameSessionOwner session)
    {
        var entities = LedMapNpcEntities(session);
        if (_readyArea is not { } area || _companionData?.Data is null) return [];
        _ledMapNpcBodies.Built(session, CurrentAreaMap, entities, _ownCompanionTemplates);
        return AreaLedMapNpcBodies.Templates(session, area, entities, MapCompanionFacts, line => GD.Print(line));
    }

    private Func<GameSessionOwner, IReadOnlySet<string>>? _ledMapNpcEntities;

    /// <summary>Rebuilds the companions when an NPC of the shown map, with a dialog or without, joined or left the party outside a dialog (a Dominate Will cast or its end, a script). The group's own walk state is recorded first.</summary>
    private void SyncLedMapNpcCompanions(GameSessionOwner session)
    {
        if (_readyMapName is null || _readyArea is null || _areaCompanions is null || _companionData?.Data is null) return;
        if (!_ledMapNpcBodies.Changed(session, CurrentAreaMap, CurrentMapRows(), _ownCompanionTemplates, ConversationOpen, _ledMapNpcEntities ??= LedMapNpcEntities)) return;
        RecordAreaCompanions("the map NPCs in the party changed");
        BindAreaCompanions();
    }
}
