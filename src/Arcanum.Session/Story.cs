namespace Arcanum.Session;

/// <summary>
/// The story of one session: quests, rumors, the story-state number, reputations, known areas, town maps and notes, and the hero's keys and kill log. Only this class changes them: the session asks for a
/// change by the methods below and reads the rest. None of them takes a revision or refuses: the session's call that asks has checked the request before and revises after its last change.
/// </summary>
internal sealed class Story
{
    private readonly Dictionary<int, SessionQuest> _quests = [];
    private readonly Dictionary<int, SessionQuestState> _globalQuests = [];
    private readonly Dictionary<int, long> _rumors = [];
    private readonly HashSet<int> _quelledRumors = [];
    private readonly HashSet<int> _knownAreas = [];
    private readonly List<SessionReputation> _reputations = [];
    private readonly HashSet<int> _revealedTownMaps = [];
    private readonly Dictionary<int, byte[]> _townMapCells = [];
    private readonly Dictionary<int, SessionTownNotes> _townNotes = [];
    private readonly Dictionary<int, SessionMapNotes> _mapNotes = [];
    private readonly List<int> _heroKeys = [];
    private readonly SessionKillRecord[] _killRecords = new SessionKillRecord[6];
    private readonly List<SessionInjury> _injuries = [];

    // ---- quests, rumors, the story state ----

    /// <summary>The PC's record of each quest it has one of.</summary>
    internal IReadOnlyDictionary<int, SessionQuest> Quests => _quests;
    /// <summary>The time each known rumor was learned.</summary>
    internal IReadOnlyDictionary<int, long> Rumors => _rumors;
    internal IReadOnlySet<int> QuelledRumors => _quelledRumors;
    /// <summary>The story-state number (ledger SS1, ARC-SCRIPT-019).</summary>
    internal int StoryState { get; private set; }

    /// <summary>The state of the quest that all players share: Accepted until it is completed or botched.</summary>
    internal SessionQuestState SharedQuestState(int quest) => _globalQuests.GetValueOrDefault(quest, SessionQuestState.Accepted);

    /// <summary>The PC's quest moves on to this record, and <paramref name="shared"/> is the state all players share after it.</summary>
    internal void MoveQuestOn(SessionQuest record, SessionQuestState shared)
    {
        _quests[record.Quest] = record;
        if (shared != SessionQuestState.Accepted) _globalQuests[record.Quest] = shared;
    }

    /// <summary>The quest ends for all players, completed or botched; the PC's own record stays.</summary>
    internal void EndQuestForAll(int quest, SessionQuestState state) => _globalQuests[quest] = state;

    /// <summary>The botched quest is open again for all players, and the PC's record loses the mark; a record that held nothing else is gone.</summary>
    internal void UnbotchQuest(int quest, long timestampMs)
    {
        _globalQuests.Remove(quest);
        if (!_quests.TryGetValue(quest, out var record)) return;
        if (record.State == SessionQuestState.Unknown) _quests.Remove(quest);
        else _quests[quest] = record with { Botched = false, TimestampMs = timestampMs };
    }

    /// <summary>The story goes on to this number; it never goes back.</summary>
    internal void RaiseStoryState(int value)
    {
        if (value > StoryState) StoryState = value;
    }

    /// <summary>The PC hears a rumor; one it knows keeps its first time.</summary>
    internal void LearnRumor(int rumor, long timestampMs) => _rumors.TryAdd(rumor, timestampMs);

    /// <summary>The rumor is proven false.</summary>
    internal void QuellRumor(int rumor) => _quelledRumors.Add(rumor);

    // ---- reputations ----

    /// <summary>The PC's reputations in the order it gained them (ARC-WORLD-044).</summary>
    internal IReadOnlyList<SessionReputation> Reputations => _reputations;

    internal bool HasReputation(int reputation) => ReputationAt(reputation) >= 0;

    internal void GainReputation(int reputation, long timestampMs) => _reputations.Add(new(reputation, timestampMs));

    /// <summary>The PC loses a reputation it holds; the later ones move up.</summary>
    internal void LoseReputation(int reputation) => _reputations.RemoveAt(ReputationAt(reputation));

    private int ReputationAt(int reputation)
    {
        for (var index = 0; index < _reputations.Count; index++)
            if (_reputations[index].Reputation == reputation) return index;
        return -1;
    }

    // ---- areas ----

    internal IReadOnlySet<int> KnownAreas => _knownAreas;
    /// <summary>The area the PC discovered last, 0 for none.</summary>
    internal int LastArea { get; private set; }

    /// <summary>The PC gets to know an area, and it is the one discovered last.</summary>
    internal void DiscoverArea(int area)
    {
        _knownAreas.Add(area);
        LastArea = area;
    }

    internal void ClearLastDiscoveredArea() => LastArea = 0;

