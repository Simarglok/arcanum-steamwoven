using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>
/// ARC-MAGIC-1644: an NPC as the wearer of the item event scripts it runs (wield on 24, wield off 25; <c>ItemScriptRuns</c>): its life target (the effect list the runs change and the life rules the changes meet) and its
/// stored stats as the runs read them (the 28 values of the setter's array with any store of the move already laid over, ledger RM3c).
/// </summary>
internal sealed record NpcWearer(string Entity, SessionLifeTarget Target, IReadOnlyList<int> Stored);

/// <summary>ARC-SCRIPT-4022: the NPC wearer's stats the best-items choice reads, under the effect list of an item script plan.</summary>
internal readonly record struct NpcChooserReads(int DamageBonus, int Aptitude, bool ExtraordinaryIntelligence, int Dexterity, int Perception)
{
    /// <summary>
    /// ARC-SCRIPT-4022: the chooser <paramref name="given"/>, made under <paramref name="start"/>, as the original reads it now (every value live, ledger IV104): the damage bonus and aptitude move by the same amounts, extraordinary intelligence follows a change,
    /// and each weapon skill level follows the cap of its key stat (dexterity for bow, melee and throwing, perception for firearms), a higher cap over the level before the cap (ARC-SCRIPT-4042, <see cref="EquipmentChooser.Uncapped"/>). Null when the host gives no such level and a level that stood at its old cap meets a higher one.
    /// </summary>
    internal EquipmentChooser? Apply(EquipmentChooser given, NpcChooserReads start)
    {
        var free = given.Uncapped;
        if (Level(given.MeleeLevel, free?.Melee, start.Dexterity, Dexterity) is not { } melee || Level(given.BowLevel, free?.Bow, start.Dexterity, Dexterity) is not { } bow
            || Level(given.ThrowingLevel, free?.Throwing, start.Dexterity, Dexterity) is not { } throwing
            || Level(given.FirearmsLevel, free?.Firearms, start.Perception, Perception) is not { } firearms) return null;
        return given with
        {
            DamageBonus = given.DamageBonus + DamageBonus - start.DamageBonus,
            MagickTechAptitude = Math.Clamp(given.MagickTechAptitude + Aptitude - start.Aptitude, EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude),
            ExtraordinaryIntelligence = ExtraordinaryIntelligence == start.ExtraordinaryIntelligence ? given.ExtraordinaryIntelligence : ExtraordinaryIntelligence,
            MeleeLevel = melee, BowLevel = bow, ThrowingLevel = throwing, FirearmsLevel = firearms,
        };

        static int? Level(int level, int? uncapped, int oldStat, int newStat)
        {
            var (old, now) = (SkillRules.KeyStatCap(oldStat), SkillRules.KeyStatCap(newStat));
            return now <= old ? Math.Min(level, now) : level < old ? level : uncapped is { } free ? Math.Min(free, now) : null;
        }
    }
}

public sealed partial class GameSessionOwner
{
    // The NPC's stats as the character owner holds them for the scripts' reads: the stored primary stats and magick and tech points, each clamped to its race's range, the entries of the given effect list laid over them.
    // Null when the stored values or the list do not fit the character rules.
    private CharacterStatsOwner? NpcScriptOwner(NpcWearer npc, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        var stored = npc.Stored;
        if (stored.Count != SessionCritterIndexedWrites.StatCount || stored[27] is < 0 or > 10 || stored[26] is not (0 or 1)) return null;
        var created = CharacterStatsOwner.Create(new((CharacterRace)stored[27], stored[26] == 0 ? CharacterGender.Female : CharacterGender.Male, InnateEffectTable.Empty,
            CharacterStatLimits.Default with { MaxAppliedEffects = SessionNpcEffectLimits.MaxEntries }));
        if (created.Owner is not { } owner) return null;
        for (var index = 0; index < 8; index++)
            if (!SetStored(owner, (CharacterStat)index, stored[index])) return null;
        if (!SetStored(owner, CharacterStat.MagickPoints, stored[22]) || !SetStored(owner, CharacterStat.TechPoints, stored[23])) return null;
        foreach (var entry in entries)
            if (definitions.TryGetValue(entry.Number, out var rule) && EffectDomain.Stats(rule) is { } modifiers
                && owner.AddEffect(modifiers, EffectCause.Spell).Disposition == CharacterStatsDisposition.Rejected) return null;
        return owner;

        static bool SetStored(CharacterStatsOwner owner, CharacterStat stat, int value)
        {
            var range = owner.RangeOf(stat);
            return owner.SetBase(stat, Math.Clamp(value, range.Minimum, range.Maximum)).Disposition != CharacterStatsDisposition.Rejected;
        }
    }

