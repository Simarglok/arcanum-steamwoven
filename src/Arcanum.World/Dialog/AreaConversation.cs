using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.NpcDialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>An NPC whose effective SAP_DIALOG attachment names a nonzero script.</summary>
public sealed record AreaSpeaker(int Index, AreaObjectRecord Row, int ScriptId, long WorldX, long WorldY);

/// <summary>
/// PROJECT diagnostic profile for ARC-SCRIPT-005 conversations in the AREA viewer. None of it is original
/// new-game state: a male human PC with intelligence 8, an initial NPC→PC reaction of 50, placeholder names,
/// and follow requests accepted. Global flags are the session's original new-game flags (ARC-SCRIPT-006).
/// </summary>
public sealed record AreaConversationProfile(DialogPcFacts Pc, DialogSpeakerNames Names, int InitialReaction, int Reach)
{
    public static AreaConversationProfile Diagnostic { get; } = new(new DialogPcFacts(DialogPcGender.Male, 8, false, 0), new("[PC]", "[NPC]"), 50, 3);

    /// <summary>The PC facts of a talk in <paramref name="session"/> as they are now: its hero's (<see cref="GameSessionOwner.QueryHeroDialogFacts"/>), or this profile's <see cref="Pc"/> without a hero. The one reader of
    /// the dialog code: the original asks the PC object at each use (ledger IQ1), so nobody keeps the answer.</summary>
    public DialogPcFacts PcOf(GameSessionOwner session) { ArgumentNullException.ThrowIfNull(session); return session.QueryHeroDialogFacts() ?? Pc; }
}

public enum AreaConversationStartStatus
{
    Started,
    NoSpeaker,
    EntryNotAdmitted,
    EntryFrontier,
    EntryError,
    DialogResourceMismatch,
    DialogUnreadable,
    /// <summary>ARC-SCRIPT-009: the dialog script ran default (the original shows the generic greeting).</summary>
    GenericGreeting,
    /// <summary>ARC-SCRIPT-009: the dialog script ended with skip default and started no conversation.</summary>
    ScriptEnded,
    /// <summary>ARC-SCRIPT-009: the session refused the script's effects.</summary>
    ScriptEffectsRejected,
    /// <summary>ARC-SCRIPT-011: a script or dialog file changed since the content first read it; nothing is applied.</summary>
    SourceChanged,
    /// <summary>ARC-SCRIPT-009: a resumption found no script in the slot (it removed itself); nothing ran.</summary>
    ScriptRemoved,
    /// <summary>ARC-SCRIPT-011: the game's script content could not be loaded for this area; nothing ran.</summary>
    ContentUnavailable,
    /// <summary>ARC-WORLD-043: the session refused to open the NPC's reaction conversation (its record budget); the dialog
    /// script's effects are applied, the conversation did not start.</summary>
    ReactionRejected,
    /// <summary>ARC-SCRIPT-1598 (0x567460): the run's effects are applied (a damage line, the slot write) and then the dialog start refused: the hero is dead or unconscious, or the NPC cannot speak (a lethal damage of the same run).
    /// Silent, as the original's start returns; no conversation started.</summary>
    DialogStartRefused,
    /// <summary>ARC-AI-1320 (GT122): the dialog point's script of a dead talk target asked for a dialog; the start callback (0x567460) refuses it silently, so no window opens and nothing is loaded (the script's other effects are applied).</summary>
    DialogRefused,
}

/// <summary>
/// ARC-AI-1640: a line the host floated over a speaker (a follower comment or an order line) with the voice the original starts with it (0x568540 → 0x5688D0).
/// </summary>
/// <param name="Text">The floated text.</param>
/// <param name="Voice">The voice identity (the override record's, see <see cref="AreaGreeting.OverrideVoice"/>), or -1 for a line without a voice (the viewer then leaves a playing voice alone).</param>
/// <param name="ListenerGender">The gender of the line's listener, whose stat 26 picks the voice file (0x5688D0: a female voice first, the male file when it is missing); null when the line has no listener.</param>
public sealed record AreaSaidLine(string Text, int Voice, DialogPcGender? ListenerGender);

/// <param name="Party">ARC-WORLD-016: the session party port of a roster companion's conversation (its
/// <see cref="SessionDialogPartyPort.LastRefusal"/> names a refused JO/UW), else null.</param>
/// <param name="Document">ARC-UI-043: the DLG the conversation runs on (its NPC lines' condition fields name their voices).</param>
/// <param name="DialogScript">ARC-UI-043: the script number of that DLG (0 without a conversation).</param>
/// <param name="GreetingLine">ARC-DEV-324: for <see cref="AreaConversationStartStatus.GenericGreeting"/> of a talk request, the line the original floats over the NPC
/// (no window opens; the host has queued it on <see cref="AreaScriptHost.TakeFloats"/>), or null when the greeting said nothing.</param>
/// <param name="EmptyLine">ARC-SCRIPT-4156: a <see cref="AreaConversationStartStatus.GenericGreeting"/> the can-speak test refused: the original still displays an empty line, which replaces the NPC's bubble and turns an idle NPC.</param>
public sealed record AreaConversationStart(AreaConversationStartStatus Status, DialogConversation? Conversation, AreaSpeaker? Speaker, string Detail,
    SessionDialogPartyPort? Party = null, DlgDocument? Document = null, int DialogScript = 0, string? GreetingLine = null, bool EmptyLine = false)
{
    /// <summary>ARC-UI-043: the voice identity of the NPC line <paramref name="line"/> of this conversation (audio study SN21):
    /// the DLG script number and the number in the line's condition field; −1 without a document, line or record, or with an
    /// empty condition field.</summary>
    public int VoiceIdentity(DialogNpcLine? line) => line?.Origin switch
    {
        // ARC-WORLD-058: an override line speaks with its own record's voice (0x418870); generated and reputation lines have none.
        { Kind: DialogLineOriginKind.Override } origin => Greeting?.OverrideVoice(origin) ?? -1,
        not null => -1,
        _ => Document is null || line is null || !Document.TryGetRecord(line.Node.Value, out var record) || record is null ? -1
            : SoundCatalog.SpeechIdentity(DialogScript, SoundCatalog.SpeechConditionField(record.Condition.Bytes)),
    };

    /// <summary>ARC-WORLD-058: the greeting port of this conversation (its override dialog), or null without one.</summary>
    public AreaGreeting? Greeting { get; init; }
}

/// <summary>
/// Opens a bounded conversation with an area NPC: effective SAP_DIALOG → SCR dispatcher (ARC-SCRIPT-009) →
/// DLG member of the dialog action → <see cref="DialogConversation"/>. Dialog consequences live in the caller's
/// <see cref="GameSessionOwner"/> (ARC-SCRIPT-006), so they persist across talks, map changes and snapshots.
/// The host owns neither the session nor the script content. Scripts and dialogs come from the game's universal content
/// stack (ARC-SCRIPT-011, <see cref="ScriptContent"/>): the original's name for each script number and the winning copy,
/// the same for every map. Synchronous, single-threaded; Begin and Resume read the files every time.
/// ARC-WORLD-043: as the original's dialog start and end (0x412FD0, 0x413280), every started conversation opens the NPC's
/// reaction conversation slot in the session (<see cref="GameSessionOwner.BeginReactionConversation"/>, which uses the hero's armed "force good reaction" fate, ARC-WORLD-054) before
/// its first effect, and the caller closes it with <see cref="EndReaction"/> on every exit path, before a resumed script runs.
/// </summary>
public sealed class AreaConversationHost
{
    private readonly AreaSnapshot _snapshot;
    private readonly SessionMapId _map;
    private readonly GameSessionOwner _session;
    private readonly ScriptContent? _content;
    private readonly string _contentDetail;
    private readonly AreaInventoryHost? _inventory;
    private readonly bool _party;
    private readonly AreaConversationProfile _baseProfile;
    private readonly Func<AreaSpeaker, AreaCompanionFacts?> _companions;
    private readonly Func<string, SessionNpcAdvancement?>? _npcAdvancement;
    private readonly Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? _npcSheet;
    // ARC-DEV-081 (MIG5): the speakers of the shown map (the first _ownCount of Speakers) and the companions carried here that were admitted
    // after them (AdmitVisitor), each with the follow facts it was admitted with; a visitor whose stored dialog state cannot be read is
    // remembered as refused (until a new session rebinds the host).
    private readonly List<AreaSpeaker> _speakers;
    private readonly int _ownCount;
    private readonly Dictionary<AreaObjectKey, AreaCompanionFacts> _visitorFacts = [];
    private readonly Dictionary<string, string> _refusedVisitors = new(StringComparer.Ordinal);
    // The inventory host as given (Rebind filters it again for the map).
    private readonly AreaInventoryHost? _givenInventory;
    // ARC-WORLD-043: the speaker whose reaction conversation slot this host opened and has not closed yet.
    private int? _reactionOpen;

    /// <param name="inventory">ARC-UI-004: when it covers this map, negative IN moves the item in the session inventory
    /// (<see cref="SessionDialogInventoryPort"/>); otherwise IN is only recorded in <see cref="AreaConversationState.Items"/>.</param>
    /// <param name="party">ARC-WORLD-016: a speaker listed by <see cref="AreaCompanionRoster"/> talks with the session party
    /// port (JO, WA, UW through <see cref="SessionDialogPartyPort"/> with its measured facts), and its "following" is the
    /// session party standing; other speakers keep the diagnostic follow key.</param>
    /// <param name="content">The game's script content (<see cref="AreaContentRoot.OpenScripts"/>), borrowed; null when it
    /// could not be loaded, and then every talk is <see cref="AreaConversationStartStatus.ContentUnavailable"/> with
    /// <paramref name="contentDetail"/>.</param>
    /// <param name="companions">ARC-WORLD-037: the follow facts of a speaker that can join the party (null when it cannot); by
    /// default the measured roster (<see cref="AreaCompanionRoster.For"/>).</param>
    /// <param name="npcAdvancement">ARC-SCRIPT-016: an NPC's stored advancement for a script's scheme change
    /// (<see cref="AreaScriptHost"/>); null: only the PC's scheme changes.</param>
    /// <param name="npcSheet">ARC-SKILLS-009: an NPC's sheet and effects from its map data, for a script's get skill
    /// (<see cref="AreaScriptHost.SkillLevel"/>); null: an NPC's level is 0.</param>
    public AreaConversationHost(AreaSnapshot snapshot, ScriptContent? content, GameSessionOwner session,
        AreaConversationProfile? profile = null, AreaInventoryHost? inventory = null, bool party = false, string contentDetail = "no script content",
        Func<AreaSpeaker, AreaCompanionFacts?>? companions = null, Func<string, SessionNpcAdvancement?>? npcAdvancement = null,
        Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? npcSheet = null)
        : this(snapshot ?? throw new ArgumentNullException(nameof(snapshot)), new SessionMapId(snapshot.RuntimeMap), FindSpeakers(snapshot), content, session,
            profile, inventory, party, contentDetail, companions, npcAdvancement, npcSheet)
    {
    }

    /// <summary>Test seam: the given speakers instead of the snapshot's dialog NPCs.</summary>
    internal AreaConversationHost(AreaSnapshot snapshot, IReadOnlyList<AreaSpeaker> speakers, ScriptContent? content, GameSessionOwner session)
        : this(snapshot ?? throw new ArgumentNullException(nameof(snapshot)), new SessionMapId(snapshot.RuntimeMap),
            speakers ?? throw new ArgumentNullException(nameof(speakers)), content, session, null, null, false, "no script content", null, null)
    {
    }

    /// <summary>Test seam (ARC-DEV-081): the given speakers listed on <paramref name="shown"/>, a map other than the snapshot's when a test needs
    /// a companion carried to another map, with the party wired as the viewer wires it in map mode.</summary>
    internal AreaConversationHost(AreaSnapshot snapshot, SessionMapId shown, IReadOnlyList<AreaSpeaker> speakers, ScriptContent? content, GameSessionOwner session,
        bool party, AreaInventoryHost? inventory = null, Func<string, SessionNpcAdvancement?>? npcAdvancement = null,
        Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? npcSheet = null,
        Func<AreaSpeaker, AreaCompanionFacts?>? companions = null)
        : this(snapshot ?? throw new ArgumentNullException(nameof(snapshot)), shown, speakers ?? throw new ArgumentNullException(nameof(speakers)), content, session,
            null, inventory, party, "no script content", companions, npcAdvancement, npcSheet)
    {
    }

    private AreaConversationHost(AreaSnapshot snapshot, SessionMapId map, IReadOnlyList<AreaSpeaker> speakers, ScriptContent? content, GameSessionOwner session,
        AreaConversationProfile? profile, AreaInventoryHost? inventory, bool party, string contentDetail,
        Func<AreaSpeaker, AreaCompanionFacts?>? companions, Func<string, SessionNpcAdvancement?>? npcAdvancement,
        Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? npcSheet = null)
    {
        _npcAdvancement = npcAdvancement;
        _npcSheet = npcSheet;
        _companions = companions ?? AreaCompanionRoster.For;
        _snapshot = snapshot;
        _map = map;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _content = content;
        _contentDetail = contentDetail ?? throw new ArgumentNullException(nameof(contentDetail));
        _baseProfile = profile ?? AreaConversationProfile.Diagnostic;
        _inventory = inventory is not null && inventory.Covers(map.RuntimeMap) ? inventory : null;
        _givenInventory = inventory;
        _speakers = [.. speakers];
        _ownCount = _speakers.Count;
        _party = party;
        State = new AreaConversationState(session, map,
            Speakers.Select(speaker => AreaConversationState.EntityId(speaker.Row)).ToArray(), _baseProfile.InitialReaction,
            party ? Speakers.Where(speaker => _companions(speaker) is not null).Select(speaker => speaker.Index).ToHashSet() : null,
            Speakers.Select(speaker => Scope(speaker.Row)).ToArray(), Speakers.Select(speaker => speaker.Row).ToArray());
        Scripts = new AreaScriptHost(session, map, _speakers, State, content, npcAdvancement, npcSheet, _baseProfile);
        Greeters = new AreaGreeters(snapshot, row => new AreaConversationState(session, map, [AreaConversationState.EntityId(row)], _baseProfile.InitialReaction,
            party ? new HashSet<int> { 0 } : null, [Scope(row)], [row]), () => session.Rules.Dialog.AnimalsGreetInWords);
    }

    /// <summary>The shown map: where every speaker's object stands for the scripts and where its own dialog state lives, except a carried
    /// companion's (<see cref="StateMap"/>).</summary>
    public SessionMapId Map => _map;

    /// <summary>
    /// ARC-DEV-081 (MIG5): the map whose entity keys hold <paramref name="speaker"/>'s dialog state (its local flags, script slot, counters
    /// and follow consent): the shown map for its own speakers, a carried companion's home map for a speaker admitted by
    /// <see cref="AdmitVisitor"/> (rows OL31–OL33 of the companion orders study: the original keeps one object wherever it stands; its
    /// state stays on the record's map until the object directory, MIG6).
    /// </summary>
    public SessionMapId StateMap(AreaSpeaker speaker) => State.MapOf(speaker.Index);

    /// <summary>True for a speaker <see cref="AdmitVisitor"/> listed after the map's own: a companion carried here, whose presence is the
    /// viewer's companion group's, not the map's data.</summary>
    public bool IsCarried(AreaSpeaker speaker) => speaker.Index >= _ownCount && speaker.Index < _speakers.Count && ReferenceEquals(_speakers[speaker.Index], speaker)
        && _visitorFacts.ContainsKey(speaker.Row.Key);

    /// <summary>ARC-SCRIPT-4626: true for a speaker <see cref="AdmitCreated"/> listed whose critter the session no longer holds on the shown map
    /// (destroyed, or gone to another map): no talk target any more.</summary>
    public bool IsCreatedGone(AreaSpeaker speaker) =>
        AreaConversationState.EntityId(speaker.Row) is var entity && SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter
        && _session.QueryCreatedObject(entity)?.Map != _map;

