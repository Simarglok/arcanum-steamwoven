using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>
/// The SCR dispatcher's host for the AREA viewer's dialog NPCs (ARC-SCRIPT-009): it reads a speaker's dialog slot
/// (the area's effective attachment, overridden by the session's map changes), the game's script content (ARC-SCRIPT-011:
/// the universal content stack, as for every map), the session's global flags and the follower standing, and it applies a run's effects to the session. Only the dialog
/// point of the map's speakers is modelled; everything the viewer does not model answers "no" (no generator, no trap,
/// alive and free, not jilted).
/// </summary>
public sealed class AreaScriptHost : ScrDelegatingQueries, IScrHost
{
    /// <summary>The PC as the scripts see it; the viewer has one.</summary>
    public const string PcCode = SessionEventKinds.PlayerEntity;
    /// <summary>Map-change keys of a speaker's dialog slot, besides <see cref="AreaConversationState.LocalFlagsProperty"/>.</summary>
    public const string CountersProperty = "dialog.counters", ScriptProperty = "dialog.script";

    /// <summary>
    /// The set the viewer runs: <see cref="ScrAdmissionSet.S3"/> (with the session's story-state number since ARC-SCRIPT-019), plus the three
    /// sound actions of <see cref="ScrAdmissionSet.S7"/> (ARC-SCRIPT-040), plus call script in and remove script call of
    /// <see cref="ScrAdmissionSet.S5"/> since the viewer pumps the session's event queue (ARC-WORLD-039), plus set auto-level
    /// scheme of <see cref="ScrAdmissionSet.S8"/> (ARC-SCRIPT-016), plus start schematic UI of <see cref="ScrAdmissionSet.S9"/>
    /// (ARC-TECHNOLOGY-005), plus the reading actions of <see cref="ScrAdmissionSet.S10"/> (ARC-UI-049). The actions of
    /// <see cref="ScrAdmissionSet.S12"/> (ARC-SCRIPT-018) are left out: a call from a dialog-point run would need the runner's dialog
    /// gates (E6) for its callee, assign object could change the dialog's NPC, which the conversation host takes from the click,
    /// and get object type needs object queries this host does not answer. Plus the quest, area, rumor and reputation actions of
    /// <see cref="ScrAdmissionSet.S13"/> (ARC-SCRIPT-019). ARC-SCRIPT-1241: plus fade (103) of <see cref="ScrAdmissionSet.S35"/>, which jumps the game clock and hands its movie to the viewer
    /// (<see cref="TakeFades"/>; Kerghan's dialog script 1105 plays movies 2, 3 and 6). ARC-RENDER-1171: plus end game and play slides (132), which asks the viewer for the end-game
    /// slide show (<see cref="TakeEndGame"/>; script 1105 ends the game after its movies).
    /// ARC-SCRIPT-1764: plus queue newspaper (85) and float newspaper headline (86) of <see cref="ScrAdmissionSet.S59"/> (<see cref="AreaScriptNewspaper"/>; the headline floats through <see cref="TakeFloats"/>).
    /// ARC-SCRIPT-1828 (WE12): plus stop script eye candy (124) of <see cref="ScrAdmissionSet.S55"/>, beside the play (120) the story actions hold: its request goes through <see cref="TakeEyeCandies"/> in action order (no installed dialog script uses it; the 22 that do are the ground rune tile scripts and the main map's heartbeat 2231).
    /// </summary>
    public static ScrAdmissionSet Admission { get; } = new("S3-area-sound-calls-scheme-schematic-reading-story", ScrAdmissionSet.S3.Conditions.Concat(ScrAdmissionSet.StoryConditions),
        ScrAdmissionSet.S3.Actions
            .Concat([ScrCatalogue.Action.SetPcQuestState, ScrCatalogue.Action.MarkMapLocation, ScrCatalogue.Action.SetRumor,
                ScrCatalogue.Action.AddReputation, ScrCatalogue.Action.RemoveReputation, ScrCatalogue.Action.PlaySound, ScrCatalogue.Action.PlaySoundOn, ScrCatalogue.Action.PlaySoundScheme,
                ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.CallScriptAt, ScrCatalogue.Action.RemoveScriptCall, ScrCatalogue.Action.SetAutoLevelScheme,
                ScrCatalogue.Action.StartSchematicUi, ScrCatalogue.Action.UseAmmoUnits, ScrCatalogue.Action.ShowBook, ScrCatalogue.Action.ShowPicture, ScrCatalogue.Action.ShowPlaque, .. ScrAdmissionSet.StoryActions, ScrCatalogue.Action.Fade, ScrCatalogue.Action.EndGame, ScrCatalogue.Action.QueueNewspaper, ScrCatalogue.Action.FloatNewspaperHeadline, ScrCatalogue.Action.StopScriptEyeCandy, ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport]),
        ScrAdmissionSet.S3.ValueKinds.Concat(ScrAdmissionSet.StoreValueKinds), ScrAdmissionSet.S3.FocusKinds);

    /// <summary>ARC-SKILLS-009: <see cref="Admission"/> plus get skill (47) of <see cref="ScrAdmissionSet.S11"/>, the set a run uses while
    /// the session has a hero (the PC's levels are the hero's; without one a script that reads a skill is refused, not run on a made-up
    /// level). Use item with skill (79) stays out: no live script of the installed data uses it (census ARC-RES-045: 2 lines, none live).</summary>
    public static ScrAdmissionSet SkillAdmission { get; } = new("S3-area-sound-calls-scheme-schematic-reading-skill", Admission.Conditions,
        Admission.Actions.Append(ScrCatalogue.Action.GetSkill), Admission.ValueKinds, Admission.FocusKinds);

    /// <summary>
    /// ARC-SCRIPT-3526 (epic #3523, slice 3): the set a talk runs while <see cref="QueryHost"/> gives a use host of this host's map: the interpreter's whole set
    /// (<see cref="ScrAdmissionSet.Latest"/>), without get skill (47) while the session has no hero (the PC's levels are the hero's). The host answers every
    /// query (<see cref="ScrDelegatingQueries"/>) and <see cref="Apply"/> applies every effect the installed dialog and deferred-call scripts reach; one it cannot apply leaves
    /// the run unapplied whole.
    /// </summary>
    public static ScrAdmissionSet TalkAdmission { get; } = new("S3-area-talk-latest-without-skill", ScrAdmissionSet.Latest.Conditions,
        ScrAdmissionSet.Latest.Actions.Where(a => a != ScrCatalogue.Action.GetSkill), ScrAdmissionSet.Latest.ValueKinds, ScrAdmissionSet.Latest.FocusKinds, ScrAdmissionSet.Latest.CounterIndexWraps);

    /// <summary>ARC-SCRIPT-3526: <see cref="TalkAdmission"/> with get skill: <see cref="ScrAdmissionSet.Latest"/> itself.</summary>
    public static ScrAdmissionSet SkillTalkAdmission => ScrAdmissionSet.Latest;

    /// <summary>The set a run of this host uses: <see cref="SkillAdmission"/> with a session hero, else <see cref="Admission"/>; ARC-SCRIPT-050:
    /// with the query commands of <see cref="TalkAdmission"/> while <see cref="QueryHost"/> gives a use host of this host's map.</summary>
    public ScrAdmissionSet RunAdmission => (_session.QueryHero() is null, Queries is null) switch
    {
        (true, true) => Admission,
        (false, true) => SkillAdmission,
        (true, false) => TalkAdmission,
        (false, false) => SkillTalkAdmission,
    };

    /// <summary>ARC-MAGIC-041 (TI8): the set a deferred call of the event queue runs under: <see cref="RunAdmission"/> plus wields an item named (21, which <see cref="WieldedItemName"/> answers for the hero without a use host), which the powered shield's script uses beside use ammunition units (135; every set of this host holds it since ARC-SCRIPT-3565). ARC-SCRIPT-1482 (ledger WE2, WE4): plus the magick-tech adjustment (91, the ratio of a worn item for the hero, <see cref="PowerRatio"/>) and
    /// play script eye candy (120, presentation only), and ARC-SCRIPT-1586 get hit points and get fatigue points (107, 108, <see cref="FatiguePoints"/>), which the deferred poison scripts of the wield-on items use; their damage (60, 138) and heal (75) come from <see cref="RunAdmission"/> (ARC-SCRIPT-1563: the talk set holds them while the shown
    /// map's use host answers, and <see cref="Apply"/> hands them to it).</summary>
    public ScrAdmissionSet CallAdmission => CallSet(RunAdmission);

