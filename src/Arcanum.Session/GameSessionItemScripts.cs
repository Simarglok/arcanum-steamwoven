using System.Collections.Immutable;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Randomness;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-042: an item's script attachment the session keeps because a run changed it (a wield-on script counting the effects it
/// added in a counter, ledger WE3): the item's entity, the attachment point and the slot as the run left it. Session item runs read it
/// instead of the host's data slot.
/// </summary>
public sealed record SessionItemScriptSlot(string Entity, int Point, int Script, uint LocalFlags, uint Counters);

/// <summary>
/// ARC-DEV-097 (MIG8, TM9, GR7, SA4): one element of a prototype's script array, as the host's prototype data holds it: the attachment point, the
/// script number (0 is "no script"; the element stays present, SA1), the 32 local flags and the four counters. An object created from the
/// prototype reads these until its first write.
/// </summary>
public readonly record struct SessionPrototypeScript(int Point, int Script, uint LocalFlags, uint Counters);

public sealed partial class GameSessionOwner
{
    /// <summary>ARC-SCRIPT-042: the item script slots the session keeps, by entity in ordinal order and then by point.</summary>
    internal IReadOnlyList<SessionItemScriptSlot> QueryItemScriptSlots()
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_inventory.CaptureScriptSlots());
    }

    // ARC-SCRIPT-2394 (IV20): the experience awards an item move's committed runs gave the hero (give quest experience, a completed quest), in order. Not state: never saved, and the host takes them in the frame the move was made in
    // (TakeItemScriptAwards) to pass the follower level step and the level-up messages on, as it does for the awards of a talk or a use script.
    private readonly List<SessionExperienceAward> _itemScriptAwards = [];
    private readonly List<AdvancementSheet> _itemScriptPointWrites = [];

    /// <summary>
    /// ARC-SCRIPT-2394 (IV20): the experience awards the committed item moves gave the hero since the last call, in order (the awards that wrote no level and gave no follower step are not queued). The host passes each one's level-up messages and follower step on
    /// (<see cref="SessionExperienceAward.LevelUps"/>, <see cref="SessionExperienceAward.Followers"/>), as for the awards of a talk. Not saved: a save first has the host take them (ARC-SCRIPT-3599, <see cref="HasUnappliedItemRunEffects"/>).
    /// </summary>
    public IReadOnlyList<SessionExperienceAward> TakeItemScriptAwards()
    {
        ThrowIfDisposed();
        var awards = _itemScriptAwards.ToArray();
        _itemScriptAwards.Clear();
        ImmutableArray<AdvancementSheet> writes = [.. _itemScriptPointWrites];
        _itemScriptPointWrites.Clear();
        RewieldHeroPointWrites(writes);
        return Array.AsReadOnly(awards);
    }

    private Func<int, IReadOnlyList<SessionPrototypeScript>?>? _prototypeScripts;

    // ARC-COMBAT-2182, ARC-SCRIPT-2887: the made item (entity and kind) a hero's throw splits off a stack for, or a created object an NPC's or container's list takes in (NewNpcEntry), only while its scripts run before it is created; null otherwise. Not state.
    private (string Entity, SessionItemKind Kind)? _pendingMade;

    /// <summary>
    /// ARC-DEV-097 (MIG8, TM9, GR7, SA4): attaches the host's prototype data for the script arrays of the objects the session creates from a
    /// prototype (<c>made:n</c> items): a created object owns no array and reads its prototype's until its first write, which copies every point
    /// of the prototype's array onto it (SA3). Not state: it is never saved and is the host's to attach again after a restore (the way
    /// <see cref="AttachItemWeights"/> is; the viewer attaches the scripts' source wherever it builds or restores a session, ARC-DEV-099, and both again when a script creates an item); null detaches it. Without one, or for a prototype it answers null or an invalid array for (a point
    /// outside 0..35 or twice, the dialog-override point 31 the store refuses, a script number outside 0..99999), a created item has no attachment
    /// until a run writes one, which is the older behaviour.
    /// </summary>
    public void AttachItemScripts(Func<int, IReadOnlyList<SessionPrototypeScript>?>? scripts)
    {
        ThrowIfDisposed();
        _prototypeScripts = scripts;
    }

    /// <summary>ARC-DEV-099: whether a prototype source is attached now (<see cref="AttachItemScripts"/>); a host check that it attached the source
    /// where it builds or restores a session. A read of the current state, in no revision.</summary>
    public bool HasItemScriptSource
    {
        get
        {
            ThrowIfDisposed();
            return _prototypeScripts is not null;
        }
    }

    /// <summary>
    /// ARC-DEV-097 (MIG8, SA2–SA4): the attachment an item has at a point now, as a script run reads it: the slot the session kept for the
    /// item (a run changed it), else, for an item the session created from a prototype that owns no kept slot, the prototype's element from
    /// <see cref="AttachItemScripts"/>; null for any other item (a map item's loaded slot is the host's data) and for a point with no element.
    /// A read of the current state, in no revision.
    /// </summary>
    public SessionItemScriptSlot? QueryItemScriptSlot(string entity, int point)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        if (_inventory.ScriptSlots.TryGetValue((entity, point), out var kept)) return new(entity, point, kept.Script, kept.LocalFlags, kept.Counters);
        return InheritedSlot(entity, point) is { } slot ? new(entity, point, slot.Script, slot.LocalFlags, slot.Counters) : null;
    }

    /// <summary>
    /// ARC-SCRIPT-1594 (VT8, SA3): keeps the slot a run left on an item the session made from a prototype (a made item or one of the starting kit, which own no object row). The first write to such an item copies every point of the prototype's array
    /// onto it (the original's setter deep-copies the whole array into an instance that owns none, <see cref="ItemScriptRuns"/>), then the written point replaces its copy. A slot equal to the one the item reads now changes nothing. Refused for an
    /// invalid entity or a point or script number outside the store's range (<see cref="GameSessionFailure.InvalidItem"/>), a stale version, an entity that is no made or kit item and holds no kept slot at the point (<see cref="GameSessionFailure.ItemNotAvailable"/>), a full
    /// slot store (<see cref="GameSessionFailure.BudgetExceeded"/>) and an exhausted revision. One revision.
    /// </summary>
    public GameSessionMutationResult StoreItemScriptSlot(GameSessionVersion expected, SessionItemScriptSlot slot)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(slot);
        if (!SessionValidation.Entity(slot.Entity) || slot.Point is < 0 or >= ScrPoint.Count || slot.Point == ScrPoint.DialogOverride
            || slot.Script is < 0 or > Arcanum.Data.Scripts.ScrCatalogue.MaxScriptNumber) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, Version);
        if (!IsCurrent(expected)) return new(GameSessionDisposition.Rejected, GameSessionFailure.StaleVersion, Version);
        // ARC-SCRIPT-3646: a map item that a committed item run already gave a kept slot at the point takes the later write there too.
        if (MadeKind(slot.Entity) is null && !_inventory.ScriptSlots.ContainsKey((slot.Entity, slot.Point))) return new(GameSessionDisposition.Rejected, GameSessionFailure.ItemNotAvailable, Version);
        var now = QueryItemScriptSlot(slot.Entity, slot.Point);
        if (now is { } same && same.Script == slot.Script && same.LocalFlags == slot.LocalFlags && same.Counters == slot.Counters
            || now is null && slot is { Script: 0, LocalFlags: 0, Counters: 0 }) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        var writes = new Dictionary<(string Entity, int Point), ScrSlot>();
        foreach (var element in InheritedSlots(slot.Entity))
            if (element is not { Script: 0, LocalFlags: 0, Counters: 0 }) writes[(slot.Entity, element.Point)] = new(element.Script, element.LocalFlags, element.Counters);
        writes[(slot.Entity, slot.Point)] = new(slot.Script, slot.LocalFlags, slot.Counters);
        if (writes.Keys.Count(key => !_inventory.ScriptSlots.ContainsKey(key)) > SessionItemScripts.MaxStoredSlots - _inventory.ScriptSlots.Count)
            return new(GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, Version);
        if (_revision == long.MaxValue) return new(GameSessionDisposition.Rejected, GameSessionFailure.RevisionExhausted, Version);
        foreach (var (key, value) in writes) _inventory.ScriptSlots[key] = value;
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// ARC-UI-1458 (FR-ITEM-008, FR-MAGIC-007): the saved kind of an item the session holds that stands on a prototype and owns no object row in any
    /// map: a made item (<c>made:n</c>) or one of the starting kit (<c>kit:n</c>), wherever it is now: the hero's lists, the ground, or an NPC's
    /// or container's list. A viewer describes such an item (the item window of an Identify, of a hover) from it, since no map row names its
    /// prototype. Null for any other entity (an item with a row, an unknown one, a deleted one nobody holds). A read of the current state, in no
    /// revision. Null for an invalid entity id too.
    /// </summary>
    public SessionItemKind? QueryPrototypeItemKind(string entity)
    {
        ThrowIfDisposed();
        return SessionValidation.Entity(entity) ? MadeKind(entity) : null;
    }

    // The kind of an item made from a prototype (a made item or one of the starting kit, ARC-UI-1458: the original makes every object as a copy of its prototype (docs/architecture/original-object-model.md),
    // so a kit item owns no row and reads its prototype's script array; the kit's creation itself was not read separately, F0) wherever the session holds it: the hero's
    // made items, the hero's kit, the ground, or an NPC's or container's list.
    private SessionItemKind? MadeKind(string entity)
    {
        // ARC-COMBAT-2182: the stack a hero's throw is about to split off answers as the made item it will be while the throw's scripts run (it is created after them).
        if (_pendingMade is { } pending && pending.Entity == entity) return pending.Kind;
        var origin = ObjectOriginOf(entity);
        if (origin is not (SessionObjectOrigin.Made or SessionObjectOrigin.Kit)) return null;
        foreach (var made in _inventory.Made)
            if (made.Entity == entity) return made.Kind;
        foreach (var kit in _inventory.Kit)
            if (kit.Entity == entity) return kit.Kind;
        if (_inventory.PlacedItem(entity) is { } placed) return placed.Kind;
        if (_inventory.NpcOf(entity) is { } holder)
            foreach (var added in _inventory.Lists.Of(holder))
                if (added.Entity == entity) return added.Kind;
        return null;
    }

    // SA4: the prototype's array of an item the session created, when the item owns no slot of its own yet (the array is read through the
    // prototype until the first write); empty otherwise. The array is the host's answer checked against what the store can keep.
    private IReadOnlyList<SessionPrototypeScript> InheritedSlots(string entity)
    {
        if (_prototypeScripts is null || MadeKind(entity) is not { } kind || _inventory.ScriptSlots.Keys.Any(key => key.Entity == entity)) return [];
        var array = _prototypeScripts(kind.Prototype);
        ThrowIfDisposed();
        if (array is null) return [];
        var points = new HashSet<int>();
        foreach (var element in array)
            if (element.Point is < 0 or >= ScrPoint.Count || element.Point == ScrPoint.DialogOverride || element.Script is < 0 or > Arcanum.Data.Scripts.ScrCatalogue.MaxScriptNumber ||
                !points.Add(element.Point)) return [];
        return array;
    }

    private ScrSlot? InheritedSlot(string entity, int point)
    {
        foreach (var element in InheritedSlots(entity))
            if (element.Point == point) return new(element.Script, element.LocalFlags, element.Counters);
        return null;
    }

    // ARC-SCRIPT-041: a gate script returned skip default, so the item stays where it is. What the run did still happens, as in the
    // original: its global flag writes (one revision when there are any), its printed lines and (ARC-SCRIPT-042) its effects and slots.
    private InventoryMutationResult Declined(int point, ItemScriptRuns runs)
    {
        runs.Prepare();
        if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
        var changed = runs.Changes || runs.AppliedAtLine;
        if (changed)
        {
            runs.Commit();
            Revise();
        }
        return new(changed ? GameSessionDisposition.Changed : GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, new(_identity, _revision))
            { DeclinedBy = point, Scripts = runs.Runs, Messages = runs.Messages };
    }

    /// <summary>
    /// ARC-SCRIPT-041: the item script runs of one transfer or (ARC-SCRIPT-042) one equipment move, in order, under
    /// <see cref="SessionItemScripts.Admission"/>. Each run reads what the earlier runs of the move did (the original applies a run's
    /// changes before the next event): their global flags, the item slots they changed and, for the magick-tech adjustment, the hero's
    /// aptitude under their effect changes. Nothing is applied before <see cref="Commit"/> but what a host applied at its line (<see cref="AtLine"/>, ARC-SCRIPT-4380). The first run whose effects the session cannot
    /// apply sets <see cref="Failure"/>, and later runs are not made.
    /// </summary>
    internal sealed partial class ItemScriptRuns
    {
        private readonly GameSessionOwner _owner;
        private readonly ISessionItemScriptHost _host;
        private readonly int _map;
        private readonly SessionFlagReads _reads;
        private readonly List<SessionItemScriptRun> _runs = [];
        private readonly List<SessionScriptMessage> _messages = [];
        private readonly List<ScrFlagWrite> _writes = [];
        // ARC-MAGIC-041 (TI8): the deferred call requests of the runs (call script in, remove script call), in action order; the commit puts
        // them in the session's event queue.
        private readonly List<ScrCallRequest> _calls = [];
        // ARC-SCRIPT-042: the items of the move with their magick/tech complexity (the objects whose slots and power ratios the runs may
        // use), the slots the runs changed, and the hero's effect list as the runs leave it with the steps that lead there.
        private readonly IReadOnlyDictionary<string, int> _items;
        private readonly Dictionary<(string Entity, int Point), ScrSlot> _slots = [];
        // ARC-SCRIPT-2432 (IV40): the attachment slots the runs so far changed on objects that are not items of the move (a looped critter's dialog point), planned as map changes in _artEdits; a later run of the move reads them (Slot) before the commit writes them.
        private readonly Dictionary<(ScrObjectRef Object, int Point), ScrSlot> _objectSlots = [];
        private readonly List<SessionEffect> _entries;
        private readonly List<EffectStep> _steps = [];
        private readonly Dictionary<int, SessionEffectDefinition> _definitions;
        private PreparedEffects? _prepared;
        private Dictionary<(string Entity, int Point), ScrSlot>? _planned;
        // ARC-MAGIC-1644: the wearer when it is an NPC (the hero otherwise): its list, stats and aptitude are the runs' reads and its effect list their target. The actions on the NPC's
        // list in order, as they apply.
        private readonly NpcWearer? _npc;
        private readonly List<NpcEffectOp> _npcOps = [];
        // ARC-SCRIPT-2335 (IV5): the map changes of the runs' change art number actions (the art ids and the closed frames of containers), planned by the host while the runs are made and written by the commit; the objects they
        // name (one change of an object a move, a second is not modelled and refuses the move).
        private readonly List<MapChangeEdit> _artEdits = [];
        private readonly HashSet<string> _artEntities = new(StringComparer.Ordinal);
        // ARC-SCRIPT-2375 (IV28, IV29): the story-state number the runs so far raised it to (the one global number, read by the later runs and raised by the commit), and the rumors the hero learns, in action order.
        private int? _storyRaised;
        // ARC-SCRIPT-2375 (IV30): the name number each renamed item of the move has so far, which a later run of the move reads (NameOf) before the commit writes it.
        private readonly Dictionary<string, int> _namePending = new(StringComparer.Ordinal);
        private readonly List<int> _rumors = [];
        // ARC-SCRIPT-3586: the state each toggled sector of the move ends in (read by the later runs; the host applies the toggles), the creations of the runs (checked together against the world host) and whether a run asked the hero's auto-level scheme.
        private readonly Dictionary<(int X, int Y), bool> _sectorBlocked = [];
        private readonly List<ScrCreateRequest> _creations = [];
        private readonly List<ScrSkillUse> _skillUses = [];
        private readonly List<ScrTeleport> _teleports = [];
        private bool _heroSchemeAsked;
        // ARC-SCRIPT-3597: the object-state requests of the runs the host applies after the commit, whether one of them holds every later run back, and (ARC-SCRIPT-4091) whether one holds back only a run that asks about shared state.
        private readonly List<ScrObjectStateRequest> _states = [];
        private bool _unappliedState;
        private bool _unappliedQuestionState;

        // ARC-SCRIPT-4091 (ledger IHR1): of the requests a script could read, those a later run is not made after, and those it is made after as long as it asks nothing about shared state. A request on an item of the move is of the first kind.
        private bool HoldsBack(ScrObjectStateRequest state) => ReadByScripts(state)
            && !(SeenOnlyByQuestions(state, _host) && !IsMoveItem(state.Object));

        private bool DamageWaits { get; set; }

        private int[] ResistanceEntries() => [.. _entries.Where(entry => _definitions.TryGetValue(entry.Number, out var definition)
            && definition.Changes.Any(change => change.Kind == Arcanum.Data.Characters.EffectAttributeKind.Resistance)).Select(entry => entry.Number).Order()];

        private bool HoldsBackQuestions(ScrObjectStateRequest state) => ReadByScripts(state) && !HoldsBack(state);
        // ARC-SCRIPT-2374 (IV18–IV21): the quest writes of the runs, planned over copies of what they touch (the PC's record, the quest's shared state) so the runs' later quest reads see them, and written by the commit without a revision
        // of their own. The experience awards of the move (ARC-SCRIPT-2410, IV20) are planned in order, each over the hero as the one before left it (a level-free award changes the experience only; one that raises a level is the move's last award and is queued for the host at the commit, ARC-SCRIPT-2394).
        private readonly Dictionary<int, SessionQuest> _questRecords = [];
        private readonly Dictionary<int, SessionQuestState> _questShared = [];
        // The experience each award gives, as 0x45F110 computes it under the hero's effects at its place in the move's order (the experience gain effect): the commit gives these again to the hero as it is then (a hero rewield plans the runs, then writes
        // the stat that caused it, then commits: a plan-time snapshot of the hero would revert that write; a level-free award changes experience only, which no stat write touches).
        private readonly List<int> _questGains = [];
        private SessionHeroState? _questHero;
        // The quest requests are planned as the run makes them (IScrQuestWrites), so the run's later quest reads see them; the first refusal ends the move once the run is over. The awards the current run gave.
        private GameSessionFailure _questFailure;
        private int _awardsInRun;
        private int _questRequestsInRun;
        // ARC-SCRIPT-2394: a planned award raises a level, which changes the hero's level and stats (an auto-level scheme may buy): a get stat or a power ratio read after it (this run's trace, or any later run of the move) would have read the changed hero in the original; a further
        // award is not planned over it (the scheme's purchases read the hero's stats, which the plan does not carry). Whether an earlier run's award raised a level, as this run began.
        // ARC-SCRIPT-2378 (IV32–IV35): the state each toggled monster generator slot of the move ends in (the last toggle of the slot, as the interpreter's request carries it), planned so the later runs' condition 46 sees it and written by the commit.
        private readonly Dictionary<int, bool> _generatorBlocked = [];
        private bool _awardRaisesLevel;
        private bool _raisedBeforeRun;
        // ARC-SCRIPT-2377 (IV44): the generator as the move's runs have drawn from it (a copy of the session's stream, taken at the first draw; the commit makes it the session's), and whether a draw ran past the end of the sequence (the move is refused).
        private SeededRandom? _trialRandom;
        private long _randomStart;
        private bool _randomExhausted;
        // ARC-SCRIPT-2377 (IV46, SQ11): the fate points the runs grant the hero (one per request for a PC), raised by the commit.
        private int _fateGrants;
        // ARC-SCRIPT-3786: the hero's blessing and curse lists as the move's runs leave them (copied at the first question or change).
        private List<SessionBlessing>? _blessings, _curses;
        private bool _blessingsChanged;
        // ARC-UI-3873: the adds the commit leaves a receipt of, in action order.
        private readonly List<SessionBlessingReceipt> _received = [];

        // ARC-SCRIPT-4611: while a run with no shown map applies at its lines (and no earlier run left a change collected), the held lists are the session's as they are now, so a line after a removal reads it.
        private bool _appliesWithoutMap;
        private List<SessionBlessing> Held(SessionBlessingKind kind)
        {
            if (_appliesWithoutMap && !_runs.Any(earlier => ChangesEffects(earlier.Run))) _blessings = _curses = null;
            return kind == SessionBlessingKind.Blessing ? _blessings ??= [.. _owner._effects.Blessings] : _curses ??= [.. _owner._effects.Curses];
        }

        /// <summary>ARC-SCRIPT-3786 (SQ6): whether the hero holds the blessing or curse, after the changes of the move's earlier runs.</summary>
        internal bool HoldsBlessing(SessionBlessingKind kind, int number) => _owner._hero is not null && Held(kind).Any(held => held.Number == number);

        private static bool IsBlessingChange(ScrStateKind kind) => kind is ScrStateKind.AddBlessing or ScrStateKind.RemoveBlessing or ScrStateKind.AddCurse or ScrStateKind.RemoveCurse;

        private static bool ChangesEffects(ScrRunResult run) => run.Effects.EffectChanges.Count > 0 || run.Effects.States.Any(state => IsBlessingChange(state.Kind));

        private static bool IsEffectAction(int action) => action is Arcanum.Data.Scripts.ScrCatalogue.Action.AddEffect or Arcanum.Data.Scripts.ScrCatalogue.Action.RemoveEffect
            or Arcanum.Data.Scripts.ScrCatalogue.Action.AddBlessing or Arcanum.Data.Scripts.ScrCatalogue.Action.RemoveBlessing
            or Arcanum.Data.Scripts.ScrCatalogue.Action.AddCurse or Arcanum.Data.Scripts.ScrCatalogue.Action.RemoveCurse;

        // A call's callee actions are not in the run's trace.
        private static bool IsCall(int action) => action is Arcanum.Data.Scripts.ScrCatalogue.Action.CallScript or Arcanum.Data.Scripts.ScrCatalogue.Action.CallScriptEx;

        internal ItemScriptRuns(GameSessionOwner owner, ISessionItemScriptHost host, int map, IReadOnlyDictionary<string, int> items, NpcWearer? npc = null)
        {
            _owner = owner; _host = host; _map = map; _items = items; _npc = npc;
            if (npc is null)
            {
                _entries = [.. owner._effects.Entries];
                _definitions = new(owner._effects.Definitions);
            }
            else
            {
                var view = owner.QueryNpcEffects(npc.Target);
                _entries = [.. view?.Entries ?? []];
                _definitions = view is null ? [] : view.Definitions.ToDictionary(rule => rule.Number);
            }
            _reads = new(owner, host, this, (host as ISessionItemWorldHost)?.WorldService(map));
        }

        /// <summary>ARC-AI-1655, ARC-MAGIC-1684: the runs' triggerer is an NPC (its ground pickup, its best-items wield): a printed line is read for an NPC triggerer (<see cref="ISessionItemScriptHost.PrintedLineForNpc"/>). Every other move keeps the hero's reading, whatever its triggerer.</summary>
        internal bool NpcTriggerer { get; set; }

        /// <summary>ARC-MAGIC-1644 (IE7, WE6): the runs are the rewield's: the condition "items are being rewielded" answers true (0x5E87E8).</summary>
        internal bool Rewielding { get; init; }

        /// <summary>ARC-MAGIC-1744 (ledger RM3c, IE7): for the hero's rewield, the hero's stored stats as the runs read them: the state's array with the store of the magick or tech points that caused the rewield laid in (the setter stores
        /// before it rewields). Null for every other move: the runs read the hero as the session holds it.</summary>
        internal IReadOnlyList<int>? HeroStored { get; init; }

        /// <summary>Whether the wearer is the hero (an NPC wearer's runs meet the hero as another object, which the session holds no stats of).</summary>
        internal bool WearsHero => _npc is null;

        /// <summary>The wearer's entity: the hero's, or the NPC's.</summary>
        private string Wearer => _npc?.Entity ?? SessionEventKinds.PlayerEntity;

        /// <summary>ARC-MAGIC-1684, ARC-SCRIPT-4022: an effect the runs added to or removed from an NPC wearer's list changes a skill the best-items choice scores a weapon with (bow, melee, throwing, firearms), which the session does not model.</summary>
        internal bool NpcWeaponSkillEffects { get; private set; }

        private static bool TouchesWeaponSkills(SessionEffectDefinition definition) => definition.Changes.Any(c => c.Kind switch
        {
            Arcanum.Data.Characters.EffectAttributeKind.BasicSkill => c.Attribute is (int)Skill.Bow or (int)Skill.Melee or (int)Skill.Throwing,
            Arcanum.Data.Characters.EffectAttributeKind.TechSkill => c.Attribute == SkillRules.FamilyIndex(Skill.Firearms),
            _ => false,
        });

        /// <summary>ARC-MAGIC-1684: the number of actions the runs so far have made on an NPC wearer's effect list (0 for the hero).</summary>
        internal int NpcEffectChanges => _npcOps.Count;

        /// <summary>
        /// ARC-MAGIC-1684, ARC-SCRIPT-4022: what the best-items choice reads of an NPC wearer (<see cref="EquipmentChooser"/>: its damage bonus, aptitude and extraordinary intelligence, and the dexterity and perception that cap its weapon skills) under the
        /// effect list the runs so far left, as the character rules derive them from the NPC's stored stats; null for the hero as wearer and for stored values or a list the rules refuse.
        /// </summary>
        internal NpcChooserReads? ChooserReads() =>
            _npc is { } npc && NpcList() is var (entries, definitions) && _owner.NpcScriptSnapshot(npc, entries, definitions) is { } snapshot
                ? new(snapshot.GetEffective(CharacterStat.DamageBonus), snapshot.GetEffective(CharacterStat.MagickTechAptitude), snapshot.GetEffective(CharacterStat.Intelligence) >= CharacterStatRules.ExtraordinaryThreshold,
                    snapshot.GetEffective(CharacterStat.Dexterity), snapshot.GetEffective(CharacterStat.Perception))
                : null;

        internal GameSessionFailure Failure { get; private set; }
        internal IReadOnlyList<SessionItemScriptRun> Runs => _runs.AsReadOnly();
        internal IReadOnlyList<SessionScriptMessage> Messages => _messages.AsReadOnly();

        /// <summary>ARC-SCRIPT-2880: the map changes the runs plan (the change art number actions), which the commit writes; the caller that writes changes of its own checks that both fit together.</summary>
        internal IReadOnlyList<MapChangeEdit> PlannedArtEdits => _artEdits.AsReadOnly();
        /// <summary>ARC-MAGIC-1830: the eye candy requests (<see cref="ScrEffects.EyeCandies"/>) of the runs so far, in run and action order, for the host to show as it shows the lines (<see cref="Messages"/>) once the runs are applied; a run the session refused has none.</summary>
        internal IReadOnlyList<ScrEyeCandy> EyeCandies => _runs.SelectMany(run => run.Run.Effects.EyeCandies).ToArray();
        /// <summary>Whether committing changes the session: a flag write, a script store cell that differs from the session's (ARC-DEV-152),
        /// a slot or an effect change, a deferred call to schedule or one to remove that is pending (ARC-MAGIC-041).</summary>
        internal bool Changes => _writes.Count > 0 || _slots.Count > 0 || _steps.Count > 0 || _npcOps.Count > 0 || RecipientChanges || _owner.EffectiveChanges(_owner.PlaceCreatedCritterWrites(_artEdits)).Length > 0 || _owner.ScriptCallsChange(_calls) || _reads.StoreChanges || _questRecords.Count > 0 || _questShared.Count > 0 || _questGains.Count > 0 || GeneratorChanges
            || _storyRaised is { } raised && raised > _owner._story.StoryState || _rumors.Any(rumor => !_owner._story.Rumors.ContainsKey(rumor)) || RandomDrawn || FateChanges || _blessingsChanged || HandUps.Any();

        /// <summary>ARC-SCRIPT-2377 (IV44): whether the runs drew from the generator (the commit moves the session's stream on).</summary>
        // ARC-SCRIPT-3567, ARC-SCRIPT-3586: the runs with something the host applies after the commit (<see cref="HasHandUp"/>); one is enough to commit the move.
        private IEnumerable<(ScrEffects Effects, ScrObjectStateRequest[] States)> HandUps =>
            _runs.Select(run => (run.Run.Effects, States: run.Run.Effects.ObjectStates.Where(IsHandedUp).ToArray())).Where(run => run.States.Length > 0 || HasHandUp(run.Effects));

        // ARC-SCRIPT-3597: the object-state requests the session does not plan itself: change art number is planned here, and so are toggle state and rename of an item of the move; every other is the host's.
        private bool IsHandedUp(ScrObjectStateRequest state) => state.Change switch
        {
            ScrObjectStateChange.ChangeArtNumber => false,
            // The move's own destroy is no hand-up (read at the commit, over every run's effects; the planning loop takes it before it asks).
            ScrObjectStateChange.Destroy when InsertedDestroyed && DestroysInserted(state) => false,
            ScrObjectStateChange.ToggleOff or ScrObjectStateChange.Rename => state.Object.Map != _map || !_items.ContainsKey(state.Object.Code),
            _ => true,
        };

        /// <summary>ARC-SCRIPT-3586: the blocked state a sector has after the move's earlier runs and the hand-ups not applied yet, else the session's.</summary>
        internal bool SectorBlockedNow(int x, int y) =>
            _sectorBlocked.TryGetValue((x, y), out var blocked) ? blocked : _owner.PendingSectorBlocked(_map, x, y) ?? _owner.QuerySectorBlocked(new SessionMapId(_map), x, y);

        private bool RandomDrawn => _trialRandom is { } trial && trial.Draws != _randomStart;

        /// <summary>ARC-SCRIPT-2377 (IV46): whether the granted fate points change the hero (at 100 points a grant is lost, FT7; a session without a hero grants none).</summary>
        private bool FateChanges => _fateGrants > 0 && _owner._hero is { } hero && hero.State.Fate.Points < FateRules.MaxPoints;

        /// <summary>
        /// ARC-SCRIPT-2377 (IV44, PG5): the number a random action draws, both bounds included, from the move's own copy of the session's generator. A draw past the end of the sequence answers the low bound and refuses the move
        /// (<see cref="GameSessionFailure.RandomExhausted"/>), as the other session rolls do.
        /// </summary>
        internal int Draw(int low, int high)
        {
            if (_trialRandom is null) { _randomStart = _owner._random.Draws; _trialRandom = new SeededRandom(_owner._random.Seed, _randomStart); }
            if (_trialRandom.TryNext(low, high, out var value)) return value;
            _randomExhausted = true;
            return low;
        }

        /// <summary>ARC-SCRIPT-3893: whether an earlier run of the move had effects, which the host's world service does not see before the commit.</summary>
        internal bool HasEarlierEffects => _runs.Any(run => !run.Run.Effects.IsEmptyBesidesLines);

        /// <summary>ARC-SCRIPT-3893: whether an earlier run of the move teaches the PC the rumor.</summary>
        internal bool LearnsRumor(int rumor) => _rumors.Contains(rumor);

        /// <summary>ARC-SCRIPT-3893: the off state the move's earlier toggles leave an item of the move in, or null.</summary>
        internal bool? PlannedOff(ScrObjectRef obj) => obj.Map == _map && _offState.TryGetValue(obj.Code, out var off) ? off : null;

        /// <summary>ARC-SCRIPT-2375 (IV30): the name number an earlier run of the move gave the item, or null.</summary>
        internal int? PendingName(ScrObjectRef obj) => obj.Map == _map && _namePending.TryGetValue(obj.Code, out var number) ? number : null;

        /// <summary>ARC-SCRIPT-2375 (IV28): the story-state number as the next run reads it: the one the move's earlier runs raised it to, else the session's.</summary>
        internal int StoryNow => _storyRaised ?? _owner._story.StoryState;

        /// <summary>ARC-SCRIPT-2378 (IV33): whether a toggled generator slot ends in a state other than the session's (a second toggle of the same slot may put it back).</summary>
        private bool GeneratorChanges => _generatorBlocked.Any(pair => (_owner.QueryGeneratorSlot(pair.Key)?.Blocked ?? false) != pair.Value);

        /// <summary>ARC-SCRIPT-2378 (IV33): the blocked state a slot has after the move's earlier runs, null when none toggled it (the session's table then answers).</summary>
        internal bool? PlannedGenerator(int slot) => _generatorBlocked.TryGetValue(slot, out var blocked) ? blocked : null;

        // ARC-SCRIPT-2593 (ledger IV47, IV74): the item an NPC's insertion may be destroyed by its own insert-item run, set by a move that can apply it; whether it was.
        internal string? Destroyable { get; set; }
        internal bool InsertedDestroyed { get; private set; }
        private bool _inserting;
        internal bool IsMoveItem(ScrObjectRef obj) => obj.Map == _map && _items.ContainsKey(obj.Code);

        // A request handed up by an earlier run of the move (or earlier in the destroying run) that names the item: the host would apply it to the gone item.
        internal bool HandsUpFor(string item) => _states.Any(state => state.Object.Code == item || state.Other?.Code == item);

        private bool DestroysInserted(ScrObjectStateRequest state) => state.Change == ScrObjectStateChange.Destroy && state.Object.Map == _map && state.Object.Code == Destroyable;

        /// <summary>ARC-SCRIPT-4380 (ledger IAT22): the runs of this move apply their effects at their line when the host can (<see cref="ISessionItemScriptHost.BeginImmediateRun"/>); the caller has no move to commit before them.</summary>
        internal bool AtLine { get; init; }

        /// <summary>ARC-SCRIPT-4396 (IV47): the NPC whose list holds the item of the move while its insert-item script runs (a give to an NPC); a destroy of the item at its line then goes through the NPC's removal.</summary>
        internal string? ItemInNpcList { get; set; }

        /// <summary>ARC-SCRIPT-4395 (IAT23): the current run applies at its line over a session that already holds the move, so what it asks (the worn, held and wielded questions, the armour, skills, vitals) is answered as the world has it and no
        /// earlier effect of the move is pending; false for a planned run.</summary>
        internal bool Live { get; private set; }

        /// <summary>
        /// ARC-SCRIPT-4395 (IAT23): the end of runs made after the move was applied (<see cref="AtLine"/> over a host that answers <see cref="ISessionItemScriptHost.AppliesAtLine"/>): what the run collected instead of applying at its line is checked and committed;
        /// a run refused (or a check that fails) keeps what applied at its line and its own slots, never the move (IAD4). Returns the failure, <see cref="GameSessionFailure.None"/> when the runs ended whole. The caller takes the move's revision.
        /// </summary>
        internal GameSessionFailure FinishAtLine()
        {
            Prepare();
            if (Failure != GameSessionFailure.None)
            {
                if (AppliedAtLine) KeepAppliedSlots();
                return Failure;
            }
            if (Changes) Commit();
            return GameSessionFailure.None;
        }

        /// <summary>Whether any request of the runs applied at its line: the session then changed whatever the plan holds.</summary>
        internal bool AppliedAtLine { get; private set; }

        // The experience awards the run's quest writes gave at their line: the level-up messages and the followers' step go to the host as a committed move's awards do (TakeItemScriptAwards).
        private void AddImmediateAward(SessionExperienceAward award)
        {
            if (award.Followers is not null || award.LevelUps is not null) _owner._itemScriptAwards.Add(award);
        }

        internal ScrRunResult? Run(int point, string attachee, string triggerer, string? extra)
        {
            if (Failure != GameSessionFailure.None) return null;
            _inserting = point == SessionScriptPoint.InsertItem && attachee == Destroyable;
            _reads.RatioReads = 0;
            _reads.StatReads.Clear();
            _reads.AskedShared = false;
            _awardsInRun = 0;
            _questRequestsInRun = 0;
            _raisedBeforeRun = _awardRaisesLevel;
            using var host = ScrRefusalRecord.ForHost("session-item");
            // ARC-SCRIPT-4380 (ledger IAT22): a run the caller marked AtLine and whose host can apply at a line applies every effect group as its line runs, in action order, so the planning below sees only what is left collected.
            // ARC-SCRIPT-4611: asked whether the host answers world questions or not (no shown map); what it cannot apply stays collected.
            using var immediate = AtLine ? _host.BeginImmediateRun(_owner._rules.Scripts, _reads.AnswersEverything ? SessionItemScripts.Admission : SessionItemScripts.OwnAdmission, new ScrObjectRef(_map, attachee), AddImmediateAward, ItemInNpcList) : null;
            // ARC-SCRIPT-4611: a host that leaves an effect change collected (the session-side run for another object's list) has not applied it, so what a later run of the move asks would miss it: that run reads as a planned one does.
            Live = immediate is not null && _reads.AnswersEverything && !_runs.Any(earlier => earlier.Run.Effects.EffectChanges.Count > 0);
            _appliesWithoutMap = immediate is not null && !_reads.AnswersEverything;
            var run = ScrDispatcher.RunObject(new(point, new ScrObjectRef(_map, attachee), new ScrObjectRef(_map, triggerer),
                extra is null ? null : new ScrObjectRef(_map, extra)), _reads, immediate?.Options ?? new() { Rules = _owner._rules.Scripts, Admission = _reads.AnswersEverything ? SessionItemScripts.Admission : SessionItemScripts.OwnAdmission });
            _owner.ThrowIfDisposed();
            // The plan of what this run left collected reads the blessing lists as its lines left them.
            if (_appliesWithoutMap && !_runs.Any(earlier => ChangesEffects(earlier.Run))) _blessings = _curses = null;
            _runs.Add(new(point, attachee, run));
            if (immediate is not null) AppliedAtLine |= immediate.Applied;
            // ARC-SCRIPT-4377: a run a call ended (an unreadable callee, the call bound, a bad call-ex point) collects no effects, but what applied at its lines stands and so does the slot the run had reached: it joins the move's slots, which
            // the commit (or a refused move's KeepAppliedSlots) writes and a later run of the move reads.
            if (immediate?.Applied == true && run.StoppedSlot is { Source: ScrSource.Object, Attachee: { } stoppedOwner } stopped && stoppedOwner.Map == _map && _items.ContainsKey(stoppedOwner.Code))
                _slots[(stoppedOwner.Code, stopped.Point)] = stopped.Slot;
            Failure = immediate?.Failed == true ? GameSessionOwner.ItemScriptUnsupported(run, "a request of the run failed at its line" + (immediate.FailedWhy is { } why ? $" ({why})" : "") + "; what applied before it stays (IAD4)")
                : _reads.UnknownFlag ? GameSessionOwner.ItemScriptUnsupported(run, "the script reads a global flag the session does not know")
                : _reads.UnknownObject ? GameSessionOwner.ItemScriptUnsupported(run, "the script names an object the session does not know")
                : _reads.MidMoveQuestion ? GameSessionOwner.ItemScriptUnsupported(run, "a held, wielded, worn or portal question in an item script is not modelled")
                : _reads.StaleQuestion ? GameSessionOwner.ItemScriptUnsupported(run, "a world question after an earlier run's effects of the move is not modelled")
                : _owner.ItemScriptEffects(run, _host, _messages, NpcTriggerer);
            if (Failure == GameSessionFailure.None && _randomExhausted) Failure = GameSessionFailure.RandomExhausted;
            if (Failure == GameSessionFailure.None) Failure = Accept(run);
            return run;
        }

        // ARC-SCRIPT-2346 (IV9–IV11): the off state each toggled item of the move ends in (an exclusive-or over the state the item has now, the earlier toggles of the move included).
        private readonly Dictionary<string, bool> _offState = new(StringComparer.Ordinal);

        // One toggle state (56) of an item of the move: the object flag "off" is flipped (OT1). Planned only for an item of the move whose own field the session can keep (a placed, dropped or made item; the data's off bit comes from the host's rows).
        // The state the item has now is the record's, else the data's (IV9); the edit is the record that leaves it in the new state (the record goes when that is the data's).
        private bool PlanOff(ScrObjectRef item)
        {
            if (item.Map != _map || !_items.ContainsKey(item.Code) || _host is not ISessionItemWorldHost world || !SessionValidation.Entity(item.Code)
                || !ObjectStateVocabulary.Mobile(item.Code, ObjectStateVocabulary.OffProperty) || world.ItemOffInData(item) is not { } dataOff) return false;
            var key = SessionItemOff.Key(item.Code);
            var now = _offState.TryGetValue(item.Code, out var pending) ? pending : _owner.QueryItemOff(new SessionMapId(item.Map), item.Code, dataOff);
            _offState[item.Code] = !now;
            var map = _owner.QueryObjectRecordMap(key) ?? new SessionMapId(item.Map);
            _artEdits.Add(new(map, key, !now == dataOff ? null : (!now ? 1 : 0)));
            return true;
        }

        // ARC-SCRIPT-2375 (IV30): one rename (92) of an item of the move: its name number (object field 0x16) is written with no type test (CQ5), planned as a map change of the item's own field; the record goes when the number is the data's. Only an item of the
        // move whose own field the session can keep and whose data name the host reads (a placed or dropped item); the hero, another object and a made item refuse the move whole, nothing applied.
        private bool PlanName(ScrObjectRef item, int number)
        {
            if (item.Map != _map || !_items.ContainsKey(item.Code) || _host is not ISessionItemWorldHost world || !SessionValidation.Entity(item.Code)
                || !ObjectStateVocabulary.Mobile(item.Code, SessionItemName.Property) || world.ItemNameInData(item) is not { } dataName) return false;
            _namePending[item.Code] = number;
            var key = SessionItemName.Key(item.Code);
            var map = _owner.QueryObjectRecordMap(key) ?? new SessionMapId(item.Map);
            _artEdits.Add(new(map, key, number == dataName ? null : number));
            return true;
        }

        // Whether the name is that of an item of the move, or one of them has a name nobody can tell.
        private bool NamesAnItemOfTheMove(int name) => _items.Keys.Any(item =>
            (PendingName(new ScrObjectRef(_map, item)) ?? (_host as ISessionItemWorldHost)?.NameOf(new ScrObjectRef(_map, item))
                ?? (_owner.MadeKind(item) is { } kind ? _owner.QueryItemName(item, kind.Name) : null)) is not { } held || held == name);

        // ARC-SCRIPT-3597: the handed-up requests of a run, checked by the world host together with those still waiting and those of the move's earlier runs, so a move is never committed with one the host cannot apply.
        private GameSessionFailure PlanStates(ScrRunResult run, List<ScrObjectStateRequest> handed, bool afterQuestionState)
        {
            // ARC-SCRIPT-4091 (IHR1): the check of a request that holds later runs back reads the state, which a damage or a toggle the host has not applied yet still has to change.
            if (afterQuestionState && handed.Any(HoldsBack)) return GameSessionOwner.ItemScriptUnsupported(run, "an object-state change after a damage or an off toggle the host has not applied yet is not modelled");
            if (_owner._checkingItemObjectStates) return GameSessionOwner.ItemScriptUnsupported(run, "an object-state change of a move made while another is checked is not modelled");
            // ARC-SCRIPT-3597 (#3529): a transfer or destroy of a named item finds the first item of that name in a list; one that names an item of the move would be checked against the lists as they were before the move.
            if (handed.Any(state => state.Change is ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed && NamesAnItemOfTheMove(state.Value)))
                return GameSessionOwner.ItemScriptUnsupported(run, "a transfer or destroy by the name of an item the move itself changes is not modelled");
            string? refusal;
            _owner._checkingItemObjectStates = true;
            try
            {
                refusal = _host is ISessionItemWorldHost world ? world.ObjectStateRefusal([.. _owner.PendingObjectStates, .. _states, .. handed]) : "no world host";
            }
            finally { _owner._checkingItemObjectStates = false; }
            _owner.ThrowIfDisposed();
            if (refusal is not null) return GameSessionOwner.ItemScriptUnsupported(run, "object state: " + refusal);
            _states.AddRange(handed);
            _unappliedState |= handed.Any(HoldsBack);
            _unappliedQuestionState |= handed.Any(HoldsBackQuestions);
            return GameSessionFailure.None;
        }

        // The run's changes join the move's: flags, the item slots (call-ex runs' first, then the event's own), and the effect changes.
        private GameSessionFailure Accept(ScrRunResult run)
        {
            var effects = run.Effects;
            // ARC-SCRIPT-3597 (#3529): the host applies the handed-up object states after the whole move, so a later run (of this move or a later one of the frame) could read what they have not changed yet.
            if (_unappliedState || _owner.PendingObjectStates.Any(HoldsBack))
                return GameSessionOwner.ItemScriptUnsupported(run, "a run after an object-state change the host has not applied yet is not modelled");
            // ARC-SCRIPT-4091 (IHR1): after a damage or a scenery's off toggle only a run that asked about shared state is held back.
            var afterQuestionState = _unappliedQuestionState || _owner.PendingObjectStates.Any(HoldsBackQuestions);
            DamageWaits = _states.Concat(_owner.PendingObjectStates).Any(state => state.Change == ScrObjectStateChange.Damage);
            if (afterQuestionState && _reads.AskedShared)
                return GameSessionOwner.ItemScriptUnsupported(run, "a question about shared state after a damage or an off toggle the host has not applied yet is not modelled");
            var slots = new List<ScrWriteback>(effects.SlotWrites);
            if (effects.Writeback is { } own) slots.Add(own);
            // A changed attachment is kept for an item of the move (the item slot store) and, ARC-SCRIPT-2432 (IV40), for an object the host plans a map change for (a critter's attachment, as a use run keeps it); the PC's or any other
            // object's has no home in the session, and the move is refused.
            foreach (var write in slots)
            {
                if (write.Source != ScrSource.Object || write.Attachee is not { } owner) return GameSessionFailure.ItemScriptUnsupported;
                if (owner.Map == _map && _items.ContainsKey(owner.Code)) continue;
                if (_host is not ISessionItemWorldHost world || !SessionValidation.Entity(owner.Code) || world.PlanObjectSlot(write) is not { } edits) return GameSessionFailure.ItemScriptUnsupported;
                // The plan is the object's own keys, whatever the host plans (the commit writes unchecked keys otherwise).
                if (edits.Any(edit => edit.Key.Entity != owner.Code)) return GameSessionFailure.ItemScriptUnsupported;
                // A later write of the same slot replaces the earlier plan whole: its clears are planned against the session's records, which do not see the move's pending edits.
                _artEdits.RemoveAll(earlier => edits.Any(edit => edit.Key == earlier.Key));
                _artEdits.AddRange(edits);
                _objectSlots[(owner, write.Point)] = write.Slot;
            }
            // ARC-SCRIPT-2335 (IV5): a change art number is planned by the host (the art files, the container's lock identity); ARC-SCRIPT-3597: every request the session plans nothing for is handed up.
            var handed = new List<ScrObjectStateRequest>();
            foreach (var state in effects.ObjectStates)
            {
                // ARC-SCRIPT-2593 (IV47): the destroy of the item the NPC just got is the move's own, which makes it after the item is in the list; nothing else may act on the gone item in the host.
                if ((_inserting || InsertedDestroyed) && DestroysInserted(state))
                {
                    // A later run that destroys it again (the nested remove-item one) finds it destroyed (0x43CCA0 returns at once).
                    InsertedDestroyed = true;
                    continue;
                }
                if (IsHandedUp(state))
                {
                    if (InsertedDestroyed && (state.Object.Code == Destroyable || state.Other?.Code == Destroyable))
                        return GameSessionOwner.ItemScriptUnsupported(run, "an object-state change of the item its insert-item run destroyed");
                    handed.Add(state);
                    continue;
                }
                // ARC-SCRIPT-2346 (IV9–IV11): toggle state of an item of the move flips its off flag, planned here as a map change of the item's own field.
                if (state.Change == ScrObjectStateChange.ToggleOff)
                {
                    if (!PlanOff(state.Object)) return GameSessionFailure.ItemScriptUnsupported;
                    continue;
                }
                // ARC-SCRIPT-2375 (IV30): rename of an item of the move.
                if (state.Change == ScrObjectStateChange.Rename)
                {
                    if (!PlanName(state.Object, state.Value)) return GameSessionFailure.ItemScriptUnsupported;
                    continue;
                }
                if (_host is not ISessionItemWorldHost world || world.ArtPlan(state.Object, state.Value) is not { } plan) return GameSessionFailure.ItemScriptUnsupported;
                // The plan is the request's own object, whatever the host plans (the commit writes unchecked keys otherwise).
                if (plan.Map != new SessionMapId(state.Object.Map) || plan.Entity != state.Object.Code) return GameSessionFailure.ItemScriptUnsupported;
                if (_owner.ArtEdits(plan) is not { } edits) return GameSessionFailure.ItemScriptUnsupported;
                if (edits.Count > 0 && !_artEntities.Add(plan.Entity)) return GameSessionFailure.ItemScriptUnsupported;
                _artEdits.AddRange(edits);
            }
            if (handed.Count > 0 && PlanStates(run, handed, afterQuestionState) is var planned && planned != GameSessionFailure.None) return planned;
            // ARC-SCRIPT-2378 (IV32–IV34): toggle monster generator (110); the request carries the state the slot ends in. ARC-SCRIPT-3586: toggle sector blocked (106) likewise, but the host applies it; a sector the session's keys do not hold refuses the move.
            foreach (var change in effects.WorldChanges)
            {
                if (change.Change == ScrWorldChange.SectorBlocked)
                {
                    if (SessionSectorBlock.Pack(change.A, change.B) is null) return GameSessionOwner.ItemScriptUnsupported(run, $"the sector ({change.A},{change.B}) to toggle is not one the session keeps");
                    _sectorBlocked[(change.A, change.B)] = change.Blocked;
                    continue;
                }
                if (change.Change != ScrWorldChange.GeneratorBlocked || change.A is < 0 or >= Arcanum.Simulation.Ai.GeneratorSettings.SlotCount) return GameSessionFailure.ItemScriptUnsupported;
                _generatorBlocked[change.A] = change.Blocked;
            }
            // ARC-SCRIPT-2410 (IV19): the run's quest requests were planned as the run made them (IScrQuestWrites, as the original applies them), so its quest reads saw the earlier writes of the run, a call-ex callee's included; a refusal of one is the move's.
            if (_questFailure != GameSessionFailure.None) return _questFailure;
            // A run the dispatcher ended with its effects dropped (the line budget, a call-ex outside the points) keeps none of its requests, yet the ones planned as it ran were applied by the original as it went: not modelled, refused.
            // ARC-SCRIPT-4396: a run applied at its line took its quest requests out of the collected ones, so there are at most as many as were planned.
            var collectedQuests = effects.States.Count(state => state.Kind is ScrStateKind.QuestState or ScrStateKind.QuestExperience);
            if (Live ? collectedQuests > _questRequestsInRun : collectedQuests != _questRequestsInRun) return GameSessionFailure.ItemScriptUnsupported;
            // ARC-SCRIPT-2375 (IV28, IV29): the story-state number only rises (0x4450A0), game-wide whoever the triggerer is; a rumor is learned by a PC only (SS3, SS4: the hero; any other object's request does nothing), a number outside the log
            // refuses the move (the original stores it unchecked). The quest requests were planned as the run made them (IV19); any other state request (a reputation, a blessing) is not admitted here.
            foreach (var request in effects.States)
            {
                if (request.Kind == ScrStateKind.Rumor)
                {
                    if (request.Object is not { } who || !_host.IsPc(who)) continue;
                    if (!SessionStoryLimits.IsRumor(request.Number)) return GameSessionFailure.ItemScriptUnsupported;
                    _rumors.Add(request.Number);
                }
                // ARC-SCRIPT-2377 (IV46, SQ11): grant fate point raises the hero's stat 20 by one when the object is a PC; any other object's request does nothing.
                else if (request.Kind == ScrStateKind.FatePoint)
                {
                    if (request.Object is { } pc && _host.IsPc(pc)) _fateGrants++;
                }
                else if (request.Kind is not (ScrStateKind.QuestState or ScrStateKind.QuestExperience) && !IsBlessingChange(request.Kind)) return GameSessionFailure.ItemScriptUnsupported;
            }
            // ARC-SCRIPT-3786: the blessing requests and the effect actions come in two lists, so their order within one run is not known (no installed item-event script has both).
            var blessingRequests = effects.States.Where(state => IsBlessingChange(state.Kind)).ToArray();
            if (blessingRequests.Length > 0 && effects.EffectChanges.Count > 0)
                return GameSessionOwner.ItemScriptUnsupported(run, "a blessing or curse change and an effect change in one run are not modelled");
            if (effects.StoryState is { } raised && raised > StoryNow) _storyRaised = raised;
            if (AwardOrderHazard(run)) return GameSessionFailure.ItemScriptUnsupported;
            // ARC-SCRIPT-3586: the host sets the schemes after the commit, so an award of the move that raises a level would buy under the old scheme where the original had the new one already.
            if (SchemeAwardHazard(run)) return GameSessionOwner.ItemScriptUnsupported(run, "a level-raising award after a set auto level scheme of the hero is not modelled");
            // ARC-SCRIPT-3586: the creations of the move so far are checked together by the world host, so a move is never committed with one the host cannot make.
            if (effects.Creations.Count > 0)
            {
                _creations.AddRange(effects.Creations);
                var refusal = _host is ISessionItemWorldHost creator ? creator.CreationRefusal([.. _owner.PendingCreations(_map), .. _creations]) : "no world host";
                _owner.ThrowIfDisposed();
                if (refusal is not null) return GameSessionOwner.ItemScriptUnsupported(run, "create object " + refusal);
            }
            // ARC-SCRIPT-3598: likewise the use item with skill requests and the teleports, which the host applies after the commit. A teleport only records a request in the original too (the object moves at the next ping), so later runs read the old place.
            if (effects.SkillUses.Count > 0)
            {
                _skillUses.AddRange(effects.SkillUses);
                var refusal = _host is ISessionItemWorldHost user ? user.SkillUseRefusal([.. _owner.PendingSkillUses, .. _skillUses]) : "no world host";
                _owner.ThrowIfDisposed();
                if (refusal is not null) return GameSessionOwner.ItemScriptUnsupported(run, "use item with skill: " + refusal);
            }
            if (effects.Teleports.Count > 0)
            {
                _teleports.AddRange(effects.Teleports);
                var refusal = _host is ISessionItemWorldHost mover ? mover.TeleportRefusal([.. _owner.PendingTeleports, .. _teleports]) : "no world host";
                _owner.ThrowIfDisposed();
                if (refusal is not null) return GameSessionOwner.ItemScriptUnsupported(run, "teleport: " + refusal);
            }
            // ARC-SCRIPT-2394 (IV20): a stat read or a power ratio read (the aptitude is derived from the magick and tech points an auto-level scheme may buy) of a run after an earlier run's level-raising award read the hero before it; the same run's own award: a get stat after it in the trace (or one a call-ex callee makes, whose order the trace does not show) read the hero before it.
            if (_raisedBeforeRun && (_reads.StatReads.Count > 0 || _reads.RatioReads > 0)) return GameSessionFailure.ItemScriptUnsupported;
            if (!_raisedBeforeRun && _awardRaisesLevel && AwardReadHazard(run)) return GameSessionFailure.ItemScriptUnsupported;
            var aptitude = HazardOf(run, _reads.RatioReads, Arcanum.Data.Scripts.ScrCatalogue.Action.MagickTechAdjustment) ? Aptitude() : (int?)null;
            // ARC-DEV-366: the same for get stat, which reads the hero's stat; the stats it read are asked again after the run's changes.
            var statReads = HazardOf(run, _reads.StatReads.Count, Arcanum.Data.Scripts.ScrCatalogue.Action.GetStat) ? _reads.StatReads.ToArray() : [];
            // ARC-SCRIPT-4022: when the trace places every effect change among the reads, the aptitude is compared at each ratio read, with only the changes made before it (30293 reads between its changes).
            var readAfter = aptitude is null ? null : ChangesBeforeRatioReads(run);
            var changesPlanned = 0;
            // ARC-SCRIPT-4091 (IHR2): a damage not applied yet reads the wearer's damage resistance, so a later run that leaves it with other resistance effects is held back, except in a rewield, which ends with the effects it began with.
            var resisting = !Rewielding && DamageWaits ? ResistanceEntries() : null;
            foreach (var change in effects.EffectChanges)
            {
                var failure = Plan(change);
                if (failure != GameSessionFailure.None) return failure;
                if (readAfter?.Contains(++changesPlanned) == true && Aptitude() != aptitude) return GameSessionFailure.ItemScriptUnsupported;
            }
            foreach (var request in blessingRequests)
            {
                var failure = PlanBlessing(run, request);
                if (failure != GameSessionFailure.None) return failure;
            }
            if (resisting is not null && !resisting.SequenceEqual(ResistanceEntries()))
                return GameSessionOwner.ItemScriptUnsupported(run, "a damage resistance change after a damage the host has not applied yet is not modelled");
            // A ratio read after an effect change of the same run (or after a call-ex, whose order the trace does not show) would have
            // read the changed aptitude in the original; the run read the aptitude before the change. A stat read is the same.
            if (readAfter is null && aptitude is { } before && Aptitude() != before) return GameSessionFailure.ItemScriptUnsupported;
            foreach (var (obj, stat, value) in statReads)
                if (Stat(obj, stat) != value) return GameSessionFailure.ItemScriptUnsupported;
            foreach (var write in effects.GlobalFlags)
            {
                _writes.Add(write);
                _reads.Pending[write.Index] = write.Value;
            }
            // ARC-DEV-152: the script stores, read by the later runs and applied at the commit (each change is a value differing from what
            // the run read, which already saw the earlier runs').
            foreach (var write in effects.GlobalVariables) _reads.PendingGlobalVariables[write.Index] = write.Value;
            // ARC-DEV-265: the session holds the arrays of the hero alone; another PC's cells are dropped (SessionScriptLimits.IsHero).
            foreach (var write in effects.PcVariables) if (SessionScriptLimits.IsHero(write.Pc)) _reads.PendingPcVariables[write.Index] = write.Value;
            foreach (var write in effects.PcFlags) if (SessionScriptLimits.IsHero(write.Pc)) _reads.PendingPcFlags[write.Index] = write.Value;
            foreach (var write in slots)
                if (write.Attachee!.Value.Map == _map && _items.ContainsKey(write.Attachee.Value.Code)) _slots[(write.Attachee.Value.Code, write.Point)] = write.Slot;
            _calls.AddRange(effects.Calls);
            return GameSessionFailure.None;
        }

        /// <summary>
        /// ARC-SCRIPT-2410 (IV20): an award is computed under the hero's effect list as the move's earlier runs left it (<see cref="XpModifiers"/>); the run's own effect changes are collected and applied after it, so an award that the trace shows after one of them
        /// would have read the changed list in the original. The runs' own order is the trace's; a call-ex callee's actions are not in it, so a run with a call-ex counts too. Only a hero wearer's list is the award's (an NPC wearer's changes touch no hero effect).
        /// </summary>
        private bool AwardOrderHazard(ScrRunResult run)
        {
            if (_awardsInRun == 0 || !WearsHero || !ChangesEffects(run)) return false;
            var trace = run.Trace;
            var lastAward = -1; var firstChange = int.MaxValue; var callEx = false;
            for (var i = 0; i < trace.Count; i++)
            {
                // A failed line ran no action (ARC-SCRIPT-3527).
                if (trace[i].Failed) continue;
                var action = trace[i].Action;
                if (action is Arcanum.Data.Scripts.ScrCatalogue.Action.SetPcQuestState or Arcanum.Data.Scripts.ScrCatalogue.Action.GiveQuestExperience) lastAward = i;
                if (IsEffectAction(action)) firstChange = Math.Min(firstChange, i);
                callEx |= IsCall(action);
            }
            return callEx || firstChange < lastAward;
        }

        // ARC-SCRIPT-3586: whether the first award of the move that raises a level comes after a set auto level scheme of the hero: an earlier run's (or an earlier move's the host has not applied yet), or this run's own where the trace shows the action before an award (a call-ex callee's order it does not show).
        private bool SchemeAwardHazard(ScrRunResult run)
        {
            var asks = run.Effects.Schemes.Any(request => _host.IsPc(request.Object));
            var earlier = _heroSchemeAsked || _owner.PendingScheme(_host.IsPc);
            _heroSchemeAsked |= asks;
            if (_raisedBeforeRun || !_awardRaisesLevel) return false;
            if (earlier) return true;
            if (!asks) return false;
            var trace = run.Trace;
            var lastAward = -1; var firstScheme = int.MaxValue; var callEx = false;
            for (var i = 0; i < trace.Count; i++)
            {
                if (trace[i].Failed) continue;
                var action = trace[i].Action;
                if (action is Arcanum.Data.Scripts.ScrCatalogue.Action.SetPcQuestState or Arcanum.Data.Scripts.ScrCatalogue.Action.GiveQuestExperience) lastAward = i;
                if (action == Arcanum.Data.Scripts.ScrCatalogue.Action.SetAutoLevelScheme) firstScheme = Math.Min(firstScheme, i);
                callEx |= IsCall(action);
            }
            return callEx || firstScheme < lastAward;
        }

        /// <summary>The hero's experience gain effects (<see cref="EffectSpecial.XpGain"/>) under the list the move's earlier runs left: the session's own list for an NPC wearer (the runs' list is the NPC's then).</summary>
        private IReadOnlyList<EffectModifier> XpModifiers() => WearsHero
            ? EffectDomain.Modifiers(_entries, _definitions, EffectSpecial.XpGain, _owner.HeroInnateRules())
            : _owner._effects.Maximum(EffectSpecial.XpGain, _owner.HeroInnateRules());

        /// <summary>ARC-SCRIPT-2410: one quest request of a run as the interpreter makes it (the original applies it at once); the first refusal is kept for the run's end.</summary>
        internal void QuestRequested(ScrStateRequest request)
        {
            _questRequestsInRun++;
            if (_questFailure == GameSessionFailure.None) _questFailure = PlanQuest(request);
        }

        /// <summary>ARC-SCRIPT-2374 (IV18, IV19): the quest state a read of the run asks for after the quest writes of the move so far (the PC's own record, or for any other object the quest's shared state), null when the move wrote none for it.</summary>
        internal int? PlannedQuest(bool pc, int quest) =>
            pc ? _questRecords.TryGetValue(quest, out var record) ? (int)record.Effective : null
               : _questShared.TryGetValue(quest, out var shared) ? (int)shared : null;

        // ARC-SCRIPT-2374 (IV18–IV21), ARC-SCRIPT-2410: one state request of a run, applied in action order as the use host applies it (AreaScriptStory.Apply): for a PC only (the original's functions do nothing for any other object), the quest rules
        // of 0x4C4D20 over the move's own copies, and the experience of a completion or of give quest experience (63) as 0x45F110 gives it, over the hero as the move's earlier awards left it and under the effects the earlier runs left. What the session
        // refuses (a quest outside the log, an undefined state) or cannot carry (a request kind the set does not admit, a further award after one that raises a level) refuses the move. An award that raises a level is kept with its level step: the commit queues the award (TakeItemScriptAwards) for the host's follower step and level-up messages.
        private GameSessionFailure PlanQuest(ScrStateRequest request)
        {
            if (request.Kind is not (ScrStateKind.QuestState or ScrStateKind.QuestExperience)) return GameSessionFailure.ItemScriptUnsupported;
            if (request.Object is not { } who || !_host.IsPc(who)) return GameSessionFailure.None;
            long questAmount = 0;
            if (request.Kind == ScrStateKind.QuestExperience)
            {
                if (_owner._hero is null || _owner._experience.Rules is not { } rules) return GameSessionFailure.None;
                questAmount = rules.QuestExperience(request.Number);
                if (Math.Abs(questAmount) > SessionExperienceLimits.MaxAward) return GameSessionFailure.ItemScriptUnsupported;
            }
            else
            {
                var quest = request.Number;
                var requested = (SessionQuestState)request.Value;
                if (!SessionStoryLimits.IsQuest(quest) || !Enum.IsDefined(requested)) return GameSessionFailure.ItemScriptUnsupported;
                var current = _questRecords.TryGetValue(quest, out var held) ? held
                    : _owner._story.Quests.TryGetValue(quest, out var stored) ? stored : new SessionQuest(quest, SessionQuestState.Unknown, false, 0);
                var shared = _questShared.TryGetValue(quest, out var pending) ? pending : _owner._story.GlobalQuests.GetValueOrDefault(quest, SessionQuestState.Accepted);
                if (GameSessionOwner.QuestStep(current, shared, requested, _owner._clock.QueryClockSnapshot().GameTimestampMs) is not { } step) return GameSessionFailure.None;
                _questRecords[quest] = step.Next;
                _questShared[quest] = step.Shared;
                // The source gives the experience for the request, before the shared state can turn it into OtherCompleted.
                if (requested != SessionQuestState.Completed || _owner._hero is null || _owner._experience.Rules is not { } rules) return GameSessionFailure.None;
                questAmount = rules.QuestExperience(rules.QuestLevel(quest));
            }
            if (_owner.Gain(questAmount, XpModifiers()) is not { } gain) return GameSessionFailure.None;
            // ARC-SCRIPT-2394: nothing is planned over a level-raising award (the scheme's purchases read the stats it changed).
            if (_awardRaisesLevel) return GameSessionFailure.ItemScriptUnsupported;
            var award = _owner.GiveGain(gain, _questHero);
            _awardRaisesLevel = award.Award.LevelsGained > 0;
            // A level-raising award's auto-level scheme buys over the hero as the session holds it; an effect change of an earlier run of the move (applied after the awards at the commit) would have moved the stats it reads in the original.
            if (_awardRaisesLevel && WearsHero && _steps.Count > 0) return GameSessionFailure.ItemScriptUnsupported;
            _questHero = award.Hero;
            _questGains.Add(gain);
            _awardsInRun++;
            return GameSessionFailure.None;
        }

        private bool AwardReadHazard(ScrRunResult run)
        {
            if (_reads.StatReads.Count == 0 && _reads.RatioReads == 0) return false;
            var trace = run.Trace;
            var lastRead = -1; var firstAward = int.MaxValue; var callEx = false;
            for (var i = 0; i < trace.Count; i++)
            {
                if (trace[i].Failed) continue;
                var action = trace[i].Action;
                if (action is Arcanum.Data.Scripts.ScrCatalogue.Action.GetStat or Arcanum.Data.Scripts.ScrCatalogue.Action.MagickTechAdjustment) lastRead = i;
                if (action is Arcanum.Data.Scripts.ScrCatalogue.Action.SetPcQuestState or Arcanum.Data.Scripts.ScrCatalogue.Action.GiveQuestExperience) firstAward = Math.Min(firstAward, i);
                callEx |= IsCall(action);
            }
            return callEx || firstAward < lastRead;
        }

        // A read (a power ratio, or get stat) that may come after an effect change of the same run: the trace shows the outer run's order,
        // but a call-ex callee's reads and changes are not in it, so a run with a call-ex and any such read counts too.
        private static bool HazardOf(ScrRunResult run, int reads, int readAction)
        {
            var trace = run.Trace;
            var lastRead = -1; var firstChange = int.MaxValue; var callEx = false;
            for (var i = 0; i < trace.Count; i++)
            {
                if (trace[i].Failed) continue;
                var action = trace[i].Action;
                if (action == readAction) lastRead = i;
                if (IsEffectAction(action)) firstChange = Math.Min(firstChange, i);
                callEx |= IsCall(action);
            }
            return ChangesEffects(run) && reads > 0 && (callEx || firstChange < lastRead);
        }

        // ARC-SCRIPT-4022: for each power-ratio read of the run, how many effect changes it made before it; null when the trace cannot say (a call, a blessing or curse change, or effect actions that did not each make one change).
        private static HashSet<int>? ChangesBeforeRatioReads(ScrRunResult run)
        {
            var before = new HashSet<int>();
            var made = 0;
            foreach (var step in run.Trace)
            {
                if (step.Failed) continue;
                if (IsCall(step.Action)) return null;
                if (step.Action is Arcanum.Data.Scripts.ScrCatalogue.Action.AddEffect or Arcanum.Data.Scripts.ScrCatalogue.Action.RemoveEffect) made++;
                else if (IsEffectAction(step.Action)) return null;
                else if (step.Action == Arcanum.Data.Scripts.ScrCatalogue.Action.MagickTechAdjustment) before.Add(made);
            }
            return made == run.Effects.EffectChanges.Count ? before : null;
        }

        // One effect action on the hero, checked as AddHeroEffect and RemoveHeroEffect check theirs (0x4E9F70, 0x4EA100); another object is
        // not the session's.
        private GameSessionFailure Plan(ScrEffectRequest change)
        {
            // ARC-SCRIPT-4002 (IV79; 0x4E9F70, 0x4EA100): both return at once for an object that is no PC or NPC, so on a junk pile or a container nothing happens (a talisman's remove-item script as it leaves one).
            if (change.Object.Map == _map && _owner.IsContainerHolder(change.Object.Code)) return GameSessionFailure.None;
            if (change.Object.Map != _map) return GameSessionFailure.ItemScriptUnsupported;
            if (change.Object.Code != Wearer) return PlanRecipient(change);
            if (_npc is not null) return PlanNpc(change, _entries, _definitions, _npcOps, wearer: true);
            // ARC-SCRIPT-4611: a step is planned by position in the hero's list, so the first one reads the list as the lines applied so far left it; a line applied after it refuses the plan (<see cref="Prepare"/>).
            if (_steps.Count == 0) ReadHeroList();
            var number = change.Effect;
            SessionEffectDefinition? definition = null;
            if (change.Change == ScrEffectChange.Add)
            {
                definition = _host.EffectDefinition(number);
                _owner.ThrowIfDisposed();
                if (definition is null) return GameSessionFailure.ItemScriptUnsupported;
            }
            if (_owner._hero is not { } hero) return GameSessionFailure.EffectsUnavailable;
            if (definition is null)
            {
                if (EffectDomain.IsInnate(hero.State, number)) return GameSessionFailure.InnateEffect;
                RemoveEntry(number);
                return GameSessionFailure.None;
            }
            if (!EffectDomain.IsValid(definition) || definition.Number != number || SessionItemScripts.Cause(change.Cause) is not { } cause || !EffectDomain.DurableCause(cause, definition))
                return GameSessionFailure.InvalidEffect;
            return AddEntry(hero, definition, cause);
        }

        // ARC-SCRIPT-3786 (SQ8, BC4, BC5; 0x4C42F0, 0x4C3E40, 0x4C4450, 0x4C3FA0): one add or remove blessing or curse request, checked as AddHeroBlessing and RemoveHeroBlessing check theirs: only a PC (any other object's
        // request does nothing); a held number is not added again and a number not held is not removed.
        private GameSessionFailure PlanBlessing(ScrRunResult run, ScrStateRequest request)
        {
            if (request.Object is not { } who || !_host.IsPc(who) || _owner._hero is not { } hero) return GameSessionFailure.None;
            var kind = request.Kind is ScrStateKind.AddBlessing or ScrStateKind.RemoveBlessing ? SessionBlessingKind.Blessing : SessionBlessingKind.Curse;
            // An NPC wearer's runs plan the NPC's effect list, not the hero's (no installed item-event script names the PC there).
            if (!WearsHero) return GameSessionOwner.ItemScriptUnsupported(run, "a blessing or curse change of the PC in an NPC wearer's run is not modelled");
            var list = Held(kind);
            var held = list.FindIndex(blessing => blessing.Number == request.Number);
            if (request.Kind is ScrStateKind.RemoveBlessing or ScrStateKind.RemoveCurse)
            {
                if (held < 0) return GameSessionFailure.None;
                var removed = list[held].Effect;
                if (EffectDomain.IsInnate(hero.State, removed)) return GameSessionFailure.InnateEffect;
                list.RemoveAt(held);
                _blessingsChanged = true;
                RemoveEntry(removed);
                return GameSessionFailure.None;
            }
            if (held >= 0) return GameSessionFailure.None;
            if (list.Count >= SessionEffectLimits.MaxBlessings) return GameSessionFailure.EffectCapacityExceeded;
            var definition = _host.BlessingEffect(kind, request.Number);
            _owner.ThrowIfDisposed();
            if (definition is null) return GameSessionOwner.ItemScriptUnsupported(run, $"a blessing or curse {request.Number} the host has no rule of");
            var cause = kind == SessionBlessingKind.Blessing ? EffectCause.Bless : EffectCause.Curse;
            if (!EffectDomain.IsValid(definition) || !EffectDomain.OwnCause(cause)) return GameSessionFailure.InvalidEffect;
            var failure = AddEntry(hero, definition, cause);
            if (failure != GameSessionFailure.None) return failure;
            list.Add(new(request.Number, definition.Number, _owner._clock.QueryClockSnapshot().GameTimestampMs));
            _received.Add(new(kind, request.Number));
            _blessingsChanged = true;
            return GameSessionFailure.None;
        }

        private GameSessionFailure AddEntry(HeroDomain hero, SessionEffectDefinition definition, EffectCause cause)
        {
            var number = definition.Number;
            if (EffectDomain.IsInnate(hero.State, number)) return GameSessionFailure.InnateEffect;
            if (_definitions.TryGetValue(number, out var known) && !known.SameAs(definition)) return GameSessionFailure.EffectMismatch;
            if (_entries.Count >= SessionEffectLimits.MaxHeroEffects) return GameSessionFailure.EffectCapacityExceeded;
            _definitions[number] = definition;
            var entry = new SessionEffect(number, cause);
            _entries.Add(entry);
            if (!EffectDomain.Bounded(_entries, _definitions, innate: _owner.HeroInnateRules())) return GameSessionFailure.InvalidEffect;
            _steps.Add(new(entry, -1));
            return GameSessionFailure.None;
        }

        // The first entry of the number, whatever caused it (0x4EA100); none left: nothing.
        private void RemoveEntry(int number)
        {
            var index = _entries.FindIndex(entry => entry.Number == number);
            if (index < 0) return;
            _entries.RemoveAt(index);
            _steps.Add(new(null, index));
        }

        // ARC-MAGIC-1644: one effect action on the NPC wearer, on its list (0x4E9F70, 0x4EA100), with the session's own checks (a cause <see cref="EffectDomain.DurableCause"/> admits, the number in use with the same rule, the capacity; the NPC's list has no innate guard); the life rules'
        // checks (the maxima, the budgets) are the commit's dry run (<see cref="Prepare"/>).
        private GameSessionFailure PlanNpc(ScrEffectRequest change, List<SessionEffect> entries, Dictionary<int, SessionEffectDefinition> definitions, List<NpcEffectOp> ops, bool wearer)
        {
            var number = change.Effect;
            if (wearer) SyncNpcList();
            if (change.Change != ScrEffectChange.Add)
            {
                var index = entries.FindIndex(entry => entry.Number == number);
                if (index < 0) return GameSessionFailure.None;
                if (definitions.TryGetValue(number, out var leaving)) NpcWeaponSkillEffects |= wearer && TouchesWeaponSkills(leaving);
                entries.RemoveAt(index);
                ops.Add(new(null, default, 0, number, 1, null));
                return GameSessionFailure.None;
            }
            var definition = _host.EffectDefinition(number);
            _owner.ThrowIfDisposed();
            if (definition is null) return GameSessionFailure.ItemScriptUnsupported;
            if (!EffectDomain.IsValid(definition) || definition.Number != number || SessionItemScripts.Cause(change.Cause) is not { } cause || !EffectDomain.DurableCause(cause, definition))
                return GameSessionFailure.InvalidEffect;
            if (definitions.TryGetValue(number, out var known) && !known.Changes.IsEmpty && !known.SameAs(definition)) return GameSessionFailure.EffectMismatch;
            if (entries.Count >= SessionNpcEffectLimits.MaxEntries) return GameSessionFailure.EffectCapacityExceeded;
            definitions[number] = definition;
            NpcWeaponSkillEffects |= wearer && TouchesWeaponSkills(definition);
            entries.Add(new SessionEffect(number, cause));
            ops.Add(new(definition, cause, 1, null, 0, null));
            return GameSessionFailure.None;
        }

        // ARC-SCRIPT-4411 (IAT36): the NPC wearer's effect list as its reads and its planned actions see it. A run applied at its line (Live) changes the NPC's own list through the host, so the copy made at construction (the planned runs'
        // list, which only the runs' own actions change) goes stale: while Live the copy is rebuilt from the list as the session holds it, with the actions this move left collected (the host could not apply them at their line) replayed over it.
        private (IReadOnlyList<SessionEffect> Entries, IReadOnlyDictionary<int, SessionEffectDefinition> Definitions) NpcList()
        {
            SyncNpcList();
            return (_entries, _definitions);
        }

        private SessionEffect[]? _plannedOver;

        private void ReadHeroList()
        {
            _entries.Clear();
            _entries.AddRange(_owner._effects.Entries);
            foreach (var (number, rule) in _owner._effects.Definitions) _definitions[number] = rule;
            _plannedOver = [.. _entries];
        }

        private void SyncNpcList()
        {
            if (!Live || _npc is not { } npc || _owner.QueryNpcEffects(npc.Target) is not { } view) return;
            _entries.Clear();
            _entries.AddRange(view.Entries);
            _definitions.Clear();
            foreach (var rule in view.Definitions) _definitions[rule.Number] = rule;
            foreach (var op in _npcOps)
            {
                if (op.Add is { } added)
                {
                    _definitions[added.Number] = added;
                    _entries.Add(new SessionEffect(added.Number, op.AddCause));
                }
                else if (op.RemoveNumber is { } number && _entries.FindIndex(entry => entry.Number == number) is var index and >= 0) _entries.RemoveAt(index);
            }
        }

        private int? NpcAptitude(NpcWearer npc) { var (entries, definitions) = NpcList(); return _owner.NpcScriptAptitude(npc, entries, definitions); }

        private int? NpcStat(NpcWearer npc, int stat) { var (entries, definitions) = NpcList(); return _owner.NpcScriptStat(npc, stat, entries, definitions); }

        // The wearer's magick/tech aptitude under the effect list the runs left.
        private int Aptitude() => _npc is { } npc ? NpcAptitude(npc) ?? 0
            : _steps.Count == 0 && HeroStored is null ? _owner.HeroAptitude() : _owner.TrialAptitude(_entries, _definitions, HeroStored);

        /// <summary>
        /// ARC-DEV-366 (GS1, GS3): the stat <paramref name="stat"/> of an object as get stat reads it (0x4B0490): the wearer's (the hero's or the NPC's), under the effect
        /// list the move's earlier runs left; since ARC-SCRIPT-4009 (IV83) another NPC of the move's map likewise and 0 for a container; null for any other object and for a stat the session does not hold (GS3), which refuses the run.
        /// </summary>
        internal int? Stat(ScrObjectRef obj, int stat) =>
            obj.Map != _map ? null : obj.Code == Wearer ? WearerStat(stat) : OtherStat(obj, stat);

        private int? WearerStat(int stat) => _npc is { } npc ? NpcStat(npc, stat)
            : _steps.Count == 0 && HeroStored is null ? _owner.QueryHeroScriptStat(stat) : _owner.TrialScriptStat(stat, _entries, _definitions, HeroStored);

        /// <summary>WE2: an item of the move and its owner's power ratio (0x461540): the hero's aptitude for the PC, 100 for an owner that is
        /// one of the move's items (not a critter); null for anything else.</summary>
        internal int? PowerRatio(ScrObjectRef item, ScrObjectRef owner)
        {
            // A complexity beyond the wear rules' bound is not one the rules compute (none installed: items are within ±100).
            if (item.Map != _map || !_items.TryGetValue(item.Code, out var complexity) || owner.Map != _map ||
                complexity is < -EquipmentLimits.MaxMagnitude or > EquipmentLimits.MaxMagnitude) return null;
            if (_npc is not null && owner.Code == _npc.Entity) return NpcAptitude(_npc) is { } npcAptitude ? EquipmentRules.EffectivePowerRatio(complexity, npcAptitude) : null;
            if (owner.Code == SessionEventKinds.PlayerEntity && _npc is null) return _owner._hero is null ? null : EquipmentRules.EffectivePowerRatio(complexity, Aptitude());
            return _items.ContainsKey(owner.Code) ? 100 : null;
        }

        /// <summary>
        /// ARC-DEV-097 (SA3): the slots the commit keeps. The first write to an item the session created from a prototype copies every point of the
        /// prototype's array onto the item (the original's setter deep-copies the whole array into an instance that owns none), then the written
        /// points replace their copies; any other item keeps just the points a run wrote.
        /// </summary>
        private Dictionary<(string Entity, int Point), ScrSlot> Writes()
        {
            var writes = new Dictionary<(string Entity, int Point), ScrSlot>();
            // ARC-SCRIPT-4380 (review F3): an item a run destroyed at its line keeps no slot (the destroy removed them; a counter raised after it would be an orphan record).
            foreach (var key in _slots.Keys.Where(key => _owner.IsItemDestroyed(key.Entity)).ToArray()) _slots.Remove(key);
            foreach (var entity in _slots.Keys.Select(key => key.Entity).Distinct(StringComparer.Ordinal))
                foreach (var element in _owner.InheritedSlots(entity))
            {
                // An all-zero element reads exactly as an absent one (the interpreter's default is the zero record), so it is not kept: the
                // copy of a sparse array costs the slots that say something.
                if (element is { Script: 0, LocalFlags: 0, Counters: 0 }) continue;
                writes[(entity, element.Point)] = new(element.Script, element.LocalFlags, element.Counters);
            }
            foreach (var (key, slot) in _slots) writes[key] = slot;
            return writes;
        }

        /// <summary>ARC-SCRIPT-4380 (IAT22, IAD4): a run refused after lines applied at their line keeps its own slot (the once-guard flags and counters of what took effect), as a use run's finish does; nothing else the refused run
        /// planned is written. The slots that do not fit the store's budget are left unwritten.</summary>
        internal void KeepAppliedSlots()
        {
            foreach (var run in _runs)
            {
                // Only the run's own slot, as a use run's finish keeps it; a slot another line wrote waits for the commit that does not come.
                if (run.Run.Effects.Writeback is { Source: ScrSource.Object, Attachee: { } owner } own && owner.Map == _map && _items.ContainsKey(owner.Code)) _slots[(owner.Code, own.Point)] = own.Slot;
            }
            if (_slots.Count == 0) return;
            var planned = Writes();
            if (planned.Keys.Count(key => !_owner._inventory.ScriptSlots.ContainsKey(key)) > SessionItemScripts.MaxStoredSlots - _owner._inventory.ScriptSlots.Count) return;
            foreach (var (key, slot) in planned) _owner._inventory.ScriptSlots[key] = slot;
        }

        /// <summary>The slot a run of the move changed, or null.</summary>
        internal ScrSlot? Slot(ScrObjectRef attachee, int point) =>
            _objectSlots.TryGetValue((attachee, point), out var planned) ? planned
            : attachee.Map == _map && _items.ContainsKey(attachee.Code) && _slots.TryGetValue((attachee.Code, point), out var slot) ? slot : null;

        /// <summary>Checks what the commit needs: the flag revisions, the room for the kept slots and the effect steps on a trial hero.</summary>
        internal void Prepare()
        {
            if (Failure != GameSessionFailure.None) return;
            if (_writes.Count > 0 && _owner._flags.Version.Revision > GlobalFlagLimits.MaxRevision - _writes.Count) { Failure = GameSessionFailure.RevisionExhausted; return; }
            if ((_questRecords.Count > 0 || _questGains.Count > 0 || GeneratorChanges || FateChanges || RandomDrawn || _blessingsChanged) && _owner._revision == long.MaxValue) { Failure = GameSessionFailure.RevisionExhausted; return; }
            // The slots are planned once, here: the commit applies this plan and asks the host nothing more after the first flag write.
            _planned = Writes();
            if (_planned.Keys.Count(key => !_owner._inventory.ScriptSlots.ContainsKey(key)) > SessionItemScripts.MaxStoredSlots - _owner._inventory.ScriptSlots.Count)
            {
                Failure = GameSessionFailure.BudgetExceeded;
                return;
            }
            if (_steps.Count > 0 && _plannedOver is not null && !_owner._effects.Entries.SequenceEqual(_plannedOver))
                Failure = GameSessionFailure.ItemScriptUnsupported;
            else if (_steps.Count > 0) Failure = _owner.PrepareEffects([.. _steps], _definitions, out _prepared);
            // ARC-MAGIC-1644: an NPC wearer's actions are checked as one sequence on its list (nothing written).
            if (Failure == GameSessionFailure.None && _npc is { } npc && _npcOps.Count > 0)
                Failure = _owner.ChangeNpcOps(_owner.Version, npc.Target, _npcOps, dryRun: true, revise: false).Failure;
            if (Failure == GameSessionFailure.None) Failure = PrepareRecipients();
            if (Failure == GameSessionFailure.None && _calls.Count > 0) Failure = _owner.CheckScriptCalls(_calls);
            if (Failure == GameSessionFailure.None && _artEdits.Count > 0 && !_owner.ChangesFit(_owner.EffectiveChanges(_artEdits))) Failure = GameSessionFailure.BudgetExceeded;
        }

        /// <summary>Applies the prepared changes, without a revision: the flags, the script stores (ARC-DEV-152), the kept slots and the
        /// effect steps.</summary>
        internal void Commit()
        {
            if (Failure != GameSessionFailure.None || (_steps.Count > 0 && _prepared is null)) throw new InvalidOperationException("ITEM_SCRIPT_COMMIT_UNPREPARED");
            foreach (var write in _writes)
            {
                var receipt = _owner._flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), _owner._flags.Version, new FlagId(write.Index), write.Value));
                // Checked before the commit; a refusal here would be a broken invariant of the flag owner.
                if (receipt.Disposition is not (GlobalFlagWriteDisposition.Applied or GlobalFlagWriteDisposition.NoChange))
                    throw new InvalidOperationException("ITEM_SCRIPT_FLAG_WRITE_" + receipt.Disposition);
            }
            // ARC-SCRIPT-2375 (IV28, IV29): the story-state number and the rumors the hero learns (a known rumor keeps its first time), without a revision of their own.
            if (_storyRaised is { } raised && raised > _owner._story.StoryState) _owner._story.StoryState = raised;
            var learned = _owner._clock.QueryClockSnapshot().GameTimestampMs;
            foreach (var rumor in _rumors) _owner._story.Rumors.TryAdd(rumor, learned);
            _reads.CommitStores();
            foreach (var (key, slot) in _planned ?? throw new InvalidOperationException("ITEM_SCRIPT_COMMIT_UNPREPARED")) _owner._inventory.ScriptSlots[key] = slot;
            // ARC-SCRIPT-2374 (IV18–IV21): the quest records, the shared states a completion or botch moved (a state still Accepted is the default, not stored: as SetQuestState) and the award.
            foreach (var (quest, record) in _questRecords) _owner._story.Quests[quest] = record;
            foreach (var (quest, shared) in _questShared) if (shared != SessionQuestState.Accepted) _owner._story.GlobalQuests[quest] = shared;
            foreach (var gain in _questGains)
            {
                var questAward = _owner.GiveGain(gain);
                _owner._hero!.Apply(questAward.Hero);
                // ARC-SCRIPT-4036: the scheme's point writes rewield the hero once the move is whole (TakeItemScriptAwards).
                _owner._itemScriptPointWrites.AddRange(questAward.PointWrites);
                // ARC-SCRIPT-2394: what the host shows and passes on for an award (the level-up messages, the followers' level step).
                if (questAward.Award.Followers is not null || questAward.Award.LevelUps is not null) _owner._itemScriptAwards.Add(questAward.Award);
            }
            // ARC-SCRIPT-2377 (IV46): the fate points, over the hero as the awards left it (FT7: the stat setter clamps at 100).
            if (FateChanges)
            {
                var fate = _owner._hero!.State.Fate;
                for (var i = 0; i < _fateGrants; i++) fate = FateRules.Grant(fate).After;
                _owner._hero.Apply(_owner._hero.State.WithFate(fate));
            }
            // The trial counts the draws this instance made from the position it began at; another instance of the same move (the hero's runs and a merchant's) may have committed since, so the draws are added to the session's position now (the two instances' runs may draw the same numbers: each began at the same position).
            if (_trialRandom is not null)
            {
                var made = _trialRandom.Draws - _randomStart;
                var at = _owner._random.Draws;
                _owner._random = new SeededRandom(_owner._random.Seed, made > long.MaxValue - at ? long.MaxValue : at + made);
            }
            foreach (var (slot, blocked) in _generatorBlocked) _owner._generators.SetBlocked(slot, blocked);
            if (_prepared is not null) _owner.ApplyEffects(_prepared);
            if (_blessingsChanged)
                foreach (var (planned, kept) in new[] { (_blessings, _owner._effects.Blessings), (_curses, _owner._effects.Curses) })
                    if (planned is not null) { kept.Clear(); kept.AddRange(planned); }
            foreach (var receipt in _received) _owner.NoteBlessingReceived(receipt.Kind, receipt.Number);
            if (_npc is { } npc && _npcOps.Count > 0 && _owner.ChangeNpcOps(_owner.Version, npc.Target, _npcOps, dryRun: false, revise: false).Failure != GameSessionFailure.None)
                throw new InvalidOperationException("ITEM_SCRIPT_NPC_EFFECTS_COMMIT");
            CommitRecipients();
            if (_calls.Count > 0) _owner.ApplyScriptCalls(_calls);
            _owner.QueueItemScriptHandUps(_map, HandUps);
            foreach (var change in _owner.EffectiveChanges(_owner.PlaceCreatedCritterWrites(_artEdits)))
            {
                if (change.Value is { } value) _owner._maps.Set(change.Map, change.Key, value);
                else _owner._maps.Remove(change.Map, change.Key);
            }
        }
    }

    // What the session applies from an item script run: global flags, printed lines and (ARC-SCRIPT-042) effect changes, slots and eye
    // candy, which ItemScriptRuns checks. A trap object to destroy and anything else refuse the move (a command outside the set only fails its line, ARC-SCRIPT-3527); a
    // flag outside the session's domain and a line the host cannot show do too. Host reads only.
    private GameSessionFailure ItemScriptEffects(ScrRunResult run, ISessionItemScriptHost scripts, List<SessionScriptMessage> messages, bool npcTriggerer)
    {
        // A script file that exists but cannot be read is not the original's missing file: refused, not skipped.
        if (run.Stop == ScrStop.UnreadableScript) return ItemScriptUnsupported(run, "a script file that cannot be read");
        var effects = run.Effects;
        // ARC-MAGIC-041: the deferred calls are the session's now (the move puts them in the event queue as it commits).
        // ARC-SCRIPT-3586: a trap object destroy needs a trap object as the attachee, which an item is not.
        if (effects.DestroyTrapObject is not null || effects.Dialog is not null)
            return ItemScriptUnsupported(run, "a trap object destroy or a dialog action in an item script");
        // ARC-SCRIPT-3893 (ledger TZ69): the whole interpreter set admits these, a move applies none of them, and no installed item script reaches one.
        if (effects.Floats.Count > 0 || effects.TownMaps.Count > 0 || effects.Newspapers.Count > 0 || effects.Slides.Any(slide => slide.Kind != ScrSlideKind.EndGame)
            || effects.ObjectStates.Any(state => state.Change == ScrObjectStateChange.Transform) || effects.EyeCandies.Any(eye => eye.Kind == ScrEyeCandyKind.StopScript))
            return ItemScriptUnsupported(run, "a float line, town map, newspaper, slide, transform or stopped eye candy in an item script");
        foreach (var write in effects.GlobalFlags)
        {
            var read = _flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), _flags.Version, new FlagId(write.Index)));
            if (read.Status != GlobalFlagReadStatus.Known) return ItemScriptUnsupported(run, $"global flag {write.Index} is outside the session's domain");
        }
        foreach (var line in effects.Lines)
        {
            var printed = scripts.PrintedLineOf(line.Script, line.Line, line.Triggerer, line.Attachee, npcTriggerer) ?? throw new InvalidOperationException("ITEM_SCRIPT_LINE_NULL");
            if (printed.Status == SessionPrintedLineStatus.Unsupported) return ItemScriptUnsupported(run, $"line {line.Line} of script {line.Script} cannot be shown: {printed.Detail}");
            if (printed.Status == SessionPrintedLineStatus.Shown) messages.Add(new(line.Script, line.Line, line.Kind, printed.Text ?? string.Empty));
        }
        return GameSessionFailure.None;
    }

    /// <summary>ARC-SCRIPT-3555: the failure of an item script the session cannot apply, with the reason it knows noted in the run-time record.</summary>
    internal static GameSessionFailure ItemScriptUnsupported(ScrRunResult run, string reason)
    {
        ScrRefusalRecord.Shared.RejectEffects(run.Script ?? 0, run.Point, ScrRefusalRecord.CurrentHost, reason);
        return GameSessionFailure.ItemScriptUnsupported;
    }

    /// <summary>ARC-MAGIC-041: whether applying these call requests would change the queue: any schedule, or a removal of a call that is pending now.</summary>
    private bool ScriptCallsChange(IReadOnlyList<ScrCallRequest> calls) => calls.Any(call => call.Kind == ScrCallKind.Schedule ||
        _events.QueryPending().Any(e => e.Kind == SessionEventKinds.ScriptCall && RemovableCall(e, call.Script, RoleOf(call.Attachee)?.Entity)));

    private static SessionScriptRole? RoleOf(ScrObjectRef? obj) => obj is { } o ? new SessionScriptRole(new SessionMapId(o.Map), o.Code) : null;

    /// <summary>
    /// ARC-MAGIC-041 (TI8): checks, before anything is applied, that the session can take an item run's deferred call requests: the roles and
    /// delays as <see cref="ScheduleScriptCall"/> checks them and the room in the event queue for the calls the move schedules (the calls it
    /// removes are not counted as free room: a move that needs the room fails, never half-applies).
    /// </summary>
    private GameSessionFailure CheckScriptCalls(IReadOnlyList<ScrCallRequest> calls)
    {
        var scheduled = 0;
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        foreach (var call in calls)
        {
            if (!ValidRole(RoleOf(call.Triggerer)) || !ValidRole(RoleOf(call.Attachee))) return GameSessionFailure.InvalidEvents;
            if (call.Kind != ScrCallKind.Schedule) continue;
            if (call.DelayMs is < 1 or > SessionEventKinds.MaxScriptCallDelayMs) return GameSessionFailure.InvalidEvents;
            if (now > long.MaxValue - call.DelayMs) return GameSessionFailure.EventBudgetExceeded;
            scheduled++;
        }
        if (scheduled == 0) return GameSessionFailure.None;
        return _events.QueryPending().Count(e => e.Kind == SessionEventKinds.ScriptCall) + scheduled > SessionEventKinds.MaxScriptCalls ||
            _events.Count + scheduled > _events.Limits.MaxPending ? GameSessionFailure.EventBudgetExceeded : GameSessionFailure.None;
    }

    /// <summary>
    /// ARC-MAGIC-041 (TI8): puts an item run's deferred call requests in the event queue, in action order, with no revision of their own (the
    /// move takes one): a schedule as <see cref="ScheduleScriptCall"/> does, a removal as <see cref="RemoveScriptCall"/> does (the first
    /// pending call of the script whose attachee is the named object, none matching: nothing). <see cref="CheckScriptCalls"/> checked them.
    /// </summary>
    private void ApplyScriptCalls(IReadOnlyList<ScrCallRequest> calls)
    {
        foreach (var call in calls)
        {
            var attachee = RoleOf(call.Attachee);
            if (call.Kind == ScrCallKind.Remove)
            {
                _events.RemoveFirst(SessionEventKinds.ScriptCall, e => RemovableCall(e, call.Script, attachee?.Entity));
                continue;
            }
            var now = _clock.QueryClockSnapshot().GameTimestampMs;
            var scheduled = _events.ScheduleAfter(SessionEventKinds.ScriptCall,
                SessionEventKinds.Payload(new SessionScriptCall(call.Script, call.Line, RoleOf(call.Triggerer), attachee), now, call.DelayMs, _actor.Map.RuntimeMap),
                call.DelayMs, EventClocks(now));
            // Checked before the commit; a refusal here would be a broken invariant of the event queue.
            if (scheduled.Disposition != GameEventScheduleDisposition.Added) throw new InvalidOperationException("ITEM_SCRIPT_CALL_" + scheduled.Disposition);
        }
    }

    /// <summary>ARC-SCRIPT-042: the hero's magick/tech aptitude, as <see cref="HeroAptitude"/> reads it, with the hero's effect list
    /// replaced by <paramref name="entries"/>.</summary>
    private int TrialAptitude(IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions, IReadOnlyList<int>? stored = null)
    {
        var trial = TrialHero(stored);
        foreach (var entry in entries) ApplyStats(trial.Stats, entry, definitions);
        return Math.Clamp(trial.Stats.Query(HeroStatContext()).Snapshot!.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
    }

    /// <summary>
    /// ARC-DEV-366: <see cref="QueryHeroScriptStat"/> with the hero's effect list replaced by <paramref name="entries"/> (a move's earlier runs
    /// left it): the effective stat under them with the life's poison and crippled legs. The level and the alignment are the stored values with the
    /// changes of that stat in the trial list laid over them (ARC-AI-2750), the gender and the race the same way (ARC-SCRIPT-3894); null for a stat the session does not hold and without a hero.
    /// </summary>
    private int? TrialScriptStat(int stat, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions, IReadOnlyList<int>? stored = null)
    {
        if (_hero is null) return null;
        if (IsStoredScriptStat(stat)) return HeroStoredStat(stat, entries, definitions);
        if (EffectiveScriptStat(stat) is not { } effective || QueryHeroLife() is not { } life) return null;
        var trial = TrialHero(stored);
        foreach (var entry in entries) ApplyStats(trial.Stats, entry, definitions);
        var state = life.Record.State;
        var read = trial.Stats.Query(new(0, Math.Clamp(state.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel), state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth)));
        return read.Snapshot?.GetEffective(effective);
    }

    /// <summary>
    /// ARC-SCRIPT-013: the item script host with global flags read from the session; an unknown flag answers false and is recorded, and
    /// the session then refuses the move. ARC-SCRIPT-042: slots come from the move's earlier runs, then from the session's kept slots, then
    /// from the host; the identified test is the host's, the power ratio the session's, and the items are being rewielded only
    /// in the runs of an NPC's rewield (ARC-MAGIC-1644).
    /// </summary>
    private sealed class SessionFlagReads(GameSessionOwner session, ISessionItemScriptHost host, ItemScriptRuns runs, IScrWorldService? service) : ScrDelegatingQueries, IScrHost, IScrQuestWrites
    {
        // ARC-SCRIPT-2335 (IV1–IV4): the world questions of the loop for, the container vicinity kinds, the follower kinds (ARC-SCRIPT-2336) and the name condition go to the host's world part. A host without it, an object or a centre it does not know makes the run unanswerable
        // (UnknownObject: the session refuses the move). Distance between (ARC-SCRIPT-2426) asks a location; random (ARC-SCRIPT-2377) draws from the move's copy of the session's generator, so no other is asked (ARC-SCRIPT-2347 added the quest state and object type answers).
        // Implementing these interfaces also switches off the dispatcher's guard that a set's commands have a host answer: a later widening of the admission (within range, the held-item, wielded-item and reputation guard conditions) must answer here first (ItemWorldScriptTests pins what the stubs below assume).
        private ISessionItemWorldHost? ItemWorld => host as ISessionItemWorldHost;

        // ARC-SCRIPT-3893 (ledger TZ68): every question the session does not answer itself goes to the host's world service, which reads the world as committed. A move plans its changes and applies them at its commit, so after an
        // earlier run of the move with effects that answer could be older than the original's: the run is then refused.
        protected override IScrWorldService World
        {
            get
            {
                StaleQuestion |= !runs.Live && runs.HasEarlierEffects;
                AskedShared = true;
                return service ?? throw new InvalidOperationException("ITEM_SCRIPT_QUERIES_UNAVAILABLE: the run's set holds a query command and the host has no world service.");
            }
        }

        /// <summary>Whether the run's set may be the whole interpreter set (<see cref="SessionItemScripts.Admission"/>): only with a world service.</summary>
        internal bool AnswersEverything => service is not null;

        /// <summary>ARC-SCRIPT-4091 (IHR1): whether the current run asked about state, or planned a quest over it, that a damage, an off toggle or a script they raise could change (a plain flag or store write is not counted, IHR2). Not set by what neither can: the
        /// clock, a random draw, the PC and object identity, an item's identified flag and rewield mode, a power ratio, the dumb background and the slot of an item of the move.</summary>
        internal bool AskedShared { get; set; }

        /// <summary>A question the world service answered after the move planned effects it does not see.</summary>
        internal bool StaleQuestion { get; private set; }

        // ARC-SCRIPT-3893: what the worn equipment changes (the armour part, skills, vitals, reaction) may be stale in any run of a move that changes it (wield on and off, remove and insert item of a worn item, a swap), and the
        // world holds the equipment of before the move: refused as an inventory question (no installed item script asks).
        public override int? ArmorOf(ScrObjectRef obj) { if (runs.Live) return base.ArmorOf(obj); MidMoveQuestion = true; return null; }
        public override int? SkillLevel(ScrObjectRef obj, int skill) { if (runs.Live) return base.SkillLevel(obj, skill); MidMoveQuestion = true; return null; }
        public override (int Current, int Maximum)? HitPoints(ScrObjectRef obj) { if (runs.Live) return base.HitPoints(obj); MidMoveQuestion = true; return null; }
        public override (int Current, int Maximum)? FatiguePoints(ScrObjectRef obj) { if (runs.Live) return base.FatiguePoints(obj); MidMoveQuestion = true; return null; }
        public override int? ReactionOf(ScrObjectRef npc, ScrObjectRef pc) { if (runs.Live) return base.ReactionOf(npc, pc); MidMoveQuestion = true; return null; }

        private T Shared<T>(T answer)
        {
            AskedShared = true;
            return answer;
        }

        /// <summary>A question the move's own change affects (held, wielded or worn), or a portal search, which the host places around no item.</summary>
        internal bool MidMoveQuestion { get; private set; }

        public override IReadOnlyList<ScrObjectRef> ContainersInVicinity(ScrObjectRef centre)
        {
            AskedShared = true;
            if (ItemWorld?.ContainersInVicinity(centre) is { } list) return list;
            UnknownObject = true;
            return [];
        }

        // ARC-SCRIPT-2336 (FK8): the follower focus kinds 2 and 3 ask the triggerer's direct followers from the host's world part; without an answer the run is unanswerable, as for the container vicinity.
        public override IReadOnlyList<ScrObjectRef> FollowersOf(ScrObjectRef leader)
        {
            AskedShared = true;
            if (ItemWorld?.FollowersOf(leader) is { } list) return list;
            UnknownObject = true;
            return [];
        }

        public override int NameOf(ScrObjectRef obj)
        {
            AskedShared = true;
            if (runs.PendingName(obj) is { } renamed) return renamed;
            if (ItemWorld?.NameOf(obj) is { } name) return name;
            UnknownObject = true;
            return 0;
        }

        public override bool IsMindControlled(ScrObjectRef obj)
        {
            AskedShared = true;
            if (ItemWorld?.IsMindControlled(obj) is { } controlled) return controlled;
            UnknownObject = true;
            return false;
        }

        // ARC-SCRIPT-2376 (IV25): the scenery and the PCs and NPCs around the attachee item go to the host's world part as the container vicinity does (the centre is the item's own location).
        public override IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre)
        {
            AskedShared = true;
            if (ItemWorld?.SceneryInVicinity(centre) is { } list) return list;
            UnknownObject = true;
            return [];
        }

        public override IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre)
        {
            AskedShared = true;
            if (ItemWorld?.CrittersInVicinity(centre) is { } list) return list;
            UnknownObject = true;
            return [];
        }

        // ARC-SCRIPT-2824 (TQ17): call script at reads the session's clock (a move leaves it where it is), its time of day counted from the profile's start hour.
        public override ScrGameTime? Time()
        {
            var clock = session.QueryClockSnapshot();
            return new ScrGameTime(clock.DayIndex, clock.Hour, clock.Minute, clock.MillisecondOfDay, clock.ProfileBinding.StartHour);
        }

        // ARC-SCRIPT-2377 (IV44): random (37) draws from the session's generator in the move (a trial copy of the stream the commit takes over), so the runs of a move continue one sequence and a refused move spends none.
        public override int Random(int low, int high) => runs.Draw(low, high);

        // ARC-SCRIPT-2377 (IV45, CQ1, CQ2): get social class and get origin go to the host's world part; an object it reads no row for stops the run as an absent one does (UnknownObject: the session refuses the move).
        public override int? SocialClassOf(ScrObjectRef obj)
        {
            AskedShared = true;
            var value = ItemWorld?.SocialClassOf(obj);
            UnknownObject |= value is null;
            return value;
        }

        public override int? OriginOf(ScrObjectRef obj)
        {
            AskedShared = true;
            var value = ItemWorld?.OriginOf(obj);
            UnknownObject |= value is null;
            return value;
        }

        // ARC-SCRIPT-2426 (IV36): distance between (71) asks the location of each of its two objects from the host's world part; an object it cannot place stops the run as an absent one does (UnknownObject: the session refuses the move). The condition
        // within range (34) and get location (95) stay out of the set, so only distance between asks.
        public override (long X, long Y)? Location(ScrObjectRef obj)
        {
            AskedShared = true;
            var at = ItemWorld?.LocationOf(obj);
            UnknownObject |= at is null;
            return at;
        }
        // ARC-SCRIPT-3786 (SQ6): obj has blessing and obj has curse: only the PC holds any, as the move's earlier runs left the lists.
        public override bool? HasBlessing(ScrObjectRef obj, int number, bool curse) => Shared(host.IsPc(obj) && runs.HoldsBlessing(curse ? SessionBlessingKind.Curse : SessionBlessingKind.Blessing, number));
        // ARC-SCRIPT-3893: the game-wide state as the move's quest requests leave it.
        public override int GlobalQuestState(int quest) => Shared(runs.PlannedQuest(pc: false, quest) ?? World.GlobalQuestState(quest));
        public override bool? RumorKnown(ScrObjectRef obj, int rumor) => Shared(host.IsPc(obj) && runs.LearnsRumor(rumor) ? true : World.RumorKnown(obj, rumor));

        /// <summary>ARC-SCRIPT-2410: the interpreter tells each quest request as it makes it; the move's runs plan it at once.</summary>
        public void QuestRequested(ScrStateRequest request)
        {
            AskedShared = true;
            runs.QuestRequested(request);
        }

        public override int QuestState(ScrObjectRef obj, int quest)
        {
            AskedShared = true;
            if (runs.PlannedQuest(host.IsPc(obj), quest) is { } planned) return planned;
            if (ItemWorld?.QuestState(obj, quest) is { } state) return state;
            UnknownObject = true;
            return 0;
        }


        // ARC-SCRIPT-3893: what an object holds or wields is what the move is changing: not modelled, the move is refused (no installed item script asks).
        public override bool HoldsItemNamed(ScrObjectRef obj, int name) { if (runs.Live) return base.HoldsItemNamed(obj, name); MidMoveQuestion = true; return false; }
        public override int? WieldedItemName(ScrObjectRef obj, int location) { if (runs.Live) return base.WieldedItemName(obj, location); MidMoveQuestion = true; return null; }
        // ARC-SCRIPT-3528: the wielded weapon is what a wear move changes; an item's armour coverage is its own field and is answered by the world service.
        public override int? WeaponType(ScrObjectRef obj) { if (runs.Live) return base.WeaponType(obj); MidMoveQuestion = true; return null; }
        // ARC-SCRIPT-4067: the gold is what a move may be changing: not modelled, the move is refused (no installed item script asks).
        public override int? GoldHeld(ScrObjectRef obj) { if (runs.Live) return base.GoldHeld(obj); MidMoveQuestion = true; return null; }
        public override IReadOnlyList<ScrObjectRef> PortalsInVicinity(ScrObjectRef centre) { if (runs.Live) return base.PortalsInVicinity(centre); MidMoveQuestion = true; return []; }
        // ARC-SCRIPT-2323: the ground is what a move may be changing: not modelled, the move is refused (no installed item script asks).
        public override IReadOnlyList<ScrObjectRef> ItemsInVicinity(ScrObjectRef centre) { if (runs.Live) return base.ItemsInVicinity(centre); MidMoveQuestion = true; return []; }
        // An object the host reads no row for ends the run as an absent object would; the session refuses the move (UnknownObject).
        public override int? ObjectType(ScrObjectRef obj)
        {
            AskedShared = true;
            var type = ItemWorld?.ObjectType(obj);
            UnknownObject |= type is null;
            return type;
        }

        // ARC-SCRIPT-2347 (IV14, IV15): obj is dead goes to the host's world part (an object it does not know refuses the move); monster generator disabled (46) reads the session's generator table as the use host does (a slot without an entry is
        // not blocked), under the toggles the move's earlier runs planned (ARC-SCRIPT-2378).
        public override bool? IsDead(ScrObjectRef obj)
        {
            AskedShared = true;
            var dead = ItemWorld?.IsDead(obj);
            UnknownObject |= dead is null;
            return dead;
        }

        public override bool GeneratorBlocked(int slot) => Shared(runs.PlannedGenerator(slot) ?? session.QueryGeneratorSlot(slot)?.Blocked ?? false);
        public override bool? IsSwitchedOff(ScrObjectRef obj) => Shared(runs.PlannedOff(obj) ?? World.IsSwitchedOff(obj));
        // ARC-SCRIPT-3597: toggle open or closed asks the state it leaves.
        public override bool? IsOpen(ScrObjectRef obj) => Shared(Known(ItemWorld?.IsOpen(obj)));
        public override bool? CanOpen(ScrObjectRef obj) => Shared(Known(ItemWorld?.CanOpen(obj)));
        private bool Known(bool? answer)
        {
            if (answer is null) UnknownObject = true;
            return answer ?? false;
        }
        // ARC-SCRIPT-3586: the state a toggle sector blocked flips.
        public override bool SectorBlocked(int x, int y) => Shared(runs.SectorBlockedNow(x, y));

        internal bool UnknownFlag { get; private set; }
        /// <summary>An item question about an object the session and the host do not know.</summary>
        internal bool UnknownObject { get; private set; }

        /// <summary>ARC-SCRIPT-041: writes of earlier runs of the same transfer, not applied yet; a read sees them first.</summary>
        internal Dictionary<int, bool> Pending { get; } = [];

        public bool GlobalFlag(int index)
        {
            AskedShared = true;
            if (Pending.TryGetValue(index, out var pending)) return pending;
            var flags = session.Flags;
            var read = flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(index)));
            if (read.Status == GlobalFlagReadStatus.Known && read.Value is { } value) return value;
            UnknownFlag = true;
            return false;
        }

        /// <summary>ARC-DEV-152: the script store writes of earlier runs of the move, not applied yet; a read sees them first.</summary>
        internal Dictionary<int, int> PendingGlobalVariables { get; } = [];
        internal Dictionary<int, int> PendingPcVariables { get; } = [];
        internal Dictionary<int, bool> PendingPcFlags { get; } = [];

        public override int GlobalVariable(int index) => Shared(PendingGlobalVariables.TryGetValue(index, out var pending) ? pending : session.QueryGlobalVariable(index));
        // A session without a hero has no PC store: its PC cells read 0 even after an earlier run of the move wrote them (SA14). ARC-DEV-265:
        // a PC that is not the hero has no arrays in the session and reads 0.
        public override int PcVariable(ScrObjectRef pc, int index) => Shared(!SessionScriptLimits.IsHero(pc) ? 0
            : session._hero is not null && PendingPcVariables.TryGetValue(index, out var pending) ? pending : session.QueryPcVariable(index));
        public override bool PcFlag(ScrObjectRef pc, int index) => Shared(SessionScriptLimits.IsHero(pc)
            && (session._hero is not null && PendingPcFlags.TryGetValue(index, out var pending) ? pending : session.QueryPcFlag(index)));

        /// <summary>Whether a pending cell differs from the session's (a later run may have written the value back).</summary>
        internal bool StoreChanges =>
            PendingGlobalVariables.Any(pair => pair.Value != session.QueryGlobalVariable(pair.Key))
            || session._hero is not null && (PendingPcVariables.Any(pair => pair.Value != session.QueryPcVariable(pair.Key))
                || PendingPcFlags.Any(pair => pair.Value != session.QueryPcFlag(pair.Key)));

        /// <summary>
        /// Writes the pending cells into the session's stores, without a revision (the move takes one). A session without a hero keeps no
        /// PC store, and the original ignores a PC write to an object that is not a PC (SA14): its PC cells are dropped.
        /// </summary>
        internal void CommitStores()
        {
            foreach (var (index, value) in PendingGlobalVariables) ScriptStores.Write(session._scripts.GlobalVariables, index, value);
            // ARC-DEV-266: the PC's arrays are the hero's own.
            if (session._hero is not { } hero) return;
            foreach (var (index, value) in PendingPcVariables) ScriptStores.Write(hero.PcVariables, index, value);
            foreach (var (flag, value) in PendingPcFlags)
            {
                var word = ScriptStores.Read(hero.PcFlags, flag >> 5);
                ScriptStores.Write(hero.PcFlags, flag >> 5, value ? word | 1 << (flag & 31) : word & ~(1 << (flag & 31)));
            }
        }

        public ScrSlot? Slot(ScrObjectRef attachee, int point)
        {
            // A script a damage raises could change the slot of any other object (change script).
            AskedShared |= !runs.IsMoveItem(attachee);
            return runs.Slot(attachee, point) ?? (session._inventory.ScriptSlots.TryGetValue((attachee.Code, point), out var kept) ? kept : session.InheritedSlot(attachee.Code, point) ?? host.Slot(attachee, point));
        }
        public ScrScriptLookup Script(int number) => host.Script(number);
        // ARC-SCRIPT-2375 (IV28): the story-state number is the session's, as the move's earlier runs raised it.
        public int StoryState() => Shared(runs.StoryNow);
        public bool IsMonsterGenerator(ScrObjectRef attachee) => host.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => Shared(host.DialogState(attachee));
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) =>
            host.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => host.IsTrapObject(attachee);
        public ScrObjectRef? Player() => host.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => Shared(host.Leader(critter));
        public bool SameObject(ScrObjectRef a, ScrObjectRef b) => host.SameObject(a, b);
        public bool IsJilted(ScrObjectRef critter) => Shared(host.IsJilted(critter));
        public bool IsPc(ScrObjectRef critter) => host.IsPc(critter);

        public override bool? IsIdentified(ScrObjectRef obj)
        {
            var identified = host.IsIdentified(obj);
            UnknownObject |= identified is null;
            return identified;
        }

        /// <summary>ARC-SCRIPT-2374: how many quest state reads the current run made.</summary>

        /// <summary>How many power ratios the current run read (call-ex callees included).</summary>
        internal int RatioReads { get; set; }

        public override int? PowerRatio(ScrObjectRef item, ScrObjectRef owner)
        {
            RatioReads++;
            var ratio = runs.PowerRatio(item, owner);
            UnknownObject |= ratio is null;
            return ratio;
        }

        public override bool ItemsBeingRewielded() => runs.Rewielding;

        // TZ29: no installed item-event script asks get magick-tech adjustment (80) with a target (30077's is the absent extra object, which the interpreter answers itself), so a target that is there is not answered: the run stops and the move is refused.
        public override int? MagickCancelPercent(ScrObjectRef item, ScrObjectRef attacker, ScrObjectRef target)
        {
            UnknownObject = true;
            return null;
        }

        /// <summary>The stats (number, value as the host answered) the current run read through get stat, in order.</summary>
        internal List<(ScrObjectRef Object, int Stat, int? Value)> StatReads { get; } = [];

        /// <summary>ARC-DEV-366 (GS1): the stat of the wearer, another NPC or a container (<see cref="ItemScriptRuns.Stat"/>) under the move's effect changes so far; any other object, a stat the session does not hold
        /// and a session without a hero answer null, which fails the asking line.</summary>
        public override int? EffectiveStat(ScrObjectRef obj, int stat)
        {
            AskedShared = true;
            var value = runs.Stat(obj, stat);
            if (value is not null) StatReads.Add((obj, stat, value));
            return value;
        }

        /// <summary>GS2: the dumb test's background rule, which only a PC can meet (an NPC has no background, IV83).</summary>
        public override bool IsDumbByBackground(ScrObjectRef obj) => obj.Code == SessionEventKinds.PlayerEntity && runs.WearsHero && session.QueryHeroDumbBackground();
    }
}