    /// <summary>A number that changes with the known areas, whatever their order. The bars ask for it every frame, so it is made here, where walking over the set allocates nothing.</summary>
    internal long KnownAreasStamp()
    {
        long areas = 0;
        foreach (var area in _knownAreas) areas = unchecked(areas + area * 2654435761L);
        return unchecked(areas * 31 + _knownAreas.Count);
    }

    // ---- town maps and notes ----

    /// <summary>The town maps revealed whole (ledger UF1, ARC-DEV-205).</summary>
    internal IReadOnlySet<int> RevealedTownMaps => _revealedTownMaps;
    /// <summary>The notes of each town map that has any (ARC-UI-104).</summary>
    internal IReadOnlyDictionary<int, SessionTownNotes> TownNotes => _townNotes;
    /// <summary>The notes of each world-map view that has any (ARC-UI-110).</summary>
    internal IReadOnlyDictionary<int, SessionMapNotes> MapNotes => _mapNotes;

    /// <summary>Whether the cell shows: the town map is revealed whole or the PC walked into the cell.</summary>
    internal bool IsTownMapCellRevealed(int townMap, int cell) => _revealedTownMaps.Contains(townMap)
        || _townMapCells.TryGetValue(townMap, out var bits) && cell / 8 < bits.Length && (bits[cell / 8] & (1 << (cell % 8))) != 0;

    /// <summary>How many cells of the town map the PC walked into.</summary>
    internal int WalkedTownMapCells(int townMap) => _townMapCells.TryGetValue(townMap, out var bits) ? bits.Sum(b => System.Numerics.BitOperations.PopCount(b)) : 0;

    /// <summary>Whether the town map holds walked cells already or there is room for one more that does.</summary>
    internal bool HasRoomForTownMapCells(int townMap) => _townMapCells.ContainsKey(townMap) || _townMapCells.Count < SessionStoryLimits.MaxTownMapsWithCells;

    internal void RevealTownMap(int townMap) => _revealedTownMaps.Add(townMap);

    /// <summary>The PC walked into a cell of a town map (a bitmap per town map, ledger WM78, ARC-WORLD-122).</summary>
    internal void RevealTownMapCell(int townMap, int cell)
    {
        if (!_townMapCells.TryGetValue(townMap, out var bits) || cell / 8 >= bits.Length)
        {
            var grown = new byte[cell / 8 + 1];
            bits?.CopyTo(grown, 0);
            bits = grown;
            _townMapCells[townMap] = bits;
        }
        bits[cell / 8] |= (byte)(1 << (cell % 8));
    }

    /// <summary>These are the notes of the town map now; without a note it has no entry.</summary>
    internal void KeepTownNotes(SessionTownNotes notes)
    {
        if (notes.Notes.Count == 0) _townNotes.Remove(notes.TownMap);
        else _townNotes[notes.TownMap] = notes;
    }

    /// <summary>These are the notes of the world-map view now; without a note it has no entry.</summary>
    internal void KeepMapNotes(SessionMapNotes notes)
    {
        if (notes.Notes.Count == 0) _mapNotes.Remove(notes.View);
        else _mapNotes[notes.View] = notes;
    }

    // ---- the hero's keys and kill log ----

    /// <summary>The numbers on the PC's key ring in the order added (ARC-UI-081).</summary>
    internal IReadOnlyList<int> HeroKeys => _heroKeys;
    /// <summary>The PC's kill statistics (ARC-UI-082): all kills, and the victims with the highest and lowest level, the most positive and most negative alignment, the highest and lowest aptitude.</summary>
    internal int KillTotal { get; private set; }
    internal IReadOnlyList<SessionKillRecord> KillRecords => _killRecords;
    internal IReadOnlyList<SessionInjury> Injuries => _injuries;

    /// <summary>A key goes onto the ring, at its end, also when the same number hangs there already.</summary>
    internal void PutKeyOnRing(int key) => _heroKeys.Add(key);

    /// <summary>The hero killed someone: one kill more, and the victim takes each of the six places it reaches.</summary>
    internal void RecordKill(int nameId, int level, int alignment, int aptitude)
    {
        var records = _killRecords;
        if (KillTotal < int.MaxValue) KillTotal++;
        // Slots: 0 highest level, 1 lowest level, 2 most positive alignment, 3 most negative alignment, 4 highest aptitude, 5 most negative aptitude.
        if (records[0].NameId == 0 || level >= records[0].Value) records[0] = new(nameId, level);
        if (records[1].NameId == 0 || level <= records[1].Value) records[1] = new(nameId, level);
        if (alignment > 0 && (records[2].NameId == 0 || alignment >= records[2].Value)) records[2] = new(nameId, alignment);
        if (alignment < 0 && (records[3].NameId == 0 || alignment <= records[3].Value)) records[3] = new(nameId, alignment);
        if (aptitude > 0 && (records[4].NameId == 0 || aptitude >= records[4].Value)) records[4] = new(nameId, aptitude);
        if (aptitude < 0 && (records[5].NameId == 0 || aptitude <= records[5].Value)) records[5] = new(nameId, aptitude);
    }