    /// <summary>
    /// ARC-SCRIPT-3894 (GS5, GS6): the stat <paramref name="stat"/> of an NPC as get stat reads it (the original's stat getter, ledger GS5), from its stored stats (<paramref name="stored"/>, a follower's record laid over them) and its effect list
    /// (the session's, else the loaded one): the primary stats (0..7), the damage bonus (9, ARC-SCRIPT-3974, GS8), the aptitude (16, with <paramref name="sectorAptitude"/>, the adjustment of the sector the NPC stands in), the level (17), the alignment (19) and the race (27).
    /// Null for another stat, a target that is no mobile NPC, and stored values or a list the character rules refuse.
    /// </summary>
    public int? QueryNpcScriptStat(string entity, SessionLifeTarget target, IReadOnlyList<int> stored, int stat, int sectorAptitude)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(entity);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(stored);
        if (QueryNpcEffects(target) is not { } list) return null;
        return NpcScriptStat(new NpcWearer(entity, target, NpcStatsOverSheet(entity, stored)), stat, list.Entries, list.Definitions.ToDictionary(rule => rule.Number), sectorAptitude);
    }

    /// <summary>
    /// ARC-MAGIC-1644 (GS1, WE2): the stat <paramref name="stat"/> of an NPC as get stat reads it (the stat getter, ledger GS1), by the original's number: the primary stats (0..7), the damage bonus (9) and the aptitude (16) are the effective values under the
    /// given effect list with the NPC's poison and crippled legs (the aptitude with <paramref name="sectorAptitude"/>; an item event gives none), the level (17), the alignment (19) and the race (27) the stored values with the list's changes of that stat,
    /// clamped; null for any other stat (GS3) and for stored values or a list the character rules refuse.
    /// </summary>
    private int? NpcScriptStat(NpcWearer npc, int stat, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions, int sectorAptitude = 0)
    {
        if (stat is ScriptStatLevel or ScriptStatAlignment or ScriptStatRace)
            return npc.Stored.Count == SessionCritterIndexedWrites.StatCount ? ClampStoredScriptStat(stat, npc.Stored[stat], EffectDomain.StatChanges(entries, definitions, stat)) : null;
        if (EffectiveScriptStat(stat) is not { } effective) return null;
        return NpcScriptSnapshot(npc, entries, definitions, sectorAptitude)?.GetEffective(effective);
    }

    // The NPC wearer's effective stats under the given effect list, with its poison and crippled legs; null for stored values or a list the character rules refuse.
    private CharacterStatsSnapshot? NpcScriptSnapshot(NpcWearer npc, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions, int sectorAptitude = 0)
    {
        if (NpcScriptOwner(npc, entries, definitions) is not { } owner) return null;
        var state = QueryLife(npc.Target).View?.Record.State;
        var poison = state is { } life ? Math.Clamp(life.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel) : 0;
        var crippled = state is { } legs && legs.Conditions.HasFlag(LifeConditions.CrippledLegsBoth);
        return owner.Query(new(Math.Clamp(sectorAptitude, -CharacterStatRules.MaxSectorAptitudeAdjustment, CharacterStatRules.MaxSectorAptitudeAdjustment), poison, crippled)).Snapshot;
    }

    /// <summary>
    /// ARC-MAGIC-1684: the NPC's stored stats with its advancement record's sheet laid over the ones the sheet holds (primary stats, level, unspent points, magick and tech points, race): a follower with a record keeps those
    /// there (ledger RM3c), so the scripts read the record's values.
    /// </summary>
    internal IReadOnlyList<int> NpcStatsOverSheet(string npc, IReadOnlyList<int> stats)
    {
        if (QueryNpcAdvancement(npc) is not { } advanced || stats.Count != SessionCritterIndexedWrites.StatCount) return stats;
        var values = stats.ToArray();
        foreach (var index in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 17, 21, 22, 23, 27 }) values[index] = SheetStat(advanced.Sheet, index)!.Value;
        return Array.AsReadOnly(values);
    }

    // The NPC wearer's aptitude as the power ratio reads it (0x461540): the effective aptitude within the equipment rules' range.
    private int? NpcScriptAptitude(NpcWearer npc, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions) =>
        NpcScriptStat(npc, ScriptStatAptitude, entries, definitions) is { } aptitude ? Math.Clamp(aptitude, EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude) : null;

    /// <summary>
    /// ARC-MAGIC-1644 (ledger RM3c, IE7, WE6; exe read 0x465530, 0x441980): the item event scripts of the rewield 0x465530 for an NPC, planned and not applied. The rewield walks the wear slots 1000 to 1008 and for each worn item
    /// runs wield off (point 25) and then wield on (24), the item as the attachee and the NPC as the triggerer, with the condition "items are being rewielded" true (0x5E87E8); an item without a script on a point does nothing.
    /// The runs read the NPC's stats and aptitude as <paramref name="stored"/> gives them (the setter's array with the store of the move laid over) under the effect changes the earlier runs made, and change its effect list
    /// (cause item). Ready (<see cref="GameSessionFailure.None"/>, <c>Runs</c> null when no worn item has a wield script, so nothing runs) when the session lists the NPC (the holder of its map's inventory view, a dressed NPC's wear
    /// record laid over the map data); with a wield script and no <paramref name="host"/>, an NPC the session does not list, or a run the session cannot apply (a script outside the admitted set, an effect on another object, a rule the
    /// host does not know, a read that an earlier effect change of the same run would have moved, a list the life rules refuse), the failure that names it and nothing is applied. The light recalculation 0x467E80 is the host's
    /// (RM3d). ARC-MAGIC-1745: the NPC is the runs' triggerer, so a printed line is read for an NPC triggerer, and the runs' lines are in <c>Runs.Messages</c> for the host (the TraitIdx write logs them); their eye candy is not shown yet.
    /// </summary>
    [OriginalFunction(0x465530, OriginalFunctionScope.Partial)]
    internal (GameSessionFailure Failure, ItemScriptRuns? Runs) PlanNpcRewield(SessionMapId map, SessionLifeTarget target, string npc, IReadOnlyList<int> stored, ISessionItemScriptHost? host)
    {
        var (listedFailure, worn, scripted) = NpcRewieldWorn(map, npc, host);
        if (listedFailure != GameSessionFailure.None || scripted.Length == 0 || host is null) return (listedFailure, null);
        if (_revision > long.MaxValue - 2) return (GameSessionFailure.RevisionExhausted, null);
        var revision = _revision;
        var items = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in worn) items[item.Entity] = ListedComplexity(item.Entity, item.Facts);
        var runs = new ItemScriptRuns(this, host, map.RuntimeMap, items, new NpcWearer(npc, target, stored)) { Rewielding = true, NpcTriggerer = true };
        foreach (var item in scripted)
        {
            if (item.Facts.HasScript(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, item.Entity, npc, null);
            if (item.Facts.HasScript(SessionScriptPoint.WieldOn)) runs.Run(SessionScriptPoint.WieldOn, item.Entity, npc, null);
            if (runs.Failure != GameSessionFailure.None) return (runs.Failure, null);
        }
        ThrowIfDisposed();
        if (_revision != revision) return (GameSessionFailure.StaleVersion, null);
        runs.Prepare();
        return runs.Failure != GameSessionFailure.None ? (runs.Failure, null) : (GameSessionFailure.None, runs);
    }

    // The NPC's worn items of the rewield walk (slots 1000 to 1008 in order, with the wield scripts the session reads for them) and those with a wield script. ItemScriptUnsupported when the session does not list the NPC or a scripted item's row
    // cannot be read (no host); the scripted list is empty when no worn item has a wield script.
    private (GameSessionFailure Failure, SessionInventoryItem[] Worn, SessionInventoryItem[] Scripted) NpcRewieldWorn(SessionMapId map, string npc, ISessionItemScriptHost? host)
    {
        if (QueryMapInventory(map)?.Holders.FirstOrDefault(holder => holder.Entity == npc && holder.Kind == SessionHolderKind.Npc) is not { } listed) return (GameSessionFailure.ItemScriptUnsupported, [], []);
        var worn = listed.Items.Where(item => item.Facts.Worn && item.Facts.InventoryLocation is >= (int)EquipmentSlot.Helmet and <= (int)EquipmentSlot.Boots)
            .OrderBy(item => item.Facts.InventoryLocation).Select(item => item with { Facts = WithWieldScripts(item.Entity, item.Facts, host) }).ToArray();
        var scripted = worn.Where(item => item.Facts.HasScript(SessionScriptPoint.WieldOn) || item.Facts.HasScript(SessionScriptPoint.WieldOff)).ToArray();
        if (scripted.Length == 0) return (GameSessionFailure.None, worn, scripted);
        if (host is null || scripted.Any(item => RowUnread(item.Entity, map, host))) return (GameSessionFailure.ItemScriptUnsupported, worn, []);
        return (GameSessionFailure.None, worn, scripted);
    }

    /// <summary>
    /// ARC-SCRIPT-4411 (ledger IAT36; exe 0x465530, as <see cref="RewieldHeroAtLine"/>): whether the rewield of an NPC's worn items can run at its lines before anything is written: None when the session lists the NPC and every scripted item's row can be read (or no
    /// worn item has a wield script), else ItemScriptUnsupported, which makes the point write not ready as the planned rewield did.
    /// </summary>
    internal GameSessionFailure CheckNpcRewieldAtLine(SessionMapId map, string npc, ISessionItemScriptHost host) => NpcRewieldWorn(map, npc, host).Failure;

    /// <summary>
    /// ARC-SCRIPT-4411 (ledger IAT36; exe 0x465530, 0x441980): the rewield of an NPC's worn items in the original's order over a host that applies at a line (<see cref="ISessionItemScriptHost.AppliesAtLine"/>): the caller has stored what caused it (the
    /// setter's store of a magick or tech point, an auto-level's sheet) and the walk of the wear slots 1000 to 1008 runs each worn item's wield off (25) and wield on (24) at their lines, the item as the attachee and the NPC as the triggerer, with the condition
    /// "items are being rewielded" true; every effect group applies as its line runs and the runs read the NPC's effect list as it is then (<c>ItemScriptRuns.Live</c>). <paramref name="stored"/> is the NPC's stored stats with that store laid over. What applied
    /// stays whatever a run comes to (IAD4). Runs is null when no worn item has a wield script (or the NPC is not listed: ItemScriptUnsupported); otherwise the runs (their lines and eye candy are the caller's to show) and the failure of a run the session could
    /// not finish. One revision when anything applied or was committed.
    /// </summary>
    [OriginalFunction(0x465530, OriginalFunctionScope.Partial)]
    internal (GameSessionFailure Failure, ItemScriptRuns? Runs) RewieldNpcAtLine(SessionMapId map, SessionLifeTarget target, string npc, IReadOnlyList<int> stored, ISessionItemScriptHost host)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(host);
        var (listedFailure, worn, scripted) = NpcRewieldWorn(map, npc, host);
        if (listedFailure != GameSessionFailure.None || scripted.Length == 0) return (listedFailure, null);
        if (_revision > long.MaxValue - EquipmentMoveRevisions) return (GameSessionFailure.RevisionExhausted, null);
        var items = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in worn) items[item.Entity] = ListedComplexity(item.Entity, item.Facts);
        var runs = new ItemScriptRuns(this, host, map.RuntimeMap, items, new NpcWearer(npc, target, stored)) { Rewielding = true, NpcTriggerer = true, AtLine = true };
        foreach (var item in scripted)
        {
            if (item.Facts.HasScript(SessionScriptPoint.WieldOff)) runs.Run(SessionScriptPoint.WieldOff, item.Entity, npc, null);
            if (item.Facts.HasScript(SessionScriptPoint.WieldOn)) runs.Run(SessionScriptPoint.WieldOn, item.Entity, npc, null);
        }
        var changed = runs.Changes || runs.AppliedAtLine;
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if (changed && _revision != long.MaxValue) Revise();
        return (failure, runs);
    }

    /// <summary>ARC-MAGIC-1644: applies the runs <see cref="PlanNpcRewield"/> prepared (ARC-MAGIC-1744: or <see cref="PlanHeroRewield"/>): their flags, script stores, kept slots, the wearer's effect changes and the deferred calls, one revision when they change anything.</summary>
    internal void CommitRewield(ItemScriptRuns? runs)
    {
        if (runs is null || !runs.Changes) return;
        runs.Commit();
        Revise();
    }
}