    /// <summary>ARC-SCRIPT-3524: the deferred-call set built over a talk set (<see cref="CallAdmission"/> over <see cref="RunAdmission"/>), also for the static census.</summary>
    public static ScrAdmissionSet CallSet(ScrAdmissionSet talk) => AmmoSets.GetOrAdd(talk, set => new(set.Id + "-ammo",
        set.Conditions.Append(ScrCatalogue.Condition.IsWieldingItem),
        set.Actions.Append(ScrCatalogue.Action.MagickTechAdjustment).Append(ScrCatalogue.Action.PlayScriptEyeCandy)
            .Append(ScrCatalogue.Action.GetHitPoints).Append(ScrCatalogue.Action.GetFatiguePoints),
        set.ValueKinds, set.FocusKinds, set.CounterIndexWraps));

    /// <summary>ARC-SCRIPT-1586 (ledger VT1, VT2, PZ11): get hit points, the current and the maximum of the PC as the session's life gives them, or of what the shown map's use host answers while it answers (an NPC of that map); null for any other object (the line fails).</summary>
    public override (int Current, int Maximum)? HitPoints(ScrObjectRef obj) => Queries is not null ? Answering.HitPoints(obj)
        : IsPc(obj) && _session.QueryHeroLife() is { } life ? (life.Status.HitPoints, life.Status.MaxHitPoints) : null;

    /// <summary>ARC-SCRIPT-1586 (VT2): get fatigue points, as <see cref="HitPoints"/>; the deferred wield-on poison scripts 2677, 2679, 2681 and 2682 read the wearer's fatigue after their first damage.</summary>
    public override (int Current, int Maximum)? FatiguePoints(ScrObjectRef obj) => Queries is not null ? Answering.FatiguePoints(obj)
        : IsPc(obj) && _session.QueryHeroLife() is { } life ? (life.Status.Fatigue, life.Status.MaxFatigue) : null;

    /// <summary>ARC-SCRIPT-1482 (WE2): a worn item's power ratio for the PC (<see cref="GameSessionOwner.QueryWornPowerRatio"/>), the item found by its entity alone (a deferred call's item role keeps the map it was scheduled on after the hero travelled, as every role but the PC's and its followers' does); for any other owner the shown map's use host answers (<see cref="AreaUseScriptHost.PowerRatio"/>: ARC-SCRIPT-1662, 100 for a container or scenery owner) while it answers; null otherwise (the run stops, as for an object the host does not know).</summary>
    public override int? PowerRatio(ScrObjectRef item, ScrObjectRef owner) => owner == Pc ? _session.QueryWornPowerRatio(item.Code) : Queries?.PowerRatio(item, owner);

    /// <summary>The identified and rewielding questions (conditions 47, 50) are the shown map's use host's; without one no set of this host holds them.</summary>
    public override bool? IsIdentified(ScrObjectRef obj) => Queries?.IsIdentified(obj);
    public override bool ItemsBeingRewielded() => Queries?.ItemsBeingRewielded() ?? false;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<ScrAdmissionSet, ScrAdmissionSet> AmmoSets = new();

    /// <summary>
    /// ARC-SCRIPT-050: the shown map's use host (<see cref="AreaUseScriptHost"/>), which answers this host's object, world and area
    /// questions as it answers a use or heartbeat run's: the objects' items, names and reputations, the session's random draws labelled
    /// <see cref="AreaUseScriptHost.RandomLabel"/>, the critters around an object at their live cells, and the shown map's area. It is used
    /// only while its shown map and the PC's map are this host's map; it reads a companion carried here by its home map's record (ARC-SCRIPT-3530, <see cref="AreaScriptWorld.Companions"/>). Null: none.
    /// </summary>
    public Func<AreaUseScriptHost?>? QueryHost { get; set; }

    // The use host's PC is the session actor's: its map must be this host's too, or float line would never find this host's PC.
    private AreaUseScriptHost? Queries => QueryHost?.Invoke() is { } host && host.ShownMap == _map.RuntimeMap && host.Pc == Pc ? host : null;

    // ARC-SCRIPT-3562: the world-object questions answer "unknown" or "no" without a use host of this map (a deferred call's set without one never holds them).
    public override bool? IsOpen(ScrObjectRef obj) => ((IScrWorldObjectQueries?)Queries)?.IsOpen(obj);
    public override bool? CanOpen(ScrObjectRef obj) => ((IScrWorldObjectQueries?)Queries)?.CanOpen(obj);
    public override bool SectorBlocked(int x, int y) => ((IScrWorldObjectQueries?)Queries)?.SectorBlocked(x, y) ?? false;
    public override bool GeneratorBlocked(int slot) => ((IScrWorldObjectQueries?)Queries)?.GeneratorBlocked(slot) ?? false;

    /// <summary>ARC-DEV-191 (GA2): the area of the PC's map as the shown map's use host answers it (what get area stores for the PC), null without such a host of this map
    /// or when it cannot answer (outside map mode, the start map's sector unread); the dialog's <c>ia</c> condition.</summary>
    public int? PcMapArea() => Queries is { } host ? host.AreaOf(host.Pc) : null;

    /// <summary>Whether the PC leads a bad associate (0x45F460) as the shown map's use host answers it, for the greeting; null without such a host of this map or when it cannot answer.</summary>
    public bool? PcHasBadAssociates() => Queries is { } host ? host.HasBadAssociates(host.Pc) : null;

    /// <summary>ARC-SCRIPT-3526: every other question of the interpreter is the shown map's use host's, the world service.</summary>
    protected override IScrWorldService World => Answering;

    private AreaUseScriptHost Answering => Queries ?? throw new InvalidOperationException("AREA_SCRIPT_QUERIES_UNAVAILABLE: the run's set holds a query command and no use host of this map answers it.");

    public override int? WieldedItemName(ScrObjectRef obj, int location) => Queries is not null ? Answering.WieldedItemName(obj, location) : IsPc(obj) ? HeroWielded(location) : null;

    // ARC-MAGIC-041 (TI8): the wear question of a deferred call when no use host of this map answers (the powered shield's timer must not die
    // because the shown map changed): the hero's own kit and carried items, as the use host reads them (AreaUseScriptHost.WieldedItemName, SG4).
    private int? HeroWielded(int location)
    {
        var worn = _session.QueryEquipment().Worn.FirstOrDefault(item => (int)item.Slot == location);
        if (worn is null) return null;
        return _session.QueryHeroKit().Where(item => item.Entity == worn.Entity).Select(item => (int?)_session.QueryItemName(item.Entity, item.Kind.Name))
            .Concat(_session.QueryPcInventory().Where(item => item.Entity == worn.Entity).Select(item => (int?)_session.QueryItemName(item.Entity, item.Kind.Name)))
            .Concat(_session.QueryMadeItems().Where(item => item.Entity == worn.Entity).Select(item => (int?)_session.QueryItemName(item.Entity, item.Kind.Name))).FirstOrDefault();
    }
    /// <summary>ARC-DEV-178 (B19, GR1): the standard effective reaction (0x4C0CC0) of one of this host's speakers toward the PC, read as the dialog's
    /// reaction conditions read it (the session's reaction with the speaker's and the PC's facts, the enemy list included); ARC-SCRIPT-2505: any other NPC of the shown map toward the PC is the use host's answer
    /// (<see cref="AreaUseScriptHost.ReactionOf"/>); null (the line fails) for any other pair.</summary>
    public override int? ReactionOf(ScrObjectRef npc, ScrObjectRef pc) => IsPc(pc) && Speaker(npc) is { } speaker ? _state.Reaction(speaker.Index) : Queries?.ReactionOf(npc, pc);

    private readonly ScrEffectOutputs _outputs = new();
    private readonly List<AreaScriptFloat> _floats = [];
    private readonly List<AreaScriptEyeCandy> _eyeCandies = [];

    /// <summary>ARC-SCRIPT-1592: the script eye candy (action 120) of the runs applied since the last call, in order, for the viewer to play on its objects (<see cref="AreaEyeCandyHost.PlayScript"/>).</summary>
    public IReadOnlyList<AreaScriptEyeCandy> TakeEyeCandies()
    {
        var eyeCandies = _eyeCandies.ToArray();
        _eyeCandies.Clear();
        return eyeCandies;
    }
    private AreaScriptNewspaper.TextsCache? _newspaperTextsField;
    private AreaScriptNewspaper.TextsCache _newspaperTexts => _newspaperTextsField ??= new(() => _content);

    /// <summary>ARC-DEV-324: queues a line for the viewer to float over <paramref name="speaker"/> as a script's float line does (the generic greeting, which is a
    /// floating line and no window).</summary>
    internal void Float(ScrObjectRef speaker, string text, ScrObjectRef? listener = null) => _floats.Add(new(speaker, text, listener));

    /// <summary>ARC-SCRIPT-050: the float lines of the runs applied since the last call, in order, each with its text, for the viewer to
    /// float over its speaker.</summary>
    public IReadOnlyList<AreaScriptFloat> TakeFloats()
    {
        var floats = _floats.ToArray();
        _floats.Clear();
        return floats;
    }

    /// <summary>ARC-SCRIPT-040: the effect sounds of the runs applied since the last call, in order, for the viewer to play
    /// (scheme requests go to the session in <see cref="Apply"/>).</summary>
    public IReadOnlyList<ScrSound> TakeSounds() => _outputs.TakeSounds();