    /// <summary>
    /// ARC-SCRIPT-4626: lists a critter the session created on the shown map (a monster generator's copy, a script's critter) as one more speaker
    /// of this host when its row carries a dialog script, as the original's talk click and dialog start never ask where an object came from
    /// (the readings are in docs/research/dialog-triage-4601.md, "#4581"). <paramref name="row"/> is its built row (<see cref="AreaCreatedCritters"/>); its dialog state is kept under
    /// its entity on the shown map. A critter already listed is returned as it is; null for a row with no dialog script, and for one whose stored
    /// dialog state cannot be read (<paramref name="refusal"/> names it that once, as <see cref="AdmitVisitor"/>).
    /// An NPC of the map's own rows that stands in the shown window while its first cell is outside it (<see cref="AreaOutsideBodies"/>) is listed the same way.
    /// </summary>
    public AreaSpeaker? AdmitCreated(AreaObjectRecord row, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(row);
        refusal = null;
        var entity = AreaConversationState.EntityId(row);
        if (_speakers.FirstOrDefault(listed => listed.Row.Key == row.Key) is { } known) return known;
        if (_refusedVisitors.ContainsKey(entity) || SpeakerOf(row, _speakers.Count, ring: true) is not { } speaker) return null;
        try { State.Admit(speaker.Index, entity, Scope(row), _map, _party && _companions(speaker) is not null, row); }
        catch (ArgumentException exception)
        {
            refusal = exception.Message;
            _refusedVisitors[entity] = refusal;
            return null;
        }
        _speakers.Add(speaker);
        return speaker;
    }

    // The NPCs loaded without a dialog script that a scripted start, or a click after a change script gave them one, has listed: speakers from then on until the host is replaced, never for a click, which goes to the greeter as before (RunCore takes it on from there).
    private readonly HashSet<AreaSpeaker> _scriptedTalkers = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The NPC a script's dialog action opens a conversation with: a listed speaker, else an NPC of the shown map (its own, or one the session created there) that holds no dialog script, which is listed now. The original's
    /// dialog start (0x567460) asks nothing about the NPC's scripts. Null for anything else, and for an NPC whose stored dialog state cannot be read.
    /// </summary>
    public AreaSpeaker? ScriptedTalker(ScrObjectRef? npc)
    {
        if (npc is not { } named) return null;
        if (_speakers.FirstOrDefault(listed => AreaConversationState.EntityId(listed.Row) == named.Code) is { } known) return known;
        if (named.Map != _map.RuntimeMap || _refusedVisitors.ContainsKey(named.Code)) return null;
        var row = _snapshot.Objects.FirstOrDefault(o => AreaConversationState.EntityId(o) == named.Code)
            ?? (SessionCreatedObject.KindOf(named.Code) == SessionCreatedKind.Critter ? _givenInventory?.Known(_session, _map.RuntimeMap).Critter(named.Code) : null);
        if (row is null || !AreaGreeters.IsGreeter(row)) return null;
        var speaker = new AreaSpeaker(_speakers.Count, row, 0, row.WorldX!.Value, row.WorldY!.Value);
        try { State.Admit(speaker.Index, named.Code, Scope(row), _map, _party, row); }
        catch (ArgumentException exception)
        {
            _refusedVisitors[named.Code] = exception.Message;
            return null;
        }
        _speakers.Add(speaker);
        _scriptedTalkers.Add(speaker);
        return speaker;
    }

    // The speaker a row is: an NPC with a dialog script (point of slot 31) at a known cell, else null. One of the sectors around a window is asked for by name only (`ring`): it is listed once it stands in the window.
    private static AreaSpeaker? SpeakerOf(AreaObjectRecord row, int index, bool ring = false)
    {
        if (row.Type != 16 || row.Scope != AreaScope.Core && !(ring && row.Scope == AreaScope.Context) || row.WorldX is not { } x || row.WorldY is not { } y) return null;
        return DialogScript(row) is { } script ? new AreaSpeaker(index, row, script, x, y) : null;
    }

    private static int? DialogScript(AreaObjectRecord row)
    {
        var scripts = row.EffectiveFields.SingleOrDefault(field => field.Slot == 31);
        var dialog = scripts?.Elements.SingleOrDefault(element => element.Key == (int)NpcDialogEvent.Dialog);
        return dialog is null || dialog.Words.Count != 3 || dialog.Words[2] is <= 0 or > 99999 ? null : (int)dialog.Words[2];
    }

    /// <summary>Whether the row's dialog point (9) holds a script.</summary>
    internal static bool HasDialogScript(AreaObjectRecord row) => DialogScript(row) is not null;

    /// <summary>
    /// ARC-DEV-081 (MIG5, was ARC-WORLD-048's visitor host): lists a companion carried to the shown map as one more speaker of this host,
    /// after the map's own and the ones admitted before, so the one host talks to every speaker standing here. A companion this host
    /// already lists is returned as it is. The speaker's object stands on the shown map for the scripts and the talk; its dialog
    /// state stays under its entity on <paramref name="template"/>'s home map (<see cref="StateMap"/>), so a talk where it visits reads
    /// and writes the state a talk at home does; JO, WA, UW and LV go through the session party with the template's follow facts. Null
    /// when the host is not party-wired (no companion talks then) or the session's state under the entity cannot be read (a damaged
    /// save): <paramref name="refusal"/> names it that once, and the host keeps refusing it (a later call returns null with no refusal)
    /// until the host is rebound over another session.
    /// </summary>
    public AreaSpeaker? AdmitVisitor(AreaCompanionTemplate template, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(template);
        refusal = null;
        // One object, one speaker: a row of the same entity id counts as listed too (the id, not the row's key, names its dialog state).
        if (_speakers.FirstOrDefault(listed => listed.Row.Key == template.Key || AreaConversationState.EntityId(listed.Row) == template.Entity) is { } known)
        {
            // An NPC a script talked with before it joined the party is the companion from now on.
            if (_party && _scriptedTalkers.Remove(known)) _visitorFacts[known.Row.Key] = template.Facts;
            return known;
        }
        if (!_party) return null;
        if (_refusedVisitors.ContainsKey(template.Entity)) return null;
        var speaker = template.Speaker with { Index = _speakers.Count };
        try { State.Admit(speaker.Index, template.Entity, Scope(speaker.Row), template.Home, row: speaker.Row); }
        catch (ArgumentException exception)
        {
            refusal = exception.Message;
            _refusedVisitors[template.Entity] = refusal;
            return null;
        }
        _speakers.Add(speaker);
        _visitorFacts[template.Key] = template.Facts;
        return speaker;
    }

    // The follow facts of a speaker that can join the party: the ones a carried companion was admitted with, else the host's own rule.
    internal AreaCompanionFacts? FactsOf(AreaSpeaker speaker) =>
        _visitorFacts.TryGetValue(speaker.Row.Key, out var facts) ? AreaWrittenCritterFields.Refresh(_session, speaker.Row, facts) : _companions(speaker);

    /// <summary>True when roster speakers talk through the session party (ARC-WORLD-016).</summary>
    public bool PartyWired => _party;

    /// <summary>
    /// A host over another session (a quick load replaced the area session): same area, content and given profile; the
    /// PC facts follow the new session's hero (ARC-WORLD-027). It starts with no reaction conversation open (ARC-WORLD-043:
    /// the viewer cannot quick-load during a talk, whose panel takes every key).
    /// Throws <see cref="ArgumentException"/> when that session holds dialog values the state ports cannot read.
    /// </summary>
    public AreaConversationHost Rebind(GameSessionOwner session)
    {
        // ARC-DEV-081: the companions carried here are admitted again over the new session when asked (their stored state is read then).
        var host = new AreaConversationHost(_snapshot, _map, _speakers.Take(_ownCount).ToArray(), _content, session, _baseProfile, _givenInventory, _party,
            _contentDetail, _companions, _npcAdvancement, _npcSheet).KeepingGreetingTexts(_greetingTexts);
        // ARC-SCRIPT-050: the shown map's use host still answers the talk's queries (it follows the viewer's session).
        host.Scripts.QueryHost = Scripts.QueryHost;
        host.Scripts.HeroTeleportRefusal = Scripts.HeroTeleportRefusal;
        host.Scripts.RequestHeroTeleport = Scripts.RequestHeroTeleport;
        host.GoldKindSource = GoldKindSource;
        host.NpcName = NpcName;
        host.HeroAttack = HeroAttack;
        host.SpreadOutStart = SpreadOutStart;
        host.HeroAttackAvailable = HeroAttackAvailable;
        host.NpcHostile = NpcHostile;
        host.SpeakerCanSpeak = SpeakerCanSpeak;
        host.HealerHost = HealerHost;
        host.SpellName = SpellName;
        host.KillNpc = KillNpc;
        host.GiveHeroItem = GiveHeroItem;
        host.WorldMapAvailable = WorldMapAvailable;
        host.SpeakerCell = SpeakerCell;
        host.PcArtCode = PcArtCode;
        return host;
    }

    /// <summary>True when negative IN goes to the session inventory.</summary>
    public bool InventoryWired => _inventory is not null;

    /// <summary>The given profile's names, reaction and reach with the PC facts as they are now (<see cref="Pc"/>).</summary>
    public AreaConversationProfile Profile => _baseProfile with { Pc = Pc };

    /// <summary>ARC-WORLD-027: a session with a hero talks with the hero's own gender, intelligence and race, read anew at each use (<see cref="AreaConversationProfile.PcOf"/>).</summary>
    public DialogPcFacts Pc => _baseProfile.PcOf(_session);

    /// <summary>ARC-SCRIPT-2787: where a speaker's shown name comes from for <c>@npcname@</c> (<see cref="AreaDialogNames.NpcNameSource"/>); null: the profile's
    /// placeholder (tests). It also serves the host's script host (a printed line a dialog script floats).</summary>
    public Func<AreaObjectRecord, string?>? NpcName { get => _npcName; set { _npcName = value; Scripts.NpcName = value; } }
    private Func<AreaObjectRecord, string?>? _npcName;

    /// <summary>ARC-SCRIPT-2787 (ledger NM1–NM5): the names a line of <paramref name="speaker"/> prints: the hero's player name and the speaker's shown name.</summary>
    internal DialogSpeakerNames NamesFor(AreaSpeaker speaker) => AreaDialogNames.For(_session, _baseProfile.Names, AreaDialogNames.NpcName(_npcName, speaker.Row));

    /// <summary>The names of a line said to <paramref name="listener"/> (0x416B00, ledger NM1, NM4): <c>@pcname@</c> is the listener's name, read without an observer, so an NPC's is its not-yet-met description
    /// (<see cref="AreaUseScriptHost.LineName(AreaObjectRecord, CritterRecognition, bool)"/> of the shown map's use host); the hero's for the hero, no listener, an unknown object or a host without a name source.</summary>
    internal DialogSpeakerNames NamesFor(AreaSpeaker speaker, string? listener) =>
        ListenerRow(listener) is { } row && Scripts.QueryHost?.Invoke()?.LineName(row, CritterRecognition.NotRecognized, false) is { } name ? NamesFor(speaker) with { PcName = name } : NamesFor(speaker);

    /// <summary>The map's dialog NPCs in object order, then the companions carried here and the created critters listed (<see cref="AdmitVisitor"/>,
    /// <see cref="AdmitCreated"/>) and the NPCs a script started a talk with (<see cref="ScriptedTalker"/>): a speaker's index is its
    /// position, and means something only in this host (its dialog state is indexed by it).</summary>
    public IReadOnlyList<AreaSpeaker> Speakers => _speakers;
    /// <summary>The shown map's NPCs without a dialog script, which answer a talk with the generic greeting (never in <see cref="Speakers"/>).</summary>
    public AreaGreeters Greeters { get; }

    /// <summary>The NPC a click on <paramref name="identity"/> talks to: the present speaker with that key, else the present NPC without a dialog script; null for anything else.</summary>
    public AreaSpeaker? PresentTalker(AreaObjectKey identity, Func<AreaSpeaker, bool> present) =>
        _speakers.FirstOrDefault(candidate => candidate.Row.Key == identity && !_scriptedTalkers.Contains(candidate) && present(candidate)) ?? (GreeterOf(identity) is { } greeter && present(greeter) ? greeter : null);

    /// <summary>The NPC a talk goal's target string names (<paramref name="targetOf"/> gives a speaker's), or null when it is none here (<see cref="AreaGreeters.Talker"/>).</summary>
    public AreaSpeaker? TalkerOf(string target, Func<AreaSpeaker, string> targetOf, Func<AreaSpeaker, bool> present)
    {
        var listed = _speakers.FirstOrDefault(speaker => !_scriptedTalkers.Contains(speaker) && targetOf(speaker) == target);
        return AreaGreeters.Talker(listed, () => Greeters.Named(target) ?? (listed is null ? null : GreeterOf(listed.Row.Key)), present);
    }

    // One of the shown map's rows, or a critter the session created there; the pointer asks for every object under it, so only a created one goes on.
    private AreaSpeaker? GreeterOf(AreaObjectKey identity) => Greeters.Of(identity)
        ?? (identity.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.Source && _givenInventory?.Known(_session, _map.RuntimeMap).Critter("oid:" + identity.ObjectIdSha256) is { } created
            ? Greeters.Of(created) : null);
    /// <summary>The session's global flags: the conversation reads and writes them directly.</summary>
    public IVersionedGlobalFlagOwner GlobalFlags => _session.Flags;
    public AreaConversationState State { get; }

    /// <summary>The map's dialog NPCs in object order (the host's <see cref="Speakers"/>).</summary>
    public static IReadOnlyList<AreaSpeaker> FindSpeakers(AreaSnapshot snapshot)
    {
        var speakers = new List<AreaSpeaker>();
        foreach (var row in snapshot.Objects)
            if (SpeakerOf(row, speakers.Count) is { } speaker) speakers.Add(speaker);
        return speakers.AsReadOnly();
    }

    /// <summary>ARC-WORLD-044: an NPC's origin (field 0x123) and faction (field 0x124), its effective fields' slots 80 and 81;
    /// 0 when absent or not an NPC. They pick the reputation effects of its reaction to the PC.</summary>
    public static (int Origin, int Faction) Scope(AreaObjectRecord row) =>
        row.Type == 16 ? (Field(row, OriginSlot), Field(row, FactionSlot)) : (0, 0);

    /// <summary>ARC-SCRIPT-049: <see cref="Scope(AreaObjectRecord)"/> as it is now (<see cref="ScopeNow"/>).</summary>
    public static (int Origin, int Faction) Scope(AreaObjectRecord row, GameSessionOwner session) =>
        row.Type == 16 ? ScopeNow(session, new SessionMapId(row.Key.RuntimeMap), AreaConversationState.EntityId(row), Scope(row)) : (0, 0);

    /// <summary>ARC-AI-5475: an NPC's origin and faction now, over its map data's <paramref name="loaded"/> ones: the origin a dialog's <c>or</c>
    /// (<see cref="SessionNpcOrigin"/>) and the faction a script's set faction (<see cref="AreaUseScriptHost.FactionProperty"/>) wrote. The one read of both for the
    /// dialog and the AI host, so their reputation sums cannot differ. The records are found by the NPC, so a companion on another map keeps its own.</summary>
    internal static (int Origin, int Faction) ScopeNow(GameSessionOwner session, SessionMapId map, string entity, (int Origin, int Faction) loaded) =>
        (OriginNow(session, map, entity, loaded.Origin), FactionNow(session, map, entity, loaded.Faction));

    /// <summary>The origin of <see cref="ScopeNow"/> (0x45D290).</summary>
    [OriginalFunction(0x45D290, OriginalFunctionScope.Partial)]
    internal static int OriginNow(GameSessionOwner session, SessionMapId map, string entity, int loaded) =>
        session.QueryObjectChange(map, SessionNpcOrigin.Key(entity)) is { } set ? unchecked((int)set) : loaded;

    /// <summary>The faction of <see cref="ScopeNow"/> (0x45D080).</summary>
    [OriginalFunction(0x45D080, OriginalFunctionScope.Partial)]
    internal static int FactionNow(GameSessionOwner session, SessionMapId map, string entity, int loaded) =>
        session.QueryObjectChange(map, MapChangeKey.ForEntity(entity, AreaUseScriptHost.FactionProperty)) is { } set ? unchecked((int)set) : loaded;