    internal void RecordInjury(int nameId, int kind) => _injuries.Add(new(nameId, kind));

    // ---- save and restore ----

    internal SessionStoryState Capture() => new(
        _quests.Values.OrderBy(quest => quest.Quest).ToArray(),
        _globalQuests.OrderBy(pair => pair.Key).Select(pair => new SessionGlobalQuest(pair.Key, pair.Value)).ToArray(),
        _rumors.OrderBy(pair => pair.Key).Select(pair => new SessionRumor(pair.Key, pair.Value)).ToArray(),
        _quelledRumors.Order().ToArray(), _knownAreas.Order().ToArray(), LastArea,
        _reputations.ToArray(), StoryState, _revealedTownMaps.Order().ToArray(),
        _townMapCells.OrderBy(pair => pair.Key).Select(pair => new SessionTownMapCells(pair.Key, Trim(pair.Value))).ToArray(), _heroKeys.ToArray(),
        new SessionKillLog(KillTotal, _killRecords[0], _killRecords[1], _killRecords[2], _killRecords[3], _killRecords[4], _killRecords[5], _injuries.ToArray()),
        _townNotes.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray(), _mapNotes.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray());

    private static byte[] Trim(byte[] bits)
    {
        var length = bits.Length;
        while (length > 0 && bits[length - 1] == 0) length--;
        return bits[..length];
    }

