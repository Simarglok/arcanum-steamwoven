using Arcanum.Data.Area;
using Arcanum.Data;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-015 (plan slice S4, viewer part): the AREA viewer's SCR host for a use click on an object whose use script can
/// reach a teleport, and since ARC-SCRIPT-017 for the tile and sector scripts the player enters (<see cref="RunPlaced"/>). The attachee is a T0 object of the shown map (any row of its snapshot, by <see cref="EntityId"/>; an
/// item or holder of another loaded map through its <see cref="AreaInventoryMap"/> rows); its use slot is the row's
/// effective attachment, overridden by the session's map changes <c>use.lf</c>, <c>use.counters</c> and
/// <c>use.script</c>. It answers the S4 guards (<see cref="IScrObjectQueries"/>) from the session: the PC's quest log and the
/// quests' global states, the hero's kit, carried and worn items, the holders' current lists, and from the rows the T0 name and
/// spell flags.
/// The PC's reputations are the session's (ARC-WORLD-044); no other object has one. Everything else the viewer does not model
/// answers "no", as for the dialog and item hosts.
/// </summary>
public sealed class AreaUseScriptHost : IScrHost, IScrWorldService, IScrWorldObjectQueries, IScrReactionQueries, IScrObjectQueries, IScrGroupQueries, IScrWorldQueries, IScrObjectStateQueries, IScrContainerQueries, IScrAreaQueries, IScrStoreQueries, IScrStatQueries, IScrSpellQueries, IScrStoryQueries, IScrVitalQueries, IScrItemQueries, IScrMagickTechQueries, IScrCritterQueries, IScrCritterStateQueries, IScrCritterFieldQueries, IScrStatAdjustQueries, IScrPortalQueries
{
    /// <summary>Map-change keys of an object's use slot.</summary>
    public const string LocalFlagsProperty = "use.lf", CountersProperty = "use.counters", ScriptProperty = "use.script";
    /// <summary>ARC-SKILLS-010: the catching-thief point (11) whose slot an NPC's run keeps as map changes too, under <c>scr11.*</c>.</summary>
    public const int CatchingThiefPoint = 11;
    /// <summary>ARC-SCRIPT-2858: the thief's caught-thief point (33).</summary>
    public const int CaughtThiefPoint = ScrPoint.CaughtThief;
    /// <summary>ARC-WORLD-114: the map-change key of an NPC a script's toggle state (56) switched off (value 1; absent while it is as its
    /// map data has it). The original flips object flag 0x2; an NPC switched off is neither drawn nor in the object lists, and its AI
    /// passes stop at the gate (<see cref="SwitchedOff"/>).</summary>
    public const string OffProperty = "obj.off";
    /// <summary>ARC-SCRIPT-049: the map-change key of the faction a script's set faction (134) gave an NPC (absent while it has its map
    /// data's; HW4). The original writes the NPC's faction field (0x124), which the save keeps; <see cref="Faction"/> reads it back.</summary>
    public const string FactionProperty = "npc.faction";
    /// <summary>ARC-SCRIPT-052: the map-change key of an NPC a script's destroy (68) took out of the world (value 1). The original sets object
    /// flag 0x1 (TD2); a destroyed NPC is neither drawn nor in the object lists, and the view no longer reaches it (<see cref="Destroyed"/>).</summary>
    public const string DestroyedProperty = GameSessionOwner.ObjectDestroyedProperty;
    /// <summary>The object flag "off" (0x2) of the original.</summary>
    public const int OffObjectFlagBit = 0x2;
    private const int PcType = 15, NpcType = 16, IdentifiedItemFlag = 0x1, DestroyedObjectFlag = 0x1, OffObjectFlag = OffObjectFlagBit, FirstItemType = 5, LastItemType = 14, WrittenItemType = 13;
    private const string ScriptPart = "script", LocalFlagsPart = "lf", CountersPart = "counters";

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Point, string Part), string> SlotProperties = new();
    /// <summary>The spell flag the original reads as mind-controlled (field 20, bit 27; ledger SG3).</summary>
    public const uint MindControlledFlag = 0x0800_0000;

    /// <summary>
    /// ARC-SCRIPT-3892, ARC-SCRIPT-3914 (ledger TZ40–TZ49): the one set of every point this host runs: use, examine, unlock, catching thief, item use, tile and sector, first heartbeat and heartbeat, leader sleeping, new sector,
    /// will-KOS, taking damage, the combat points and an NPC's own drop, dying and the other points <see cref="RunDangerPoint"/> and its kin run, caught thief, destroy and BUST. It is <see cref="ScrAdmissionSet.Latest"/>
    /// whole (ARC-SCRIPT-3915: transform object, 40, which a run applies to a placed NPC only, <see cref="TransformRefusal"/>); the original's script executor (0x447220) has no per-point set. A command the host cannot apply leaves its run unapplied with the reason
    /// (<see cref="AreaScriptedUse.Detail"/>); a conversation asked for by a run of examine, unlock, catching thief, item use, a trap script or a bed is left unapplied (no installed script reaches it there).
    /// </summary>
    public static ScrAdmissionSet Admission { get; } = new("latest-area-uses", ScrAdmissionSet.Latest.Conditions,
        ScrAdmissionSet.Latest.Actions, ScrAdmissionSet.Latest.ValueKinds, ScrAdmissionSet.Latest.FocusKinds, ScrAdmissionSet.Latest.CounterIndexWraps);

    /// <summary>ARC-SCRIPT-3915 (ledger TI5, F11): the later actions of a run that transforms its attachee name the made critter (<see cref="FinishTransforming"/>).</summary>
    public bool RebindsTransformedAttachee => true;

    /// <summary>ARC-WORLD-114: whether a script switched the NPC <paramref name="entity"/> of map <paramref name="map"/> off
    /// (<see cref="OffProperty"/>).</summary>
    public static bool SwitchedOff(GameSessionOwner session, int map, string entity) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectChange(new SessionMapId(map), MapChangeKey.ForEntity(entity, OffProperty)) == 1;

    /// <summary>
    /// ARC-SCRIPT-1360: whether an NPC of the shown map is switched off now. Toggle state (56) flips the object flag "off" (0x2) of the original, so an NPC the map data
    /// stores off (the quest NPCs a heartbeat switches on once the story reaches them) is off until a toggle clears the bit: the session's object-flag change over the data's
    /// (<see cref="GameSessionOwner.WriteObjectFlag"/>), or a script's toggle of an NPC the data stores on (<see cref="OffProperty"/>).
    /// </summary>
    public static bool NpcOff(GameSessionOwner session, int map, string entity, long dataFlags) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectFlags(entity).Object(unchecked((int)dataFlags)) is var flags && (flags & OffObjectFlag) != 0 || SwitchedOff(session, map, entity);

    /// <summary>ARC-SCRIPT-052: whether a script destroyed the NPC <paramref name="entity"/> of map <paramref name="map"/>
    /// (<see cref="DestroyedProperty"/>). ARC-SCRIPT-3941: a created critter is destroyed by the session's removal of it (its number is never given again), so one the session no longer holds reads as destroyed.</summary>
    public static bool Destroyed(GameSessionOwner session, int map, string entity) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectChange(new SessionMapId(map), MapChangeKey.ForEntity(entity, DestroyedProperty)) == 1
        || SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter && session.QueryCreatedObject(entity) is null;

    /// <summary>ARC-SCRIPT-049: the faction of the NPC <paramref name="row"/> now: the one a script's set faction gave it
    /// (<see cref="FactionProperty"/>), else <paramref name="loaded"/>, its map data's.</summary>
    public static int Faction(GameSessionOwner session, AreaObjectRecord row, int loaded)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(row);
        return AreaConversationHost.FactionNow(session, new SessionMapId(row.Key.RuntimeMap), EntityId(row), loaded);
    }

    /// <summary>ARC-SCRIPT-1163 (NS3): the standpoint of the NPC <paramref name="entity"/> now: the location a script's set day or night standpoint wrote (<see cref="SessionNpcStandpoint"/>), else null (the map data's stands).</summary>
    public static AreaRouteLocation? Standpoint(GameSessionOwner session, int map, string entity, bool day) =>
        (session ?? throw new ArgumentNullException(nameof(session))).QueryObjectChange(new SessionMapId(map), SessionNpcStandpoint.Key(entity, day)) is { } set ? AreaRouteLocation.FromNumber(set) : null;

    /// <summary>ARC-WORLD-081: the label of a script's random draws on the session's generator.</summary>
    public const string RandomLabel = "scr.random";

    private readonly ScrEffectOutputs _outputs = new();
    private readonly List<AreaScriptFloat> _floats = [];
    // ARC-SCRIPT-2881: the lines the remove-item script (28) of the item a use script destroyed printed during the apply in flight, read by the use after it.
    private readonly List<SessionScriptMessage> _removalMessages = [];
    private readonly List<AreaScriptEyeCandy> _eyeCandies = [];

    /// <summary>ARC-SCRIPT-1592: the script eye candy (action 120) of the runs applied since the last call, in order, for the viewer to play on its objects (<see cref="AreaEyeCandyHost.PlayScript"/>); the talk host's
    /// <see cref="AreaScriptHost.TakeEyeCandies"/> holds those of a dialog's runs.</summary>
    public IReadOnlyList<AreaScriptEyeCandy> TakeEyeCandies()
    {
        var eyeCandies = _eyeCandies.ToArray();
        _eyeCandies.Clear();
        return eyeCandies;
    }

    private AreaScriptNewspaper.TextsCache? _newspaperTextsField;
    private AreaScriptNewspaper.TextsCache _newspaperTexts => _newspaperTextsField ??= new(() => _content);

    /// <summary>ARC-SCRIPT-3565: the schematic window requests (129) of the runs applied since the last call (<see cref="AreaScriptHost.TakeSchematics"/>).</summary>
    public IReadOnlyList<AreaSchematicScriptOpen> TakeSchematics() => _outputs.TakeSchematics();

    /// <summary>ARC-RENDER-1171 (SS4): whether a run applied since the last call asked for the end of the game (132); see <see cref="AreaScriptHost.TakeEndGame"/>.</summary>
    public bool TakeEndGame() => _outputs.TakeEndGame();

    /// <summary>ARC-SCRIPT-1241: the fades (103) of the runs applied since the last call that ask for a movie, in order, for the viewer to play (their clock jumps are done; a fade with no movie and a sound is in <see cref="TakeSounds"/>).</summary>
    public IReadOnlyList<AreaScriptFade> TakeFades() => _outputs.TakeFades();

    /// <summary>ARC-UI-2034 (ledger TB16): how many fade actions (103) the runs applied since the last call, whether or not they ask for a movie; each empties the speech bubble table first (see <see cref="AreaScriptHost.TakeFadeClears"/>).</summary>
    public int TakeFadeClears() => _outputs.TakeFadeClears();

    /// <summary>ARC-DEV-298: the float lines (23) of the runs applied since the last call, in order, each with its text, for the viewer to float over its speaker
    /// (the talk host's <see cref="AreaScriptHost.TakeFloats"/> for a tile script).</summary>
    public IReadOnlyList<AreaScriptFloat> TakeFloats()
    {
        var floats = _floats.ToArray();
        _floats.Clear();
        return floats;
    }

    /// <summary>ARC-SCRIPT-3561: the effect sounds of the runs applied since the last call (play sound, play sound on, a fade without a movie), in order, for the viewer to play; scheme requests went to the session.</summary>
    public IReadOnlyList<ScrSound> TakeSounds() => _outputs.TakeSounds();

    private readonly List<SessionScriptMessage> _itemHandUpLines = [];

    /// <summary>ARC-SCRIPT-3597: the lines the item scripts run by handed-up item actions printed since the last call, in order, for the message window.</summary>
    public IReadOnlyList<SessionScriptMessage> TakeItemHandUpLines()
    {
        var lines = _itemHandUpLines.ToArray();
        _itemHandUpLines.Clear();
        return lines;
    }

    // ARC-SCRIPT-3586: the creations of a handed-up item run, checked again (the shown map may be another one by now) and made by the shared step.
    private bool CreateFromItemRun(ScrEffects effects) => Creatable(effects.Creations) is null && ApplyCreations(effects);

    /// <summary>ARC-SCRIPT-3586: the first create object of an item move's runs this host or the session cannot make, named; null when every one can be.</summary>
    internal string? ItemCreationRefusal(IReadOnlyList<ScrCreateRequest> creations) => Creatable(creations);

    /// <summary>ARC-UI-049: the reading actions of the runs applied since the last call whose viewer is the PC, in order.</summary>
    public IReadOnlyList<ScrReadingRequest> TakeReadings() => _outputs.TakeReadings();

    private readonly GameSessionOwner _session;
    private readonly IReadOnlyCollection<AreaInventoryMap> _maps;
    private readonly ScriptContent? _content;
    private readonly int _shownMap;
    private readonly List<SessionExperienceAward> _awards = [];

    /// <summary>ARC-SCRIPT-019: the experience awards the runs' completed quests gave since the last call, in order; the viewer passes
    /// their follower steps and level-up messages on.</summary>
    public IReadOnlyList<SessionExperienceAward> TakeAwards()
    {
        var awards = _awards.ToArray();
        _awards.Clear();
        return awards;
    }
    private readonly Dictionary<string, AreaObjectRecord> _shown = new(StringComparer.Ordinal);
    // ARC-WORLD-081: the shown map's scenery in snapshot order, for the vicinity; ARC-SCRIPT-047: its NPCs likewise.
    // ARC-SCRIPT-2041: its portals likewise (focus kind 19); ARC-SCRIPT-2322: its containers (focus kinds 17 and 18).
    private readonly List<(string Entity, AreaObjectRecord Row)> _scenery = [], _npcs = [], _portals = [], _containers = [];
    private readonly AreaScriptWorld? _world;
    private readonly List<AreaScriptCreation> _created = [];
    private (string Entity, AreaObjectRecord Row)? _clicked;

    /// <summary>ARC-WORLD-081: the create objects of the runs applied since the last call, in order.</summary>
    public IReadOnlyList<AreaScriptCreation> TakeCreations()
    {
        var created = _created.ToArray();
        _created.Clear();
        return created;
    }

    /// <param name="shownMap">The shown map's runtime number.</param>
    /// <param name="shown">The shown map's object rows (its snapshot's): any of them can be the attachee or a guard's object.</param>
    /// <param name="maps">The loaded maps' inventory rows (items and holders), for objects of other maps.</param>
    /// <param name="content">The game's scripts; null when they could not be loaded. The host borrows it.</param>
    /// <param name="world">ARC-WORLD-081: the viewer's answers for the world actions; without it the vicinity is empty, a create object is
    /// not applied (the run's effects are refused) and random still draws.</param>
    public AreaUseScriptHost(GameSessionOwner session, int shownMap, IEnumerable<AreaObjectRecord> shown, IReadOnlyCollection<AreaInventoryMap> maps,
        ScriptContent? content, AreaScriptWorld? world = null)
    {
        _world = world;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        ArgumentNullException.ThrowIfNull(shown);
        _maps = maps ?? throw new ArgumentNullException(nameof(maps));
        _content = content;
        _shownMap = shownMap;
        // A mobile id repeated by several rows keeps the first; the clicked row answers for its own (Run).
        foreach (var row in shown)
        {
            _shown.TryAdd(EntityId(row), row);
            if (row.Type == SceneryType && row.WorldX is not null && row.WorldY is not null) _scenery.Add((EntityId(row), row));
            if (row.Type == PortalObjectType && row.WorldX is not null && row.WorldY is not null) _portals.Add((EntityId(row), row));
            if (row.Type == ContainerObjectType && row.WorldX is not null && row.WorldY is not null) _containers.Add((EntityId(row), row));
            if (row.Type == NpcType && row.WorldX is not null && row.WorldY is not null && _shown[EntityId(row)] == row) _npcs.Add((EntityId(row), row));
        }
    }

    // ARC-DEV-3728: null outside ProbeExamine; inside it, whether the dispatch asked for a draw.
    private bool? _probeDrew;

    /// <summary>ARC-WORLD-081 (PG5): a draw from the session's generator, labelled <see cref="RandomLabel"/>.</summary>
    public int Random(int low, int high)
    {
        if (_probeDrew is not null) { _probeDrew = true; return low; }
        var roll = _session.Roll(RandomLabel, low, high);
        return roll.Roll?.Value ?? throw new InvalidOperationException($"AREA_USE_SCRIPT_RANDOM_REFUSED {roll.Failure}");
    }

    public ScrObjectRef Pc => new(_session.QueryActor().Map.RuntimeMap, AreaScriptHost.PcCode);

    /// <summary>ARC-SCRIPT-050: the shown map's runtime number (the dialog host borrows this host's answers only for its own map).</summary>
    public int ShownMap => _shownMap;
}