    private const int OriginSlot = 80, FactionSlot = 81;

    private static int Field(AreaObjectRecord row, int slot) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == slot) is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= int.MaxValue ? (int)n : 0;

    /// <summary>Chebyshev distance from a world cell to the speaker (at <paramref name="at"/> when given: where a moving
    /// companion stands now, ARC-WORLD-016; its T0 cell otherwise).</summary>
    public static long Distance(AreaSpeaker speaker, long worldX, long worldY, Func<AreaSpeaker, (long X, long Y)>? at = null)
    {
        var (x, y) = at?.Invoke(speaker) ?? (speaker.WorldX, speaker.WorldY);
        return Math.Max(Math.Abs(x - worldX), Math.Abs(y - worldY));
    }

    /// <summary>The nearest speaker within the profile's Chebyshev reach (a project diagnostic rule, not source range),
    /// among those <paramref name="present"/> admits (ARC-WORLD-017: a companion standing on another map is not here).</summary>
    public AreaSpeaker? Nearest(long worldX, long worldY, Func<AreaSpeaker, (long X, long Y)>? at = null, Func<AreaSpeaker, bool>? present = null) => Speakers
        .Where(speaker => !_scriptedTalkers.Contains(speaker) && (present?.Invoke(speaker) ?? true))
        .Select(speaker => (speaker, distance: Distance(speaker, worldX, worldY, at)))
        .Where(item => item.distance <= _baseProfile.Reach)
        .OrderBy(item => item.distance).ThenBy(item => item.speaker.Index)
        .Select(item => item.speaker).FirstOrDefault();

    /// <param name="startRefused">ARC-SCRIPT-1598: the dialog-start callback's refusal test (0x567460: the hero dead or unconscious, the NPC that cannot speak), asked after the run's effects are applied and before the DLG opens, as the
    /// original's dialog action calls the start after its earlier actions; null asks nothing. ARC-SCRIPT-4156 (SU21): the talk request 0x57CC70 asks nothing before the script, so this is the only place of the whole start's refusals (a second dialog and the combat-mode leave too).</param>
    /// <param name="greetingRefused">ARC-SCRIPT-4156 (SU15, 0x4132A0): the can-speak test at flag 0 (with its level-2 interrupt) of the generic greeting of a run-default talk: true gives the empty line; null asks nothing.</param>
    public AreaConversationStart Begin(AreaSpeaker? speaker, CancellationToken token = default, bool deadTarget = false, Func<AreaSpeaker, bool>? startRefused = null,
        Func<AreaSpeaker, bool>? greetingRefused = null)
    {
        SchematicCrafter = null;
        if (speaker is null) return new(AreaConversationStartStatus.NoSpeaker, null, null, "no dialog NPC within reach");
        return Run(speaker, 0, token, deadTarget, startRefused, greetingRefused);
    }

    /// <summary>
    /// ARC-SCRIPT-009: continues the speaker's dialog script after a conversation ended with "return to script"
    /// (<see cref="DialogEndKind.ReturnToScript"/>): line N for a response of −N, the line after the dialog action for
    /// 0. The script may start another conversation, which is returned like <see cref="Begin"/>.
    /// </summary>
    [OriginalFunction(0x568480, OriginalFunctionScope.Partial)]
    public AreaConversationStart Resume(AreaSpeaker speaker, DialogScriptLine line, CancellationToken token = default, Func<AreaSpeaker, bool>? startRefused = null)
    {
        SchematicCrafter = null;
        ArgumentNullException.ThrowIfNull(speaker);
        return Run(speaker, line.Value, token, startRefused: startRefused, afterReply: true);
    }

    /// <summary>
    /// ARC-WORLD-039: runs a deferred SCR call the session's event pass hands over (<see cref="ISessionScriptWorld.RunScriptCall"/>)
    /// through the SCR dispatcher with this area's script host and the session's current rules, and applies its effects.
    /// False, with the reason, when the content is missing or changed, the session refuses an effect,
    /// or the run starts a conversation with an object that is no dialog NPC of this host (nothing is applied); a conversation it starts is <see cref="LastCallDialog"/> (ARC-WORLD-2358).
    /// </summary>
    public bool RunCall(SessionScriptCall call, out string detail)
    {
        ArgumentNullException.ThrowIfNull(call);
        using var _host = ScrRefusalRecord.ForHost("dialog-call");
        Scripts.ResetRejection();
        var ok = RunCallCore(call, out detail);
        // ARC-SCRIPT-3555: a rejection is the host's own (the dispatcher records the failed lines itself).
        if (!ok)
            AreaScriptRefusal.Note(call.Script, ScrPoint.Use, detail, Scripts.LastRefusal);
        return ok;
    }

    private bool RunCallCore(SessionScriptCall call, out string detail)
    {
        LastCallDialog = null;
        if (_content is null) { detail = _contentDetail; return false; }
        if (!_content.VerifySeen()) { detail = "a script or dialog file changed since it was first read"; return false; }
        var result = ScrDispatcher.RunCall(new(call.Script, call.Line, Scripts.Local(call.Triggerer), Scripts.Local(call.Attachee)), Scripts,
            Scripts.RunOptions(Scripts.CallAdmission, out var talkRun));
        LastCall = result;
        try
        {
            if (_content.Changed) { detail = $"script {call.Script}: a script file changed since it was first read"; return false; }
            // ARC-WORLD-2358 (ledger TT20): the dialog action opens the dialog inside the run (0x567460) and ends it, so the conversation is the run's last effect. It goes to an NPC of this host (a speaker of the shown map or a carried companion) or the run
            // is left unapplied whole (what applied at its line stays, Abandon), as a tile script's is (AreaUseScriptHost); the caller opens it after the run applied (LastCallDialog), with the speaker rules of any scripted talk start.
            if (result.Effects.Dialog is { } dialog)
            {
                if (ScriptedTalker(dialog.Npc) is null)
                { detail = $"script {call.Script}: a conversation of script {dialog.Script} with {dialog.Npc?.Code ?? "no NPC"}, which is no dialog NPC here, is not modelled"; return false; }
            }
            // ARC-WORLD-2382: the dialog action stores the run's changed flags or counters into the speaker's use slot (0x447282, point 1); Apply writes it through the shown map's use host, and refuses the run whole where that host cannot place it.
            if (!Scripts.Apply(result.Effects, talkRun, result.StoppedSlot))
            {
                detail = result.Effects.Dialog is not null && result.Effects.Writeback is { Point: ScrPoint.Use }
                    ? $"script {call.Script} {result.Stop}: the session refused its effects (the speaker's use-slot write needs the shown map's use host and an object of it with a use slot)"
                    : $"script {call.Script} {result.Stop}: the session refused its effects";
                return false;
            }
            // The speaker destroyed by this very run has no view to talk in (ARC-SCRIPT-052 for a tile run): the run stands, the conversation is not offered. A destroy applied at its line is not collected here: the viewer's dialog start
            // asks the can-speak rule (destroyed or off, answer 5), which refuses it silently as the original's start does (ledger IAT16).
            LastCallDialog = result.Effects.Dialog is { Npc: { } speaking } start
                && !result.Effects.ObjectStates.Any(r => r.Change == ScrObjectStateChange.Destroy && r.Object == speaking) ? start : null;
            detail = $"script {call.Script} {result.Stop} at SCR line {result.StopLine}" + (LastCallDialog is { } offered ? $": conversation of script {offered.Script} node {offered.Node}" : "");
            return true;
        }
        finally { Scripts.Abandon(talkRun, result.Effects, result.StoppedSlot); }
    }

    /// <summary>ARC-WORLD-2358: the conversation the last applied <see cref="RunCall"/> started with its dialog action (null when it started none); the caller opens it as a scripted talk start (the viewer's <c>BeginScriptedConversation</c>).</summary>
    public ScrDialogStart? LastCallDialog { get; private set; }

    /// <summary>
    /// ARC-WORLD-043: closes the reaction conversation slot a started conversation opened (the original's dialog end, 0x413280,
    /// on every exit: a reply that ends the talk, the player's close, a frontier or failure, teardown, a map change): the
    /// session moves the value to the remembered slot, so the NPC has met the PC and the next talk's ME 1 holds. False when no
    /// slot is open, or when the session refused the end (not expected: the begin already made the record); the refusal is
    /// <see cref="ReactionFailure"/> and the host no longer counts the slot as open (the next begin of that NPC overwrites it).
    /// </summary>
    [OriginalFunction(0x413280, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x5678D0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x5679C0, OriginalFunctionScope.Partial)]
    public bool EndReaction()
    {
        if (_reactionOpen is not { } speaker) { ReactionFailure = GameSessionFailure.None; return false; }
        _reactionOpen = null;
        var ended = State.EndReaction(speaker);
        ReactionFailure = ended.Disposition == GameSessionDisposition.Rejected ? ended.Failure : GameSessionFailure.None;
        return ReactionFailure == GameSessionFailure.None;
    }

    /// <summary>The session's refusal of the last <see cref="EndReaction"/>, else <see cref="GameSessionFailure.None"/>.</summary>
    public GameSessionFailure ReactionFailure { get; private set; }

    /// <summary>The speaker whose reaction conversation slot is open, or null (ARC-WORLD-043).</summary>
    public int? ReactionOpen => _reactionOpen;

    /// <summary>The last deferred call run of <see cref="RunCall"/>.</summary>
    public ScrRunResult? LastCall { get; private set; }

    /// <summary>The last dialog script run of <see cref="Begin"/> or <see cref="Resume"/> (outcome, stop, trace).</summary>
    public ScrRunResult? LastRun { get; private set; }

    /// <summary>ARC-DEV-304 (SU15): whether the speaker's dialog script lets a dead NPC run its own dialog: its file has the death-speech flag 0x8, or the session's rules let it speak without
    /// (<see cref="ScrDispatcher.SpeaksWhenDead"/>); else point 9 of a dead NPC runs default. Null when the script cannot be read.</summary>
    public bool? DeathSpeech(AreaSpeaker speaker)
    {
        ArgumentNullException.ThrowIfNull(speaker);
        // The live dialog slot, as the dispatcher reads it (the session's script change over the map data's).
        if (_content is null || Scripts.Slot(Scripts.Object(speaker), ScrPoint.Dialog) is not { } slot) return null;
        return _content.Script(slot.Script).Program is { } program ? ScrDispatcher.SpeaksWhenDead(slot.Script, program, _session.Rules.Scripts) : null;
    }

    /// <summary>The dispatcher's host over this area and session.</summary>
    public AreaScriptHost Scripts { get; }

    // Talk request and resumption run SAP_DIALOG through the SCR dispatcher (ARC-SCRIPT-009): run default is the
    // original's generic greeting (not modelled here), a dialog action starts the DLG of the run's script.
    private AreaConversationStart Run(AreaSpeaker speaker, int line, CancellationToken token, bool deadTarget = false, Func<AreaSpeaker, bool>? startRefused = null,
        Func<AreaSpeaker, bool>? greetingRefused = null, bool afterReply = false)
    {
        using var _host = ScrRefusalRecord.ForHost("dialog");
        var before = LastRun;
        Scripts.ResetRejection();
        var start = RunCore(speaker, line, token, deadTarget, startRefused, greetingRefused, afterReply);
        // ARC-SCRIPT-3555: the host's own rejections (the dispatcher records the failed lines itself).
        var ran = ReferenceEquals(LastRun, before) ? null : LastRun;
        if (start.Status is AreaConversationStartStatus.ScriptEffectsRejected
                or AreaConversationStartStatus.SourceChanged or AreaConversationStartStatus.ContentUnavailable
            || start.Status == AreaConversationStartStatus.EntryNotAdmitted)
            AreaScriptRefusal.Note(ran?.Script ?? 0, ScrPoint.Dialog, $"{start.Status}: {start.Detail}", start.Status == AreaConversationStartStatus.ScriptEffectsRejected ? Scripts.LastRefusal : null);
        return start;
    }

    private AreaConversationStart RunCore(AreaSpeaker speaker, int line, CancellationToken token, bool deadTarget, Func<AreaSpeaker, bool>? startRefused,
        Func<AreaSpeaker, bool>? greetingRefused, bool afterReply)
    {
        token.ThrowIfCancellationRequested();
        // ARC-WORLD-043: a talk whose end the caller missed is ended before any script runs, as the original ends a dialog
        // before the caller's script continues.
        EndReaction();
        if (_content is null) return new(AreaConversationStartStatus.ContentUnavailable, null, speaker, _contentDetail);
        // ARC-SCRIPT-011: one content never mixes two versions of a file; every file read before is checked again, and once
        // one changed nothing more runs from it.
        if (!_content.VerifySeen()) return new(AreaConversationStartStatus.SourceChanged, null, speaker, "a script or dialog file changed since it was first read");
        // A click on an NPC a change script gave a dialog script since it was loaded: its script talks as that NPC, so it needs a place of its own in State (a greeter's index is 0 whoever it is).
        if (Greeters.Holds(speaker) && Scripts.Slot(Scripts.Object(speaker), ScrPoint.Dialog) is { Script: > 0 } given)
        {
            if (ScriptedTalker(Scripts.Object(speaker)) is not { } own)
                return new(AreaConversationStartStatus.EntryNotAdmitted, null, speaker, $"script {given.Script}: the stored dialog state of the NPC it was given to cannot be read");
            speaker = own;
        }
        var slot = AreaScriptHost.LoadedSlot(speaker);
        // An NPC without a dialog script has no slot to bind, and its index is not one of State's.
        if (!Greeters.Holds(speaker)) State.Bind(speaker.Index, slot?.LocalFlags ?? 0, slot?.Counters ?? 0);
        var result = ScrDispatcher.RunObject(new(ScrPoint.Dialog, Scripts.Object(speaker), Scripts.Pc, null, line), Scripts,
            Scripts.RunOptions(Scripts.RunAdmission, out var talkRun) with { AfterReply = afterReply });
        LastRun = result;
        try
        {
            if (_content.Changed) return new(AreaConversationStartStatus.SourceChanged, null, speaker, $"script {result.Script}: a script file changed since it was first read");
            // The DLG is read before any effect is applied, so a changed dialog file applies nothing; a DLG that is missing or
            // unreadable leaves the script's effects applied, as they were before ARC-SCRIPT-011.
            (AreaConversationStartStatus Status, DlgDocument? Document, string Detail) loaded = (AreaConversationStartStatus.DialogResourceMismatch, null, "no dialog action");
            // ARC-AI-1320 (GT122): a dead talk target never starts the dialog (0x567460 refuses silently): the script's effects apply, the dialog is not read and not opened.
            if (deadTarget && result.Effects.Dialog is not null)
            {
                token.ThrowIfCancellationRequested();
                return Scripts.Apply(result.Effects, talkRun, result.StoppedSlot)
                    ? new(AreaConversationStartStatus.DialogRefused, null, speaker, $"script {result.Script} {result.Stop}: the dialog of a dead target is refused")
                    : new(AreaConversationStartStatus.ScriptEffectsRejected, null, speaker, $"script {result.Script} {result.Stop}: the session refused its effects");
            }
            if (result.Effects.Dialog is { } requested)
            {
                // ARC-DATA-022: the session's current rules choose the data fixes, read at this decision.
                loaded = AreaScriptHost.LoadDialog(_content, requested.Script, requested.Node, _session.Rules.Data);
                if (loaded.Status == AreaConversationStartStatus.SourceChanged) return new(loaded.Status, null, speaker, loaded.Detail);
            }
            token.ThrowIfCancellationRequested();
            // ARC-SCRIPT-2760 (0x447220 case 4 -> 0x567460, ledger X11): the dialog action's attachee is the NPC the conversation opens with, which is the NPC whose script ran the action. A resumed
            // script that called another NPC's dialog point (Virgil's whisper at the Crash Site: the agent's 1714 calls Virgil's point 9) opens with that NPC, not with the one whose conversation just
            // closed; the resume that follows then runs the new speaker's slot. A named attachee that is no speaker of this host leaves the run unapplied whole (as RunCall's), none keeps the caller's.
            var talker = speaker;
            if (result.Effects.Dialog is { Npc: { } named })
            {
                if (named.Code == AreaConversationState.EntityId(speaker.Row)) talker = speaker;
                else if (ScriptedTalker(named) is not { } found)
                    return new(AreaConversationStartStatus.EntryNotAdmitted, null, speaker, $"script {result.Script}: a conversation of script {result.Effects.Dialog.Script} with {named.Code}, which is no dialog NPC of this host, is not modelled");
                else talker = found;
            }
            if (!Scripts.Apply(result.Effects, talkRun, result.StoppedSlot))
                return new(AreaConversationStartStatus.ScriptEffectsRejected, null, speaker, $"script {result.Script} {result.Stop}: the session refused its effects");
            if (result.Effects.Dialog is not { } dialog)
                return line != 0 && result.Stop == ScrStop.NoScript
                    ? new(AreaConversationStartStatus.ScriptRemoved, null, speaker, "the dialog slot holds no script: nothing to resume")
                    : result.Outcome == ScrOutcome.RunDefault
                    ? (deadTarget ? new(AreaConversationStartStatus.GenericGreeting, null, speaker, $"script {result.Script?.ToString() ?? "none"} {result.Stop}: run default (a dead target: the empty line)") : GenericGreeting(speaker, line, result, greetingRefused))
                    : new(AreaConversationStartStatus.ScriptEnded, null, speaker, $"script {result.Script} {result.Stop} at SCR line {result.StopLine}: skip default");
            // ARC-SCRIPT-1598 (X11, SU11): the dialog action stores the slot and then calls the start (0x567460), which refuses a dead or unconscious PC and an NPC that cannot speak (a damage action of the same run may have
            // killed either): silent, the run's earlier effects stay.
            if (startRefused?.Invoke(talker) == true) return new(AreaConversationStartStatus.DialogStartRefused, null, talker, $"script {result.Script}: the dialog start refused after the run's effects");
            if (loaded.Status != AreaConversationStartStatus.Started) return new(loaded.Status, null, talker, loaded.Detail);
            // The new speaker's local flags and counters (its dialog slot, as the run's call left them) are the ones the DLG's LF and LC read.
            if (!ReferenceEquals(talker, speaker) && WithoutSlot(talker, dialog, loaded.Document!) is { } withoutSlot) return withoutSlot;
            if (!ReferenceEquals(talker, speaker)) State.Bind(talker.Index, AreaScriptHost.LoadedSlot(talker)?.LocalFlags ?? 0, AreaScriptHost.LoadedSlot(talker)?.Counters ?? 0);
            var opened = Open(talker, dialog, loaded.Document!);
            // ARC-SCRIPT-3250 (ledger TG10, inferred from 0x567460 -> 0x412FD0 and 0x441980, not run): the talk opens inside the dialog action, so the first NPC line's action string has run
            // by the time the run ends; the run's end store (a changed working copy of the point-9 attachment, the NPC's own) then lies over the flags and counters that string wrote.
            // The first replies' conditions were read before it, from the slot the line's action left.
            // ARC-SCRIPT-5301 (owner decision 2026-12-22): a gameplay bug, so Steamwoven keeps the line's writes (ScrRuleProfile.DialogEndStoreOverwritesFirstLine).
            if (_session.Rules.Scripts.DialogEndStoreOverwritesFirstLine && opened.Status == AreaConversationStartStatus.Started && dialog.Point == ScrPoint.Dialog && ReferenceEquals(talker, speaker)
                && result.Effects.Writeback is { Source: ScrSource.Object, Point: ScrPoint.Dialog, Attachee: { } own } end && own.Code == AreaConversationState.EntityId(speaker.Row))
                Scripts.StoreRunSlotAfterDialog(end);
            return opened;
        }
        finally { Scripts.Abandon(talkRun, result.Effects, result.StoppedSlot); }
    }

    // ARC-DEV-324 (B24, GT219): a talk request whose dialog point ran default shows the generic greeting: the greeting builder's line over the NPC as a floating line (0x57CC70
    // calls 0x5681C0, which builds the text with 0x4132A0), no window. A resumed dialog script (line != 0) is no talk request and says nothing.
    [OriginalFunction(0x5681C0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x57CC70, OriginalFunctionScope.Partial)]
    private AreaConversationStart GenericGreeting(AreaSpeaker speaker, int line, ScrRunResult result, Func<AreaSpeaker, bool>? refused)
    {
        var detail = $"script {result.Script?.ToString() ?? "none"} {result.Stop}: run default";
        if (line != 0) return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + " (a resumed script: no greeting)");
        // The state the greeting's facts read holds this host's speakers and greeters only.
        if (!Speakers.Contains(speaker) && !Greeters.Holds(speaker)) return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + " (not a speaker of this host: nothing said)");
        if (refused?.Invoke(speaker) == true) return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + " (the NPC cannot speak: the empty line)", EmptyLine: true);
        DialogGenericGreetingResult said;
        try
        {
            var greeting = Greeting(speaker);
            if (greeting is null) return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + " (the generic greeting's texts did not load: nothing said)");
            said = DialogGenericGreeting.Say(greeting, new DialogReactionQuery(AreaConversationState.Npc(speaker.Index), AreaConversationState.PcParticipant), NamesFor(speaker),
                DialogTextEncoding.Windows1252, DialogConversationOptions.HardMaxTextBytes);
        }
        // The greeting is a courtesy of the talk, not its gate: a texts, facts or session failure says nothing and never escapes the host (typed failure at the boundary).
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + $" (the generic greeting failed: {exception.GetType().Name}: nothing said)");
        }
        if (said.Status != DialogGenericGreetingStatus.Said) return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + $" (the generic greeting says nothing: {said.Status})");
        Scripts.Float(Scripts.Object(speaker), said.Text);
        return new(AreaConversationStartStatus.GenericGreeting, null, speaker, detail + $" (the generic greeting: {said.Origin!.Kind} {said.Origin.Number})", GreetingLine: said.Text);
    }

    /// <summary>
    /// ARC-AI-1527 (FR-DIALOG-003, VB4-1, VB4-2, VB4-4): a follower's comment line (the combat taunt 0x413F50, the upset line 0x414370, the near-death line 0x414490): a random line of <paramref name="lines"/> of the plain NPC files,
    /// the speaker's own override line first (<see cref="DialogFollowerComment.Say"/>), floated over the speaker as a script's float line (<see cref="AreaScriptHost.TakeFloats"/>, the original's callback 0x5F8488). The
    /// text is read from the player's generated files and never stored. Returns the line said, or null when nothing was said (a speaker this host does not hold, texts that did not load, a range without an entry, a refused roll).
    /// The line's voice rides with it (<see cref="AreaSaidLine.Voice"/>, the override record's, else -1); the viewer plays it. The can-speak test is the caller's. ARC-UI-2079 (ledger TB28): <paramref name="listener"/> is the object the speech display turns the speaker to (an entity code; the PC by default, as for a follower's comment;
    /// null: none).
    /// </summary>
    public AreaSaidLine? SayFollowerLine(AreaSpeaker speaker, LoyaltyLines lines, string? listener = AreaScriptHost.PcCode)
    {
        var facts = ListenerFacts(listener);
        var said = SayLine(speaker, (greeting, query) => DialogFollowerComment.Say(greeting, query, lines.First, lines.Last, NamesFor(speaker, listener), DialogTextEncoding.Windows1252,
            DialogConversationOptions.HardMaxTextBytes, null), facts, listener is null ? null : facts.Gender);
        if (said is not null) Scripts.Float(Scripts.Object(speaker), said.Text, listener is null ? null : Scripts.Entity(listener));
        return said;
    }

    /// <summary>
    /// ARC-UI-1740 (0x418780 behind the phrase generators 0x414020 and its twins): a random line of <paramref name="lines"/> of the plain NPC files for the
    /// speaker, its own override line first, as <see cref="SayFollowerLine"/> reads it but not floated: the barter window prints it on its quote line. The
    /// text is read from the player's generated files and never stored. Returns null when nothing can be said (a speaker this host does not hold, texts that
    /// did not load, a range without an entry, a refused roll). The line pick draws one random number of the session generator. ARC-UI-1765: <paramref name="price"/> fills the line's first <c>%d</c>.
    /// </summary>
    public string? PickLine(AreaSpeaker speaker, LoyaltyLines lines, int? price = null) =>
        SayLine(speaker, (greeting, query) => DialogFollowerComment.Say(greeting, query, lines.First, lines.Last, NamesFor(speaker), DialogTextEncoding.Windows1252,
            DialogConversationOptions.HardMaxTextBytes, price))?.Text;

    /// <summary>
    /// ARC-UI-1765 (0x413910 → 0x418480): the speaker's class line of <paramref name="group"/> (the item identify and repair windows' "no money" line is group 2000), its own override line first
    /// (<see cref="DialogFollowerComment.SayClass"/>), not floated; same rules and failures as <see cref="PickLine"/>.
    /// </summary>
    public string? PickClassLine(AreaSpeaker speaker, int group) =>
        SayLine(speaker, (greeting, query) => DialogFollowerComment.SayClass(greeting, query, group, NamesFor(speaker), DialogTextEncoding.Windows1252, DialogConversationOptions.HardMaxTextBytes))?.Text;

    /// <summary>
    /// ARC-UI-2085: the speaker's race line of <paramref name="group"/> (the curse order's insult is group 1000, the builder 0x413D40 over the race generator), its own override line first (<see cref="DialogFollowerComment.SayRace"/>),
    /// floated over the speaker toward <paramref name="listener"/> as <see cref="SayFollowerLine"/> floats a range. Returns the line said, or null when nothing was said (a speaker this host does not hold, texts that did not load,
    /// a refused roll). The can-speak test is the caller's.
    /// </summary>
    [OriginalFunction(0x413D40, OriginalFunctionScope.Partial)]
    public AreaSaidLine? SayRaceLine(AreaSpeaker speaker, int group, string? listener = AreaScriptHost.PcCode)
    {
        var facts = ListenerFacts(listener);
        var said = SayLine(speaker, (greeting, query) => DialogFollowerComment.SayRace(greeting, query, group, NamesFor(speaker, listener), DialogTextEncoding.Windows1252, DialogConversationOptions.HardMaxTextBytes),
            facts, listener is null ? null : facts.Gender);
        if (said is not null) Scripts.Float(Scripts.Object(speaker), said.Text, listener is null ? null : Scripts.Entity(listener));
        return said;
    }

    // ARC-AI-2114 (0x418780), ARC-AI-2555: the line's listener facts when the listener is an NPC of this map (its gender and race, from its written fields): a speaker of this host or any other object row of the map's
    // snapshot (the leader NPC of the near-death line is no dialog speaker; the original reads the listener object's own stat 26), else ARC-WORLD-5877 a companion carried here or a created critter; the PC's for an object nobody knows.
    private DialogPcFacts ListenerFacts(string? listener) =>
        ListenerFactsOf(listener, Pc, entity => ListenerRow(entity) is { } other ? AreaWrittenCritterFields.Read(_session, other) : null);

    // The object row of an NPC listener; null for the hero, no listener and an object nobody knows.
    private AreaObjectRecord? ListenerRow(string? listener) => listener is null || listener == AreaScriptHost.PcCode ? null
        : Speakers.FirstOrDefault(candidate => AreaConversationState.EntityId(candidate.Row) == listener)?.Row
            ?? _snapshot.Objects.FirstOrDefault(row => AreaConversationState.EntityId(row) == listener)
            ?? _givenInventory?.Known(_session, _map.RuntimeMap).Critter(listener);

    /// <summary>ARC-AI-2114: the facts of a line's listener: the PC's for the hero, none, or an object whose fields <paramref name="fieldsOf"/> cannot give; an NPC's own (<see cref="AreaGreeting.ListenerFacts"/>) otherwise.</summary>
    public static DialogPcFacts ListenerFactsOf(string? listener, DialogPcFacts pc, Func<string, CombatFields?> fieldsOf)
    {
        ArgumentNullException.ThrowIfNull(pc); ArgumentNullException.ThrowIfNull(fieldsOf);
        return listener is null || listener == AreaScriptHost.PcCode ? pc : AreaGreeting.ListenerFacts(fieldsOf(listener)) ?? pc;
    }

    private AreaSaidLine? SayLine(AreaSpeaker speaker, Func<AreaGreeting, DialogReactionQuery, DialogGenericGreetingResult> say, DialogPcFacts? listener = null, DialogPcGender? gender = null)
    {
        ArgumentNullException.ThrowIfNull(speaker);
        if (!Speakers.Contains(speaker)) return null;
        DialogGenericGreetingResult said;
        var voice = -1;
        try
        {
            var greeting = Greeting(speaker, listener);
            if (greeting is null) return null;
            said = say(greeting, new DialogReactionQuery(AreaConversationState.Npc(speaker.Index), AreaConversationState.PcParticipant));
            voice = greeting.OverrideVoice(said.Origin);
        }
        // A comment is a courtesy of the fight, not its gate: a texts, facts or session failure says nothing and never escapes the host (typed failure at the boundary).
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
        return said.Status == DialogGenericGreetingStatus.Said ? new AreaSaidLine(said.Text, voice, gender) : null;
    }

    /// <summary>
    /// ARC-SCRIPT-046: opens the conversation a tile script, or a script it called, asked for with its dialog action (0x447282: the DLG
    /// of the running script at the action's node, the PC with the action's attachee): <paramref name="speaker"/> is that attachee and
    /// the run's effects are applied already (<see cref="AreaUseScriptHost.RunPlaced"/>), so no dialog script runs.
    /// ARC-SCRIPT-2961 (ledger TG10): the DLG's LF and LC read and write the speaker's dialog slot (point 9) whichever script or point started the
    /// talk (the action side and the condition side both pass attachment point 9), so a start at another point uses the same state
    /// as a talk's; the dialog action's own store went to the attachment of the run's point (X11, <see cref="AreaScriptHost.Apply"/>). A speaker
    /// whose live dialog slot holds no script makes lf and lc do nothing and read false and 0, which the state does not model (KC3): such a
    /// start is refused (<see cref="AreaConversationStartStatus.EntryNotAdmitted"/>) when it can come to an LF or LC operation (<see cref="DialogSlotUse"/>). A "return to
    /// script" end resumes the speaker's dialog slot as a talk's does (<see cref="Resume"/>: the original runs point 9 of the NPC at the reply's
    /// line, or the held line + 1 where the line is the dialog action's own line in the script that started the talk, ledger TG10).
    /// </summary>
    public AreaConversationStart BeginScripted(AreaSpeaker speaker, ScrDialogStart dialog, CancellationToken token = default)
    {
        SchematicCrafter = null;
        ArgumentNullException.ThrowIfNull(speaker); ArgumentNullException.ThrowIfNull(dialog);
        token.ThrowIfCancellationRequested();
        EndReaction();
        if (_content is null) return new(AreaConversationStartStatus.ContentUnavailable, null, speaker, _contentDetail);
        if (!_content.VerifySeen()) return new(AreaConversationStartStatus.SourceChanged, null, speaker, "a script or dialog file changed since it was first read");
        var slot = AreaScriptHost.LoadedSlot(speaker);
        State.Bind(speaker.Index, slot?.LocalFlags ?? 0, slot?.Counters ?? 0);
        var loaded = AreaScriptHost.LoadDialog(_content, dialog.Script, dialog.Node, _session.Rules.Data);
        if (loaded.Status != AreaConversationStartStatus.Started) return new(loaded.Status, null, speaker, loaded.Detail);
        if (WithoutSlot(speaker, dialog, loaded.Document!) is { } refused) return refused;
        token.ThrowIfCancellationRequested();
        return Open(speaker, dialog, loaded.Document!);
    }

    /// <summary>ARC-SCRIPT-5363: a scripted start over a DLG the caller holds instead of the content's file, for the generated dialog walk (docs/workflow/completability-checks.md); everything after the read is
    /// <see cref="BeginScripted"/>'s. The start node must be an NPC record of <paramref name="document"/>, or the conversation fails at its entry.</summary>
    internal AreaConversationStart BeginDocument(AreaSpeaker speaker, ScrDialogStart dialog, DlgDocument document)
    {
        SchematicCrafter = null;
        ArgumentNullException.ThrowIfNull(speaker); ArgumentNullException.ThrowIfNull(dialog); ArgumentNullException.ThrowIfNull(document);
        EndReaction();
        var slot = AreaScriptHost.LoadedSlot(speaker);
        State.Bind(speaker.Index, slot?.LocalFlags ?? 0, slot?.Counters ?? 0);
        return Open(speaker, dialog, document);
    }

    // The refusal of a talk that can come to an LF or LC of a speaker whose live dialog slot holds no script (KC3, DialogSlotUse); null admits it. A start from the dialog point has the slot it ran from, except for an NPC loaded without one.
    private AreaConversationStart? WithoutSlot(AreaSpeaker speaker, ScrDialogStart dialog, DlgDocument document) =>
        (dialog.Point != ScrPoint.Dialog || !HasDialogScript(speaker.Row)) && Scripts.Slot(Scripts.Object(speaker), ScrPoint.Dialog) is not { Script: > 0 } && DialogSlotUse.Reaches(document, dialog.Node)
            ? new(AreaConversationStartStatus.EntryNotAdmitted, null, speaker, $"script {dialog.Script}: the conversation from node {dialog.Node} reads local flags or counters of a speaker with no dialog script (not modelled)")
            : null;

    [OriginalFunction(0x412FD0, OriginalFunctionScope.Partial)]
    private AreaConversationStart Open(AreaSpeaker speaker, ScrDialogStart dialog, DlgDocument document)
    {
        var participants = new DialogParticipants(new DialogId(dialog.Script), AreaConversationState.PcParticipant, AreaConversationState.Npc(speaker.Index));
        var party = PartyPort(speaker);
        // ARC-WORLD-043: the original starts the reaction conversation before the dialog's first NPC line and action (0x412FD0).
        if (State.BeginReaction(speaker.Index).Disposition == GameSessionDisposition.Rejected)
            return new(AreaConversationStartStatus.ReactionRejected, null, speaker, $"script {dialog.Script}: the session refused the NPC's reaction conversation");
        _reactionOpen = speaker.Index;
        var greeting = Greeting(speaker);
        var conversation = DialogConversation.Start(document,
            new DialogConversationRequest(new DialogNodeId(dialog.Node), participants, new DialogScriptLine(dialog.Line), new DialogPcSource(() => Pc), NamesFor(speaker)),
            new DialogConversationPorts(State, State, _session.Flags, State, party, InventoryPort(), State,
                // ARC-SKILLS-004: the skill gates read the session hero; the diagnostic PC has no skills, so they stay unadmitted.
                _session.QueryHero() is null ? null : new SessionDialogSkillPort(_session, AreaConversationState.PcParticipant, () => AreaEducator.Teach(_session, _npcSheet)), State,
                // ARC-WORLD-054: FP gives the session hero a fate point; without a hero it stays unadmitted.
                _session.QueryHero() is null ? null : new SessionDialogFatePort(_session, AreaConversationState.PcParticipant),
                // ARC-WORLD-044: RP reads and changes the session PC's reputations.
                new SessionDialogReputationPort(_session, AreaConversationState.PcParticipant),
                // ARC-TECHNOLOGY-006: SU asks for the schematic window with the speaker as crafter; the host opens it once the talk ended.
                new SchematicPort(this),
                // ARC-WORLD-058: an NPC g: greeting, when the module's greeting texts load.
                greeting,
                // ARC-UI-050: a b: reply asks for the barter window with the speaker as merchant; it needs the session hero.
                _session.QueryHero() is null ? null : new BarterPort(this),
                // ARC-DEV-152: gv, pv and pf read and write the session's global variables and the hero's variables and flags; with the
                // diagnostic PC (no hero) the PC cells read 0 and a PC write is ignored (SA14), the global variables work as with a hero.
                new SessionDialogScriptStorePort(_session, AreaConversationState.PcParticipant),
                // ARC-DEV-178: xp gives the session hero the experience of a quest experience level; the award's follower steps are the host's
                // (TakeAwards), as for a completed quest. Without a hero or the experience tables it stays unadmitted, as before.
                _session.QueryHero() is null || _session.Experience is null ? null : new SessionDialogExperiencePort(_session, AreaConversationState.PcParticipant, State.AddAward),
                // ARC-DEV-179: $$ reads and moves the hero's and the followers' gold and the speaker's; it needs the session hero and the inventory
                // wiring (the NPCs' piles live in the map seeds); without them it stays unadmitted.
                _session.QueryHero() is null || _inventory is null ? null
                    : _inventory.GoldDialogPort(_session, SpeakerEntity, GoldKindSource?.Invoke() ?? new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0),
                        _session.Rules.Dialog.ShortPayerPaysNothing),
                // ARC-DEV-180: qu, qa and qb read the quest log the QU action writes (the session's, which has the one PC).
                new SessionDialogQuestPort(_session, AreaConversationState.PcParticipant),
                // ARC-DEV-190: co runs the attack event of the hero on the speaker through the viewer's AI host; without that host (no AI) it stays unadmitted.
                HeroAttack is null || HeroAttackAvailable?.Invoke() == false ? null : new CombatPort(this),
                // ARC-DEV-191: ss reads and raises the game's story state, ar asks the session's known areas (the set mm writes), ia the area of the PC's map.
                new SessionDialogStoryPort(_session, AreaConversationState.PcParticipant),
                new SessionDialogAreaPort(_session, AreaConversationState.PcParticipant),
                // The map's area is answered by the shown map's use host (map mode only; the PC and its map do not change during a talk); without an answer ia stays unadmitted.
                Scripts.PcMapArea() is null ? null : new MapAreaPort(this),
                // ARC-DEV-192: ch, pe, le, al, ma, ta and na read the session hero's stats; the diagnostic PC has none, so they stay unadmitted.
                _session.QueryHero() is null ? null : new SessionDialogStatPort(_session, AreaConversationState.PcParticipant),
                // ARC-DEV-193, ARC-AI-5477: the hostile check of the dialog start and of the reply step after an action string; without the AI host (no AI) the check is not made.
                NpcHostile is null || HeroAttackAvailable?.Invoke() == false ? null : new HostilePort(this),
                // ARC-DEV-194: in and ni read the item lists of the hero, its followers, the speaker and the speaker's substitute container; they need the session hero and the inventory wiring.
                _session.QueryHero() is null || _inventory is null ? null : _inventory.ItemHoldDialogPort(_session, SpeakerEntity),
                // ARC-DEV-199: the non-negative IN action hands the hero's item to the speaker; it needs the same wiring.
                _session.QueryHero() is null || _inventory is null ? null : _inventory.TakeItemDialogPort(_session, SpeakerEntity),
                // ARC-DEV-195: fo and wt read the speaker's party record, wa, lv, so and sc change it (a wait gets the roster's timer facts); the session party needs no hero.
                CompanionPort(speaker),
                // ARC-DEV-196: lc reads and writes the speaker's dialog-attachment counters, kept beside its local flags.
                State,
                // ARC-DEV-197: sc reads the session hero's college ranks; the diagnostic PC has no spell book, so it stays unadmitted.
                _session.QueryHero() is null ? null : new SessionDialogCollegePort(_session, AreaConversationState.PcParticipant),
                // ARC-DEV-227: pa reads the name and the mind-controlled flag of the hero's followers from their stored records (the inventory wiring's resolver, a travelling companion's home map included).
                _inventory is null ? null : new SessionDialogFollowerNamePort(_session, AreaConversationState.PcParticipant, FollowerFacts),
                // ARC-DEV-227: nk kills the speaker with no killer; the viewer supplies the kill (none without it: the action stays unadmitted).
                KillNpc is null ? null : new KillPort(this),
                // ARC-UI-088: the c-e window (the speaker's character sheet) opens once the talk ended; the item windows (ii, ri) are not built, so their replies stay
                // blocked (ARC-DEV-229). ARC-DEV-230: np queues a newspaper issue in the session's queue, or sets the speaker's origin.
                _session.QueryHero() is null ? null : new WindowPort(this),
                new NewspaperPort(_session),
                new OriginPort(this),
                // ARC-SCRIPT-1150: the t: reply's skill menu names the skills from skill.mes and reads the hero's own gold; it needs the hero and the texts.
                _session.QueryHero() is null || _greetingTexts?.Skills is null ? null
                    : new SessionDialogTrainerPort(_session, AreaConversationState.PcParticipant, skill => _greetingTexts.SkillName(skill)),
                // ARC-SCRIPT-1304: the paid r: rumor reads the hero's own gold.
                _session.QueryHero() is null ? null : new SessionDialogPursePort(_session, AreaConversationState.PcParticipant),
                // ARC-SCRIPT-1358: an l: reply asks for the world map once the talk ended; the viewer says whether it has one (map mode) and opens it.
                WorldMapAvailable?.Invoke() == true ? new WorldMapPort(this) : null,
                // ARC-SCRIPT-1532: a q: reply picks its record from the module's quest rules table; without the table the reply stays a frontier.
                QuestReplies: _greetingTexts?.QuestReplies is { } questReplies ? new QuestReplyPort(questReplies) : null,
                // ARC-SCRIPT-1533: the d: and x: replies read the area names and locations of the module's area table and where the speaker stands.
                Directions: _greetingTexts?.Areas is { } areaTable ? new AreaDialogDirections(areaTable, speaker, SpeakerCell) : null,
                // ARC-SCRIPT-1732: the h: reply's healer menu reads the speaker's college rank and heal skill from the shown map's AI host and starts the service or the spell there;
                // without that host, the hero, or the skill and spell texts the reply stays blocked.
                Healer: _session.QueryHero() is null || _greetingTexts?.Skills is null || HealerHost?.Invoke() is not { } healerAi || healerAi.HealerFacts(AreaConversationState.EntityId(speaker.Row)) is null ? null
                    : new HealerPort(this, healerAi, AreaConversationState.EntityId(speaker.Row), AreaConversationState.Npc(speaker.Index)),

                // ARC-UI-1739: the p: reply reads the session's issue queue and the newspaper file's headlines, and gives the printed issue through the viewer's item maker.
                NewspaperStand: _greetingTexts?.Written is { } written && GiveHeroItem is not null && _session.QueryHero() is not null ? new NewspaperStandPort(this, written) : null,
                // A picked reply first asks whether the speaker can still speak.
                Speech: SpeakerCanSpeak is null ? null : new SpeechPort(this)));
        // 0x567460: the uncovering of both sides stands behind the return of a start that ended on the NPC's last line (state 4: the hostile answer of 0x412FD0, a greeting that refuses or only floats a line), so such a talk leaves everybody hidden.
        if (!AreaConversationText.EndsWithNpcLine(conversation)) State.EndConcealment(speaker.Index);
        return new(AreaConversationStartStatus.Started, conversation, speaker, $"script {dialog.Script} SCR line {dialog.Line} -> DLG node {dialog.Node}", party,
            document, dialog.Script) { Greeting = greeting };
    }

    /// <summary>ARC-WORLD-058: the module's greeting texts, read through the script content's stack at the first conversation
    /// of this host (a <see cref="Rebind"/> keeps them); null before.</summary>
    public AreaGreetingTexts? GreetingTexts { get => _greetingTexts; internal set => _greetingTexts = value; }

    private AreaGreetingTexts? _greetingTexts;

    private AreaConversationHost KeepingGreetingTexts(AreaGreetingTexts? texts) { _greetingTexts = texts; return this; }

    // The greeting port of a speaker, or null (a g: node then stays a frontier) when the texts did not load.
    private AreaGreeting? Greeting(AreaSpeaker speaker, DialogPcFacts? listener = null)
    {
        _greetingTexts ??= AreaGreetingTexts.Load(_content!.Plan);
        if (_greetingTexts.Status != AreaGreetingTextsStatus.Ready) return null;
        // The override dialog is read with the session's current data-fix rules, as the conversation's own DLG.
        var overrides = AreaGreeting.OverrideScript(speaker) is { } script && _content!.Dialog(script, _session.Rules.Data) is { Status: ScriptContentStatus.Read } read
            ? read.Document : null;
        return new AreaGreeting(_session, speaker, Greeters.StateOf(speaker) ?? State, listener is null ? new DialogPcSource(() => Pc) : listener, _greetingTexts, overrides) { BadAssociates = Scripts.PcHasBadAssociates, PcArtCode = PcArtCode };
    }

    /// <summary>ARC-DEV-195: the companion port of a speaker: the party record of its entity in the session; a wait timer is scheduled for a roster speaker (its wait index and the hero's side; ARC-WORLD-2127: the NPC leader's side
    /// when an NPC leads it and the AI host reads that leader), none for another.</summary>
    private SessionDialogCompanionPort CompanionPort(AreaSpeaker speaker)
    {
        var npc = AreaConversationState.Npc(speaker.Index);
        var entity = AreaConversationState.EntityId(speaker.Row);
        return new SessionDialogCompanionPort(_session, AreaConversationState.PcParticipant,
            participant => participant == npc ? entity : null,
            participant => participant == npc && FactsOf(speaker) is { } facts ? WaitFactsOf(facts, entity) : null,
            entity => SpreadOutStart?.Invoke(entity));
    }

    // ARC-WORLD-2127 (0x4AA7A0): the wait timer reads the DIRECT leader's values. A speaker an NPC leads gets that leader's (the AI host reads them); when they cannot be read, the index alone (no leader step), never the
    // hero's side. Any other speaker has the hero (or the diagnostic PC) as leader.
    internal PartyWaitFacts WaitFactsOf(AreaCompanionFacts facts, string entity)
    {
        // ARC-WORLD-5233 (0x4AA7A0, ledger NLD3): the mind-controlled test is the spell flag, read by the AI host (the roster's is fixed false).
        if (_session.QueryLeader(entity) is not { } leader || leader == SessionEventKinds.PlayerEntity)
        {
            var wait = AreaCompanionRoster.WaitFacts(facts, _session.QueryHeroPartySide());
            return HealerHost?.Invoke() is { } heroAi ? heroAi.WithMindControl(wait, entity) : wait;
        }
        var ai = HealerHost?.Invoke();
        if (ai?.LeaderWaitFacts(entity) is { } read) return read with { WaitIndex = facts.WaitIndex };
        // The leader's stats are not readable here: the index alone, with the NPC's own flag where the AI host reads it.
        var alone = new PartyWaitFacts(facts.WaitIndex, PersuasionTraining.None, 0, false);
        return ai is null ? alone : ai.WithMindControl(alone, entity);
    }

    // ARC-WORLD-2135 (0x4AD950): a speaker another NPC leads has that leader's effective charisma in the join's facts (the "another leader" step); the AI host reads it. None for any other speaker, and when the host or the leader's stats are not at hand
    // (the session then refuses the facts of an NPC-led speaker, as before).
    private int? OtherLeaderCharismaOf(string entity) => HealerHost?.Invoke()?.OtherLeaderCharisma(entity);

    // The consent facts of a join or unwait of the speaker now (ARC-MAGIC-1642: its written level and alignment, the PC side, the reaction).
    internal PartyConsentFacts? ConsentFactsOf(AreaSpeaker speaker)
    {
        if (FactsOf(speaker) is not { } facts) return null;
        var entity = AreaConversationState.EntityId(speaker.Row);
        var consent = AreaCompanionRoster.Facts(facts, State.Alignment, State.Reaction(speaker.Index),
            AreaAdvancement.Level(_session, entity, facts.Level), _session.QueryHeroPartySide(), OtherLeaderCharismaOf(entity));
        // ARC-WORLD-5233 (0x4AD950, ledger NLD8): the mind-control bits are the controller record's (the roster's are fixed false); without the AI host they stay so.
        return HealerHost?.Invoke() is { } ai ? ai.WithMindControl(consent, entity) : consent;
    }

    /// <summary>The session party port for a roster speaker when the party is wired; facts are read at each call.</summary>
    private SessionDialogPartyPort? PartyPort(AreaSpeaker speaker)
    {
        if (!_party || FactsOf(speaker) is null) return null;
        var npc = AreaConversationState.Npc(speaker.Index);
        var entity = AreaConversationState.EntityId(speaker.Row);
        return new SessionDialogPartyPort(_session, AreaConversationState.PcParticipant,
            participant => participant == npc ? entity : null,
            // ARC-MAGIC-1642: read at each command, so a stat written after the dialog opened counts.
            participant => participant == npc ? ConsentFactsOf(speaker) : null,
            // ARC-WORLD-2127: a speaker waiting under an NPC leader is unwaited against that leader's side, read by the AI host.
            participant => participant == npc ? HealerHost?.Invoke()?.LeaderUnwaitFacts(entity) : null);
    }

    // ARC-DEV-081: negative IN goes to the session by the speaker's entity, a carried companion's too: the session finds its seed holder
    // in the maps attached (the resolver's home maps included) and refuses an entity it holds none for (UnknownHolder).
    /// <summary>ARC-DEV-179: where the kind of a new gold pile (the gold prototype with its stored name) is read when the talk starts, or null
    /// to use the prototype alone; the viewer sets it from its barter data, which loads in the background.</summary>
    public Func<SessionItemKind?>? GoldKindSource { get; set; }

    /// <summary>
    /// ARC-DEV-190: the attack event of the hero on the NPC with the given entity (<see cref="AreaAiHost.HeroAttacked"/>: loudness 1, no flags), run by
    /// the viewer's AI host; false when it cannot run (no AI host). Null: the <c>co</c> action stays unadmitted (the conversation stops there).
    /// </summary>
    public Func<string, bool>? HeroAttack { get; set; }

    /// <summary>ARC-DEV-190: whether <see cref="HeroAttack"/> can run now (the viewer: the AI host exists); read when a talk starts. False: the <c>co</c> action
    /// stays unadmitted for that talk, so it is never offered and then refused. Null: always available.</summary>
    public Func<bool>? HeroAttackAvailable { get; set; }

    /// <summary>ARC-SCRIPT-1135 (CF4): the spread-out goal's start for the NPC with the given entity (<see cref="AreaAiHost.StartSpreadOut"/>), run when an <c>so</c> action newly set the flag;
    /// null: only the flag is set (no AI host).</summary>
    public Func<string, bool>? SpreadOutStart { get; set; }

    /// <summary>The armour part of the art the PC is shown with now, for the greeting (<see cref="AreaHeroWearArt.ArmorPart"/>); null: the greeting does not ask.</summary>
    public Func<int?>? PcArtCode { get; set; }

    /// <summary>ARC-DEV-193, ARC-AI-5477: whether the NPC with the given entity is alive and kill-on-sight toward the hero now, asked at a talk's start and at a picked reply (<see cref="AreaAiHost.HostileToHero"/>);
    /// read by the reply step after an action string (HR1–HR3). Offered with <see cref="HeroAttackAvailable"/> (the AI host exists); without it the
    /// check is not made.</summary>
    public Func<string, bool>? NpcHostile { get; set; }

    /// <summary>Whether the speaker can speak to the hero now, asked at every picked reply before anything of it (0x413130): the whole can-speak test of a talk's start (<see cref="AreaCanSpeak.DialogStart"/>), which also ends the speaker's
    /// low runs. Null: the test is not made.</summary>
    public Func<AreaSpeaker, bool>? SpeakerCanSpeak { get; set; }

    /// <summary>ARC-SCRIPT-1732: the shown map's AI host (the viewer's), which answers the healer menu's facts and starts its heal and spells; null or answering null: the <c>h:</c> reply stays blocked.</summary>
    public Func<AreaAiHost?>? HealerHost { get; set; }

    /// <summary>ARC-SCRIPT-1732: a spell's name as the healer menu shows it (<c>spell.mes</c>; the viewer's spell data), or null for none.</summary>
    public Func<int, string?>? SpellName { get; set; }

    internal IDialogInventoryPort? InventoryPort() => _inventory?.DialogPort(_session, SpeakerEntity);

    // ARC-SCRIPT-1732: the healer seam over the AI host of one talk (read when the talk starts); the host answers for the speaker only.
    private sealed class HealerPort(AreaConversationHost host, AreaAiHost ai, string entity, DialogParticipantId npc) : IDialogHealerPort
    {
        public DialogHealerFacts Facts(DialogHealerQuery query)
        {
            if (query.PlayerCharacter != AreaConversationState.PcParticipant || query.Npc != npc) throw new ArgumentException("Not the talk's speaker.", nameof(query));
            var facts = ai.HealerFacts(entity, query.Skill) ?? throw new InvalidOperationException("The speaker is neither an NPC nor a companion of the AI host.");
            return new(facts.Rank, facts.SkillAllowed, facts.SkillLevel, facts.SkillTraining, facts.LedByPc, facts.NoPcLeader);
        }

        public string? SkillName(int skill) => host._greetingTexts?.SkillName(skill);

        public string? SpellName(int spell) => host.SpellName?.Invoke(spell);

        public DialogCommandResult Execute(HealerSkillCommand command) =>
            command.PlayerCharacter == AreaConversationState.PcParticipant && command.Npc == npc && ai.HealerService(entity, command.Skill, command.NoPcLeader) ? DialogCommandResult.Applied : DialogCommandResult.Rejected;

        public DialogCommandResult Execute(HealerSpellCommand command) =>
            command.PlayerCharacter == AreaConversationState.PcParticipant && command.Npc == npc && ai.HealerCast(entity, command.Spell, command.Free) ? DialogCommandResult.Applied : DialogCommandResult.Rejected;
    }

    /// <summary>ARC-TECHNOLOGY-006: the NPC crafter the last SU asked for (its entity), set when the port applied it; the host opens the
    /// schematic window with it after the conversation ended with <see cref="DialogEndKind.SchematicWindow"/>.</summary>
    public string? SchematicCrafter { get; private set; }

    /// <summary>Takes the crafter the last SU asked for, once.</summary>
    public string? TakeSchematicCrafter()
    {
        var crafter = SchematicCrafter;
        SchematicCrafter = null;
        return crafter;
    }

    // SU (ledger NC1): the original's open (0x56D130) refuses a dead crafter or viewer; the session knows both lives. ARC-WORLD-4665: both by the dead
    // test 0x45D8D0, so a crafter whose maximum fell under its damage with no death is refused too (QueryNpcDeadByLife).
    private sealed class SchematicPort(AreaConversationHost host) : IDialogSchematicPort
    {
        public DialogCommandResult Execute(OpenSchematicsCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || host.SpeakerEntity(command.Npc) is not { } entity) return DialogCommandResult.Rejected;
            if (host._session.QueryNpcDeadByLife(entity) || host._session.QueryHeroLife() is { Status.IsDead: true }) return DialogCommandResult.Rejected;
            host.SchematicCrafter = entity;
            return DialogCommandResult.Applied;
        }
    }

    // ia (ledger DCC7, GA2): the area of the PC's map, read from the shown map's use host at each call.
    private sealed class MapAreaPort(AreaConversationHost host) : IDialogMapAreaPort
    {
        public int? Area(DialogParticipantId playerCharacter) => playerCharacter == AreaConversationState.PcParticipant ? host.Scripts.PcMapArea() : null;
    }

    // The hostile check of the dialog start (ledger DSH1) and of the reply step (HR1–HR3): the speaker is alive and kill-on-sight toward the hero, asked of the shown map's AI host.
    private sealed class HostilePort(AreaConversationHost host) : IDialogHostilePort
    {
        public bool Hostile(DialogHostileQuery query) =>
            query.PlayerCharacter == AreaConversationState.PcParticipant && host.SpeakerEntity(query.Npc) is { } entity && host.NpcHostile is { } hostile && hostile(entity);
    }

    // The can-speak test of a picked reply (0x413130): the speaker as this host lists it.
    private sealed class SpeechPort(AreaConversationHost host) : IDialogSpeechPort
    {
        public bool CanSpeak(DialogSpeechQuery query) =>
            query.PlayerCharacter != AreaConversationState.PcParticipant || host.SpeakerOf(query.Npc) is not { } speaker || host.SpeakerCanSpeak is not { } asks || asks(speaker);
    }

    // nk (ledger PN4): the speaker is killed with no killer (0x45D900), as a script's kill action does; the talk goes on.
    private sealed class KillPort(AreaConversationHost host) : IDialogKillPort
    {
        public DialogCommandResult Execute(KillNpcCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || host.SpeakerEntity(command.Npc) is not { } entity || host.KillNpc is not { } kill)
                return DialogCommandResult.Rejected;
            return kill(entity) ? DialogCommandResult.Applied : DialogCommandResult.Rejected;
        }
    }

    // np (ledger NQ1–NQ3): the session's newspaper queue takes the issue by the original's rule; an issue already queued is the rule's own no-change outcome.
    private sealed class NewspaperPort(GameSessionOwner session) : IDialogNewspaperPort
    {
        public DialogCommandResult Execute(QueueNewspaperCommand command) =>
            session.QueueNewspaper(session.Version, command.Issue, command.Front).Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
    }

    /// <summary>
    /// ARC-UI-1739 (ledger NP6): the newspaper item (prototype <see cref="NewspaperPrototype"/>, the executable's basic number 14064; 0x4BF210) of the original's vendor made in the hero's pack with the issue as its written start line (the field 0xCB, 0x406D40); the
    /// vendor's reads are the session's queue (0x4BF200) and the headlines of the newspaper file (0x56CCA0). Rejected when the viewer cannot make the item or the session refuses the start line.
    /// </summary>
    private sealed class NewspaperStandPort(AreaConversationHost host, Arcanum.Data.Written.WrittenTexts texts) : IDialogNewspaperStandPort
    {
        public DialogNewspaperIssues Issues()
        {
            var queue = host._session.QueryNewspaper();
            return new(queue.HeadIssue, queue.Entries.Take(SessionNewspaperState.Head).Where(word => word != -1).ToArray());
        }

        public string Headline(int issue) => texts.Headline(issue, host._session.Rules.Written);

        [OriginalFunction(0x4BF210, OriginalFunctionScope.Partial)]
        public DialogCommandResult Execute(GiveNewspaperCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || host.GiveHeroItem is not { } give || give(NewspaperPrototype) is not { Item: { } item } made ||
                made.Disposition == GameSessionDisposition.Rejected)
                return DialogCommandResult.Rejected;
            // The made item is the hero's (or lies on the hero's tile when the pack had no room): its written start line is the issue, which the reading window reads.
            return host._session.SetItemWrittenStart(host._session.Version, item, command.Issue).Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
        }
    }

    /// <summary>ARC-UI-1739: the newspaper prototype the vendor gives, as a script's create-object number (the executable's basic 14064, 0x36F0 of 0x4BF210).</summary>
    public const int NewspaperPrototype = 14064;

    /// <summary>ARC-UI-1739: the viewer's maker of a new item of a script's prototype number in the hero's pack (<c>AreaUseScriptHost.GiveHeroPrototypeItem</c> with the inventory's insert check); null: the <c>p:</c> reply stays blocked.</summary>
    public Func<int, InventoryMutationResult?>? GiveHeroItem { get; set; }

    // or (ledger NQ6): the speaker's origin is the session's set origin (npc.origin on the speaker's map), cleared when it equals the map data's; the live talk reads it at its next reaction.
    private sealed class OriginPort(AreaConversationHost host) : IDialogOriginPort
    {
        [OriginalFunction(0x45D2D0, OriginalFunctionScope.Full)]
        public DialogCommandResult Execute(SetOriginCommand command)
        {
            var at = command.Npc.Value - 1000;
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || at < 0 || at >= host._speakers.Count) return DialogCommandResult.Rejected;
            var index = (int)at;
            var row = host._speakers[index].Row;
            // The original sets the field only on an NPC (0x45D2D0 tests the object type) and does nothing for another object.
            if (row.Type != 16) return DialogCommandResult.Applied;
            var loaded = Scope(row).Origin;
            var result = host._session.ApplyChanges(host._session.Version, null,
                [new(new SessionMapId(row.Key.RuntimeMap), SessionNpcOrigin.Key(AreaConversationState.EntityId(row)), command.Origin == loaded ? null : command.Origin)]);
            if (result.Disposition == GameSessionDisposition.Rejected) return DialogCommandResult.Rejected;
            return DialogCommandResult.Applied;
        }
    }

    /// <summary>ARC-DEV-227: the viewer's kill of the NPC with the given entity on the shown map (a death with no killer, <c>AreaScriptWorld.Kill</c>'s); false when it cannot be killed.
    /// Null: the <c>nk</c> action stays unadmitted.</summary>
    public Func<string, bool>? KillNpc { get; set; }

    private (int Name, bool MindControlled)? FollowerFacts(string entity) => _inventory?.FollowerNameFacts(_session, entity);

    // co (ledger SU13, CA2): the attack event of the hero on the speaker; the conversation asks once, after the action string.
    private sealed class CombatPort(AreaConversationHost host) : IDialogCombatPort
    {
        public DialogCommandResult Execute(StartCombatCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || host.SpeakerEntity(command.Npc) is not { } entity || host.HeroAttack is not { } attack)
                return DialogCommandResult.Rejected;
            return attack(entity) ? DialogCommandResult.Applied : DialogCommandResult.Rejected;
        }
    }

    /// <summary>ARC-SCRIPT-1533: where a speaker stands now (a following companion's live cell), read when a <c>d:</c> or <c>x:</c> reply tells the way; null: its T0 cell.</summary>
    public Func<AreaSpeaker, (long X, long Y)>? SpeakerCell { get; set; }

    /// <summary>ARC-SCRIPT-1358: whether the viewer can open the world map after a talk (map mode); read when a talk starts. Null or false: an <c>l:</c>
    /// reply stays blocked as an unsupported interaction.</summary>
    public Func<bool>? WorldMapAvailable { get; set; }

    /// <summary>ARC-SCRIPT-1358: set when an <c>l:</c> reply asked for the world map (the port applied it); the viewer opens the map with the bar's own
    /// rules after the conversation ended with <see cref="DialogEndKind.WorldMapWindow"/>.</summary>
    public bool WorldMapRequested { get; private set; }

    /// <summary>Takes the world map request of the last <c>l:</c> reply, once.</summary>
    public bool TakeWorldMapRequest()
    {
        var requested = WorldMapRequested;
        WorldMapRequested = false;
        return requested;
    }

    // l: (ledger VA5): the original's dialog state 6 opens the world map for the local PC only (0x567E30 tests the handle against the local PC, 0x40D9F0).
    /// <summary>ARC-SCRIPT-1532: the module's <c>rules\gamequest.mes</c> numbers for the <c>q:</c> reply.</summary>
    private sealed class QuestReplyPort(QuestReplyTable table) : IDialogQuestReplyPort
    {
        public int? Field(int quest, int index) => table.Field(quest, index);
    }

    private sealed class WorldMapPort(AreaConversationHost host) : IDialogWorldMapPort
    {
        public DialogCommandResult Execute(OpenWorldMapCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant) return DialogCommandResult.Rejected;
            host.WorldMapRequested = true;
            return DialogCommandResult.Applied;
        }
    }

    /// <summary>ARC-UI-050: the merchant the last b: reply asked for (its entity and speaker index), set when the port applied it; the
    /// host opens the barter window with it after the conversation ended with <see cref="DialogEndKind.BarterWindow"/>.</summary>
    public (string Entity, int Speaker)? BarterMerchant { get; private set; }

    /// <summary>Takes the merchant the last b: reply asked for, once.</summary>
    public (string Entity, int Speaker)? TakeBarterMerchant()
    {
        var merchant = BarterMerchant;
        BarterMerchant = null;
        return merchant;
    }

    // b: (ledger BT7): the original's open refuses only a dead or missing PC (0x572370); the partner is not checked.
    private sealed class BarterPort(AreaConversationHost host) : IDialogBarterPort
    {
        public DialogCommandResult Execute(OpenBarterCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || host.SpeakerEntity(command.Npc) is not { } entity) return DialogCommandResult.Rejected;
            if (host._session.QueryHero() is null || host._session.QueryHeroLife() is { Status.IsDead: true }) return DialogCommandResult.Rejected;
            host.BarterMerchant = (entity, (int)(command.Npc.Value - 1000));
            return DialogCommandResult.Applied;
        }
    }

    /// <summary>ARC-UI-088: the speaker whose character sheet the last c-e reply asked for (its entity and speaker index), set when the port applied
    /// it; the host opens the NPC sheet with it after the conversation ended with <see cref="DialogEndKind.NpcSheetWindow"/>.</summary>
    public (string Entity, int Speaker)? NpcSheetSpeaker { get; private set; }

    /// <summary>Takes the speaker the last c-e reply asked for, once.</summary>
    public (string Entity, int Speaker)? TakeNpcSheetSpeaker()
    {
        var speaker = NpcSheetSpeaker;
        NpcSheetSpeaker = null;
        return speaker;
    }

    /// <summary>ARC-UI-1731: the item service the last <c>ii</c> or <c>ri</c> reply asked for (the window kind, the speaker's entity and speaker index), set
    /// when the port applied it; the host opens the identify or repair window with it after the conversation ended with
    /// <see cref="DialogEndKind.ItemIdentifyWindow"/> or <see cref="DialogEndKind.ItemRepairWindow"/>.</summary>
    public (DialogWindowKind Window, string Entity, int Speaker)? ItemServiceRequest { get; private set; }

    /// <summary>Takes the item service the last <c>ii</c> or <c>ri</c> reply asked for, once.</summary>
    public (DialogWindowKind Window, string Entity, int Speaker)? TakeItemServiceRequest()
    {
        var request = ItemServiceRequest;
        ItemServiceRequest = null;
        return request;
    }

    // c-e, ii, ri (ledger WN1, WN2, IS1): the sheet of the dialog's NPC opens for the local PC (mode 2), or the item identify (mode 5) or item repair (mode 6) window.
    private sealed class WindowPort(AreaConversationHost host) : IDialogWindowPort
    {
        public bool Offers(DialogWindowKind kind) => kind is DialogWindowKind.NpcSheet or DialogWindowKind.ItemIdentify or DialogWindowKind.ItemRepair;

        public DialogCommandResult Execute(OpenWindowCommand command)
        {
            if (command.PlayerCharacter != AreaConversationState.PcParticipant || host.SpeakerEntity(command.Npc) is not { } entity) return DialogCommandResult.Rejected;
            var speaker = (int)(command.Npc.Value - 1000);
            // The last window action of a reply decides the window (WN1), so a window an earlier action of the same reply asked for is dropped.
            if (command.Window == DialogWindowKind.NpcSheet) { host.NpcSheetSpeaker = (entity, speaker); host.ItemServiceRequest = null; }
            else { host.ItemServiceRequest = (command.Window, entity, speaker); host.NpcSheetSpeaker = null; }
            return DialogCommandResult.Applied;
        }
    }

    private AreaSpeaker? SpeakerOf(DialogParticipantId npc) => npc.Value - 1000 is var index && index >= 0 && index < Speakers.Count ? Speakers[(int)index] : null;

    private string? SpeakerEntity(DialogParticipantId npc) => SpeakerOf(npc) is { } speaker ? AreaConversationState.EntityId(speaker.Row) : null;
}