    // Beyond each record's own range, the records must agree with the rules: no time after the saved clock, a PC
    // record Completed/OtherCompleted only under a shared Completed state, a botched one only under shared Botched,
    // and an open PC record (Accepted, Unknown or one not completed) under any shared state, since a script can finish a quest game-wide
    // before the PC record follows (ARC-SCRIPT-1165). A shared state without a PC record is kept
    // (the source's shared state is not owned by one PC).
    internal static GameSessionFailure Restore(SessionStoryState saved, long clockMs, out Story story)
    {
        story = new();
        foreach (var quest in saved.Quests)
        {
            if (!SessionStoryLimits.IsQuest(quest.Quest)) return GameSessionFailure.InvalidQuest;
            // The stored state is never Botched itself, and an untouched quest is not listed.
            if (quest.State is < SessionQuestState.Unknown or > SessionQuestState.OtherCompleted || quest.TimestampMs < 0 ||
                (quest.State == SessionQuestState.Unknown && !quest.Botched)) return GameSessionFailure.InvalidQuestState;
            if (quest.TimestampMs > clockMs) return GameSessionFailure.InvalidSnapshot;
            if (!story._quests.TryAdd(quest.Quest, quest)) return GameSessionFailure.InvalidSnapshot;
        }
        foreach (var quest in saved.GlobalQuests)
        {
            if (!SessionStoryLimits.IsQuest(quest.Quest)) return GameSessionFailure.InvalidQuest;
            if (quest.State is not (SessionQuestState.Completed or SessionQuestState.Botched)) return GameSessionFailure.InvalidQuestState;
            if (!story._globalQuests.TryAdd(quest.Quest, quest.State)) return GameSessionFailure.InvalidSnapshot;
        }
        foreach (var rumor in saved.Rumors)
        {
            if (!SessionStoryLimits.IsRumor(rumor.Rumor)) return GameSessionFailure.InvalidRumor;
            if (rumor.TimestampMs < 0 || rumor.TimestampMs > clockMs) return GameSessionFailure.InvalidSnapshot;
            if (!story._rumors.TryAdd(rumor.Rumor, rumor.TimestampMs)) return GameSessionFailure.InvalidSnapshot;
        }
        foreach (var rumor in saved.QuelledRumors)
        {
            if (!SessionStoryLimits.IsRumor(rumor)) return GameSessionFailure.InvalidRumor;
            if (!story._quelledRumors.Add(rumor)) return GameSessionFailure.InvalidSnapshot;
        }
        // ARC-WORLD-056: known areas, and a last discovered area that the PC knows (the original sets it with the known bit).
        foreach (var area in saved.KnownAreas)
            if (!SessionStoryLimits.IsArea(area) || !story._knownAreas.Add(area)) return GameSessionFailure.InvalidSnapshot;
        if (saved.LastArea != 0 && !story._knownAreas.Contains(saved.LastArea)) return GameSessionFailure.InvalidSnapshot;
        story.LastArea = saved.LastArea;
        if (saved.StoryState < 0) return GameSessionFailure.InvalidSnapshot;
        story.StoryState = saved.StoryState;
        // ARC-DEV-205: the town maps revealed whole, each a town-map number once.
        foreach (var townMap in saved.RevealedTownMaps)
            if (!SessionStoryLimits.IsTownMap(townMap) || !story._revealedTownMaps.Add(townMap)) return GameSessionFailure.InvalidSnapshot;
        // ARC-WORLD-122: the cells walked into, ascending town maps, each a bitmap with no trailing zero byte (the codec checks the shape).
        foreach (var cells in saved.TownMapCells)
        {
            if (!SessionStoryLimits.IsTownMap(cells.TownMap) || cells.Bits.Count == 0 || cells.Bits.Count > SessionStoryLimits.LastTownMapCell / 8 + 1
                || cells.Bits[^1] == 0 || story._townMapCells.Count >= SessionStoryLimits.MaxTownMapsWithCells
                || !story._townMapCells.TryAdd(cells.TownMap, [.. cells.Bits])) return GameSessionFailure.InvalidSnapshot;
        }
        // ARC-UI-104: the notes of each town map, ascending town maps, each valid (the codec checks the shape too).
        var lastNotesTown = 0;
        foreach (var notes in saved.TownNotes)
        {
            if (!notes.IsValid() || notes.TownMap <= lastNotesTown || story._townNotes.Count >= SessionStoryLimits.MaxTownMapsWithCells) return GameSessionFailure.InvalidSnapshot;
            lastNotesTown = notes.TownMap;
            story._townNotes[notes.TownMap] = notes;
        }
        // ARC-UI-110: the notes of each world-map view, ascending views, each valid.
        var lastNotesView = 0;
        foreach (var notes in saved.MapNotes)
        {
            if (!notes.IsValid() || notes.View <= lastNotesView) return GameSessionFailure.InvalidSnapshot;
            lastNotesView = notes.View;
            story._mapNotes[notes.View] = notes;
        }
        // ARC-UI-081: the PC's key numbers, in the stored order, within the policy limit.
        if (saved.HeroKeys.Count > SessionStoryLimits.MaxKeys || saved.HeroKeys.Any(key => !SessionStoryLimits.IsKey(key))) return GameSessionFailure.InvalidSnapshot;
        story._heroKeys.AddRange(saved.HeroKeys);
        // ARC-UI-082: the PC's kill log, the numbers non-negative, the injuries within the policy limit and of a known kind.
        var log = saved.KillLog;
        var records = new[] { log.HighestLevel, log.LowestLevel, log.MostPositiveAlignment, log.MostNegativeAlignment, log.HighestAptitude, log.LowestAptitude };
        if (log.Total < 0 || records.Any(record => record.NameId < 0) || log.Injuries.Count > SessionStoryLimits.MaxInjuries
            || log.Injuries.Any(injury => injury.NameId < 1 || injury.Kind is < 0 or >= SessionStoryLimits.InjuryKinds)) return GameSessionFailure.InvalidSnapshot;
        story.KillTotal = log.Total;
        for (var i = 0; i < records.Length; i++) story._killRecords[i] = records[i];
        story._injuries.AddRange(log.Injuries);
        var reputations = story.RestoreReputations(saved.Reputations, clockMs);
        if (reputations != GameSessionFailure.None) return reputations;
        foreach (var quest in story._quests.Values)
        {
            // A quest the PC completed or botched has that shared state; one the PC holds in any other state may have a final shared state too (the script action
            // set quest global state, ARC-SCRIPT-1165, writes it without the PC's record).
            var shared = quest.Effective switch
            {
                SessionQuestState.Botched => SessionQuestState.Botched,
                SessionQuestState.Completed or SessionQuestState.OtherCompleted => SessionQuestState.Completed,
                _ => (SessionQuestState?)null,
            };
            if (shared is { } required && story._globalQuests.GetValueOrDefault(quest.Quest, SessionQuestState.Accepted) != required) return GameSessionFailure.InvalidQuestState;
        }
        return GameSessionFailure.None;
    }

    // Beyond its range: no repeated number and no time after the saved clock or before an earlier entry's (the list is in the
    // order gained, and game time does not run back).
    private GameSessionFailure RestoreReputations(IReadOnlyList<SessionReputation> saved, long clockMs)
    {
        long previous = 0;
        var seen = new HashSet<int>();
        foreach (var held in saved)
        {
            if (!SessionStoryLimits.IsReputation(held.Reputation)) return GameSessionFailure.InvalidReputation;
            if (held.TimestampMs < previous || held.TimestampMs > clockMs || !seen.Add(held.Reputation)) return GameSessionFailure.InvalidSnapshot;
            previous = held.TimestampMs;
            _reputations.Add(held);
        }
        return GameSessionFailure.None;
    }
}
