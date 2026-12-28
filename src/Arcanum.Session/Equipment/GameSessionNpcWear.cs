using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>ARC-WORLD-103: one worn item of an NPC the session dressed: its slot and the item entity (a seed item of the NPC's list or a
/// made item the session added to it).</summary>
public readonly record struct SessionNpcWornItem(EquipmentSlot Slot, string Item);

/// <summary>ARC-WORLD-103: the worn items of an NPC the session dressed, in slot order (empty: it wears nothing).</summary>
public sealed record SessionNpcWear(string Npc, IReadOnlyList<SessionNpcWornItem> Worn);

/// <summary>ARC-RENDER-4167: the body armour (slot 1006) of an NPC that is no longer the one its map data wears: the item it wears there now, or null for none.</summary>
public sealed record SessionNpcBodyArmorChange(string? Item);

/// <summary>ARC-WORLD-103: the host's wear facts of one item of an NPC's list (its entity and facts as the session's list shows them): null
/// for an item that is worn nowhere. The answer must not call back into the owner.</summary>
public delegate SessionWearableItem? SessionNpcWearableLookup(SessionInventoryItem item);

/// <summary>
/// ARC-RENDER-5131, ARC-RENDER-5417: the host's answer to the wear check's art lookup in a best-items wield (as <see cref="SessionWearArtCheck"/>), given what the critter wears at that moment of the wield
/// (<paramref name="worn"/>): the original builds the attack art from the weapon and the shield it holds then (0x4650D0, ledger WA7, WA8). The answer must not call back into the owner.
/// </summary>
public delegate bool SessionWieldArtCheck(EquipmentSlot slot, SessionWearableItem item, IReadOnlyDictionary<EquipmentSlot, SessionWearableItem> worn);

/// <summary>
/// ARC-WORLD-103: what the host gives for an NPC's best-items wield after a regeneration (0x4654F0, ledger RK15): the NPC as a wearer
/// (race, gender, crippled arms in its current life state) and as the choice scores it (<see cref="EquipmentChooser"/>: its damage bonus,
/// aptitude, weapon skill levels, extraordinary intelligence; the session sets <see cref="EquipmentChooser.IsPc"/> false and the carried
/// ammunition from the NPC's stacks), the wear facts of the items of its list and the art lookup of the weapon, shield and body-armour slots.
/// </summary>
public sealed record SessionNpcWielder(EquipmentWearer Wearer, EquipmentChooser Chooser, SessionNpcWearableLookup Items, SessionWieldArtCheck ArtCheck);

/// <summary>
/// ARC-WORLD-103: what an NPC's best-items wield after a regeneration did: <see cref="GameSessionFailure.None"/> with the steps in slot
/// order (as <see cref="GameSessionOwner.EquipBest"/> reports them), or the reason nothing was wielded and the NPC's worn items stayed as
/// the regeneration left them: <see cref="GameSessionFailure.EquipmentUnavailable"/> (the host gives no wielder: Not ready),
/// <see cref="GameSessionFailure.InvalidEquipment"/> (a chooser outside the bounds the weapon score reads: skill levels 0..20, the
/// aptitude's range, a damage bonus within ±1,000,000),
/// <see cref="GameSessionFailure.InvalidItem"/> (an item's facts are invalid), <see cref="GameSessionFailure.InventoryMismatch"/> (an
/// item's facts disagree with the session's list: another kind, or no wear facts for a worn item), <see cref="GameSessionFailure.StaleVersion"/>
/// (a host callback changed the session).
/// </summary>
public sealed record SessionNpcWield(GameSessionFailure Failure, IReadOnlyList<SessionEquipBestStep> Steps)
{
    /// <summary>ARC-MAGIC-1684: the printed lines of the item event scripts the wield ran, in order (the viewer posts them for the restock event and a created critter's stocking, ARC-MAGIC-1745).</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];

    /// <summary>ARC-MAGIC-1830: the eye candy requests of those scripts (action 120 and its kin), in order, for the viewer to play on the NPC as it plays any script's eye candy.</summary>
    public IReadOnlyList<ScrEyeCandy> EyeCandies { get; init; } = [];
}

/// <summary>
/// ARC-MAGIC-1684: what the item event scripts of an NPC's best-items wield need of the host (<see cref="ISessionRestockWorld.NpcWieldScripts"/>): the shown map's item script host, the NPC's life target (its effect list, which the
/// scripts change, and the life rules those changes meet) and its stored stats as the host holds them (the 28 values of the setter's array with what a spell wrote laid over; the session lays an advancement record's sheet over them).
/// The answers must not call back into the owner.
/// </summary>
public sealed record SessionNpcWieldScripts(ISessionItemScriptHost Host, SessionLifeTarget Target, IReadOnlyList<int> Stored);

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-WORLD-103: the worn items of an NPC the session dressed (a regeneration's best-items wield) that are still in its list, in slot
    /// order; null when the session never dressed it, so the inventory locations of its map data stand. The session's lists of the NPC
    /// (<see cref="QueryMapInventory"/>) already show these locations. Throws for an invalid entity id.
    /// </summary>
    public SessionNpcWear? QueryNpcWorn(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        if (_inventory.WornBy(npc) is not { } worn) return null;
        return new(npc, Array.AsReadOnly(worn.Where(pair => _inventory.NpcOf(pair.Value) == npc || SeedListing(npc, pair.Value) is not null)
            .Select(pair => new SessionNpcWornItem(pair.Key, pair.Value)).ToArray()));
    }

    // The base stats whose write rewields a critter (0x4B0980 cases 22 and 23).
    private const int ScriptStatMagickPoints = 22, ScriptStatTechPoints = 23;

    /// <summary>
    /// ARC-RENDER-5731 (0x467E80 and its callers 0x465530, 0x4677B0, 0x467CB0; ledger RM3d): what a light recalculation of the NPC ran for, as one value that changes with it: the items it wears that are still its own and
    /// whole, by slot, and its magick and tech points (stats 22 and 23, a spell's or script's write and its own sheet's). Null for an NPC whose worn items the session never recalculated: it was never dressed and none of its two
    /// points was written, so its saved light stands. The session's revision moves with every AI tick; this value does not, so a reader keeps its answer while it is equal. Does not build the NPC's item list. Throws for an invalid entity id.
    /// </summary>
    public int? QueryNpcWearStamp(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        var record = _inventory.WornBy(npc);
        var stamp = new HashCode();
        var written = false;
        if (_maps.MayHaveIndexedWrites(npc))
            for (var stat = ScriptStatMagickPoints; stat <= ScriptStatTechPoints; stat++)
                foreach (var (_, value) in QueryEntityChanges(npc, SessionCritterIndexedWrites.StatProperty(stat))) { written = true; stamp.Add(stat); stamp.Add(value); }
        if (record is null && !written) return null;
        if (_advancement.Npcs.TryGetValue(npc, out var level)) { stamp.Add(SheetStat(level.Sheet, ScriptStatMagickPoints)); stamp.Add(SheetStat(level.Sheet, ScriptStatTechPoints)); }
        void Add(int slot, string item)
        {
            if (_durability.Destroyed.Contains(item) || _durability.Records.TryGetValue(item, out var condition) && condition.Broken) return;
            stamp.Add(slot); stamp.Add(item, StringComparer.Ordinal);
        }
        if (record is not null)
        {
            // By slot, not over the record: asked every frame, and an enumerator would be an allocation each time.
            for (var slot = EquipmentSlot.Helmet; slot <= EquipmentSlot.Boots; slot++) if (record.TryGetValue(slot, out var item) && (_inventory.NpcOf(item) == npc || SeedListing(npc, item) is not null)) Add((int)slot, item);
        }
        else if (NpcHolderSeed(npc, out var map, out var seed, out var row))
            foreach (var item in row.Items)
                if (seed.Items[item].Facts is { Worn: true } facts && !_inventory.Taken.Contains(item) && DroppedCell(map, seed, item) is null) Add(facts.InventoryLocation, item);
        return stamp.ToHashCode();
    }

    /// <summary>
    /// ARC-SCRIPT-2351 (ledger AR8): whether the body armour (slot 1006) the NPC's map data wears has been taken off since, for an NPC the session never dressed (no <see cref="QueryNpcWorn"/> record): a seed item of the NPC at
    /// slot 1006 is no longer in its current list (a script take by name or a steal, ARC-SCRIPT-1987; the loot of its body; a second break that deletes it; a barter take writes a worn record and so answers through the dressed branch) or no longer worn there, or the session's durability record of it says broken (the first break takes a worn item off, ItemDamageOutcome.TakeOffAndRunBust). The original's removal and its wield-off hook (ledger AR2) then set the armour part of the NPC's
    /// art to 0 (AR2), which the stored art does not show. False for a dressed NPC (its record answers), an NPC whose map data wore no body armour, or one no attached seed lists. Throws for an invalid entity id.
    /// </summary>
    public bool QueryNpcBodyArmorTakenOff(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        if (_inventory.WornBy(npc) is not null || !NpcHolderSeed(npc, out var map, out var seed, out var row)) return false;
        var data = row.Items.Where(entity => seed.Items[entity].Facts.InventoryLocation == (int)EquipmentSlot.Armor).ToList();
        if (data.Count == 0) return false;
        var now = _inventory.Current(seed, row, entry => DroppedCell(map, seed, entry)).Where(entry => entry.Facts.InventoryLocation == (int)EquipmentSlot.Armor).Select(entry => entry.Entity).ToHashSet(StringComparer.Ordinal);
        return data.Any(entity => !now.Contains(entity) || _durability.Records.TryGetValue(entity, out var condition) && condition.Broken);
    }

    /// <summary>
    /// ARC-RENDER-4167 (ledger BA1): whether the item in the body-armour slot (1006) of an NPC differs from its map data's, so its body art is no longer the stored one: the original's insert and removal of that slot rewrite the art,
    /// of a dead holder too, and nothing else does. For a dressed NPC (<see cref="QueryNpcWorn"/>) its record answers; else the map data's body armour is gone once it left the list or was broken (<see cref="QueryNpcBodyArmorTakenOff"/>).
    /// Null when the same item is worn there as in the map data (or none in both), and for an NPC no attached seed lists. Read per frame by the drawing, so it builds no list. Throws for an invalid entity id.
    /// </summary>
    public SessionNpcBodyArmorChange? QueryNpcBodyArmorChange(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        if (!NpcHolderSeed(npc, out var map, out var seed, out var row)) return null;
        string? data = null;
        foreach (var entity in row.Items)
            if (seed.Items[entity].Facts.InventoryLocation == (int)EquipmentSlot.Armor) { data = entity; break; }
        string? now;
        if (_inventory.WornBy(npc) is { } worn)
            now = worn.TryGetValue(EquipmentSlot.Armor, out var item) && (_inventory.NpcOf(item) == npc || SeedListing(npc, item) is not null) ? item : null;
        else now = data is not null && !_inventory.Taken.Contains(data) && DroppedCell(map, seed, data) is null ? data : null;
        if (now is not null && _durability.Records.TryGetValue(now, out var condition) && condition.Broken) now = null;
        // ARC-RENDER-4176: a slot a record changed once stays what the hooks wrote, so the art is derived even where it now holds the map data's item again (or none in both).
        return string.Equals(data, now, StringComparison.Ordinal) && !_inventory.NpcBodyArt.Contains(npc) ? null : new(now);
    }

    /// <summary>
    /// ARC-RENDER-4176 (ledger BA1, BA10): writes the NPC's worn record and notes the NPC when the record puts another item (or none) in its body-armour slot than the slot held before
    /// (the record's, else the map data's): the wield hooks then rewrote its body art, which no later restore of the data's slot undoes. A record that keeps the slot as it was runs no hook for it.
    /// ARC-RENDER-6242 (RM3d): <paramref name="light"/>, an item of the record has light flags, notes the NPC too: its light is the recalculation's from then on (<see cref="QueryNpcWoreLight"/>).
    /// </summary>
    private void SetNpcWorn(string npc, SortedDictionary<EquipmentSlot, string> record, bool light)
    {
        string? before = null;
        if (_inventory.WornBy(npc) is { } old) old.TryGetValue(EquipmentSlot.Armor, out before);
        else if (NpcHolderSeed(npc, out _, out var seed, out var row))
            foreach (var entity in row.Items)
                if (seed.Items[entity].Facts.InventoryLocation == (int)EquipmentSlot.Armor) { before = entity; break; }
        record.TryGetValue(EquipmentSlot.Armor, out var after);
        _inventory.Dress(npc, record, newBodyArt: !string.Equals(before, after, StringComparison.Ordinal) && _inventory.NpcBodyArt.Count < SessionInventoryState.MaxNpcWorn, light: light);
    }

    /// <summary>
    /// Whether the session ever dressed the NPC in an item with light flags. The original's recalculation then wrote its light fields, and once no light item is worn it leaves
    /// no light: the light of the NPC's map data does not come back (ARC-RENDER-6242, 0x467CB0, 0x467E80; ledger RM3d). Throws for an invalid entity id.
    /// </summary>
    public bool QueryNpcWoreLight(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        return _inventory.NpcWornLight.Contains(npc);
    }

    // ARC-WORLD-103: whether an item of the NPC's list is worn, as the session's lists show it (a dressed NPC's record, else the map data).
    private bool NpcWears(string npc, string item, SessionItemFacts facts) => _inventory.Worn(npc, item, facts).Worn;

    /// <summary>
    /// ARC-WORLD-103: the NPC's best-items wield at the end of its regeneration (0x463E20 calls 0x4654F0 for an NPC, type 16, after the
    /// lines, without a target, ledger RK15): for each slot from the helmet (1000) to the boots (1008) the rules of
    /// <see cref="EquipBest"/> (WB1–WB8) over the NPC's list in its order, starting from what it wears after the clear (its persistent
    /// items keep their slots). Its insert check takes an item a step takes off. ARC-MAGIC-1684: the moves run the items' item event scripts
    /// when the host gives their context (<see cref="ISessionRestockWorld.NpcWieldScripts"/>), in the regeneration's one revision; without it, or for a script the session cannot apply, a choice with a move script is not
    /// wielded (the original would), and a choice with item spells is wielded only with that context and the host's <see cref="StandingItemTriggers"/>. On success the NPC's worn items are recorded (the record then
    /// replaces its map data's inventory locations); on a refusal nothing is recorded. Part of the regeneration's one revision.
    /// </summary>
    private SessionNpcWield WieldNpcBest(ISessionRestockWorld world, SessionMapId map, InventoryDomain.Seed seed, string npc)
    {
        // ARC-SCRIPT-4485 (IAT46): with the host's script context each slot's moves are made and their scripts run at their lines (the regeneration's one revision then holds more).
        if (HasNpcWieldScripts(world, map, npc))
        {
            // The regeneration changed the list without a revision: the cast host, which reads a holder's items once per revision, must know the new ones as the NPC's.
            if (StandingItemTriggers is not null && _revision != long.MaxValue) Revise();
            var walked = WieldNpcBestAtLine(world, map, seed, npc, Enum.GetValues<EquipmentSlot>());
            return new(walked.Failure, walked.Steps) { Messages = walked.Messages, EyeCandies = walked.EyeCandies };
        }
        var planned = PlanNpcWield(world, map, seed, npc, Enum.GetValues<EquipmentSlot>());
        if (planned.Failure != GameSessionFailure.None) return new(planned.Failure, []);
        SetNpcWorn(npc, planned.Record!, planned.Light);
        foreach (var worn in planned.Record!.Values) _inventory.ForgetSlot(worn);
        return new(GameSessionFailure.None, planned.Steps);
    }

    /// <summary>
    /// ARC-AI-1139: the AI gate's re-wield of a live NPC (0x4A8570): CHECK_WIELD calls the best-items wield of every slot (0x4654F0,
    /// <paramref name="allSlots"/>), CHECK_WEAPON alone the best item of the weapon slot (0x465170 with 1004), over the NPC's list as the session
    /// shows it now and the NPC's ammunition stacks, so a bow whose ammunition the NPC no longer carries is not chosen and goes to its pack (fists
    /// when no weapon qualifies). The same rules, policy and refusals as <see cref="WieldNpcBest"/> (the world is the host's restock world; none, or no wielder for the NPC: <see cref="GameSessionFailure.EquipmentUnavailable"/>). One revision and the NPC's worn
    /// record when a worn item changed, or one revision (the record untouched) when only the scripts of a step changed the session (ARC-MAGIC-1684), else <see cref="GameSessionDisposition.NoChange"/> with the NPC's record untouched.
    /// </summary>
    public EquipBestResult RewieldNpc(GameSessionVersion expected, string npc, bool allSlots, ISessionRestockWorld? world)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) return RejectBest(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectBest(GameSessionFailure.StaleVersion);
        if (world is null) return RejectBest(GameSessionFailure.EquipmentUnavailable);
        if (!NpcHolderSeed(npc, out var map, out var seed, out _)) return RejectBest(UnseededHolder());
        // ARC-SCRIPT-4485 (IAT46): with the host's script context the moves are made slot by slot and their scripts run at their lines; a failure that moved nothing is a refusal, one after lines applied keeps them (IAD4).
        if (HasNpcWieldScripts(world, map, npc))
        {
            var walked = WieldNpcBestAtLine(world, map, seed, npc, allSlots ? Enum.GetValues<EquipmentSlot>() : [EquipmentSlot.Weapon]);
            if (walked.Stop != GameSessionFailure.None && !walked.Moved && walked.Runs.Count == 0) return RejectBest(walked.Stop);
            return new(walked.Moved ? GameSessionDisposition.Changed : GameSessionDisposition.NoChange, walked.Failure, walked.Steps, Version)
                { Messages = walked.Messages, EyeCandies = walked.EyeCandies, Scripts = walked.Runs };
        }
        var planned = PlanNpcWield(world, map, seed, npc, allSlots ? Enum.GetValues<EquipmentSlot>() : [EquipmentSlot.Weapon]);
        if (planned.Failure != GameSessionFailure.None) return RejectBest(planned.Failure);
        if (!planned.Changed) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, planned.Steps, Version);
        if (_revision == long.MaxValue) return RejectBest(GameSessionFailure.RevisionExhausted);
        // A first record for an NPC the session never dressed counts against the saved budget (a save holds at most MaxNpcWorn, as the restock's wield checks).
        if (!_inventory.CanDress(npc)) return RejectBest(GameSessionFailure.BudgetExceeded);
        SetNpcWorn(npc, planned.Record!, planned.Light);
        foreach (var worn in planned.Record!.Values) _inventory.ForgetSlot(worn);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, planned.Steps, Version);
    }

    // The spell flags of a body that wears nothing: the four "body of" forms (air, earth, fire, water) and polymorphed.
    private const int NoWearSpellFlags = SessionSpellCaster.BodyOfAirSpellFlag | 0x8 | 0x10 | 0x20 | SessionSpellCaster.PolymorphedSpellFlag;

    // EQ1 (0x464D20): the hero or a critter whose spell flags hold such a form is a wearer every slot refuses.
    private bool InNoWearForm(string entity) => (QueryObjectFlags(entity).Spell(0) & NoWearSpellFlags) != 0;

    /// <summary>ARC-MAGIC-5580 (EQ1, 0x464D20): <paramref name="wearer"/>, the host's facts of the NPC <paramref name="npc"/>, as the wear check reads it now: in a polymorph or a "body of" form, which only the session's spell flags hold, it wears nothing.</summary>
    public EquipmentWearer NpcWearerNow(string npc, EquipmentWearer wearer)
    {
        ArgumentNullException.ThrowIfNull(wearer);
        return InNoWearForm(npc) ? wearer with { Transformed = true } : wearer;
    }

    // One NPC wield over <slots>, planned and not applied, for a host that gives no script context (an item with a move script is not moved): the steps, the worn record it would write, whether a worn item differs from what the NPC wears now and whether one has light flags.
    private sealed record NpcWieldPlan(GameSessionFailure Failure, IReadOnlyList<SessionEquipBestStep> Steps, SortedDictionary<EquipmentSlot, string>? Record, bool Changed, bool Light);

    private NpcWieldPlan PlanNpcWield(ISessionRestockWorld world, SessionMapId map, InventoryDomain.Seed seed, string npc, IReadOnlyList<EquipmentSlot> slots)
    {
        try
        {
            var (plan, before) = ReadNpcPlan(world, map, seed, npc, null, []);
            foreach (var slot in slots) WieldBest(plan, slot);
            plan.Fresh();
            var record = new SortedDictionary<EquipmentSlot, string>();
            foreach (var (slot, worn) in plan.Worn) record[slot] = worn.Entity;
            var changed = record.Count != before.Count || record.Any(pair => !before.TryGetValue(pair.Key, out var entity) || entity != pair.Value);
            return new(GameSessionFailure.None, Array.AsReadOnly(plan.Steps.ToArray()), record, changed, plan.WearsLight);
        }
        catch (BestPlan.Refused refused) { return new(refused.Failure, [], null, false, false); }
    }

    /// <summary>
    /// The plan of an NPC's best-items wield as the session holds the NPC now: its list with the items' facts, what it wears and the chooser its choice scores with (the host's, its ammunition read from the session). Refused (throws
    /// <see cref="BestPlan.Refused"/>) when the host has no wielder for it or a fact does not fit; <paramref name="before"/> is the worn record the plan starts from. Part of <see cref="PlanNpcWield"/> and of the walk that applies at a line (ARC-SCRIPT-4485).
    /// </summary>
    private (BestPlan Plan, SortedDictionary<EquipmentSlot, string> Before) ReadNpcPlan(ISessionRestockWorld world, SessionMapId map, InventoryDomain.Seed seed, string npc, ISessionItemScriptHost? host, HashSet<string> blocked)
    {
        if (world.RestockWielder(map, npc) is not { Wearer: not null, Chooser: not null, Items: not null, ArtCheck: not null } wielder) throw new BestPlan.Refused(GameSessionFailure.EquipmentUnavailable);
        if (!ValidChooser(wielder.Chooser)) throw new BestPlan.Refused(GameSessionFailure.InvalidEquipment);
        var current = _inventory.Current(seed, seed.Holders[npc], item => DroppedCell(map, seed, item)).ToArray();
        var insert = world.RestockInsertCheck(map, npc);
        var listed = current.ToDictionary(item => item.Entity, StringComparer.Ordinal);
        var chooser = wielder.Chooser with
        {
            IsPc = false,
            Ammunition = Enumerable.Range(0, SessionAmmoRecord.AmmoTypes).Select(type => (type, stack: NpcStackOfType(npc, type)))
                .Where(pair => pair.stack is not null).ToDictionary(pair => pair.type, pair => pair.stack!.Value.Units),
        };
        // ARC-SCRIPT-4612 (EQ1, 0x464D20): a critter a spell polymorphed or gave a "body of" form wears nothing (GrandFix's End order restores the art with the flag still set).
        var wearer = NpcWearerNow(npc, wielder.Wearer);
        // An item a step takes off goes to the NPC's pack (the original's unwield to the grid).
        BestPlan plan = null!;
        plan = new BestPlan(this, [], wearer, chooser, (slot, item) => wielder.ArtCheck(slot, item, plan.WornFacts()),
            worn => insert(new(worn.Entity, listed[worn.Entity].Facts with { InventoryLocation = -1 })));
        var before = new SortedDictionary<EquipmentSlot, string>();
        foreach (var item in current)
        {
            var facts = wielder.Items(item);
            plan.Fresh();
            if (facts is null)
            {
                if (item.Facts.Worn) throw new BestPlan.Refused(GameSessionFailure.InventoryMismatch);
                continue;
            }
            if (!ValidWearable(facts) || facts.Weight is < 0 or > EquipmentChoice.MaxWeight) throw new BestPlan.Refused(GameSessionFailure.InvalidItem);
            facts = Conditioned(item.Entity, facts);
            // ARC-SCRIPT-4018 (IV96): the wield points the session reads for the item (as the take of the worn item does) join the host's facts, so a wield-on and its wield-off run as a pair; an item whose row
            // the host cannot read here is not moved. The row is read with the context's host also after the plan gave up running scripts.
            var wield = WithWieldScripts(item.Entity, item.Facts, host).ScriptPoints.Where(point => point is SessionScriptPoint.WieldOn or SessionScriptPoint.WieldOff).Except(facts.ScriptPoints).ToArray();
            if (wield.Length > 0) facts = facts with { ScriptPoints = [.. facts.ScriptPoints, .. wield] };
            if (facts.ScriptPoints.Any(point => point is SessionScriptPoint.WieldOn or SessionScriptPoint.WieldOff) && RowUnread(item.Entity, map, host)) blocked.Add(item.Entity);
            if (facts.Kind != item.Facts.Kind || !EquipmentDomain.Matches(facts.Kind.Type, facts.Item.Kind)) throw new BestPlan.Refused(GameSessionFailure.InventoryMismatch);
            plan.Facts[item.Entity] = facts;
            plan.Held.Add(item.Entity);
            if (!item.Facts.Worn) continue;
            // A worn item sits in its own wear slot (a ring in either ring slot), one per slot.
            var slot = (EquipmentSlot)item.Facts.InventoryLocation;
            if (EquipmentRules.WearSlot(facts.Item) is not { } own || own != slot && !(own is EquipmentSlot.Ring1 or EquipmentSlot.Ring2 && slot is EquipmentSlot.Ring1 or EquipmentSlot.Ring2) ||
                plan.Worn.ContainsKey(slot)) throw new BestPlan.Refused(GameSessionFailure.InventoryMismatch);
            plan.Worn[slot] = new(slot, item.Entity, facts.Item)
            {
                ScriptPoints = EquipmentDomain.MovePoints(facts.ScriptPoints),
                ItemSpells = facts.HasItemSpells,
            };
            before[slot] = item.Entity;
        }
        return (plan, before);
    }

    private static bool ValidSkillLevel(int level) => level is >= 0 and <= Arcanum.Simulation.Combat.AttackRules.MaxSkillLevel;

    // A level before the key stat's cap is a skill level no lower than the capped one.
    private static bool ValidUncapped(int uncapped, int capped) => ValidSkillLevel(uncapped) && uncapped >= capped;

    // The bounds the choice's weapon score reads: skill levels 0..20, the aptitude's range, a damage bonus the combat rules admit.
    private static bool ValidChooser(EquipmentChooser chooser) =>
        new[] { chooser.MeleeLevel, chooser.BowLevel, chooser.ThrowingLevel, chooser.FirearmsLevel }.All(ValidSkillLevel) &&
        (chooser.Uncapped is not { } free || ValidUncapped(free.Melee, chooser.MeleeLevel) && ValidUncapped(free.Bow, chooser.BowLevel)
            && ValidUncapped(free.Throwing, chooser.ThrowingLevel) && ValidUncapped(free.Firearms, chooser.FirearmsLevel)) &&
        chooser.MagickTechAptitude is >= EquipmentLimits.MinAptitude and <= EquipmentLimits.MaxAptitude &&
        Math.Abs((long)chooser.DamageBonus) <= Arcanum.Simulation.Combat.CombatSkillRules.MaxValue && Enum.IsDefined(chooser.Difficulty);
}