/// <summary>
/// Dialog state ports over a <see cref="GameSessionOwner"/> (ARC-SCRIPT-006). Session-owned and therefore kept across
/// talks, map changes and snapshots: global flags (through the conversation's GF port), PC quest states, known
/// rumors and quelled rumors (RQ, ARC-UI-008; the session story domain), the NPC→PC reaction (the session reaction domain, ARC-WORLD-026: the speaker's
/// record, else its own base reaction), and, per speaker, the attachment local flags and the
/// follow consent as map-local entity changes on the speaker's map (absent = loaded baseline: attachment flags
/// from the area, not following). The reaction facts of a speaker are its own (ARC-AI-5567, <see cref="NpcFactsFor"/>); one
/// with no readable row is a human of the profile's initial reaction. The PC is the session hero when there is one, else a human with reaction modifier
/// 0 and no effects; both carry the session PC's reputation sum for the speaker's origin and faction (ARC-WORLD-044,
/// <see cref="PcFactsFor"/>). Since ARC-WORLD-043 the host opens the speaker's reaction conversation slot for each
/// conversation and closes it at its end, so changes during a talk land in that slot and ME reads the session's "met
/// before". Still PROJECT diagnostic, in memory only and
/// lost with this object: PC alignment, items given (IN) when the host has no session inventory (ARC-UI-004 wires it),
/// and areas marked (MM); they wait for their own owners.
/// </summary>
public sealed class AreaConversationState : IDialogStateQueryPort, IDialogCommandPort, IDialogWorldPort, IDialogRumorPort, IDialogMetBeforePort, IDialogCounterPort
{
    public const string LocalFlagsProperty = "dialog.lf";
    public const string FollowProperty = "follow.pc";
    /// <summary>Source floor for the NPC's reaction when the PC accepts its quest, and the bonus on completion.</summary>
    public const int AcceptedQuestReaction = ReactionRules.AcceptedQuestReaction;
    public const int CompletedQuestReactionBonus = ReactionRules.CompletedQuestBonus;
    /// <summary>The PC's reaction facts in a session without a hero (diagnostic).</summary>
    public static ReactionPcFacts DiagnosticPc { get; } = new(CharacterRace.Human, 0, 0, [], [], [], false);
    public static readonly DialogParticipantId PcParticipant = new(1);

