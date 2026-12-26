// smoke zones: as src/Arcanum.World/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// ARC-SCRIPT-1165 (E5-c): the effect rule of a blessing or curse number (the module's blessing and curse table's effect entry, then the effect table's rule), which a script's add blessing (25) or add curse (27)
    /// needs; the viewer sets it once the tables are read. Without it such an action is refused (<see cref="AreaScriptStory.Apply"/>).
    /// </summary>
    public Func<SessionBlessingKind, int, SessionEffectDefinition?>? BlessingEffects { get; set; }

    /// <summary>ARC-SCRIPT-2787: where an object's shown name comes from for <c>@npcname@</c> in a printed or floated line (<see cref="AreaDialogNames.NpcNameSource"/>); null: the diagnostic placeholder.</summary>
    public Func<AreaObjectRecord, string?>? NpcName { get; set; }

    /// <summary>ARC-SCRIPT-2811 (ledger NM3, NM4): where any object's shown name comes from as an observer sees it (<see cref="AreaDialogNames.ObjectNameSource"/>): the not-yet-met description an NPC triggerer's <c>@pcname@</c> prints, an item attachee's
    /// name; null: those names are not read (a printed line prints the hero's name, an item host's line naming them is refused).</summary>
    public AreaObjectNameSource? ObjectName { get; set; }

    /// <summary>ARC-SCRIPT-2811: the name a printed line's token prints for <paramref name="row"/> (empty when its name has no text); null when this host has no name source.</summary>
    public string? LineName(AreaObjectRecord row, CritterRecognition recognition, bool markedIdentified)
    {
        ArgumentNullException.ThrowIfNull(row);
        return ObjectName is { } source ? source(row, recognition, markedIdentified) ?? string.Empty : null;
    }

    /// <summary>ARC-SCRIPT-2811: <see cref="LineName(AreaObjectRecord, CritterRecognition, bool)"/> of the row this host reads for <paramref name="obj"/>; null for an object it has no row of (and for the hero, whose name is the session's).</summary>
    public string? LineName(ScrObjectRef obj, CritterRecognition recognition, bool markedIdentified) => !IsPc(obj) && Row(obj) is { } row ? LineName(row, recognition, markedIdentified) : null;

    /// <summary>
    /// ARC-SCRIPT-2811 (ledger NM4): the names of a printed line: <c>@pcname@</c> is the first object of the line context, the run's triggerer: the hero's player name, or for an NPC (or any other object this host has a row of, observer none) its name
    /// read by <see cref="ObjectName"/> (an NPC's not-yet-met description); <c>@npcname@</c> is the attachee, its own observer (a recognized NPC). An object with no row or a host with no source keeps the hero's name and the speaker name of <see cref="NpcName"/>.
    /// </summary>
    private DialogSpeakerNames LineNames(ScrObjectRef? triggerer, ScrObjectRef? attachee)
    {
        var pcName = triggerer is { } who ? LineName(who, CritterRecognition.NotRecognized, false) : null;
        // The attachee is its own observer; an item the session marked identified shows its identified name (ObjectName reads the marks, the NpcName source only the stored flags).
        var npcName = attachee is not { } at ? AreaDialogNames.NpcName(NpcName, null)
            : IsPc(at) ? AreaDialogNames.PcName(_session)
            : Row(at) is { } row && ObjectName is not null ? LineName(row, CritterRecognition.Recognized, row.Type is >= 5 and <= 14 && _session.QueryItemIdentified(at.Code))
            : AreaDialogNames.NpcName(NpcName, Row(at));
        return AreaDialogNames.Of(_session, AreaConversationProfile.Diagnostic.Names, pcName, npcName);
    }

    // SQ1–SQ12 (ARC-SCRIPT-1165): the story and time questions, from the session.
    /// <summary>
    /// ARC-SCRIPT-3914 (ledger TZ46): get skill (47). The PC's effective level from the session hero; 0 for an object that is no critter. Not modelled (null, so the dispatch ends with nothing applied) for a session without a hero
    /// and for an NPC, whose effects' changes this host does not read: the installed use and tile scripts that ask (1628, 3039, 3040) leave the script before it unless the triggerer is the PC.
    /// </summary>
    public int? SkillLevel(ScrObjectRef obj, int skill) => skill is < 0 or >= SkillRules.BasicCount + SkillRules.TechCount ? 0
        : IsPc(obj) ? _session.QueryHeroSkills()?[(Skill)skill].Level
        : Row(obj) is { Type: not (NpcType or PcType) } ? 0 : null;

    public ScrGameTime? Time() => AreaScriptStoryQueries.Time(_session);
    public int GlobalQuestState(int quest) => AreaScriptStoryQueries.GlobalQuestState(_session, quest);
    public bool? RumorKnown(ScrObjectRef obj, int rumor) => AreaScriptStoryQueries.RumorKnown(_session, IsPc(obj), rumor);
    public bool RumorQuelled(int rumor) => AreaScriptStoryQueries.RumorQuelled(_session, rumor);
    public bool? HasBlessing(ScrObjectRef obj, int number, bool curse) => AreaScriptStoryQueries.HasBlessing(_session, IsPc(obj), number, curse);

    /// <summary>ARC-SCRIPT-019: the session's story-state number.</summary>
    public int StoryState() => _session.QueryStoryState();

    /// <summary>ARC-DEV-100 (GV1–GV4): the session's global variables and the hero's variables and flags, which the sets of this host admit
    /// (the use, tile, sector and heartbeat runs). A session without a hero reads 0 for the PC's.</summary>
    public int GlobalVariable(int index) => _session.QueryGlobalVariable(index);
    // ARC-DEV-265: the session holds the hero's arrays alone; another PC reads 0 (SessionScriptLimits.IsHero).
    public int PcVariable(ScrObjectRef pc, int index) => SessionScriptLimits.IsHero(pc) ? _session.QueryPcVariable(index) : 0;
    public bool PcFlag(ScrObjectRef pc, int index) => SessionScriptLimits.IsHero(pc) && _session.QueryPcFlag(index);
    // ARC-SCRIPT-047 / ARC-SCRIPT-2464: the dialog gates of a call-ex or call script callee on an NPC's dialog point (E6, TG5), all three read on the NPC's row of the shown map: dead as the session holds it (map data or killed),
    // surrendered as the session's danger record says (0x4AF210, <see cref="IsSurrendered"/>) and mind-controlled by bit 0x8000000 of the spell flags, field 0x14 (<see cref="IsMindControlled(AreaObjectRecord)"/>).
    // The gates are independent, as the dispatcher tests them one after the other. The PC, another map's object and anything that is not an NPC meet none.
    public ScrDialogState DialogState(ScrObjectRef attachee)
    {
        if (!StandsHere(attachee) || Row(attachee) is not { } row) return ScrDialogState.Normal;
        var state = ScrDialogState.Normal;
        // ARC-WORLD-4665: the dispatcher's gate (0x4449B0, point 9) asks the dead test 0x45D8D0, a maximum fallen under the damage included.
        if (_session.QueryNpcDeadByLife(attachee.Code)) state |= ScrDialogState.Dead;
        if (IsSurrendered(attachee) == true) state |= ScrDialogState.Surrendered;
        if (IsMindControlled(row)) state |= ScrDialogState.MindControlled;
        return state;
    }
    /// <summary>ARC-SCRIPT-1842 (0x45DE00): the critter's leader as the session holds it: the PC for a follower or waiting NPC of the hero, the NPC leader of a follower of an NPC (named on the critter's map), else null.</summary>
    public ScrObjectRef? Leader(ScrObjectRef critter) => IsPc(critter) ? null : _session.QueryLeader(critter.Code) switch
    {
        null => null,
        AreaScriptHost.PcCode => Pc,
        var leader => new ScrObjectRef(critter.Map, leader),
    };

    // The hero's side: the PC's follower or waiting NPC (the host's own reads that mean the hero's party, not the script leader query).
    private bool FollowsPc(ScrObjectRef critter) => !IsPc(critter) && _session.QueryCompanion(critter.Code).LedByPc;
    public bool SameObject(ScrObjectRef a, ScrObjectRef b) => AreaScriptHost.SameCritter(a, b);
    public bool IsJilted(ScrObjectRef critter) => !IsPc(critter) && _session.QueryCompanion(critter.Code).Jilted;

    // SG1: the PC's own entry (botched reads as 6); any other object the quest's global state. A number outside the quest
    // log's range (1000..1999) names no quest the session holds and reads 0; no installed script asks one (the real-data check).
    public int QuestState(ScrObjectRef obj, int quest)
    {
        if (!SessionStoryLimits.IsQuest(quest)) return 0;
        if (!IsPc(obj)) return (int)_session.QueryGlobalQuest(quest);
        return _session.QueryQuest(quest) is { } entry ? entry.Botched ? (int)SessionQuestState.Botched : (int)entry.State : 0;
    }

    // SG2: a direct item of the object's current list (the hero: kit and carried items; a holder: its list now).
    public bool HoldsItemNamed(ScrObjectRef obj, int name) => Items(obj).Any(item => item.Name == name);

    // SG3: the object's own name number (field 22) and spell flags (field 20) of any type, from its row's effective fields.
    // The PC has no row: its name number is not modelled and reads 0, its spell flags none.
    // ARC-SCRIPT-2323: an item the shown map has no row for answers by the row it carried here, else by its kind (a made or script-created item has no row: its name is its prototype's, or the one a script gave it).
    public int NameOf(ScrObjectRef obj) => (Row(obj) ?? (IsPc(obj) ? null : CarriedItemRow(obj))) is { } row ? NameOf(_session, row) : IsPc(obj) ? 0 : RowlessItemName(obj);

    private int RowlessItemName(ScrObjectRef obj) => _session.QueryPrototypeItemKind(obj.Code) is { } kind ? _session.QueryItemName(obj.Code, kind.Name) : 0;

    public bool IsMindControlled(ScrObjectRef obj) => Row(obj) is { } row && IsMindControlled(row);

    /// <summary>SG3 (and the dialog's PA condition, ARC-DEV-227): a row's own name number (field 22), 0 when it holds none.</summary>
    public static int NameOf(AreaObjectRecord row) => Number(row, NameSlot) is { } name ? unchecked((int)name) : 0;

    /// <summary>SG3 (and the dialog's PA condition, ARC-DEV-227): whether a row's own spell flags (field 20) carry the mind-controlled bit.</summary>
    public static bool IsMindControlled(AreaObjectRecord row) => Number(row, SpellFlagsSlot) is { } flags && (unchecked((uint)flags) & MindControlledFlag) != 0;

    /// <summary>
    /// ARC-SCRIPT-1772 (CQ5): <see cref="NameOf(AreaObjectRecord)"/> with the name number a script's rename gave an NPC (<see cref="SessionNpcName.Property"/>, kept only while it differs from the map data's), which the name conditions and the dialog's follower-named test
    /// read; ARC-SCRIPT-2375 (IV30): and an item (<see cref="SessionItemName.Property"/>); every other row keeps its own.
    /// </summary>
    public static int NameOf(GameSessionOwner session, AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(row);
        if (row.Type == NpcType && session.QueryMapChange(new SessionMapId(row.Key.RuntimeMap), SessionNpcName.Key(EntityId(row))) is { } renamed) return unchecked((int)renamed);
        // ARC-SCRIPT-2375 (IV30): an item's renamed number is the item's own field, found by its identity wherever the item is now.
        return row.Type is >= FirstItemType and <= LastItemType && session.QueryObjectChange(new SessionMapId(row.Key.RuntimeMap), SessionItemName.Key(EntityId(row))) is { } itemRenamed ? unchecked((int)itemRenamed) : NameOf(row);
    }

    private const int SpellFlagsSlot = 19, NameSlot = 21, SocialClassSlot = 85, CurrentArtSlot = 0;

    private static long? Number(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot) is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= uint.MaxValue ? n : null;

    // SG4: the item in that inventory location (the hero's worn slots; a holder's items by their location).
    public int? WieldedItemName(ScrObjectRef obj, int location) => Items(obj).FirstOrDefault(item => item.Location == location)?.Name;

    /// <summary>SG5: only a PC has reputations; the session PC's (ARC-WORLD-044).</summary>
    public bool HasReputation(ScrObjectRef obj, int reputation) => IsPc(obj) && _session.HeroHasReputation(reputation);
}