    /// <summary>ARC-TECHNOLOGY-005: the schematic window requests of the runs applied since the last call, in order, each already
    /// resolved (<see cref="ResolveSchematic"/>), for the viewer to open the hero's window or report the refusal.</summary>
    public IReadOnlyList<AreaSchematicScriptOpen> TakeSchematics() => _outputs.TakeSchematics();

    /// <summary>ARC-UI-049: the reading actions of the runs applied since the last call whose viewer is the PC, in order (the original
    /// opens the window for the local player only), for the viewer to show.</summary>
    public IReadOnlyList<ScrReadingRequest> TakeReadings() => _outputs.TakeReadings();

    /// <summary>ARC-SCRIPT-1241: the fades (103) of the runs applied since the last call that ask for a movie, in order, for the viewer to play (their clock jumps are done; a fade with no
    /// movie and a sound is in <see cref="TakeSounds"/>).</summary>
    public IReadOnlyList<AreaScriptFade> TakeFades() => _outputs.TakeFades();

    /// <summary>ARC-UI-2034 (ledger TB16): how many fade actions (103) the runs applied since the last call, whether or not they ask for a movie or a sound. Each one empties the speech
    /// bubble table first (the original's case for it clears the table before it reads an operand, in single player, ledger TB16), so the viewer clears its bubbles for each.</summary>
    public int TakeFadeClears() => _outputs.TakeFadeClears();

    /// <summary>ARC-RENDER-1171 (SS4): whether a run applied since the last call asked for the end of the game (132); the viewer starts the end-game show once the movies of the same run have played.</summary>
    public bool TakeEndGame() => _outputs.TakeEndGame();

    /// <summary>ARC-SCRIPT-040: the speaker the scripts name, or null for the PC and anything else (the viewer knows where it
    /// stands now).</summary>
    public AreaSpeaker? SpeakerOf(ScrObjectRef critter) => Speaker(critter);

    private readonly GameSessionOwner _session;
    private readonly SessionMapId _map;
    private readonly IReadOnlyList<AreaSpeaker> _speakers;
    private readonly AreaConversationState _state;
    private readonly ScriptContent? _content;
    private readonly Func<string, SessionNpcAdvancement?>? _npcAdvancement;
    private readonly Func<string, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?>? _npcSheet;
    private readonly AreaConversationProfile _profile;

    /// <param name="npcSheet">ARC-SKILLS-009: an NPC's sheet and effects as its map data holds them, by entity id, for get skill; null for
    /// an object that is not such an NPC (its level is 0).</param>
    /// <param name="content">The game's scripts; null when they could not be loaded, and then every script is missing.
    /// The host borrows it.</param>
    /// <param name="npcAdvancement">ARC-SCRIPT-016: an NPC's advancement as its map data holds it (sheet and scheme), by entity id, or
    /// null for an object that is not such an NPC; a scheme request for one is ignored, as the original ignores an object that is
    /// neither a PC nor an NPC. Without it only the PC's scheme changes.</param>
    /// <param name="profile">ARC-SCRIPT-050: the talks' given profile (null: the diagnostic one): its names and, without a session hero, its PC facts, which a float line's text uses.</param>
    public AreaScriptHost(GameSessionOwner session, SessionMapId map, IReadOnlyList<AreaSpeaker> speakers, AreaConversationState state, ScriptContent? content,
        Func<string, SessionNpcAdvancement?>? npcAdvancement = null, Func<string, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?>? npcSheet = null,
        AreaConversationProfile? profile = null)
    {
        _session = session; _map = map; _speakers = speakers; _state = state; _content = content; _npcAdvancement = npcAdvancement; _npcSheet = npcSheet;
        _profile = profile ?? AreaConversationProfile.Diagnostic;
        Pc = new ScrObjectRef(map.RuntimeMap, PcCode);
    }

    public ScrObjectRef Pc { get; }

    /// <summary>ARC-UI-2079: the object an entity code names on this host's map (the PC's code names the PC); the listener of a bark.</summary>
    public ScrObjectRef Entity(string code) => code == PcCode ? Pc : new(_map.RuntimeMap, code);

    public ScrObjectRef Object(AreaSpeaker speaker) => new(_map.RuntimeMap, AreaConversationState.EntityId(speaker.Row));

    /// <summary>The slot the area loaded for a speaker: flags, counters and script of its effective dialog element, or
    /// null when the row has none (a well-formed element has three words).</summary>
    public static ScrSlot? LoadedSlot(AreaSpeaker speaker)
    {
        var element = speaker.Row.EffectiveFields.SingleOrDefault(field => field.Slot == 31)?.Elements.SingleOrDefault(e => e.Key == ScrPoint.Dialog);
        if (element is not { Words.Count: 3 } || element.Words[2] is < 0 or > ScrCatalogue.MaxScriptNumber || element.Words[0] is < 0 or > uint.MaxValue || element.Words[1] is < 0 or > uint.MaxValue)
            return null;
        return new((int)element.Words[2], (uint)element.Words[0], (uint)element.Words[1]);
    }

    // ARC-SCRIPT-4269 (FM1): a companion body carried here and named by its home map (a deferred call's role) is an object of this host's map: the use host's one resolver
    // (AreaUseScriptHost.Here) gives it this map's number; without a use host of this map, and for any other object, the reference stays as it is.
    private ScrObjectRef Here(ScrObjectRef obj) => obj.Map != _map.RuntimeMap && Queries is { } host ? host.Here(obj) : obj;