    private readonly GameSessionOwner _session;
    private readonly SessionMapId _map;
    private readonly List<string> _entities;
    // ARC-DEV-081: the dialog state map of a carried companion's speaker (its home map); a speaker not here has the shown map's.
    private readonly Dictionary<int, SessionMapId> _stateMaps = [];
    private readonly Dictionary<int, uint> _baseline = [];
    private readonly Dictionary<int, uint> _baselineCounters = [];
    private readonly HashSet<int> _areas = [];
    private readonly List<int> _items = [];
    private readonly int _initialReaction;
    private readonly HashSet<int> _party;
    private readonly List<SessionExperienceAward> _awards = [];
    private readonly List<(int Origin, int Faction)> _scopes;
    private readonly Dictionary<string, AreaObjectRecord> _rows = new(StringComparer.Ordinal);

    /// <summary>ARC-WORLD-036: the experience awards the talk's commands gave (a completed quest) since the last call, in order;
    /// the host passes their follower steps on (<see cref="AreaAdvancement.LevelFollowers"/>).</summary>
    /// <summary>ARC-SCRIPT-019: an award of a dialog script's quest action (<see cref="AreaScriptHost"/>), queued with the commands' own.</summary>
    internal void AddAward(SessionExperienceAward award) => _awards.Add(award ?? throw new ArgumentNullException(nameof(award)));

    public IReadOnlyList<SessionExperienceAward> TakeAwards()
    {
        var awards = _awards.ToArray();
        _awards.Clear();
        return awards;
    }

    /// <param name="speakerEntities">Stable session entity id of each speaker index (see <see cref="EntityId"/>).</param>
    /// <param name="partySpeakers">ARC-WORLD-016: speaker indexes whose "following" is the session party standing
    /// (<see cref="SessionCompanion.LedByPc"/>, true while waiting too) instead of the diagnostic follow key.</param>
    /// <param name="scopes">ARC-WORLD-044: each speaker's origin and faction in its map data, which with what the session wrote over them
    /// (<see cref="AreaConversationHost.ScopeNow"/>) select the reputation effects of its reaction; 0 and 0 when not given.</param>
    /// <param name="rows">ARC-AI-5567: each speaker's map row, which gives its reaction facts (<see cref="NpcFactsFor"/>).</param>
    /// <param name="initialReaction">The base reaction of a speaker with no readable row.</param>
    public AreaConversationState(GameSessionOwner session, SessionMapId map, IReadOnlyList<string> speakerEntities, int initialReaction,
        IReadOnlySet<int>? partySpeakers = null, IReadOnlyList<(int Origin, int Faction)>? scopes = null, IReadOnlyList<AreaObjectRecord>? rows = null)
    {
        _scopes = scopes?.ToList() ?? [];
        if (scopes is not null && _scopes.Count != speakerEntities.Count) throw new ArgumentException("One scope per speaker.", nameof(scopes));
        if (rows is not null && rows.Count != speakerEntities.Count) throw new ArgumentException("One row per speaker.", nameof(rows));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        ArgumentNullException.ThrowIfNull(speakerEntities);
        _map = map; _entities = [.. speakerEntities]; _initialReaction = initialReaction;
        for (var i = 0; i < (rows?.Count ?? 0); i++) _rows[_entities[i]] = rows![i];
        _party = partySpeakers?.ToHashSet() ?? [];
        if (!ReactionRules.IsValid(DiagnosticNpc)) throw new ArgumentOutOfRangeException(nameof(initialReaction));
        // A restored session may carry any long under these keys; refuse values this port cannot read.
        foreach (var entity in _entities) ValidateStored(session, map, entity);
    }