    private AreaSpeaker? Speaker(ScrObjectRef critter) =>
        Here(critter).Map == _map.RuntimeMap ? _speakers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == critter.Code) : null;

    /// <summary>ARC-WORLD-039: a deferred call's role as this host's object. The session moves a call's player and follower
    /// roles with the PC to another map, so the PC and this host's speakers are taken on this host's map by their ids; any
    /// other object keeps its map.</summary>
    public ScrObjectRef? Local(SessionScriptRole? role) => role is not { } r ? null
        : r.Entity == PcCode || _speakers.Any(s => AreaConversationState.EntityId(s.Row) == r.Entity) ? new ScrObjectRef(_map.RuntimeMap, r.Entity)
        : new ScrObjectRef(r.Map.RuntimeMap, r.Entity);

    public ScrSlot? Slot(ScrObjectRef attachee, int point)
    {
        // ARC-WORLD-2382: the use slot is the shown map's use host's to answer (a deferred call's dialog action compares the run's flags with it); null without such a host.
        if (point == ScrPoint.Use) return Queries?.Slot(attachee, point);
        // ARC-SCRIPT-2198: an object this host holds no speaker for (a call-ex or change script on another object of the shown map, at any point) is the use host's to answer.
        if (point != ScrPoint.Dialog || Speaker(attachee) is null) return Queries?.Slot(attachee, point);
        // An NPC loaded without a dialog slot: a slot a change script placed is the use host's to answer, listed as a speaker or not.
        if (LoadedSlot(Speaker(attachee)!) is not { } loaded) return Queries?.Slot(attachee, point);
        // ARC-DEV-081: a carried companion's slot is its home map's key (AreaConversationState.MapOf).
        var stateMap = _state.MapOfEntity(attachee.Code);
        long? Read(string property) => _session.QueryObjectChange(stateMap, MapChangeKey.ForEntity(attachee.Code, property));
        return new(Read(ScriptProperty) is { } script ? checked((int)script) : loaded.Script,
            Read(AreaConversationState.LocalFlagsProperty) is { } flags ? checked((uint)flags) : loaded.LocalFlags,
            Read(CountersProperty) is { } counters ? checked((uint)counters) : loaded.Counters);
    }

    /// <summary>The script the original names for the number (<see cref="ScriptNameIndex"/>), read from the stack's
    /// winning copy. A copy that cannot be framed, or that changed since this content first read it, is unreadable.</summary>
    public ScrScriptLookup Script(int number) => Lookup(_content, number);

    /// <summary>The lookup of <see cref="Script"/> over any content (shared with the item script host, ARC-SCRIPT-013).</summary>
    public static ScrScriptLookup Lookup(ScriptContent? content, int number)
    {
        if (content is null || number <= 0 || number > ScrCatalogue.MaxScriptNumber) return ScrScriptLookup.Missing;
        var read = content.Script(number);
        return read.Status switch
        {
            ScriptContentStatus.Read => ScrScriptLookup.Of(read.Program!),
            ScriptContentStatus.NoName or ScriptContentStatus.NotFound => ScrScriptLookup.Missing,
            _ => ScrScriptLookup.Unreadable,
        };
    }

    /// <summary>
    /// The DLG a dialog action names: the script's name with the <c>dlg</c> folder and extension (as the original
    /// derives it), read as the original reads it (ARC-SCRIPT-012) with the data fixes of <paramref name="rules"/>
    /// (ARC-DATA-022; the caller passes the session's current rules), whose <paramref name="node"/> is an NPC record. <see cref="AreaConversationStartStatus.Started"/>
    /// with the document, or the typed reason.
    /// </summary>
    public static (AreaConversationStartStatus Status, DlgDocument? Document, string Detail) LoadDialog(ScriptContent content, int script, int node,
        Arcanum.Data.Fixes.DataFixProfile rules)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(rules);
        var read = content.Dialog(script, rules);
        switch (read.Status)
        {
            case ScriptContentStatus.Read: break;
            case ScriptContentStatus.Changed: return (AreaConversationStartStatus.SourceChanged, null, read.Detail);
            case ScriptContentStatus.Invalid or ScriptContentStatus.Unreadable: return (AreaConversationStartStatus.DialogUnreadable, null, read.Detail);
            // Missing, and (ARC-SCRIPT-012) Empty: the game does not open a DLG without records either.
            default: return (AreaConversationStartStatus.DialogResourceMismatch, null, $"dialog {script}: {read.Detail}");
        }
        if (!read.Document!.TryGetRecord(node, out var record) || record!.Role != DlgRecordRole.Npc)
            return (AreaConversationStartStatus.DialogResourceMismatch, null, $"dialog {script} has no NPC node {node}");
        return (AreaConversationStartStatus.Started, read.Document, string.Empty);
    }

    public bool GlobalFlag(int index)
    {
        var flags = _session.Flags;
        var read = flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(index)));
        return read.Status == GlobalFlagReadStatus.Known && read.Value is { } value ? value : throw new InvalidOperationException("AREA_SCRIPT_FLAG_UNREADABLE");
    }

    /// <summary>ARC-SCRIPT-019: the session's story-state number.</summary>
    public int StoryState() => _session.QueryStoryState();

    /// <summary>ARC-DEV-100 (GV1–GV4): the session's global variables and the hero's variables and flags, which <see cref="Admission"/> admits.
    /// A session without a hero reads 0 for the PC's.</summary>
    public override int GlobalVariable(int index) => _session.QueryGlobalVariable(index);
    // ARC-DEV-265: the session holds the hero's arrays alone; another PC reads 0 (SessionScriptLimits.IsHero).
    public override int PcVariable(ScrObjectRef pc, int index) => SessionScriptLimits.IsHero(pc) ? _session.QueryPcVariable(index) : 0;
    public override bool PcFlag(ScrObjectRef pc, int index) => SessionScriptLimits.IsHero(pc) && _session.QueryPcFlag(index);
    public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
    // ARC-DEV-304 (SU15, E6), ARC-SCRIPT-2464: the dialog gates of an NPC of this map: dead as the session holds it (map data or killed), so point 9 of a dead NPC whose dialog file lacks the death-speech flag 0x8 runs default;
    // surrendered (0x4AF210, flag 0x10) and mind-controlled (spell flag 0x8000000, which runs 2188) as the shown map's use host answers them, for the speaker as for any other NPC of the map (a callee's attachee on another
    // NPC, ARC-SCRIPT-2198, is not a speaker at all). Without a use host of this map the speaker's gates are dead alone. ARC-WORLD-4665: dead is the dead test 0x45D8D0 (0x4449B0), a maximum fallen under the damage included.
    public ScrDialogState DialogState(ScrObjectRef attachee) => IsPc(attachee) ? ScrDialogState.Normal
        : (Queries?.DialogState(attachee) ?? ScrDialogState.Normal)
            | (Speaker(attachee) is not null && _session.QueryNpcDeadByLife(attachee.Code) ? ScrDialogState.Dead : ScrDialogState.Normal);
    public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
    public bool IsTrapObject(ScrObjectRef attachee) => Queries?.IsTrapObject(attachee) == true;
    public ScrObjectRef? Player() => Pc;
    // ARC-SCRIPT-1842 (0x45DE00): a speaker of this map follows the PC as the conversation state holds it, else the NPC leader the session holds for it (named on this host's map, where the speaker stands).
    public ScrObjectRef? Leader(ScrObjectRef critter) => Speaker(critter) is not { } speaker ? null : _state.Follows(speaker.Index) ? Pc
        : _session.QueryLeader(critter.Code) is { } leader && leader != PcCode ? new ScrObjectRef(_map.RuntimeMap, leader) : null;
    /// <summary>ARC-SCRIPT-1899: one critter named by two maps is one object (the original keeps it wherever it stands, FM1): the PC and a mobile (its id is the object's own, <see cref="AreaConversationState.EntityId"/>) are told by their id, any other object by the reference.</summary>
    public static bool SameCritter(ScrObjectRef a, ScrObjectRef b) => a == b || a.Code == b.Code && (a.Code == PcCode || a.Code.StartsWith("oid:", StringComparison.Ordinal));
    public bool SameObject(ScrObjectRef a, ScrObjectRef b) => SameCritter(a, b);
    public bool IsJilted(ScrObjectRef critter) => false;

    // ARC-SCRIPT-1842: the first PC up a speaker's chain of leaders (0x45DDA0), which the schematic window takes as its viewer: the PC for a follower of the hero or of its companion, null for an NPC led by an NPC alone.
    private ScrObjectRef? PcLeader(ScrObjectRef critter) => Speaker(critter) is not { } speaker ? null
        : _state.Follows(speaker.Index) || _session.QueryPcLeader(critter.Code) is not null ? Pc : null;
    public bool IsPc(ScrObjectRef critter) => critter == Pc;

    /// <summary>ARC-SCRIPT-3564 (adjust stat, action 137): answered by the shown map's use host (the same rule as a use run's); a talk run without one never admits the action.</summary>
    public override bool CanAdjustStat(ScrObjectRef obj, int stat) => Queries?.CanAdjustStat(obj, stat) == true;

    /// <summary>ARC-SCRIPT-2440 (TI5, F11): a talk run's transform makes the later actions of the run name the made critter (<see cref="Apply"/> rebinds the interpreter's placeholder to it).</summary>
    public bool RebindsTransformedAttachee => true;

    /// <summary>ARC-SCRIPT-1165 (E5-c): the effect rule of a blessing or curse number, which a dialog script's add blessing (25) or add curse (27) needs; see <see cref="AreaUseScriptHost.BlessingEffects"/>.</summary>
    public Func<SessionBlessingKind, int, SessionEffectDefinition?>? BlessingEffects { get; set; }

    /// <summary>ARC-SCRIPT-2787: where a speaker's shown name comes from for <c>@npcname@</c> in a floated line (<see cref="AreaDialogNames.NpcNameSource"/>); null: the profile's placeholder.</summary>
    public Func<AreaObjectRecord, string?>? NpcName { get; set; }

    // SQ1–SQ12 (ARC-SCRIPT-1165): the story and time questions, from the session.
    public override ScrGameTime? Time() => AreaScriptStoryQueries.Time(_session);
    public override int GlobalQuestState(int quest) => AreaScriptStoryQueries.GlobalQuestState(_session, quest);
    public override bool? RumorKnown(ScrObjectRef obj, int rumor) => AreaScriptStoryQueries.RumorKnown(_session, IsPc(obj), rumor);
    public override bool RumorQuelled(int rumor) => AreaScriptStoryQueries.RumorQuelled(_session, rumor);
    public override bool? HasBlessing(ScrObjectRef obj, int number, bool curse) => AreaScriptStoryQueries.HasBlessing(_session, IsPc(obj), number, curse);


    /// <summary>ARC-SKILLS-009 (SX1, SX2): the PC's effective level from the session hero (0 without one; the run's set then has no get
    /// skill); an NPC of this host's map whose map data the viewer reads: from the sheet the session saved for it, else that map data,
    /// under the effects and poison the session holds for it, else the map data's (ARC-COMBAT-5703); ARC-SCRIPT-4269: a companion body carried here and named by its home map is such an NPC
    /// (<see cref="Here"/>); 0 for any other object (an NPC whose map data is not read, a saved sheet included, or an object of
    /// another map).</summary>
    public override int? SkillLevel(ScrObjectRef obj, int skill)
    {
        if (skill is < 0 or >= SkillRules.BasicCount + SkillRules.TechCount) return 0;
        if (obj == Pc) return _session.QueryHeroSkills() is { } hero ? hero[(Skill)skill].Level : 0;
        return Here(obj).Map == _map.RuntimeMap && _npcSheet?.Invoke(obj.Code) is { } npc ? _session.QueryNpcSkills(npc.Loaded, npc.Modifiers)[(Skill)skill].Level : 0;
    }

    /// <summary>ARC-WORLD-2038 (ledger TT20): why the hero's teleport a dialog script or a deferred call asked for cannot be queued as the map transfer (<see cref="AreaMapTransfers.ScriptTeleportRefusal"/>), or null; null too while a transfer is
    /// pending (the request is dropped, TR4). Without it, or without <see cref="RequestHeroTeleport"/>, a run that teleports the hero is left unapplied.</summary>
    public Func<ScrTeleport, string?>? HeroTeleportRefusal { get; set; }

    /// <summary>ARC-WORLD-2038 (TT20): queues the hero's teleport as the map transfer (<see cref="AreaMapTransfers.QueueScriptTeleport"/>), called after the run applied; the viewer takes it at its next safe point, the original's ping.</summary>
    public Action<ScrTeleport>? RequestHeroTeleport { get; set; }

    /// <summary>ARC-WORLD-2038: the last teleport requests a run of this host recorded, in action order (test and smoke seam; empty before any).</summary>
    public IReadOnlyList<ScrTeleport> LastTeleportRequests { get; private set; } = [];

    /// <summary>
    /// ARC-WORLD-2038 (TT20): why a run's teleports cannot be recorded, or null. The original's slot holds one request whoever makes it, so a run that teleports the hero and another object is not told apart (not modelled);
    /// the hero's goes through <see cref="HeroTeleportRefusal"/>, an NPC's through the shown map's use host (<see cref="AreaUseScriptHost.NpcTeleportRefusedBecause"/>), which is only there while it answers this map.
    /// </summary>
    private string? TeleportRefusal(ScrEffects effects, out ScrTeleport? asked)
    {
        asked = effects.Teleports.FirstOrDefault();
        if (asked is null) return null;
        var heroAsked = effects.Teleports.Any(t => IsPc(t.Object));
        // ARC-WORLD-2261 (TT20): a conversation the same run starts is no reason to refuse the hero's teleport. The original opens the dialog inside the run (0x567460, which ends the run: only a teleport before the dialog action is recorded) and
        // the ping applies the request at the next frame whatever mode is open; the transfer is a ByTalkScript one, which the viewer takes under any interface-mode window (IV58).
        if (heroAsked && effects.Teleports.Any(t => !IsPc(t.Object))) return "a run that teleports the hero and another object is not modelled";
        foreach (var teleport in effects.Teleports)
        {
            var why = heroAsked
                ? HeroTeleportRefusal is null || RequestHeroTeleport is null ? "a teleport of the hero is not modelled here" : HeroTeleportRefusal(teleport)
                : Queries is null ? "a teleport of an NPC needs the shown map's use host" : Queries.NpcTeleportRefusedBecause(teleport);
            if (why is not null) { asked = teleport; return why; }
        }
        return null;
    }

    /// <summary>ARC-SCRIPT-4369 (ledger IAT16): what one run of this host applied at its lines through the shown map's use host (its scope) and the use host that took them, so <see cref="Apply(ScrEffects, TalkRun?)"/> refuses a run whose at-line request failed and ends the run's bookkeeping.</summary>
    internal sealed class TalkRun(AreaUseScriptHost use, AreaUseScriptHost.ImmediateScope scope)
    {
        public AreaUseScriptHost Use { get; } = use;
        public AreaUseScriptHost.ImmediateScope Scope { get; } = scope;
        /// <summary>Set when <see cref="Apply(ScrEffects, TalkRun?)"/> or <see cref="Abandon"/> ended the run.</summary>
        public bool Closed { get; set; }
    }

    /// <summary>ARC-SCRIPT-4369 (review): a run that ends between its dispatch and <see cref="Apply(ScrEffects, TalkRun?)"/> (a changed file, a dialog NPC no speaker here, a cancel) left what applied at its line applied: its own slot is stored (IAD4) and the use host's remove-item lines go, as when it is refused.</summary>
    internal void Abandon(TalkRun? run, ScrEffects effects, ScrWriteback? stoppedSlot = null)
    {
        if (run is null || run.Closed) return;
        run.Closed = true;
        try { if (run.Scope.Applied) KeepOwnSlot(effects.Writeback ?? stoppedSlot); }
        finally { run.Use.EndTalkRun(run.Scope); }
    }

    internal ScrRunOptions RunOptions(ScrAdmissionSet admission) => RunOptions(admission, out _);

    // ARC-SCRIPT-4092 (ledger NSC1, IAD1-IAD3), ARC-SCRIPT-4369 (IAT16): the options of a run of this host (a talk's and a deferred call's). With the shown map's use host answering, every effect group the immediate runs of that
    // host apply at their line (fade, make follow, kill, toggle, destroy, create, item moves, story writes, slots, damage, heal, attack, effects, adjust stat) is applied here in action order through its paths, as the original's
    // actions do: a later line, the dialog's next node and the dialog start read the changed state. Without it only a fade applies at its line (the rest stays collected and refuses the run in Apply). What applied at its line stays
    // applied whatever the run comes to. A run nested in this one (a dying script an at-line kill raised) has a scope of its own.
    internal ScrRunOptions RunOptions(ScrAdmissionSet admission, out TalkRun? run)
    {
        run = null;
        Func<ScrFade, bool> fade = fade => ScrEffectApplier.ApplyFadeAtAction(_session, fade, _outputs);
        if (Queries is not { } use) return new() { Rules = _session.Rules.Scripts, Admission = admission, ApplyFadeAtAction = fade };
        var options = use.TalkRun(_session.Rules.Scripts, admission, _state.AddAward, fade, out var scope);
        run = new(use, scope);
        var apply = options.ApplyAtAction!;
        // What the use host answered to a script damage, heal, attack or cast applied at its line is this host's last one too (the finish copies the same).
        return options with
        {
            ApplyAtAction = request =>
            {
                var done = apply(request);
                if (done && request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable) LastDamage = use.LastDamage;
                else if (done && request.Change == ScrObjectStateChange.HealHitPoints) LastHeal = use.LastHeal;
                else if (done && request.Change == ScrObjectStateChange.Attack) LastAttack = use.LastAttack;
                else if (done && request.Change == ScrObjectStateChange.CastSpell) LastCast = use.LastCast;
                return done;
            },
        };
    }

    /// <summary>
    /// Applies a run's effects: the global flags, the sound requests, the deferred calls, the scheme changes (ARC-SCRIPT-016), the schematic window requests (ARC-TECHNOLOGY-005), then
    /// the speaker's slot as map changes (a value equal to the loaded one clears its key). The session has no transaction across its flag owner and its map changes; a rejected step
    /// stops the later ones and is reported. The dialog start is the caller's.
    /// </summary>
    public bool Apply(ScrEffects effects) => Apply(effects, null);

    /// <summary>ARC-SCRIPT-4369: <see cref="Apply(ScrEffects)"/> for a run whose effects applied at their line (<see cref="RunOptions(ScrAdmissionSet, out TalkRun?)"/>): the effects left collected are applied as before, a request that
    /// failed at its line refuses the run, and a run refused after something applied at its line stores its own slot (the once-guard flags of what already took effect), as a use run's finish does (IAD4).</summary>
    internal bool Apply(ScrEffects effects, TalkRun? run, ScrWriteback? stoppedSlot = null)
    {
        ResetRejection();
        if (run is not null) run.Closed = true;
        try
        {
            var ok = run?.Scope.Failed is { } failed
                ? Reject("an effect failed at its line", failed is ScrObjectStateRequest state ? $"{state.Change} of {state.Object.Code} failed at its line" : $"{failed.GetType().Name} failed at its line" + (run.Scope.FailedWhy is { } why ? $": {why}" : ""), effects.OriginOf(failed))
                : ApplyCore(effects);
            // ARC-SCRIPT-4377: a run a call ended (an unreadable callee, the call bound) collects no effects, but what applied at its lines stands, so the slot it had reached is stored too
            if ((!ok || stoppedSlot is not null) && run?.Scope.Applied == true) KeepOwnSlot(effects.Writeback ?? stoppedSlot);
            return ok;
        }
        finally { run?.Use.EndTalkRun(run.Scope); }
    }

    // ARC-SCRIPT-4369 (IAD4): the run's own slot of a run refused after part of it applied (the speaker's use slot through the use host, or the dialog slot as map changes); a slot that cannot be placed stays as it was.
    private void KeepOwnSlot(ScrWriteback? ownSlot)
    {
        if (ownSlot is not { } writeback) return;
        if (writeback is { Source: ScrSource.Object, Point: ScrPoint.Use })
        {
            if (Queries is { } use && use.CanWriteUseSlot(writeback)) use.WriteUseSlot(writeback);
            return;
        }
        if (writeback.Source != ScrSource.Object || writeback.Point != ScrPoint.Dialog || writeback.Attachee is not { } attachee || SlotBaseline(attachee) is not { } loaded) return;
        // the refusal already told is the run's; a refused slot write here does not replace it
        var (rejection, refusal) = (LastRejection, LastRefusal);
        WriteDialogSlot(writeback, loaded, attachee);
        (LastRejection, LastRefusal) = (rejection, refusal);
    }

    /// <summary>ARC-SCRIPT-3250 (ledger TG10): the end store of a point-9 run whose dialog action opened the talk, written after the first NPC line's action string ran (same write as <see cref="KeepOwnSlot"/>).</summary>
    internal void StoreRunSlotAfterDialog(ScrWriteback writeback) => KeepOwnSlot(writeback);

    /// <summary>ARC-SCRIPT-3555: why the last <see cref="Apply"/> returned false (null after one that applied).</summary>
    public string? LastRejection { get; private set; }

    /// <summary>ARC-SCRIPT-3555: forgets the last rejection (a caller's step that fails before <see cref="Apply"/> must not carry an earlier one).</summary>
    public void ResetRejection() { LastRejection = null; LastRefusal = null; }

    /// <summary>ARC-SCRIPT-4217: the specific reason behind <see cref="LastRejection"/> (which names the kind only, so that censuses can group by
    /// it) and the line of the refused request.</summary>
    internal AreaScriptRefusal? LastRefusal { get; private set; }

    private bool Reject(string why, string? reason = null, ScrRequestOrigin? origin = null) { LastRejection = why; LastRefusal = new(reason ?? why, origin); return false; }

    private bool ApplyCore(ScrEffects effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        // ARC-SCRIPT-3526 (ledger): print line (24) and queue slide (131) are admitted with the whole interpreter set, and no installed dialog or deferred-call script reaches them; a run that asks for either is left unapplied whole.
        if (effects.Lines.Count > 0) return Reject("a print line a talk run cannot show", origin: effects.OriginOf(effects.Lines[0]));
        if (effects.Slides.FirstOrDefault(request => request.Kind != ScrSlideKind.EndGame) is var slide && effects.Slides.Any(request => request.Kind != ScrSlideKind.EndGame))
            return Reject("a queued slide a talk run cannot keep", origin: effects.OriginOf(slide));
        // ARC-SCRIPT-2440 (TI5, F10, TI5e): a dialog action in the run of a transform would open the conversation with the made critter (a speaker no host here has): the run is left unapplied whole, so no conversation opens with the destroyed old NPC. No installed script can run it (TI5e, the census `TransformThenDialogCensusRealDataTests`), so the refusal is the whole model until one does (issue #2507).
        if (effects.Dialog is not null && effects.ObjectStates.Any(r => r.Change == ScrObjectStateChange.Transform)) return Reject("a dialog action together with a transform", origin: effects.OriginOf(effects.Dialog));
        // ARC-SCRIPT-3563 (review): a dialog action after a destroy or toggle state of the NPC it names would open the conversation with a gone or hidden NPC (the conversation host guards the call path's destroy only): the run is left unapplied whole.
        if (effects.Dialog is { Npc: { } talker } && effects.ObjectStates.Any(r => (r.Change is ScrObjectStateChange.Destroy or ScrObjectStateChange.ToggleOff or ScrObjectStateChange.Kill) && r.Object == talker))
            return Reject("a dialog action together with a destroy, kill or toggle state of its NPC", origin: effects.OriginOf(effects.Dialog));
        // ARC-WORLD-2038 (TT20): a teleport the hosts cannot record leaves the run unapplied whole, checked before anything applies.
        if (TeleportRefusal(effects, out var teleportAsked) is { } teleportWhy) return Reject("a teleport the hosts cannot record", teleportWhy, effects.OriginOf(teleportAsked));
        // ARC-SCRIPT-1598: the speaker's slot write is resolved before anything applies (a pure lookup of the run's own object): a run whose write cannot be placed is refused whole, so a damage line is never left applied with the dialog unopened.
        (ScrSlot Loaded, ScrObjectRef Attachee)? slotWrite = null;
        // ARC-WORLD-2382 (point 1, 0x447282): a deferred call's dialog action stores the run's flags and counters in the speaker's use slot, written through the shown map's use host as a tile run's are; one that host cannot place refuses the run whole.
        var useWrite = effects.Writeback is { Source: ScrSource.Object, Point: ScrPoint.Use } useRequest ? useRequest : null;
        var useHost = Queries;   // captured once: a victim's script or a death can move what the delegate answers before the write below
        if (useWrite is not null && useHost?.CanWriteUseSlot(useWrite) != true) return Reject("the speaker's use-slot write needs the shown map's use host");
        // ARC-SCRIPT-2198: the slots of other objects the run wrote, a disband, a create item and a transform go through the shown map's use host; the run is refused before anything applies when the use host cannot plan them (a transform always; a disband the session later rejects stops the later steps, as the other session steps do).
        var stateHost = useHost;
        // ARC-SCRIPT-4217: the kind stays one text for every such run; the planner's own reason and the refused line go beside it.
        const string cannotApply = "a slot write, use item with skill, trap object destroy, disband, create item, transform, create object or sector/generator toggle the talk set cannot apply";
        if (stateHost is null && (effects.SlotWrites.Count > 0 || effects.SkillUses.Count > 0 || effects.DestroyTrapObject is not null || effects.Creations.Count > 0 || effects.WorldChanges.Count > 0 || effects.EffectChanges.Count > 0 || effects.ObjectStates.Any(r => r.Change != ScrObjectStateChange.GiveSpellMastery)))
            return Reject(cannotApply, "no use host answers this map");
        ObjectChangePlans? changePlans = null;
        if (stateHost?.TalkStateRefusal(effects, out changePlans) is { } planned) return Reject(cannotApply, planned, effects.OriginOf(stateHost.RefusedRequest));
        if (effects.Writeback is { } slotRequest && useWrite is null)
        {
            if (slotRequest.Source != ScrSource.Object || slotRequest.Point != ScrPoint.Dialog || slotRequest.Attachee is not { } slotAttachee
                || SlotBaseline(slotAttachee) is not { } slotLoaded) return Reject("the dialog slot write has no speaker with a loaded slot");
            slotWrite = (slotLoaded, slotAttachee);
        }
        // ARC-SCRIPT-1563: a script's damage and heal go through the shown map's use host (the talk set holds them only while it answers); one it cannot apply refuses the run whole, before anything applies.
        foreach (var request in effects.ObjectStates)
            if (request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable && Queries is not { CanApplyScriptDamage: true }
                || request.Change == ScrObjectStateChange.HealHitPoints && Queries is not { CanApplyScriptHeal: true }
                // ARC-SCRIPT-1168: a script's cast goes through the use host's AI path (the dialog set holds the six cast actions only while it answers); a world without the AI host refuses the run whole.
                || request.Change == ScrObjectStateChange.CastSpell && Queries is not { CanApplyScriptCast: true }
                // ARC-SCRIPT-1620 (TI6): a script's attack goes through the use host's AI path too; an attacker it cannot apply (an object, VB2-2 gap d) refuses the run whole.
                || request.Change == ScrObjectStateChange.Attack && (Queries is not { CanApplyScriptAttack: true } || Queries.AttackRefusal(request) is not null))
                return Reject("a script damage, heal, cast or attack the shown map's use host cannot apply",
                    (request.Change == ScrObjectStateChange.Attack ? Queries?.AttackRefusal(request) : null) ?? $"the use host cannot apply {request.Change} of {request.Object.Code}", effects.OriginOf(request));
        // ARC-SCRIPT-050 (FL2, FL4): each float line's text, read before anything applies. A DLG that is missing or unreadable floats nothing,
        // as the original's load fails; a line the NPC-line step would do more for (an action field, generated text) is not modelled and
        // leaves the run unapplied.
        var floats = new List<AreaScriptFloat>();
        var floatActions = new List<AreaScriptFloatAction>();
        foreach (var line in effects.Floats)
        {
            if (_content?.Dialog(line.Script, _session.Rules.Data) is not { Status: ScriptContentStatus.Read, Document: { } document }) continue;
            var printed = ScrPrintedLine.Read(document, line.Line, _profile.PcOf(_session).Gender != Arcanum.Scripting.Dialog.DialogPcGender.Male,
                AreaDialogNames.For(_session, _profile.Names, AreaDialogNames.NpcName(NpcName, Speaker(line.Speaker)?.Row)));
            if (printed.Status != ScrPrintedLineStatus.Shown)
            {
                // ARC-SCRIPT-2965 (FL4): a line with an action string runs it between the PC and the speaker; the step is planned now, so a string this host cannot run leaves the run unapplied whole.
                if (!ScrPrintedLine.HasActionField(document, line.Line) || PrepareFloatAction(line, document) is not { } action) return Reject("a float line with an action field this host cannot prepare", origin: effects.OriginOf(line));
                floatActions.Add(action);
                printed = new(ScrPrintedLineStatus.Shown, action.Text, printed.Detail);
            }
            floats.Add(new(line.Speaker, printed.Text, line.Pc, AreaScriptFloat.VoiceOf(document, line.Script, line.Line), line.Script, line.Line));
        }
        // ARC-SCRIPT-1764 (NP10): the float newspaper headline requests, read before anything applies.
        floats.AddRange(AreaScriptNewspaper.Floats(_session, effects, _newspaperTexts.Get));
        // The effect rule of every blessing or curse the run adds is known before anything applies (a missing rule refuses the run whole).
        if (!AreaScriptStory.BlessingRulesResolve(_session, effects, IsPc, BlessingEffects)) return Reject("a blessing the rules do not resolve");
        // ARC-SCRIPT-2440 (ledger TI5, F11): a transform of the speaker (Kerghan's change of shape, 1105 line 80) is applied in action order among the object requests: the requests before it (an attack, a damage, a disband of the old attachee) land first, as the original runs them inline,
        // then the new critter replaces the interpreter's placeholder in everything that follows (the planned requests, which no placeholder passes, are unchanged). A session refusal of the creation stops the run before it changes anything else of the transform; the old NPC is destroyed
        // after the new one exists.
        var damageHost = Queries;   // taken once: the damage's own effects (a victim's script, a death) may move what QueryHost answers
        bool ApplyObjectState(ScrObjectStateRequest request)
        {
            if (request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable) { damageHost!.ApplyScriptDamage(request); LastDamage = damageHost.LastDamage; return true; }
            if (request.Change == ScrObjectStateChange.HealHitPoints) { damageHost!.ApplyScriptHeal(request); LastHeal = damageHost.LastHeal; return true; }
            if (request.Change == ScrObjectStateChange.Attack) { damageHost!.ApplyScriptAttack(request); LastAttack = damageHost.LastAttack; return true; }
            if (request.Change == ScrObjectStateChange.CastSpell) { damageHost!.ApplyScriptCast(request); LastCast = damageHost.LastCast; return true; }
            // ARC-SCRIPT-3563 (slice 2d): every other request goes through the use host's one per-request path, as a use run applies it (the planned refusal checked it).
            if (request.Change != ScrObjectStateChange.GiveSpellMastery) return stateHost!.ApplyObjectState(request, changePlans);
            if (request.Object == Pc) return AreaScriptSpells.GiveMastery(_session, null, request.Value);
            return Here(request.Object).Map != _map.RuntimeMap || _npcAdvancement?.Invoke(request.Object.Code) is not { } npc || AreaScriptSpells.GiveMastery(_session, npc, request.Value);
        }
        // ARC-SCRIPT-3562: create object and the sector and generator toggles through the use host's shared applier steps (TalkStateRefusal planned them), before the object requests (a transform among them destroys the object a creation may name, so they come first), as in a use run; unlike the use host's, they run before the fades.
        if ((effects.Creations.Count > 0 || effects.WorldChanges.Count > 0) && !stateHost!.ApplyCreationsAndWorldChanges(effects)) return Reject("a creation or a world toggle the session refused");
        var statesDone = 0;
        var transformAt = effects.ObjectStates.ToList().FindIndex(r => r.Change == ScrObjectStateChange.Transform);
        if (transformAt >= 0)
        {
            for (; statesDone < transformAt; statesDone++)
                if (!ApplyObjectState(effects.ObjectStates[statesDone]))
                    return Reject("an object-state change failed", $"{effects.ObjectStates[statesDone].Change} of {effects.ObjectStates[statesDone].Object.Code} failed", effects.OriginOf(effects.ObjectStates[statesDone]));
            var transform = effects.ObjectStates[transformAt];
            if (stateHost!.ApplyTransform(transform) is not { } made) return Reject("a transform the use host could not make");
            statesDone = transformAt + 1;
            var placeholder = ScrTransformedObject.Placeholder(transform.Object.Map, 1);
            effects = effects.Rebind(placeholder, made);
            for (var i = 0; i < floats.Count; i++)
                floats[i] = floats[i] with { Speaker = floats[i].Speaker == placeholder ? made : floats[i].Speaker, Listener = floats[i].Listener == placeholder ? made : floats[i].Listener };
        }
        _floats.AddRange(floats);
        _eyeCandies.AddRange(AreaScriptEyeCandy.Of(effects));
        if (ScrEffectApplier.ApplyState(_session, effects, IsPc, _state.AddAward, BlessingEffects, stateHost is null ? null : stateHost.AdjustNpcStat, stateHost is null ? null : stateHost.QuestGiverReaction) is { } stateWhy) return Reject(stateWhy);
        // ARC-SCRIPT-040: scheme pairs are the session's request, in action order; one the session drops (sound locked, as the
        // original drops it) or refuses (a negative id, a project guard) changes nothing and stops nothing. Effect sounds wait
        // for the viewer. Like the flags, they stay applied when a later step is refused (the original applies as it goes).
        ScrEffectApplier.ApplySounds(_session, effects, _outputs);
        // ARC-SCRIPT-3526 (WE1): the add effect and remove effect requests, where a use run applies them (TalkStateRefusal planned them).
        if (effects.EffectChanges.Count > 0 && !stateHost!.ApplyEffectChangesOfRun(effects)) return Reject("the session refused an effect change");
        // ARC-MAGIC-041 (TI8), ARC-SCRIPT-3565: the use ammunition units requests, before the deferred calls (the powered shield's call spends a cell and then schedules the next call).
        if (ScrEffectApplier.ApplyAmmo(_session, effects, IsPc) is { } ammoWhy) return Reject(ammoWhy);
        // ARC-WORLD-039: deferred calls go to the session's queue in action order (the viewer pumps it); a refused request
        // stops the later steps, as a refused flag write does.
        if (ScrEffectApplier.ApplyCalls(_session, effects) is { } callsWhy) return Reject(callsWhy);
        // ARC-SCRIPT-016: the set auto level scheme requests (the shared applier).
        if (ScrEffectApplier.ApplySchemes(_session, effects, IsPc, request => _npcAdvancement?.Invoke(request.Code)) is { } schemeWhy) return Reject(schemeWhy);
        // ARC-MAGIC-030 (SC5): each give spell mastery request in action order, for the PC or an NPC of this map (ARC-SCRIPT-4269: a carried body named by its home map included) whose advancement the viewer reads; any other object is ignored (the
        // original does nothing for an object that is not a PC or NPC). The spell-book rule decides; a session that cannot take the change stops the later steps.
        // ARC-SCRIPT-1563 (GT194–GT196): a script's damage and heal apply here too, in the action order of the requests: the use host's session path (victim, amount, type, unresistable; the victim's taking-damage script is asked, GT198).
        // The dialog opens after this (X11: the dialog action ends the run), so a talk's damage lands before the window.
        // The use host is taken once: the damage's own effects (a victim's script, a death) may move what QueryHost answers.
        ScrObjectStateRequest? failedState = null;
        if (!ScrEffectApplier.ApplyObjectStates(effects, request => { if (ApplyObjectState(request)) return true; failedState = request; return false; }, statesDone))
            return Reject("an object-state change failed", failedState is { } failed ? $"{failed.Change} of {failed.Object.Code} failed" : null, effects.OriginOf(failedState));
        foreach (var write in effects.SlotWrites)
            if (!stateHost!.WriteObjectSlot(write)) return Reject("the use host refused an object slot write", origin: effects.OriginOf(write));
        // ARC-SCRIPT-3565 (SX3): the use item with skill requests start through the use host (TalkStateRefusal planned them), after the run's other object effects, as a use run does.
        ScrEffectApplier.ApplySkillUses(effects, use => LastSkillUse = stateHost!.StartSkillUse(use));
        // ARC-TECHNOLOGY-005: the start schematic UI requests (the shared applier); an NPC that is no speaker still has its session PC leader (the use host's answer), a speaker also the follow state the conversation holds.
        ScrEffectApplier.ApplySchematics(effects, IsPc, obj => PcLeader(obj) ?? (_session.QueryPcLeader(obj.Code) is not null ? Pc : null), _outputs);
        // ARC-SCRIPT-3565 (E3): a trap object whose script became 0 is destroyed in place of its writeback, through the use host.
        if (effects.DestroyTrapObject is { } trap && !ScrEffectApplier.ApplyTrapDestroy(trap, stateHost!.DestroyTrapObjectOfRun)) return Reject("a trap object the use host could not destroy");
        // ARC-UI-049: a reading action shows its document to the PC only (0x4EE290); it changes no session state either.
        var fadesApplied = ScrEffectApplier.ApplyShow(_session, effects, IsPc, _outputs);
        if (!fadesApplied) return Reject("a fade the session refused");
        // ARC-WORLD-2038 (TT20): the requests are recorded after the run applied, in action order (the script goes on; the object moves at the next ping).
        LastTeleportRequests = [.. effects.Teleports];
        var teleportHost = Queries;
        foreach (var teleport in effects.Teleports)
            if (IsPc(teleport.Object)) RequestHeroTeleport!(teleport);
            else teleportHost?.RequestNpcTeleport(teleport);
        // ARC-SCRIPT-2965 (FL6): the float lines' action strings run after the run's other effects (their order among the run's actions is not kept) and before the run's own slot write: the original stores a changed
        // working copy of the attachment at the run's end, over a flag the string set in the same attachment.
        foreach (var action in floatActions)
        {
            var slot = LoadedSlot(action.Speaker);
            _state.Bind(action.Speaker.Index, slot?.LocalFlags ?? 0, slot?.Counters ?? 0);
            if (!action.Conversation.RunNpcLine()) return Reject("the NPC line did not run");
        }
        if (useWrite is not null) return useHost?.WriteUseSlot(useWrite) == true || Reject("the speaker's use-slot write failed");
        if (effects.Writeback is not { } writeback || slotWrite is not { } placed) return true;
        var (loaded, attachee) = placed;
        return WriteDialogSlot(writeback, loaded, attachee);
    }

    // What a speaker's dialog slot write is stored against: the loaded element, or zeros for one a change script made (TZ97); null without either.
    private ScrSlot? SlotBaseline(ScrObjectRef attachee) => Speaker(attachee) is not { } speaker ? null
        : LoadedSlot(speaker) ?? (Slot(attachee, ScrPoint.Dialog) is null ? null : new ScrSlot(0, 0, 0));

    private bool WriteDialogSlot(ScrWriteback writeback, ScrSlot loaded, ScrObjectRef attachee)
    {
        var stateMap = _state.MapOfEntity(attachee.Code);
        // ARC-DEV-096: a part back at its loaded value is cleared where the object's record sits, which may be another map than the speaker's state map.
        MapChangeEdit Edit(string property, long value, long baseline)
        {
            var key = MapChangeKey.ForEntity(attachee.Code, property);
            return value == baseline ? new(_session.QueryObjectRecordMap(key) ?? stateMap, key, null) : new(stateMap, key, value);
        }
        var result = _session.ApplyChanges(_session.Version, null,
        [
            Edit(ScriptProperty, writeback.Slot.Script, loaded.Script),
            Edit(AreaConversationState.LocalFlagsProperty, writeback.Slot.LocalFlags, loaded.LocalFlags),
            Edit(CountersProperty, writeback.Slot.Counters, loaded.Counters),
        ]);
        return result.Disposition != GameSessionDisposition.Rejected || Reject($"the session refused the dialog slot write: {result.Failure}");
    }

    // ARC-SCRIPT-2965: the planned NPC-line step of a float line whose DLG record has an action string, or null when this host cannot run it (the speaker is no dialog NPC of
    // this host, an operation needs an open conversation, generated text, an unreadable text).
    private AreaScriptFloatAction? PrepareFloatAction(ScrFloatLine line, DlgDocument document)
    {
        if (Speaker(line.Speaker) is not { } speaker) return null;
        var participants = new Arcanum.Scripting.Dialog.DialogParticipants(new Arcanum.Scripting.Dialog.DialogId(line.Script), AreaConversationState.PcParticipant, AreaConversationState.Npc(speaker.Index));
        var names = AreaDialogNames.For(_session, _profile.Names, AreaDialogNames.NpcName(NpcName, speaker.Row));
        var request = new Arcanum.Scripting.Dialog.DialogConversationRequest(new Arcanum.Scripting.Dialog.DialogNodeId(line.Line), participants,
            new Arcanum.Scripting.Dialog.DialogScriptLine(0), _profile.PcOf(_session), names);
        var gated = new AreaFloatActionPorts(_state, npc => Slot(new ScrObjectRef(_map.RuntimeMap, AreaConversationState.EntityId(_speakers[checked((int)(npc.Value - 1000))].Row)), ScrPoint.Dialog) is { Script: > 0 });
        var ports = new Arcanum.Scripting.Dialog.DialogConversationPorts(_state, gated, _session.Flags, World: _state, Rumors: _state, Stores: new SessionDialogScriptStorePort(_session, AreaConversationState.PcParticipant),
            Story: new SessionDialogStoryPort(_session, AreaConversationState.PcParticipant), Counters: gated);
        var conversation = Arcanum.Scripting.Dialog.DialogConversation.PrepareNpcLine(document, request, ports);
        return conversation.NpcLinePrepared && conversation.NpcLine is { } npcLine ? new(speaker, conversation, npcLine.Text) : null;
    }

    /// <summary>ARC-SCRIPT-3565: what the AI host answered to the last use item with skill (79) a talk run applied (test and smoke seam; null before any).</summary>
    public string? LastSkillUse { get; private set; }

    /// <summary>ARC-SCRIPT-1563: what the viewer answered to the last script damage a run of this host applied (test and smoke seam; null before any).</summary>
    public string? LastDamage { get; private set; }

    /// <summary>ARC-SCRIPT-1563: what the viewer answered to the last script heal a run of this host applied (test and smoke seam; null before any).</summary>
    public string? LastHeal { get; private set; }

    /// <summary>ARC-SCRIPT-1620: what the AI host answered to the last script attack a run of this host applied (the stop of the event's plan; test and smoke seam; null before any).</summary>
    public string? LastAttack { get; private set; }

    /// <summary>ARC-SCRIPT-1168: what the AI host answered to the last script cast a talk run applied (smoke and test seam; null before any).</summary>
    public string? LastCast { get; private set; }

    /// <summary>ARC-SCRIPT-016: whether a refused scheme change stops the later steps of <see cref="Apply"/>: the session could not
    /// take it (the record budget, the revision, a stale version); a number outside 0..199 or a missing hero does not.</summary>
    public static bool SchemeRefusalStops(GameSessionFailure failure) =>
        failure is not (GameSessionFailure.None or GameSessionFailure.InvalidAdvancement or GameSessionFailure.AdvancementUnavailable);

    /// <summary>
    /// ARC-TECHNOLOGY-005/006: what start schematic UI (129) does for its object (ledger SW8, NC3; TC2, both fixed, both modes): the
    /// PC opens its own window (crafter and viewer the PC); an NPC with a PC leader (the first PC up its leader chain) opens the window
    /// with the NPC as crafter and the leader as viewer, never through the original's unfilled callback; any other object (an NPC
    /// without a leader, an absent or non-critter object) opens nothing (null).
    /// </summary>
    public static AreaSchematicScriptOpen? ResolveSchematic(ScrObjectRef obj, bool isPc, ScrObjectRef? leader) =>
        isPc ? new(obj, obj, AreaSchematicScriptStatus.Open)
        : leader is { } viewer ? new(obj, viewer, AreaSchematicScriptStatus.Open) : null;

    /// <summary>A script object as a deferred call's session role (map and entity id), or null for an absent one.</summary>
    public static SessionScriptRole? Role(ScrObjectRef? obj) => obj is { } o ? new SessionScriptRole(new SessionMapId(o.Map), o.Code) : null;
}