    private static void ValidateStored(GameSessionOwner session, SessionMapId map, string entity)
    {
        var lf = session.QueryObjectChange(map, MapChangeKey.ForEntity(entity, LocalFlagsProperty));
        var follow = session.QueryMapChange(map, MapChangeKey.ForEntity(entity, FollowProperty));
        var counters = session.QueryObjectChange(map, MapChangeKey.ForEntity(entity, AreaScriptHost.CountersProperty));
        var script = session.QueryObjectChange(map, MapChangeKey.ForEntity(entity, AreaScriptHost.ScriptProperty));
        if (lf is < 0 or > uint.MaxValue || follow is not (null or 1)
            || counters is < 0 or > uint.MaxValue || script is < int.MinValue or > int.MaxValue)
            throw new ArgumentException("AREA_SESSION_DIALOG_STATE_INVALID", nameof(session));
    }

    /// <summary>
    /// ARC-DEV-081 (MIG5): adds a speaker after the ones listed, <paramref name="index"/> being the next free one, whose dialog state lives
    /// under <paramref name="entity"/> on <paramref name="stateMap"/> (a carried companion's home map) and whose "following" is the
    /// session party standing. Throws <see cref="ArgumentException"/>, adding nothing, when the session holds values under that
    /// entity this port cannot read.
    /// </summary>
    internal void Admit(int index, string entity, (int Origin, int Faction) scope, SessionMapId stateMap, bool party = true, AreaObjectRecord? row = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (index != _entities.Count) throw new ArgumentOutOfRangeException(nameof(index));
        ValidateStored(_session, stateMap, entity);
        while (_scopes.Count < _entities.Count) _scopes.Add((0, 0));
        _entities.Add(entity); _scopes.Add(scope); _stateMaps[index] = stateMap;
        if (party) _party.Add(index);
        if (row is not null) _rows[entity] = row;
    }

    /// <summary>The map whose entity keys hold the speaker's dialog state: the shown map's, or a carried companion's home map.</summary>
    public SessionMapId MapOf(int speaker) => _stateMaps.TryGetValue(speaker, out var map) ? map : _map;

    /// <summary><see cref="MapOf(int)"/> of the speaker with this entity id; the shown map's for an entity this port does not list.</summary>
    internal bool IsCarried(string entity) => _entities.IndexOf(entity) is var index and >= 0 && _stateMaps.ContainsKey(index);

    internal SessionMapId MapOfEntity(string entity) => _entities.IndexOf(entity) is var index and >= 0 ? MapOf(index) : _map;

    /// <summary>Session entity id of an area object: its source object-id fingerprint.</summary>
    public static string EntityId(AreaObjectRecord row) => "oid:" + row.Key.ObjectIdSha256;

    public static DialogParticipantId Npc(int speaker) => new(1000 + speaker);
    /// <summary>The session's quests and rumors (detached copy).</summary>
    public SessionStoryState Story => _session.QueryStory();
    public IReadOnlySet<int> Areas => _areas;
    public IReadOnlyList<int> Items => _items;
    // The diagnostic PC's alignment without a session hero (starts at 0, not session state).
    private int _diagnosticAlignment;

    /// <summary>PC alignment: the session hero's stored alignment (ARC-WORLD-067), else the diagnostic PC's, starting at 0.</summary>
    public int Alignment => _session.QueryHero()?.Alignment ?? _diagnosticAlignment;
    public bool Follows(int speaker) => _party.Contains(speaker)
        ? _session.QueryCompanion(_entities[speaker]).LedByPc : Read(speaker, FollowProperty) == 1;
    [OriginalFunction(0x444F10, OriginalFunctionScope.Full)]
    public bool LocalFlag(int speaker, int bit) => (LocalFlags(speaker) & (1u << bit)) != 0;
    public int Reaction(int speaker) =>
        _session.QueryReaction(_entities[speaker], NpcFactsFor(speaker), PcFactsFor(speaker)).View?.Effective ?? throw new InvalidOperationException("AREA_SESSION_REACTION_INVALID");

    // The NPC side of a speaker with no readable row: a human of the profile's base.
    private ReactionNpcFacts DiagnosticNpc => new(_initialReaction, CharacterRace.Human, false, false);

    /// <summary>ARC-AI-5567: the NPC side of a speaker's reaction, read at every question as the AI host reads it (<see cref="AreaReactionFacts"/>).</summary>
    public ReactionNpcFacts NpcFactsFor(int speaker) => NpcFactsOf(_entities[speaker]);

    /// <summary><see cref="NpcFactsFor"/> by entity; a human of the profile's initial reaction for one with no row here, or whose row does not read.</summary>
    internal ReactionNpcFacts NpcFactsOf(string entity) =>
        (_rows.TryGetValue(entity, out var row) ? AreaReactionFacts.Npc(_session, row) : null) ?? DiagnosticNpc;

    /// <summary>The PC side: the session hero's facts, else <see cref="DiagnosticPc"/>.</summary>
    public ReactionPcFacts PcFacts => PcFactsFor(-1);

    /// <summary>ARC-WORLD-044: the PC side toward a speaker: the hero's facts, else <see cref="DiagnosticPc"/>, with the session's
    /// reputation sum for the speaker's origin and faction (0 and 0 for an unknown speaker index).</summary>
    public ReactionPcFacts PcFactsFor(int speaker)
    {
        // ARC-AI-5475: read at every question, so an or, a set faction or a load during the talk counts at once, as in the AI host.
        var (origin, faction) = speaker >= 0 && speaker < _entities.Count
            ? AreaConversationHost.ScopeNow(_session, MapOf(speaker), _entities[speaker], speaker < _scopes.Count ? _scopes[speaker] : (0, 0)) : (0, 0);
        return PcFactsToward(_session, origin, faction);
    }

    /// <summary>The PC side toward an NPC of this origin and faction (<see cref="PcFactsFor"/>).</summary>
    internal static ReactionPcFacts PcFactsToward(GameSessionOwner session, int origin, int faction) => session.QueryHeroReactionFacts(origin, faction)
        ?? DiagnosticPc with { ReputationAdjustment = (int)Math.Clamp(session.QueryReputationReaction(origin, faction), int.MinValue, int.MaxValue) };

    /// <summary>Records the loaded effective SAP_DIALOG attachment flags as the speaker's baseline.</summary>
    internal void Bind(int speaker, uint loadedFlags, uint loadedCounters = 0)
    {
        _baseline[speaker] = loadedFlags;
        _baselineCounters[speaker] = loadedCounters;
    }

    private uint Counters(int speaker) => Read(speaker, AreaScriptHost.CountersProperty) is { } value ? checked((uint)value) : _baselineCounters.GetValueOrDefault(speaker);

    /// <summary>ARC-DEV-196 (KC1): the byte counter <paramref name="query"/> names in the speaker's dialog attachment, the session's value or the loaded one.</summary>
    [OriginalFunction(0x444FD0, OriginalFunctionScope.Full)]
    public int Read(DialogCounterQuery query) => (int)((Counters(Speaker(query.Npc)) >> (8 * query.Index)) & 0xFF);

    /// <summary>ARC-DEV-196 (KC2): stores the low eight bits of the value in the counter; a value equal to the loaded one clears the session entry, as the flags do.</summary>
    [OriginalFunction(0x445020, OriginalFunctionScope.Full)]
    public DialogCommandResult Execute(CounterWriteCommand command)
    {
        var speaker = Speaker(command.Npc);
        var shift = 8 * command.Index;
        var counters = (Counters(speaker) & ~(0xFFu << shift)) | ((uint)(command.Value & 0xFF) << shift);
        return Result(Write(speaker, AreaScriptHost.CountersProperty, counters, _baselineCounters.GetValueOrDefault(speaker)));
    }

    private uint LocalFlags(int speaker) => Read(speaker, LocalFlagsProperty) is { } value ? checked((uint)value) : _baseline.GetValueOrDefault(speaker);

    private int Speaker(DialogParticipantId npc)
    {
        var speaker = checked((int)(npc.Value - 1000));
        if (speaker < 0 || speaker >= _entities.Count) throw new ArgumentOutOfRangeException(nameof(npc));
        return speaker;
    }

    private MapChangeKey Key(int speaker, string property) => MapChangeKey.ForEntity(_entities[speaker], property);
    // ARC-DEV-096: the dialog slot is an attachment of the object (found by its identity), the follow mark a field of the map's.
    private long? Read(int speaker, string property) => property == FollowProperty ? _session.QueryMapChange(MapOf(speaker), Key(speaker, property))
        : _session.QueryObjectChange(MapOf(speaker), Key(speaker, property));

    // A value equal to the loaded baseline clears the key, so an untouched NPC has no session entry.
    // ARC-DEV-096: a clear of the dialog slot finds the object's record wherever it was written (a use host's call-ex may have moved it to its map).
    private GameSessionMutationResult Write(int speaker, string property, long value, long baseline) => value == baseline
        ? _session.ClearMapChange(_session.Version, property == FollowProperty ? MapOf(speaker) : _session.QueryObjectRecordMap(Key(speaker, property)) ?? MapOf(speaker), Key(speaker, property))
        : _session.SetMapChange(_session.Version, MapOf(speaker), Key(speaker, property), value);

    private static DialogCommandResult Result(GameSessionMutationResult result) =>
        result.Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;

    public LocalFlagReadResult Read(LocalFlagQuery query) =>
        LocalFlagReadResult.Found(LocalFlag(Speaker(query.Npc), query.Index) ? 1 : 0);

    [OriginalFunction(0x444F60, OriginalFunctionScope.Full)]
    public DialogCommandResult Execute(LocalFlagWriteCommand command)
    {
        var speaker = Speaker(command.Npc);
        var flags = LocalFlags(speaker);
        flags = command.Value == 1 ? flags | (1u << command.Index) : flags & ~(1u << command.Index);
        return Result(Write(speaker, LocalFlagsProperty, flags, _baseline.GetValueOrDefault(speaker)));
    }

    /// <summary>
    /// QU through the session's quest rules. A quest that became Accepted lifts the NPC's reaction to at least 41 and
    /// one that became Completed adds 10 (source quest rules). A completion gives the quest's experience inside the session's quest
    /// rules when the session has experience data (with --hero since ARC-UI-007) and adds the quest's alignment change (ARC-SCRIPT-2956, in the session's quest rules).
    /// </summary>
    public DialogCommandResult Execute(QuestStateCommand command)
    {
        var speaker = Speaker(command.NpcContext);
        if (!Enum.IsDefined((SessionQuestState)command.State)) return DialogCommandResult.Rejected;
        var result = _session.SetQuestState(_session.Version, command.QuestId, (SessionQuestState)command.State, out var award);
        if (award is not null) _awards.Add(award);
        if (result.Disposition != GameSessionDisposition.Changed) return Result(result);
        var entity = _entities[speaker];
        // Source quest rules: accepted raises the effective reaction to at least 41 (a delta), completed adds 10.
        var written = _session.QueryQuest(command.QuestId)!.Value.Effective switch
        {
            SessionQuestState.Accepted when Reaction(speaker) < AcceptedQuestReaction =>
                _session.SetReaction(_session.Version, entity, NpcFactsOf(entity), PcFactsFor(speaker), AcceptedQuestReaction),
            SessionQuestState.Completed => _session.AdjustReaction(_session.Version, entity, NpcFactsOf(entity), PcFactsFor(speaker), CompletedQuestReactionBonus),
            _ => null,
        };
        // The quest change is already committed: a refused reaction write is a partial effect, reported as indeterminate.
        if (written?.Disposition == GameSessionDisposition.Rejected) throw new InvalidOperationException("AREA_SESSION_QUEST_REACTION_REJECTED");
        return DialogCommandResult.Applied;
    }

    public DialogCommandResult Execute(RumorLogCommand command) => Result(_session.LearnRumor(_session.Version, command.RumorId));

    public DialogCommandResult Execute(QuellRumorCommand command) => Result(_session.QuellRumor(_session.Version, command.RumorId));

    /// <summary>ARC-DEV-171: the RU condition reads the session's rumors (the PC's known ones; the session has one PC, so the query's participant is not needed); the RQ condition
    /// its quelled set.</summary>
    public bool IsKnown(DialogRumorQuery query) => _session.QueryRumor(query.Rumor) is not null;

    public bool IsQuelled(int rumor) => _session.QueryRumorQuelled(rumor);

    public DialogReactionReadResult ReadReaction(DialogReactionQuery query) => DialogReactionReadResult.Of(Reaction(Speaker(query.Npc)));

    /// <summary>ARC-WORLD-043: ME reads whether the speaker remembers the PC (its remembered slot; the open conversation does
    /// not count).</summary>
    public bool MetBefore(DialogReactionQuery query) => MetBefore(Speaker(query.Npc));

    /// <summary>Whether the speaker has met the PC before (the session's remembered reaction slot).</summary>
    public bool MetBefore(int speaker) =>
        _session.QueryReaction(_entities[speaker], NpcFactsFor(speaker), PcFactsFor(speaker)).View?.MetBefore ?? throw new InvalidOperationException("AREA_SESSION_REACTION_INVALID");

    /// <summary>ARC-WORLD-043: opens the speaker's reaction conversation slot (no "force good reaction" fate point: fate points
    /// are not session state).</summary>
    internal SessionReactionResult BeginReaction(int speaker) =>
        _session.BeginReactionConversation(_session.Version, _entities[speaker], NpcFactsFor(speaker));

    /// <summary>The talk opened: the hero and the speaker are hidden no more (ledger ST4, R6945-1).</summary>
    internal void EndConcealment(int speaker) => _session.EndConcealmentForDialog(_session.Version, _entities[speaker]);

    /// <summary>ARC-WORLD-043: closes the speaker's reaction conversation slot; the value moves to the remembered slot.</summary>
    internal SessionReactionResult EndReaction(int speaker) =>
        _session.EndReactionConversation(_session.Version, _entities[speaker], NpcFactsFor(speaker));

    public DialogCommandResult Execute(ReactionCommand command)
    {
        var entity = _entities[Speaker(command.Npc)];
        var result = command.Mode == DialogReactionMode.Target
            ? _session.SetReaction(_session.Version, entity, NpcFactsOf(entity), PcFactsFor(Speaker(command.Npc)), command.Value)
            : _session.AdjustReaction(_session.Version, entity, NpcFactsOf(entity), PcFactsFor(Speaker(command.Npc)), command.Value);
        return result.Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
    }

    public DialogCommandResult Execute(GiveItemCommand command) { _items.Add(command.ItemName); return DialogCommandResult.Applied; }
    /// <summary>MM (ledger WT2): an area of the session's range becomes known to the PC in the session (<see cref="GameSessionOwner.DiscoverArea"/>: the world map shows it,
    /// the <c>ar</c> condition reads it, ARC-DEV-191); a known area is a successful no-change. A number outside 1..4095 (area 0 included), which the session cannot hold,
    /// is only recorded here as before.</summary>
    public DialogCommandResult Execute(MarkAreaCommand command)
    {
        _areas.Add(command.Area);
        if (!SessionStoryLimits.IsArea(command.Area)) return DialogCommandResult.Applied;
        return _session.DiscoverArea(_session.Version, command.Area).Disposition == GameSessionDisposition.Rejected ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
    }

    /// <summary>AL: with a session hero its stored alignment changes (clamped to −1000..1000) and the followers are armed in one
    /// revision (ARC-WORLD-067, <see cref="GameSessionOwner.ChangeHeroAlignment"/>); without one the diagnostic PC's alignment changes
    /// after the followers are armed (ARC-WORLD-045, OL17). A refusal leaves the alignment as it was.</summary>
    public DialogCommandResult Execute(AlignmentCommand command)
    {
        long next = command.Mode == DialogReactionMode.Target ? command.Value : (long)Alignment + command.Value;
        if (_session.QueryHero() is not null)
            return _session.ChangeHeroAlignment(_session.Version, next).Disposition == GameSessionDisposition.Rejected
                ? DialogCommandResult.Rejected : DialogCommandResult.Applied;
        if (next is < int.MinValue or > int.MaxValue) return DialogCommandResult.Rejected;
        var value = (int)next;
        if (_session.RecordPcAlignmentChange(_session.Version, Alignment, value).Disposition == GameSessionDisposition.Rejected) return DialogCommandResult.Rejected;
        _diagnosticAlignment = value;
        return DialogCommandResult.Applied;
    }

    /// <summary>Follow requests are accepted (diagnostic profile); the consent is session state of the NPC.</summary>
    public DialogJoinResult Execute(JoinCommand command) =>
        Write(Speaker(command.Npc), FollowProperty, 1, 0).Disposition == GameSessionDisposition.Rejected
            ? DialogJoinResult.Rejected : DialogJoinResult.Accepted;
}

/// <summary>Display strings for the diagnostic panel. They carry decoded record text and typed identifiers only.</summary>
public static class AreaConversationText
{
    public static string Option(DialogOption option) => OptionText(option, numbered: true);

    /// <summary>ARC-UI-2019: a reply's line, with its number in front (the Steamwoven setting) or without it (Original).</summary>
    public static string OptionText(DialogOption option, bool numbered)
    {
        var text = option.TextKind switch
        {
            DialogOptionTextKind.Record => option.Text,
            DialogOptionTextKind.Generated when option.Text.Length > 0 => option.Text,
            DialogOptionTextKind.Generated => $"[generated '{option.Marker!.Value.Letter}:' phrase; generic text not loaded]",
            _ when option.Text.Length > 0 => option.Text,
            _ => "[no reply qualifies: generated farewell; generic text not loaded]",
        };
        // ARC-UI-2791: the reply row is the reply's own text only; the reason a reply cannot run is BlockReason (log, tooltip), never part of the row.
        return numbered ? $"{option.Number}. {text}" : text;
    }

    /// <summary>ARC-UI-2791: why the runtime cannot run this reply (a project diagnostic for the log and the Steamwoven tooltip), or null when it runs.</summary>
    public static string? BlockReason(DialogOption option) =>
        option.Block is { } blocked ? $"not supported here: {blocked.Kind}{Where(blocked.Source)}" : null;

    /// <summary>ARC-UI-2028 (ledger DF1–DF3): the dialog ended with the NPC's last line (a final line, the last words after an insult, a refusal to talk on): the original says it as a
    /// bubble and closes the dialog at once, so no window shows it.</summary>
    public static bool EndsWithNpcLine(DialogConversation conversation) =>
        conversation.Phase == DialogConversationPhase.Ended && conversation.End?.Kind is DialogEndKind.NpcFinalLine or DialogEndKind.Insulted or DialogEndKind.HostileRefusal;

    public static string Outcome(DialogConversation conversation) => conversation.Phase switch
    {
        DialogConversationPhase.Ended when conversation.End!.Kind == DialogEndKind.ReturnToScript =>
            $"[dialog ended; the caller script would continue at SCR line {conversation.End.ScriptLine!.Value.Value} (not executed)]",
        DialogConversationPhase.Ended when conversation.End!.Kind == DialogEndKind.NpcFinalLine => "[dialog ended with the NPC's final line]",
        DialogConversationPhase.Ended when conversation.End!.Kind == DialogEndKind.Insulted => "[the insult ended the dialog with the NPC's last line]",
        DialogConversationPhase.Ended when conversation.End!.Kind == DialogEndKind.HostileRefusal => "[the NPC turned hostile and ended the dialog with its last line]",
        DialogConversationPhase.Ended => "[dialog closed]",
        DialogConversationPhase.AtFrontier => $"[stopped at a frontier: {conversation.Frontier!.Kind} at node {conversation.Frontier.Node.Value}{Where(conversation.Frontier.Source)}]",
        DialogConversationPhase.Failed => $"[failed: {conversation.Failure!.Kind} at node {conversation.Failure.Node.Value}{Where(conversation.Failure.Source)}]",
        _ => string.Empty,
    };

    public static string Effect(DialogEffectReceipt receipt)
    {
        var command = receipt.Command switch
        {
            GlobalFlagWriteCommand global => $"GF {global.Flag} = {(global.Value ? 1 : 0)}{(receipt.GlobalFlag?.Disposition == GlobalFlagWriteDisposition.NoChange ? " (already set)" : string.Empty)}",
            LocalFlagWriteCommand local => $"LF {local.Index} = {local.Value}",
            QuestStateCommand quest => $"QU {quest.QuestId} -> {quest.State}",
            RumorLogCommand rumor => $"RU {rumor.RumorId} logged",
            QuellRumorCommand quell => $"RQ {quell.RumorId} quelled",
            ReactionCommand reaction => reaction.Mode == DialogReactionMode.Target ? $"RE target {reaction.Value}"
                : $"RE adjust {reaction.Value:+0;-0;+0}{(receipt.Source.FieldKind == DlgFieldKind.Text ? " (insult)" : string.Empty)}",
            GiveItemCommand item => $"IN item name {item.ItemName} NPC -> PC",
            TakeItemCommand take => $"IN item name {take.ItemName} PC -> NPC",
            CounterWriteCommand counter => $"LC {counter.Index} = {counter.Value}",
            KillNpcCommand => "NK NPC killed",
            GiveNewspaperCommand give => $"p: newspaper issue {give.Issue} given",
            HealerSkillCommand heal => $"h: heal skill {heal.Skill} on the PC",
            HealerSpellCommand cast => $"h: spell {cast.Spell} on the PC{(cast.Free ? " (free)" : string.Empty)}",
            CompanionCommand companion => companion.Action switch { DialogCompanionAction.Wait => "WA NPC waits", DialogCompanionAction.Leave => "LV NPC leaves the party", DialogCompanionAction.SpreadOut => "SO spread out", _ => "SC spread out cleared" },
            MarkAreaCommand area => $"MM area {area.Area} known",
            AlignmentCommand alignment => alignment.Mode == DialogReactionMode.Target ? $"AL set {alignment.Value}" : $"AL adjust {alignment.Value:+0;-0;+0}",
            SkillTrainingCommand training => $"TR skill {training.Skill} -> tier {training.Training}",
            FatePointCommand => "FP fate point +1",
            JoinCommand => "JO follow request",
            ReputationCommand reputation => $"RP {(reputation.Add ? "add" : "remove")} {reputation.Reputation}",
            ScriptStoreCommand store => $"{store.Store switch { DialogScriptStore.GlobalVariable => "GV", DialogScriptStore.PcVariable => "PV", _ => "PF" }} {store.Index} = {store.Value}",
            _ => receipt.Command.GetType().Name,
        };
        return $"#{receipt.Ordinal} turn {receipt.Turn}: {command} [{receipt.Outcome}]";
    }

    private static string Where(DialogOperationSource? source) => source is { } s ? $", record {s.RecordId.Value} {s.FieldKind} op {s.OperationOrdinal}" : string.Empty;
}