/// <summary>ARC-SCRIPT-050: one float line a run applied: the object it floats over and its text. ARC-UI-2055 (TB26): <see cref="Listener"/> is the object the speech display turns an idle living speaker to (the script float line's nearby PC, the headline's triggerer, a follower's leader), or null for no turn.</summary>
/// <param name="Script">ARC-SCRIPT-4149: the dialog script whose line this is (0 for a line the host made itself, such as the generic greeting).</param>
/// <param name="Line">ARC-SCRIPT-4149: the line's number in that script's dialog (0 with no <paramref name="Script"/>); the headless scenarios compare lines by these ids, never by text.</param>
/// <param name="Voice">ARC-SCRIPT-3124: the speech identity the float callback hands the speech display (0x568430 → 0x568540 → 0x5688D0), or -1 for a line without a voice (a playing voice is then left alone).</param>
public readonly record struct AreaScriptFloat(ScrObjectRef Speaker, string Text, ScrObjectRef? Listener = null, int Voice = -1, int Script = 0, int Line = 0)
{
    // ARC-SCRIPT-3124 (exe read: float line 0x44B1F0 → 0x413A30 mode 1 → 0x416840 → composer 0x4189C0).
    /// <summary>The voice of a script float line is the speech identity of its DLG line, the same composer and field as the dialog's NPC line (the running script's number and the number in the line's condition field); −1 for a line the DLG does not hold or one without a condition field.</summary>
    public static int VoiceOf(DlgDocument document, int script, int line) =>
        document.TryGetRecord(line, out var record) && record is not null
            ? Arcanum.Data.Audio.SoundCatalog.SpeechIdentity(script, Arcanum.Data.Audio.SoundCatalog.SpeechConditionField(record.Condition.Bytes)) : -1;
}

/// <summary>ARC-TECHNOLOGY-005: how a start schematic UI request resolved.</summary>
public enum AreaSchematicScriptStatus
{
    /// <summary>The window opens: the PC's own (crafter and viewer the PC), or an NPC crafter's with its PC leader as viewer.</summary>
    Open = 0,
}

/// <summary>ARC-TECHNOLOGY-005: one resolved start schematic UI request: the crafter, the viewer and the outcome.</summary>
public readonly record struct AreaSchematicScriptOpen(ScrObjectRef Crafter, ScrObjectRef Viewer, AreaSchematicScriptStatus Status);
