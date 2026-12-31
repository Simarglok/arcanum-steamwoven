using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Randomness;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>Why an NPC's stored fields give no combat values (<see cref="SessionCritterCombat.From"/>).</summary>
public enum SessionCritterCombatFailure
{
    None,
    /// <summary>Not an NPC (type 16 with its NPC block).</summary>
    NotAnNpc,
    InvalidEntity,
    /// <summary>The race stat is not 0..10 or the gender stat not 0 or 1.</summary>
    InvalidRaceOrGender,
    /// <summary>The character owner refused a stat (outside every bound it admits even after the race clamp).</summary>
    StatRefused,
    /// <summary>The pools, level or stored life state are outside the life rules' bounds.</summary>
    InvalidLife,
    /// <summary>The experience worth or pool is outside 0..100,000,000.</summary>
    InvalidExperience,
    /// <summary>A worn item (inventory location 1000..1008) is not a wearable the wear rules admit, or two share a slot.</summary>
    InvalidWornItem,
    /// <summary>A stored skill, resistance or armour class is beyond the bound the combat rules read (±1,000,000).</summary>
    InvalidCombatValues,
}

/// <param name="Combat">The NPC's combat values, or null with the failure.</param>
public sealed record SessionCritterCombatBuild(SessionCritterCombatFailure Failure, SessionCritterCombat? Combat);

/// <summary>
/// One NPC's combat values from its stored fields (ARC-COMBAT-005; ARC-DATA-021 <see cref="CombatFields"/>, the instance's own
/// fields over its prototype's), the bridge the hero's attack (<see cref="GameSessionOwner.AttackCritter"/>) and later AI reads:
/// its life facts and loaded life state (<see cref="SessionLifeTarget.Critter"/>), its experience worth and pool, and what
/// <see cref="Arcanum.Simulation.Combat.Combatant"/> it defends as under a life state. Effective stats are the character owner's
/// for the NPC's race and gender over its stored base stats, each clamped to the race's range first (monsters store values
/// beyond it); its effect list is laid over the build by <see cref="GameSessionOwner.WithNpcEffects"/>. Skills follow <see cref="CombatSkillRules"/>
/// (melee 20 for a monstrous critter); the worn armour gives armour class, resistances and light through the wear rules; its stored
/// material is what a melee hit on it wears the attacker's weapon or hands by (ARC-COMBAT-007; a value outside the fourteen
/// materials defends as flesh, which wears nothing, as in the original).
/// Immutable.
/// </summary>
public sealed class SessionCritterCombat
{
    // Stored stat indices: 0..7 primary, 17 level, 19 alignment, 22 magick points, 23 tech points, 24 poison level, 26 gender,
    // 27 race.
    private const int LevelStat = 17, AlignmentStat = 19, MagickPointsStat = 22, TechPointsStat = 23, PoisonStat = 24, GenderStat = 26, RaceStat = 27;
    // Critter flags (OBJ_F_CRITTER_FLAGS) and flags 2, object flags, spell flags: the source's bits.
    private const uint Undead = 0x4, Animal = 0x8, Stunned = 0x20, Paralyzed = 0x40, Blinded = 0x80, ArmOne = 0x100, ArmsBoth = 0x200,
        LegsBoth = 0x400, Sleeping = 0x1000, Monster = 0x8000, LightSmall = 0x80000, LightMedium = 0x100000, LightLarge = 0x200000,
        LightExtraLarge = 0x400000, Unrevivifiable = 0x800000, Unresurrectable = 0x1000000, FatigueImmune = 0x4000000,
        Mechanical = 0x20000000, FatigueLimiting = 0x80000000;
    private const uint FatigueDraining2 = 0x8, NighInvulnerable2 = 0x200, DarkSight2 = 0x800;
    private const uint InvulnerableObject = 0x400000;
    private const uint StonedSpell = 0x10000, MagneticInversionSpell = 0x400000;

    private readonly CharacterStatsOwner _stats;
    private readonly IReadOnlyDictionary<EquipmentSlot, EquipmentItem> _worn;
    private readonly IReadOnlyList<int> _basicSkills;
    private readonly IReadOnlyList<int> _techSkills;
    private readonly AdvancementSheet? _sheet;
    private readonly int _baseArmorClass;
    private readonly DamageResistances _storedResistances;
    private readonly LightEmission _ownLight;
    private readonly CombatantFlags _flags;
    private readonly ObjectMaterial _material;
    private readonly int _criticalBody;
    private readonly int _constitutionMaximum;
    private readonly CharacterRace _race;
    private readonly CharacterGender _gender;
    private readonly DamageRanges _natural;
    private readonly LaidEffects _laid;

    private SessionCritterCombat(string entity, CharacterStatsOwner stats, IReadOnlyDictionary<EquipmentSlot, EquipmentItem> worn,
        IReadOnlyList<int> basicSkills, IReadOnlyList<int> techSkills, int baseArmorClass, DamageResistances storedResistances, LightEmission ownLight,
        CombatantFlags flags, ObjectMaterial material, int criticalBody, CharacterRace race, CharacterGender gender, LifeFacts facts, LifeState loaded,
        SessionNpcExperience experience, bool monstrous, int level, DamageRanges natural, SessionKillFacts killFacts, AdvancementSheet? sheet = null,
        IReadOnlyList<SessionEffect>? storedEffects = null, LaidEffects? laid = null)
    {
        StoredEffects = storedEffects ?? [];
        _laid = laid ?? LaidEffects.None;
        _natural = natural; KillFacts = killFacts;
        Entity = entity; _stats = stats; _worn = worn; _basicSkills = basicSkills; _techSkills = techSkills; _sheet = sheet; _baseArmorClass = baseArmorClass;
        _storedResistances = storedResistances; _ownLight = ownLight; _flags = flags; _material = material; _criticalBody = criticalBody;
        _race = race; _gender = gender; _constitutionMaximum = CharacterStatRules.Range(race, CharacterStat.Constitution).Maximum; Facts = facts; Loaded = loaded; Experience = experience; Monstrous = monstrous; Level = level;
        Target = SessionLifeTarget.Critter(entity, facts, loaded, StoredEffects);
    }

    /// <summary>ARC-DEV-348: the effect list the map or prototype data stores (number and cause of each entry); the session's NPC effect calls start from it (<see cref="SessionLifeTarget.LoadedEffects"/>).</summary>
    public IReadOnlyList<SessionEffect> StoredEffects { get; }

    public string Entity { get; }
    public LifeFacts Facts { get; }
    /// <summary>The life state the map data stores (hit-point and fatigue damage, poison, injuries); the session's record wins
    /// once it has one.</summary>
    public LifeState Loaded { get; }
    public SessionLifeTarget Target { get; }
    /// <summary>The experience worth and pool the map data stores.</summary>
    public SessionNpcExperience Experience { get; }
    /// <summary>Mechanical, monster, animal or undead (the source's 0x45F730).</summary>
    public bool Monstrous { get; }
    public int Level { get; }

    /// <summary>ARC-UI-097: what the PC's kill and injury log reads of this NPC (description numbers, stored alignment; the aptitude is read through the stat getter at the kill, ARC-WORLD-5056).</summary>
    public SessionKillFacts KillFacts { get; }

    /// <summary>
    /// The same NPC under the sheet the session levelled it to (a follower's saved advancement record): its skills (ARC-SKILLS-002, read under the sheet's own stats and the effect list laid over the build, as
    /// <see cref="GameSessionOwner.QueryNpcSkills"/> reads it), its level and, since ARC-COMBAT-5590, its primary stats, magick and tech points and the life facts made of them (<see cref="LevelledFacts"/>), with the
    /// worn armour's resistances under its aptitude. Its other values stay the map data's, the monstrous test too (ARC-WORLD-5507: the saved sheet's flag is not read). The stats are the bare ones: the effect list is
    /// laid afterwards (<see cref="WithEffects"/>), also over a build that carried it before.
    /// </summary>
    internal SessionCritterCombat WithSheet(AdvancementSheet sheet)
    {
        if (ReferenceEquals(sheet, _sheet)) return this;
        if (_sheetVariant is { } kept && ReferenceEquals(kept._sheet, sheet)) return kept;
        var stats = SheetStats(_race, _gender, sheet) ?? _stats;
        var values = SectorValues(stats, SectorAptitude);
        var facts = LevelledFacts(Facts, sheet) with { NormalResistance = values.Normal, NormalResistanceBase = values.NormalBase };
        return _sheetVariant = new(Entity, stats, _worn, sheet.BasicSkills, sheet.TechSkills, _baseArmorClass,
            _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, facts, Loaded, Experience, Monstrous, sheet.Level,
            _natural, KillFacts, sheet, StoredEffects, _laid) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = SectorAptitude, MonstrousBits = MonstrousBits };
    }

    // A stat owner over a sheet's stored stats, each clamped to the race's range as the build clamps the map data's; null when the owner refuses one.
    private static CharacterStatsOwner? SheetStats(CharacterRace race, CharacterGender gender, AdvancementSheet sheet)
    {
        if (CharacterStatsOwner.Create(new(race, gender, InnateEffectTable.Empty, CharacterStatLimits.Default)).Owner is not { } owner) return null;
        foreach (var (stat, index) in StoredStats())
        {
            var range = owner.RangeOf(stat);
            var value = stat switch { CharacterStat.MagickPoints => sheet.MagickPoints, CharacterStat.TechPoints => sheet.TechPoints, _ => sheet.Stats[index] };
            if (owner.SetBase(stat, Math.Clamp(value, range.Minimum, range.Maximum)).Disposition == CharacterStatsDisposition.Rejected) return null;
        }
        return owner;
    }

    /// <summary>
    /// ARC-COMBAT-5590: an NPC's life facts under the sheet the session levelled it to: the sheet's hit and fatigue points with their adjustments, its level and the stats the life formulas read,
    /// without the effect list. Every value is the sheet's own, none is added to what <paramref name="facts"/> hold, so facts that went through it already stay the same and the points and level count once. The normal
    /// resistance is kept (a build works it out, <see cref="WithSheet"/>). Facts the life rules refuse with the sheet over them stay as they are: the life API never throws for a record.
    /// </summary>
    internal static LifeFacts LevelledFacts(LifeFacts facts, AdvancementSheet sheet)
    {
        // The gender moves none of these stats (an owner without innate effects).
        if (SheetStats(facts.Race, CharacterGender.Female, sheet) is not { } stats) return facts;
        var levelled = WithLifeStats(facts, stats) with
        {
            HitPointPoints = sheet.HitPointPoints,
            HitPointAdjustment = sheet.HitPointAdjustment,
            FatiguePoints = sheet.FatiguePoints,
            FatigueAdjustment = sheet.FatigueAdjustment,
            Level = sheet.Level,
        };
        return LifeRules.IsValid(levelled) ? levelled : facts;
    }

    // The stats the life formulas read, from a stat owner: the map data's (FromWorn) or a levelled sheet's.
    private static LifeFacts WithLifeStats(LifeFacts facts, CharacterStatsOwner stats)
    {
        var plain = stats.Query(new(0)).Snapshot!;
        return facts with
        {
            Strength = plain.GetEffective(CharacterStat.Strength),
            PoisonedStrength = [.. new[] { 100, 200, 300 }.Select(p => stats.Query(new(0, p)).Snapshot!.GetEffective(CharacterStat.Strength))],
            Constitution = plain.GetEffective(CharacterStat.Constitution),
            Willpower = plain.GetEffective(CharacterStat.Willpower),
            HealRate = plain.GetEffective(CharacterStat.HealRate),
            PoisonRecovery = plain.GetEffective(CharacterStat.PoisonRecovery),
        };
    }

    // ARC-AI-5508: the build under the sheet it was last asked for (a sheet is immutable: a level step stores a new one).
    private SessionCritterCombat? _sheetVariant;

    /// <summary>
    /// ARC-DEV-358 (MA-1): the body spell its unarmed attacks add damage for, read from the spell flags it holds (<see cref="GameSessionOwner.UnarmedBodyOf"/>): Body of Earth, Fire or Water,
    /// else Hardened Hands (0x4B67F1). The session sets it where it hands the NPC out under its effects (<see cref="GameSessionOwner.WithNpcEffects"/>).
    /// </summary>
    internal UnarmedBodySpell UnarmedBody { get; init; }

    /// <summary>ARC-DEV-358: the spell flags (<c>obj_f_spell_flags</c>) the map data or prototype stores for this NPC; the body spell reads them with the session's written change.</summary>
    internal int DataSpellFlags { get; init; }

    /// <summary>ARC-COMBAT-1720: whether the critter is under magnetic inversion (its spell flag 0x400000 at the combat build), for a weapon re-wield's target (<see cref="SessionWieldTarget"/>).</summary>
    public bool MagneticInversion => _flags.HasFlag(CombatantFlags.MagneticInversion);

    /// <summary>
    /// ARC-MAGIC-056 (MA-9, Tempus Fugit): the speed change the NPC reads (+10 holding the spell, -10 otherwise while some critter holds it, else 0:
    /// <see cref="GameSessionOwner.TempusFugitShiftOf"/>); the session sets it where it hands the NPC out under its effects (<see cref="GameSessionOwner.WithNpcEffects"/>).
    /// </summary>
    internal int SpeedShift { get; init; }

    /// <summary>
    /// ARC-WORLD-3975 (AQ3, AQ5): the aptitude adjustment of the sector the NPC stands in, which the stat getter adds to its aptitude (kept within the owner's bound ±100 by <see cref="StatContext"/>);
    /// the session sets it where it hands the NPC out under its effects (<see cref="GameSessionOwner.WithNpcEffects"/>, from <see cref="GameSessionOwner.NpcSectorAptitude"/>).
    /// </summary>
    internal int SectorAptitude { get; init; }

    /// <summary>ARC-MAGIC-1323: the stored critter flags the monstrous test reads (0x2000800C: undead, animal, monster, mechanical; 0x45F730), for the session to lay its written critter flags over (<see cref="WithWrittenMonstrousBits"/>).</summary>
    internal uint MonstrousBits { get; init; }

    /// <summary>
    /// ARC-MAGIC-1323 (VC24, VC26): the same NPC as the critter flags the session holds now (the written flags over the data's) make it: the undead trait (flag 0x4: never unconscious, poison and heal
    /// refusals, the undead hit effects) and the monstrous test (any of 0x2000800C) are read from <paramref name="layered"/>, the layered <see cref="MonstrousBits"/>, not from the flags the life row was built with.
    /// ARC-MAGIC-5047: when the test flips, the normal resistance (no effects laid yet) is rebuilt from its base under the new clamp, and the effect-list rule reads <see cref="LifeFacts.NormalResistanceUnclamped"/> afresh.
    /// </summary>
    internal SessionCritterCombat WithWrittenMonstrousBits(uint layered)
    {
        layered &= MonstrousMask;
        var undead = (layered & Undead) != 0;
        var monstrous = layered != 0;
        if (undead == Facts.Traits.HasFlag(LifeTraits.Undead) && monstrous == Monstrous) return this;
        var traits = undead ? Facts.Traits | LifeTraits.Undead : Facts.Traits & ~LifeTraits.Undead;
        return new(Entity, _stats, _worn, _basicSkills, _techSkills, _baseArmorClass,
            _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, Facts with { Traits = traits, NormalResistanceUnclamped = monstrous, MonstrousBits = layered, NormalResistance = Facts.NormalResistanceBase is { } baseResistance ? CombatantRules.NormalResistance(baseResistance, monstrous, []) : Facts.NormalResistance }, Loaded, Experience, monstrous, Level,
            _natural, KillFacts, _sheet, StoredEffects, _laid) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = SectorAptitude, MonstrousBits = layered };
    }

    // The one mask of the monstrous test 0x45F730 (undead, animal, monster, mechanical), shared with the advancement sheet.
    private const uint MonstrousMask = Arcanum.Simulation.Sound.SoundCueRules.MonstrousCritterFlags;

    /// <summary>
    /// ARC-WORLD-3975, ARC-WORLD-5002 (AQ3, AQ5): the same NPC with the aptitude adjustment of the sector it stands in. The build fixes the worn equipment's resistances
    /// with adjustment 0 (<see cref="From"/>); the original's stat getter reads the aptitude at every use, so a changed adjustment works both out again from the NPC's stored stats (its aptitude
    /// without the effect list, the equipment's resistance sum under it, the normal resistance clamped as the build clamps it). The result is kept on the build it came from, and the numbers per
    /// worn set, stats and adjustment, so a host that asks for the same sector again (every AI tick) does no stat query and no equipment evaluation, and no allocation for the same build object. Call it before
    /// <see cref="WithEffects"/> and <see cref="WithWrittenMonstrousBits"/>: the build's own monstrous test then gives the clamp in every sector.
    /// </summary>
    internal SessionCritterCombat WithSectorAptitude(int adjustment)
    {
        if (adjustment == SectorAptitude) return this;
        if (_sectorVariant is { } kept && kept.Adjustment == adjustment) return kept.Npc;
        var values = SectorValues(_stats, adjustment);
        var facts = Facts with { NormalResistance = values.Normal, NormalResistanceBase = values.NormalBase };
        var made = new SessionCritterCombat(Entity, _stats, _worn, _basicSkills, _techSkills, _baseArmorClass,
            _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, facts, Loaded, Experience, Monstrous, Level,
            _natural, KillFacts, _sheet, StoredEffects, _laid) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = adjustment, MonstrousBits = MonstrousBits };
        _sectorVariant = (adjustment, made);
        return made;
    }

    private (int Adjustment, SessionCritterCombat Npc)? _sectorVariant;

    // The numbers a sector adjustment changes, kept per worn set (shared by every copy of a build) for the stats and monstrous test they were worked out from.
    private sealed record SectorNumbers(CharacterStatsOwner Stats, int Adjustment, bool Monstrous, int Aptitude, int Normal, int NormalBase);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyDictionary<EquipmentSlot, EquipmentItem>, SectorNumbers> SectorNumbersByWorn = new();

    private SectorNumbers SectorValues(CharacterStatsOwner stats, int adjustment)
    {
        if (SectorNumbersByWorn.TryGetValue(_worn, out var kept) && ReferenceEquals(kept.Stats, stats) && kept.Adjustment == adjustment && kept.Monstrous == Monstrous) return kept;
        var snapshot = stats.Query(new(Math.Clamp(adjustment, -CharacterStatRules.MaxSectorAptitudeAdjustment, CharacterStatRules.MaxSectorAptitudeAdjustment))).Snapshot!;
        var aptitude = snapshot.GetEffective(CharacterStat.MagickTechAptitude);
        var equipment = EquipmentRules.Evaluate(_worn, Math.Clamp(aptitude, EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude), SkillTraining.None);
        var resistances = CombatantRules.Resistances(_storedResistances, equipment.Resistances, snapshot.GetEffective(CharacterStat.Constitution), Monstrous);
        var made = new SectorNumbers(stats, adjustment, Monstrous, aptitude, resistances.Normal, _storedResistances.Normal + equipment.Resistances.Normal);
        SectorNumbersByWorn.AddOrUpdate(_worn, made);
        return made;
    }

    internal SessionCritterCombat WithSpeedShift(int shift) => shift == SpeedShift ? this : new(Entity, _stats, _worn, _basicSkills, _techSkills, _baseArmorClass,
        _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, Facts, Loaded, Experience, Monstrous, Level,
        _natural, KillFacts, _sheet, StoredEffects, _laid) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = shift, SectorAptitude = SectorAptitude, MonstrousBits = MonstrousBits };

    // The stat context of a query under this life state: the sector's aptitude adjustment, poison, crippled legs and the Tempus Fugit speed change.
    private CharacterStatContext StatContext(LifeState state) => new(Math.Clamp(SectorAptitude, -CharacterStatRules.MaxSectorAptitudeAdjustment, CharacterStatRules.MaxSectorAptitudeAdjustment), Math.Clamp(state.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel),
        state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth), SpeedShift: SpeedShift);

    /// <summary>The same NPC with these traits: the held, undead and invulnerable ones as the session's written flags have them over the map data's.</summary>
    internal SessionCritterCombat WithTraits(LifeTraits traits) => traits == Facts.Traits ? this : new(Entity, _stats, _worn, _basicSkills, _techSkills, _baseArmorClass,
        _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, Facts with { Traits = traits },
        Loaded, Experience, Monstrous, Level, _natural, KillFacts, _sheet, StoredEffects, _laid) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = SectorAptitude, MonstrousBits = MonstrousBits };

    /// <summary>The same NPC asleep or awake (critter flag 0x1000) as the session's written flags have it over the map data's: a sleeper seated in a bed in play is asleep to the checks too.</summary>
    internal SessionCritterCombat WithWrittenSleep(SessionObjectFlags written)
    {
        var flags = (written.CritterSet & Sleeping) != 0 ? _flags | CombatantFlags.Sleeping : (written.CritterCleared & Sleeping) != 0 ? _flags & ~CombatantFlags.Sleeping : _flags;
        return flags == _flags ? this : new(Entity, _stats, _worn, _basicSkills, _techSkills, _baseArmorClass,
            _storedResistances, _ownLight, flags, _material, _criticalBody, _race, _gender, Facts, Loaded, Experience, Monstrous, Level,
            _natural, KillFacts, _sheet, StoredEffects, _laid) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = SectorAptitude, MonstrousBits = MonstrousBits };
    }

    internal SessionCritterCombat WithUnarmedBody(UnarmedBodySpell body) => body == UnarmedBody ? this : new(Entity, _stats, _worn, _basicSkills, _techSkills, _baseArmorClass,
        _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, Facts, Loaded, Experience, Monstrous, Level,
        _natural, KillFacts, _sheet, StoredEffects, _laid) { UnarmedBody = body, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = SectorAptitude, MonstrousBits = MonstrousBits };

    // A throwaway owner of the same race and gender over the same base values with the entries applied (the shared one is never touched; the cause is of no consequence there,
    // the race and gender causes of a loaded list belong to the owner's setters and are applied as spell entries); null when the owner refuses anything.
    private CharacterStatsOwner? ClonedStats(StatEffectDefinition[] modifiers)
    {
        var created = CharacterStatsOwner.Create(new(_race, _gender, InnateEffectTable.Empty,
            CharacterStatLimits.Default with { MaxAppliedEffects = SessionNpcEffectLimits.MaxEntries }));
        if (created.Owner is not { } owner) return null;
        var plain = _stats.Query(new(0)).Snapshot!;
        foreach (var (stat, _) in StoredStats())
            if (owner.SetBase(stat, plain.GetBase(stat)).Disposition == CharacterStatsDisposition.Rejected) return null;
        foreach (var modifier in modifiers)
            if (owner.AddEffect(modifier, EffectCause.Spell).Disposition == CharacterStatsDisposition.Rejected) return null;
        return owner;
    }

    /// <summary>
    /// ARC-MAGIC-027 (MA-2): the same NPC under an effect list (the session's, else the loaded one: <see cref="GameSessionOwner.QueryNpcEffects"/>): the stat changes of the entries are
    /// applied to its stats (so its speed, strength, armour class adjustment and the rest read through them: the turn-based action points, the attack pause, the combat values) and
    /// its resistance changes to the effective resistances (0x43D6D0) it defends with. The numbers of the loaded list the host gave no rule for have none. Its skill changes reach
    /// every skill the build reads, a levelled sheet's too (ARC-COMBAT-5408, 0x4C5EB0 and 0x4C65E0: before the clamp and the key stat's cap); a list laid again replaces the one before. The NPC's life facts (maximum hit points under its strength, the normal resistance a poison tick meets) are not re-read here: the session lays its own list over the life facts (ARC-WORLD-1144, ARC-UI-1145), ledger EF1 consequences stay with the life record.
    /// </summary>
    internal SessionCritterCombat WithEffects(IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(definitions);
        if (entries.Count == 0) return this;
        var resistances = EffectDomain.Resistances(entries, definitions);
        var modifiers = entries.Select(entry => definitions.TryGetValue(entry.Number, out var rule) ? EffectDomain.Stats(rule) : null).OfType<StatEffectDefinition>().ToArray();
        // A stat refusal (more applied entries than the owner admits) keeps the base stats but not the resistances' loss: the resistance changes still apply.
        var stats = _stats;
        if (modifiers.Length > 0 && ClonedStats(modifiers) is { } cloned) stats = cloned;
        var rules = entries.Select(entry => definitions.GetValueOrDefault(entry.Number)).OfType<SessionEffectDefinition>().SelectMany(rule => rule.Changes).ToArray();
        var changes = AdvancementModifiers.None with
        {
            Stats = ReferenceEquals(stats, _stats) ? [] : [.. modifiers.SelectMany(modifier => modifier.Modifiers)],
            BasicSkills = [.. EffectDomain.Skills(rules, EffectAttributeKind.BasicSkill)],
            TechSkills = [.. EffectDomain.Skills(rules, EffectAttributeKind.TechSkill)],
        };
        return new(Entity, stats, _worn, _basicSkills, _techSkills, _baseArmorClass, _storedResistances, _ownLight, _flags, _material, _criticalBody, _race, _gender, Facts, Loaded,
            Experience, Monstrous, Level, _natural, KillFacts, _sheet, StoredEffects, new(resistances, changes)) { UnarmedBody = UnarmedBody, DataSpellFlags = DataSpellFlags, SpeedShift = SpeedShift, SectorAptitude = SectorAptitude, MonstrousBits = MonstrousBits };
    }

    /// <summary>
    /// ARC-MAGIC-033 (D6c): the magic resistance a spell's save reads for this NPC: <paramref name="stored"/> (its stored resistance 4) under the <c>resistmagic</c> changes of the effect list
    /// it was handed out with (<see cref="WithEffects"/>), both modes (<see cref="SpellResistanceRules.ResistanceUnderEffects"/>). The stored value itself for an NPC with no such change.
    /// </summary>
    public int SaveMagicResistance(int stored) => SpellResistanceRules.ResistanceUnderEffects(stored, _laid.Resistances.Magic, Monstrous);

    /// <summary>
    /// The five resistances of the NPC in their display form (0x43D6D0 with its identified-only argument, ledger EQ8, CS6), which the lines of its character sheet and the armour rating of its doll
    /// (<see cref="DollValues"/>) both read: the stored resistances, the worn items' adjustments without the magic ones of a magickal item that is not <paramref name="identified"/> (by wear slot), the
    /// poison bonus of the effective constitution and the changes of the effect list it was handed out with (<see cref="WithEffects"/>), 0 to 95 unless the NPC is monstrous. The magic one starts from
    /// <paramref name="storedMagic"/> (the fifth stored resistance; a save reads that value without the armour, <see cref="SaveMagicResistance"/>). <paramref name="wornNow"/> as in <see cref="AttackValues"/>.
    /// </summary>
    public (DamageResistances Damage, int Magic) DisplayResistances(LifeState state, int storedMagic, Func<EquipmentSlot, bool> identified, IEnumerable<EquipmentSlot>? wornNow = null)
    {
        ArgumentNullException.ThrowIfNull(identified);
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        return DisplayResistances(snapshot, DisplayedEquipment(snapshot, identified, wornNow), storedMagic);
    }

    private (DamageResistances Damage, int Magic) DisplayResistances(CharacterStatsSnapshot snapshot, EquipmentCombat displayed, int storedMagic) =>
        (CombatantRules.Resistances(_storedResistances, displayed.Resistances, snapshot.GetEffective(CharacterStat.Constitution), Monstrous, _laid.Resistances),
            CombatantRules.MagicResistance(storedMagic, displayed.Resistances.Magic, Monstrous, _laid.Resistances.Magic));

    // The worn items' values in the display form, each magic adjustment scaled by the wearer's aptitude.
    private EquipmentCombat DisplayedEquipment(CharacterStatsSnapshot snapshot, Func<EquipmentSlot, bool> identified, IEnumerable<EquipmentSlot>? wornNow) =>
        EquipmentRules.Evaluate(_worn.Where(pair => wornNow?.Contains(pair.Key) ?? true).ToDictionary(pair => pair.Key, pair => EquipmentRules.Displayed(pair.Value, identified(pair.Key))),
            Math.Clamp(snapshot.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude), SkillTraining.None);

    /// <summary>
    /// Builds the values of the NPC <paramref name="entity"/> from its fields and the fields of the items it carries
    /// (<paramref name="carried"/>; only those whose stored inventory location is a wear slot, 1000..1008, count). Never throws for data.
    /// </summary>
    public static SessionCritterCombatBuild From(string entity, CombatFields fields, IEnumerable<CombatFields>? carried = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var worn = new List<KeyValuePair<EquipmentSlot, CombatFields>>();
        foreach (var item in carried ?? [])
            if (item?.Item is { } held && Enum.IsDefined((EquipmentSlot)held.InventoryLocation)) worn.Add(new((EquipmentSlot)held.InventoryLocation, item));
        return FromWorn(entity, fields, worn);
    }

    /// <summary>
    /// ARC-WORLD-106: builds the values of the NPC <paramref name="entity"/> from its fields and the items it wears now, each in the wear
    /// slot the caller names (the session's lists: a regeneration's best-items record, else the map data's locations; an item's stored
    /// location is not read, so a made item's prototype fields serve). An item must be a wearable of that slot (a ring in either ring slot),
    /// one per slot, else <see cref="SessionCritterCombatFailure.InvalidWornItem"/>. Never throws for data.
    /// </summary>
    [OriginalFunction(0x45FB90, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x45F730, OriginalFunctionScope.Partial)]
    public static SessionCritterCombatBuild FromWorn(string entity, CombatFields fields, IEnumerable<KeyValuePair<EquipmentSlot, CombatFields>> wornItems)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(wornItems);
        if (!SessionValidation.Entity(entity)) return Fail(SessionCritterCombatFailure.InvalidEntity);
        if (fields.Object.Type != CombatFieldReader.NpcType || fields.Critter is not { } critter || fields.Npc is not { } npc)
            return Fail(SessionCritterCombatFailure.NotAnNpc);
        var stats = critter.BaseStats;
        var raceValue = stats[RaceStat]; var genderValue = stats[GenderStat];
        if (raceValue is < 0 or > 10 || genderValue is not (0 or 1)) return Fail(SessionCritterCombatFailure.InvalidRaceOrGender);
        static bool Bounded(int value) => Math.Abs((long)value) <= CombatSkillRules.MaxValue;
        if (critter.BasicSkills.Count < 5 || !critter.BasicSkills.All(Bounded) || !critter.TechSkills.All(Bounded) || !fields.Object.Resistances.All(Bounded)
            || !Bounded(fields.Object.ArmorClass))
            return Fail(SessionCritterCombatFailure.InvalidCombatValues);
        var race = (CharacterRace)raceValue;
        var gender = genderValue == 0 ? CharacterGender.Female : CharacterGender.Male;
        var created = CharacterStatsOwner.Create(new(race, gender, InnateEffectTable.Empty, CharacterStatLimits.Default));
        if (created.Owner is not { } owner) return Fail(SessionCritterCombatFailure.StatRefused);
        foreach (var (stat, index) in StoredStats())
        {
            var range = owner.RangeOf(stat);
            if (owner.SetBase(stat, Math.Clamp(stats[index], range.Minimum, range.Maximum)).Disposition == CharacterStatsDisposition.Rejected)
                return Fail(SessionCritterCombatFailure.StatRefused);
        }

        var worn = new SortedDictionary<EquipmentSlot, EquipmentItem>();
        foreach (var (location, item) in wornItems)
        {
            if (item?.Item is null || !Enum.IsDefined(location) || SessionEquipmentFacts.FromCombatFields(item) is not { } wearable ||
                EquipmentRules.WearSlot(wearable) is not { } slot || !Fits(slot, location) || !worn.TryAdd(location, wearable))
                return Fail(SessionCritterCombatFailure.InvalidWornItem);
        }

        var flags = critter.Flags; var flags2 = critter.Flags2; var spell = fields.Object.SpellFlags;
        var traits = LifeTraits.None;
        void Trait(bool on, LifeTraits trait) { if (on) traits |= trait; }
        Trait((flags & Undead) != 0, LifeTraits.Undead);
        Trait((flags & Mechanical) != 0, LifeTraits.Mechanical);
        Trait((flags & FatigueImmune) != 0, LifeTraits.FatigueImmune);
        Trait((spell & StonedSpell) != 0, LifeTraits.Stoned);
        Trait((flags & Paralyzed) != 0, LifeTraits.Paralyzed);
        Trait((fields.Object.Flags & InvulnerableObject) != 0, LifeTraits.Invulnerable);
        Trait((flags2 & NighInvulnerable2) != 0, LifeTraits.NighInvulnerable);
        Trait((flags & Unrevivifiable) != 0, LifeTraits.Unrevivifiable);
        Trait((flags & Unresurrectable) != 0, LifeTraits.Unresurrectable);
        // ARC-WORLD-1158 (PO10): critter flags 2's "no decay" keeps the body.
        Trait(!Arcanum.Simulation.Combat.BodyDecayRules.Schedules(flags2), LifeTraits.NoBodyDecay);
        var conditions = LifeConditions.None;
        void Condition(bool on, LifeConditions condition) { if (on) conditions |= condition; }
        Condition((flags & Stunned) != 0, LifeConditions.Stunned);
        Condition((flags & Blinded) != 0, LifeConditions.Blinded);
        Condition((flags & ArmOne) != 0, LifeConditions.CrippledArmOne);
        Condition((flags & ArmsBoth) != 0, LifeConditions.CrippledArmsBoth);
        Condition((flags & LegsBoth) != 0, LifeConditions.CrippledLegsBoth);
        var monstrous = (flags & MonstrousMask) != 0;
        var combatFlags = CombatantFlags.None;
        if ((flags & Sleeping) != 0) combatFlags |= CombatantFlags.Sleeping;
        if ((flags & FatigueLimiting) != 0) combatFlags |= CombatantFlags.FatigueLimiting;
        if ((flags2 & FatigueDraining2) != 0) combatFlags |= CombatantFlags.FatigueDraining;
        if ((flags2 & DarkSight2) != 0) combatFlags |= CombatantFlags.DarkSight;
        if ((spell & MagneticInversionSpell) != 0) combatFlags |= CombatantFlags.MagneticInversion;
        var light = (flags & LightExtraLarge) != 0 ? LightEmission.ExtraLarge : (flags & LightLarge) != 0 ? LightEmission.Large
            : (flags & LightMedium) != 0 ? LightEmission.Medium : (flags & LightSmall) != 0 ? LightEmission.Small : LightEmission.None;

        var level = stats[LevelStat];
        var poison = stats[PoisonStat];
        var loaded = new LifeState(fields.Object.HitPointDamage, critter.FatigueDamage, poison, conditions, 0);
        var plain = owner.Query(new(0)).Snapshot!;
        int Effective(CharacterStatsSnapshot snapshot, CharacterStat stat) => snapshot.GetEffective(stat);
        var effectiveAptitude = Effective(plain, CharacterStat.MagickTechAptitude);
        var aptitude = Math.Clamp(effectiveAptitude, EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        var equipment = EquipmentRules.Evaluate(worn, aptitude, SkillTraining.None);
        var resistances = CombatantRules.Resistances(StoredResistances(fields.Object.Resistances), equipment.Resistances,
            Effective(plain, CharacterStat.Constitution), monstrous);
        var facts = WithLifeStats(new LifeFacts
        {
            HitPointPoints = fields.Object.HitPoints,
            HitPointAdjustment = fields.Object.HitPointAdjustment,
            FatiguePoints = critter.FatiguePoints,
            FatigueAdjustment = critter.FatigueAdjustment,
            Level = level,
            NormalResistance = resistances.Normal,
            // ARC-UI-1145: the sum before the effects, so a list the session holds for the NPC reaches what its poison tick meets (WithCritterEffects).
            NormalResistanceBase = StoredResistances(fields.Object.Resistances).Normal + equipment.Resistances.Normal,
            NormalResistanceUnclamped = monstrous,
            MonstrousBits = flags & MonstrousMask,
            Traits = traits,
            Race = race,
        }, owner);
        if (!LifeRules.IsValid(facts) || !LifeRules.IsValid(loaded)) return Fail(SessionCritterCombatFailure.InvalidLife);
        var experience = new SessionNpcExperience(entity, npc.ExperienceWorth, npc.ExperiencePool);
        if (!ExperienceDomain.Valid(experience)) return Fail(SessionCritterCombatFailure.InvalidExperience);
        var lightEmission = (LightEmission)Math.Max((int)light, (int)equipment.Light);
        // ARC-WORLD-106: the four stored tech skills (repair, firearms, pick locks, disarm traps); a missing entry is 0.
        var tech = Enumerable.Range(0, SkillRules.TechCount).Select(index => index < critter.TechSkills.Count ? critter.TechSkills[index] : 0).ToArray();
        return new(SessionCritterCombatFailure.None, new(entity, owner, worn, critter.BasicSkills, Array.AsReadOnly(tech), fields.Object.ArmorClass,
            StoredResistances(fields.Object.Resistances), lightEmission, combatFlags, Material(fields.Object.Material), critter.CriticalHitChart,
            race, gender, facts, loaded, experience, monstrous, level, Natural(npc.Damage),
            new(fields.Object.Description, npc.UnknownDescription, Math.Clamp(stats[AlignmentStat], SessionHeroLimits.MinAlignment, SessionHeroLimits.MaxAlignment)), sheet: null,
            storedEffects: Array.AsReadOnly((critter.Effects ?? []).Select(e => new SessionEffect(e.Number, (EffectCause)e.Cause)).ToArray())) { DataSpellFlags = unchecked((int)spell), MonstrousBits = flags & MonstrousMask });

        static SessionCritterCombatBuild Fail(SessionCritterCombatFailure failure) => new(failure, null);
    }

    /// <summary>The item the map data has the NPC wear in a slot (ARC-COMBAT-009: the arm-hit drops ask the wear check about it).</summary>
    internal EquipmentItem? WornItem(EquipmentSlot slot) => _worn.TryGetValue(slot, out var item) ? item : null;

    internal IReadOnlyDictionary<EquipmentSlot, EquipmentItem> WornItems => _worn;

    /// <summary>ARC-AI-1560: the light the NPC gives off (its flags and worn items), the prowling difficulty's source light.</summary>
    internal LightEmission OwnLight => _ownLight;

    /// <summary>The NPC as a wearer under <paramref name="conditions"/>: race, gender and crippled arms; its spells, background and art
    /// are not read (never transformed, magick-allergic or unique), so a body armour's unique-art refusal is not seen.</summary>
    public EquipmentWearer Wearer(LifeConditions conditions) => new()
    {
        Race = _race,
        Gender = _gender,
        CrippledArmOne = conditions.HasFlag(LifeConditions.CrippledArmOne),
        CrippledArmsBoth = conditions.HasFlag(LifeConditions.CrippledArmsBoth),
    };

    /// <summary>
    /// ARC-WORLD-103: the NPC as its best-items choice scores it (<see cref="EquipmentChoice"/>) in this life state: its effective damage
    /// bonus, aptitude and intelligence under its poison and crippled legs, and the melee, bow and throwing levels of its stored basic skills
    /// (or of the sheet it was levelled to), as <see cref="AttackValues"/> reads them; firearms from its stored tech skill (ARC-WORLD-106,
    /// <see cref="SkillReader"/>). An NPC chooser (<see cref="EquipmentChooser.IsPc"/> false), with no ammunition: the session adds its stacks.
    /// </summary>
    public EquipmentChooser Chooser(LifeState state)
    {
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        var skills = Skills(snapshot, state);
        return new EquipmentChooser
        {
            DamageBonus = snapshot.GetEffective(CharacterStat.DamageBonus),
            MagickTechAptitude = Math.Clamp(snapshot.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude),
            MeleeLevel = skills.Level(Skill.Melee),
            BowLevel = skills.Level(Skill.Bow),
            ThrowingLevel = skills.Level(Skill.Throwing),
            FirearmsLevel = skills.Level(Skill.Firearms),
            Uncapped = new(skills.Uncapped(Skill.Melee), skills.Uncapped(Skill.Bow), skills.Uncapped(Skill.Throwing), skills.Uncapped(Skill.Firearms)),
            ExtraordinaryIntelligence = snapshot.GetEffective(CharacterStat.Intelligence) >= CharacterStatRules.ExtraordinaryThreshold,
            IsPc = false,
        };
    }

    /// <summary>ARC-MAGIC-014: the NPC's race (its stored race stat).</summary>
    public CharacterRace Race => _race;

    /// <summary>ARC-MAGIC-014: an effective stat of the NPC in this life state (under its poison and crippled legs), as
    /// <see cref="Combatant"/> reads them.</summary>
    public int EffectiveStat(CharacterStat stat, LifeState state) =>
        _stats.Query(StatContext(state))
            .Snapshot!.GetEffective(stat);

    /// <summary>ARC-COMBAT-5647: every stat of the NPC in this life state from one query, with the entries laid over them: what its character sheet shows (the values of <see cref="EffectiveStat"/>).</summary>
    public CharacterStatsSnapshot Stats(LifeState state) => _stats.Query(StatContext(state)).Snapshot!;

    /// <summary>ARC-RENDER-3126: two <see cref="EffectiveStat"/> values from one query of the stats (a critter's hostility facts read perception and intelligence together).</summary>
    public (int First, int Second) EffectiveStats(CharacterStat first, CharacterStat second, LifeState state)
    {
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        return (snapshot.GetEffective(first), snapshot.GetEffective(second));
    }

    /// <summary>
    /// ARC-WORLD-2127: the NPC's max followers (stat 15 through the getter 0x4B0490, ledger AP4) in this life state: its effective charisma / 4, plus one at Persuasion training Expert or Master
    /// (<paramref name="persuasion"/>), then its effects on that stat, clamped to 1..7 (the hero's value is <see cref="GameSessionOwner.QueryHeroPartySide"/>).
    /// </summary>
    public int MaxFollowers(LifeState state, Arcanum.Simulation.Party.PersuasionTraining persuasion)
    {
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        var unclamped = snapshot.GetEffective(CharacterStat.Charisma) / 4 + (persuasion >= Arcanum.Simulation.Party.PersuasionTraining.Expert ? 1 : 0);
        return Math.Clamp(CharacterStatRules.ApplyModifiers(CharacterStat.MaxFollowers, unclamped, snapshot.AppliedEffects),
            Arcanum.Simulation.Party.FollowConsentRules.MinMaxFollowers, Arcanum.Simulation.Party.FollowConsentRules.MaxMaxFollowers);
    }

    /// <summary>What the NPC defends as in this life state: effective stats under its poison and crippled legs, armour class
    /// (<see cref="AttackRules.ArmorClass"/> under <paramref name="profile"/>), resistances, dodge, light and conditions.</summary>
    public Combatant Combatant(LifeStatus status, LifeState state, CombatAnomalyProfile profile)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(profile);
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        var aptitude = Math.Clamp(snapshot.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        var equipment = EquipmentRules.Evaluate(_worn, aptitude, SkillTraining.None);
        var skills = Skills(snapshot, state);
        return new Combatant
        {
            IsPc = false,
            Level = Level,
            Strength = snapshot.GetEffective(CharacterStat.Strength),
            Perception = snapshot.GetEffective(CharacterStat.Perception),
            ExtraordinaryIntelligence = snapshot.GetEffective(CharacterStat.Intelligence) >= CharacterStatRules.ExtraordinaryThreshold,
            DamageBonus = snapshot.GetEffective(CharacterStat.DamageBonus),
            MagickTechAptitude = aptitude,
            ArmorClass = AttackRules.ArmorClass(_baseArmorClass, equipment.ArmorClassAdjustment, snapshot.GetEffective(CharacterStat.AcAdjustment),
                value => snapshot.ApplyEffects(CharacterStat.AcAdjustment, value), profile),
            Resistances = CombatantRules.Resistances(_storedResistances, equipment.Resistances, snapshot.GetEffective(CharacterStat.Constitution), Monstrous, _laid.Resistances),
            Conditions = CombatantRules.Conditions(status, state, Facts.Traits, _flags),
            LightEmission = _ownLight,
            Material = _material,
            DodgeLevel = skills.Level(Skill.Dodge),
            DodgeTraining = skills.Training(Skill.Dodge),
            BackstabLevel = skills.Level(Skill.Backstab),
            BackstabTraining = skills.Training(Skill.Backstab),
            CriticalBody = _criticalBody,
            Constitution = snapshot.GetEffective(CharacterStat.Constitution),
            ConstitutionMaximum = _constitutionMaximum,
            Worn = CombatantRules.WornItems(_worn.Keys),
            Scarred = state.Scars > 0,
            UnarmedBodySpell = UnarmedBody,
        };
    }

    /// <summary>
    /// ARC-WORLD-092: what the NPC attacks with in this life state (the AI's hit step, 0x4B3170 with an NPC attacker): its
    /// <see cref="Combatant"/>, the wielded weapon from the worn items it was built with (its map data's, or since ARC-WORLD-106 the
    /// session's through <see cref="FromWorn"/>), else a monstrous critter's own damage table (NPC
    /// field 0x12F, two values per damage type) and any other critter's bare hands with its gauntlets' bonus (0x465F70 reads the
    /// gauntlets for melee only, then the monster test 0x45F730 picks the table over them); the weapon's skill with the level and training
    /// of the NPC's stored basic skill (melee 20 and the tiers for a monstrous critter; firearms its stored tech skill, ARC-WORLD-106), or
    /// of the sheet it was levelled to; the weapon
    /// speed and attack cost; the reach (1 bare-handed). <see cref="SessionNpcAttackValues.Supported"/> is a melee, bow or firearms attack (ARC-DEV-273: the NPC's ranged
    /// attack) or a boomerang's (ARC-COMBAT-3848: a wielded weapon of the throwing skill; it flies and returns); throws stay with goal 37. <paramref name="wornNow"/> names the wear slots whose built item the NPC still
    /// wears (a critical may have dropped or destroyed one); null: all of them.
    /// </summary>
    public SessionNpcAttackValues AttackValues(LifeStatus status, LifeState state, CombatAnomalyProfile profile, IEnumerable<EquipmentSlot>? wornNow = null)
    {
        var worn = wornNow is null ? _worn : _worn.Where(pair => wornNow.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
        var combatant = Combatant(status, state, profile) with { Worn = CombatantRules.WornItems(worn.Keys) };
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        var aptitude = Math.Clamp(snapshot.GetEffective(CharacterStat.MagickTechAptitude), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        var wielded = worn.TryGetValue(EquipmentSlot.Weapon, out var item) ? item : null;
        var skill = wielded?.Weapon?.Skill ?? CombatSkill.Melee;
        var (level, training) = SkillOf(skill, snapshot, state);
        var equipment = EquipmentRules.Evaluate(worn, aptitude, training);
        var weapon = wielded is null && Monstrous ? CombatWeapon.Natural(_natural) : equipment.Weapon;
        var range = weapon.Kind == WeaponKind.Unarmed ? 1 : Math.Max(1, weapon.Range);
        return new(combatant, weapon, skill, level, training, equipment.WeaponSpeed, equipment.AttackCost, snapshot.GetEffective(CharacterStat.Speed),
            range, skill is CombatSkill.Melee or CombatSkill.Bow or CombatSkill.Firearms || skill == CombatSkill.Throwing && weapon.Kind == WeaponKind.Weapon);
    }

    /// <summary>
    /// ARC-UI-1121 (B30, ledger IW25, IW29, IW41–IW43): the numbers the loot window's doll view prints for this NPC and the overlay it draws: the displayed damage rating
    /// (0x464630, <see cref="DollRatings.Damage"/>: what <see cref="AttackValues"/> strikes with and the skill's effectiveness without a target), the displayed armour
    /// rating (0x464700, <see cref="DollRatings.Armour"/>) and whether the weapon in the weapon slot needs more strength than the NPC has. The armour rating reads
    /// the display form of the armour class and resistances (0x43D880 and 0x43D6D0 with their identified-only argument): a worn magickal item that is not
    /// identified (<paramref name="identified"/> by wear slot, 0x464370) gives none of its magic adjustments. <paramref name="storedMagicResistance"/> is the
    /// NPC's stored magic resistance (the fifth stored resistance); <paramref name="wornNow"/> as in <see cref="AttackValues"/>.
    /// </summary>
    public SessionDollRatings DollValues(LifeStatus status, LifeState state, CombatAnomalyProfile profile, int storedMagicResistance,
        Func<EquipmentSlot, bool> identified, IEnumerable<EquipmentSlot>? wornNow = null)
    {
        ArgumentNullException.ThrowIfNull(identified);
        var values = AttackValues(status, state, profile, wornNow);
        var snapshot = _stats.Query(StatContext(state)).Snapshot!;
        var effectiveness = AttackRules.AttackEffectiveness(values.Skill, values.SkillLevel, values.Combatant.ExtraordinaryIntelligence, isPc: false,
            GameDifficulty.Normal, targetMagneticInversion: false);
        var damage = DollRatings.Damage(values.Weapon, values.Combatant.DamageBonus, values.Skill, effectiveness);
        var equipment = DisplayedEquipment(snapshot, identified, wornNow);
        var armorClass = AttackRules.ArmorClass(_baseArmorClass, equipment.ArmorClassAdjustment, snapshot.GetEffective(CharacterStat.AcAdjustment),
            value => snapshot.ApplyEffects(CharacterStat.AcAdjustment, value), profile);
        var (resistances, magic) = DisplayResistances(snapshot, equipment, storedMagicResistance);
        var armour = DollRatings.Armour(armorClass, resistances.Normal, resistances.Fire, resistances.Electrical, resistances.Poison, magic);
        return new(damage, armour, _worn.ContainsKey(EquipmentSlot.Weapon) && (wornNow?.Contains(EquipmentSlot.Weapon) ?? true) && DollRatings.TooHeavy(values.Weapon.MinimumStrength, values.Combatant.Strength))
        {
            WeaponMinimumStrength = values.Weapon.MinimumStrength, Detail = new(effectiveness, DollRatings.Ranges(values.Weapon, values.Combatant.DamageBonus, values.Skill), armorClass, resistances.Normal, resistances.Fire, resistances.Electrical, resistances.Poison, magic),
        };
    }

    /// <summary>
    /// ARC-WORLD-113: the level and training of the NPC's combat <paramref name="skill"/> in this life state, as
    /// <see cref="AttackValues"/> reads its weapon's skill: the stored basic skill (melee, bow, throwing; melee 20 and the tiers for a
    /// monstrous critter) under its effective dexterity, firearms from its stored tech skill, or the sheet it was levelled to. The
    /// throw of an NPC (<see cref="GameSessionOwner.ThrowByNpc"/>) checks with its throwing skill (TW3: skill 3).
    /// </summary>
    public (int Level, SkillTraining Training) SkillValues(CombatSkill skill, LifeState state)
    {
        if (!Enum.IsDefined(skill)) throw new ArgumentOutOfRangeException(nameof(skill));
        return SkillOf(skill, _stats.Query(StatContext(state)).Snapshot!, state);
    }

    private (int Level, SkillTraining Training) SkillOf(CombatSkill skill, CharacterStatsSnapshot snapshot, LifeState state)
    {
        var skills = Skills(snapshot, state);
        return (skills.Level(SkillRules.Of(skill)), skills.Training(SkillRules.Of(skill)));
    }

    private SkillReader Skills(CharacterStatsSnapshot snapshot, LifeState state) => new(this, snapshot,
        _sheet is null ? null : SessionSkills.Of(_sheet.WithMonstrous(Monstrous), _laid.Changes with { PoisonLevel = Math.Clamp(state.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel) }));

    /// <summary>
    /// ARC-COMBAT-5408: the one reader of the NPC's skills (0x4C5EB0, 0x4C65E0, 0x4C60C0, 0x4C67F0): four per stored point (20 for a monstrous critter's melee), the skill changes of the effect list laid over the
    /// build, the clamp to 0..20, then the cap of the effective key stat under the life state. A levelled follower's come from its sheet under the same changes (<see cref="SessionSkills.Of"/>).
    /// </summary>
    private readonly struct SkillReader(SessionCritterCombat npc, CharacterStatsSnapshot snapshot, SessionSkills? sheet)
    {
        public int Level(Skill skill) => sheet?[skill].Level
            ?? SkillRules.Level(skill, npc.Stored(skill), snapshot.GetEffective(SkillRules.KeyStat(skill)), npc.Monstrous, npc._laid.Changes.Of(skill));

        public int Uncapped(Skill skill) => sheet?.Uncapped(skill) ?? SkillRules.UncappedLevel(skill, npc.Stored(skill), npc.Monstrous, npc._laid.Changes.Of(skill));

        public SkillTraining Training(Skill skill) => sheet?[skill].Training
            ?? SkillRules.Training(skill, npc.Stored(skill), npc.Monstrous, skill == Skill.Melee ? Level(skill) : 0, npc.Level);
    }

    private int Stored(Skill skill) => (SkillRules.IsTech(skill) ? _techSkills : _basicSkills)[SkillRules.FamilyIndex(skill)];

    // What an effect list changes in the build: its resistances, and its stat and skill changes as a levelled sheet reads them.
    private sealed record LaidEffects(EffectResistances Resistances, AdvancementModifiers Changes)
    {
        public static readonly LaidEffects None = new(EffectResistances.None, AdvancementModifiers.None);
    }

    // The monster damage table in the damage order (normal, poison, electrical, fire, fatigue); a missing entry is 0.
    private static DamageRanges Natural(IReadOnlyList<CombatDamageRange> stored)
    {
        DamageRange At(CombatDamageIndex index) => (int)index < stored.Count ? new(stored[(int)index].Minimum, stored[(int)index].Maximum) : DamageRange.Zero;
        return new(At(CombatDamageIndex.Normal), At(CombatDamageIndex.Poison), At(CombatDamageIndex.Electrical), At(CombatDamageIndex.Fire),
            At(CombatDamageIndex.Fatigue));
    }

    // A stored material outside the fourteen wears nothing in the original (its wear table treats every other value as 0), which a
    // critter defending as flesh reproduces: a critter's material is read by the wear alone.
    private static ObjectMaterial Material(int stored) => Enum.IsDefined((ObjectMaterial)stored) ? (ObjectMaterial)stored : ObjectMaterial.Flesh;

    // A worn item is admitted in its own wear slot; rings take either ring slot.
    private static bool Fits(EquipmentSlot wearSlot, EquipmentSlot location) =>
        wearSlot == location || (wearSlot is EquipmentSlot.Ring1 or EquipmentSlot.Ring2 && location is EquipmentSlot.Ring1 or EquipmentSlot.Ring2);

    // Stored resistances are in the source's resistance order: normal, fire, electrical, poison, magic.
    private static DamageResistances StoredResistances(IReadOnlyList<int> stored) => new(stored[0], stored[3], stored[2], stored[1]);

    private static IEnumerable<(CharacterStat Stat, int Index)> StoredStats()
    {
        for (var index = 0; index < 8; index++) yield return ((CharacterStat)index, index);
        yield return (CharacterStat.MagickPoints, MagickPointsStat);
        yield return (CharacterStat.TechPoints, TechPointsStat);
    }
}

/// <summary>
/// ARC-WORLD-092: what an NPC attacks with (<see cref="SessionCritterCombat.AttackValues"/>), as <see cref="SessionHeroAttack"/>
/// describes the hero's: the combatant, weapon, skill with its level and training, weapon speed, the attack's action-point cost, the
/// effective Speed stat (the attack animation's rate), the reach and whether this session can run the attack (melee).
/// </summary>
public sealed record SessionNpcAttackValues(Combatant Combatant, CombatWeapon Weapon, CombatSkill Skill, int SkillLevel, SkillTraining Training,
    int WeaponSpeed, int AttackCost, int Speed, int Range, bool Supported);

/// <summary>
/// ARC-UI-1121: the two numbers a doll view prints (the displayed damage rating, 0x464630, and armour rating, 0x464700) and whether the weapon in its
/// weapon slot is too heavy for its wearer (the slot is filled, 0x465E90), as <see cref="SessionCritterCombat.DollValues"/> reads them.
/// </summary>
public sealed record SessionDollRatings(int Damage, int Armour, bool WeaponTooHeavy)
{
    /// <summary>The minimum strength the weapon asks of its wearer, which <see cref="WeaponTooHeavy"/> compares and the line on a too heavy weapon prints. (0x465E90, ledger R6331-1)</summary>
    public int WeaponMinimumStrength { get; init; }

    /// <summary>ARC-UI-1924 (ledger IW46): the values behind the two ratings that the weapon and armour stat lines print (0x556220, 0x5566B0); null when the reader gave none.</summary>
    public SessionDollDetail? Detail { get; init; }
}

/// <summary>
/// ARC-UI-1924 (ledger IW46): the facts of the weapon stat lines, the weapon skill's effectiveness (the percent line) and the five damage ranges in <see cref="DamageType"/> order,
/// and of the armour stat lines, the displayed armour class and the five displayed resistances (normal, fire, electrical, poison, magic), as the two ratings are made of them.
/// </summary>
public sealed record SessionDollDetail(int SkillEffectiveness, IReadOnlyList<(int Min, int Max)> Ranges, int ArmorClass, int Normal, int Fire, int Electrical, int Poison, int Magic);

/// <summary>
/// What the hero attacks with (<see cref="GameSessionOwner.QueryHeroAttack"/>): its <see cref="Combatant"/> under its life state,
/// the weapon it strikes with (bare hands without one), the weapon's skill with its level and training, the weapon speed, the
/// effective Speed stat (the attack animation's rate), the weapon's range (1 for bare hands) and whether the attack is one this
/// session can run: melee, bow and firearms (ARC-COMBAT-015), and since ARC-COMBAT-019 a throwing-skill weapon (a boomerang, weapon
/// flag 0x40, 0x465D80), whose projectile flies back to the hero. A weapon that "default throws" (ARC-COMBAT-017) is described as
/// wielded; its throw is <see cref="SessionAttack.Throw"/>.
/// </summary>
public sealed record SessionHeroAttack(Combatant Combatant, CombatWeapon Weapon, CombatSkill Skill, int SkillLevel, SkillTraining Training,
    int WeaponSpeed, int Speed, int Range, bool Supported)
{
    /// <summary>ARC-COMBAT-015: the skill takes the shared check's distance terms (RA2: bow, throwing, firearms): the range limit, the
    /// range penalty and the line of fire's difficulty.</summary>
    public bool RangedSkill => Skill is CombatSkill.Bow or CombatSkill.Throwing or CombatSkill.Firearms;

    /// <summary>ARC-COMBAT-012/015: the attack takes the original's ranged path (RA1: the throwing skill or a range above 1), whose line
    /// of fire may strike another object first (RA4).</summary>
    public bool RangedPath => Skill == CombatSkill.Throwing || Range > 1;
}

/// <summary>
/// ARC-COMBAT-015: the line of fire from the hero's tile to the struck object's as the host traced it (0x4ADE00,
/// <see cref="LineOfFireRules.Trace{TObject}"/>): its summed <see cref="Cost"/> (the shared check's cover, SC8) and whether an object
/// other than the struck one stops it (<see cref="Blocked"/>: the check's impossible +1,000,000).
/// </summary>
public readonly record struct SessionLineOfFire(int Cost, bool Blocked);

/// <summary>
/// ARC-COMBAT-1929 (0x45F9D0, 0x4B2210): what a host knows of the struck critter that decides whether a melee attack is a backstab
/// (<see cref="AttackRules.Backstab"/>): whether the target faces the attacker (0x45EFF0, the direction from the target to the attacker
/// against its art rotation) and whether it sees (0x4AF260) or hears (0x4AF470, silent) the attacker. Both are asked only when the
/// attacker's level, training and wielded weapon allow a backstab, in the original's order, so a host may trace lines in them.
/// </summary>
public sealed record SessionBackstabFacts(Func<bool> TargetFacesAttacker, Func<bool> TargetPerceivesAttacker);

/// <summary>
/// One attack of the hero on an NPC (<see cref="GameSessionOwner.AttackCritter"/>). <see cref="Aim"/> is the aimed location (null:
/// not aimed, rolled); <see cref="Distance"/> the tile distance to the target (the larger coordinate difference, 0x4B96F0): a melee
/// weapon's must be within its reach, a bow's or firearm's may lie beyond its range, which the check makes impossible (SC8).
/// <see cref="HeroWorn"/> and <see cref="TargetWorn"/> are the items in the hero's and the target's wear slots with their durability
/// baselines, for the attack's wear (ARC-COMBAT-007, <see cref="GameSessionOwner.ApplyAttackWear"/>); the hero's must be exactly the
/// items it wears. Null: the host passes no item data and that side's items take no wear (the bare-handed hero's own wear still
/// applies).
/// </summary>
public sealed record SessionAttack(SessionCritterCombat Target)
{
    public HitLocation? Aim { get; init; }
    /// <summary>ARC-COMBAT-016: the shot flies as a projectile (the wielded weapon has a projectile art, field 127, on the ranged path,
    /// ledger PF1): the attack is decided now and a hit's damage waits for the strike (<see cref="GameSessionOwner.LandShot"/>);
    /// the result names the shot in flight (<see cref="SessionAttackResult.Shot"/>), a hit or a miss.</summary>
    public bool Flight { get; init; }
    /// <summary>ARC-COMBAT-017: the wielded weapon carries the "default throws" flag (0x200) and is thrown (ledger RH2, TW rows): unless
    /// its no-drop flag keeps it in the hand, it is checked with the throwing skill and its thrown range, leaves the hero at the shot and
    /// flies (<see cref="Flight"/> is required) until it lands (<see cref="GameSessionOwner.LandThrownItem"/>).</summary>
    public SessionThrow? Throw { get; init; }
    public int Distance { get; init; } = 1;
    /// <summary>ARC-COMBAT-015: the line of fire to the target, read by the bow and firearms skills only (RA2); null: an open line
    /// without cover.</summary>
    public SessionLineOfFire? LineOfFire { get; init; }
    public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? HeroWorn { get; init; }
    public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? TargetWorn { get; init; }
    /// <summary>The target's cell now, where a critical drops its items (ARC-COMBAT-009); null: its drops are not applied.</summary>
    public Arcanum.Simulation.Movement.CellCoord? TargetCell { get; init; }
    /// <summary>ARC-WORLD-1149 (FR-LIGHT-011): the light level 0..255 at the target's cell (the host's <c>LightLuminance</c> grey, at most 254, of the colour the target is lit with; 255 is full light),
    /// which the check's darkness penalty reads (<see cref="AttackRules.LightPenalty"/>); null: full light, no penalty (the hosts that have no lighting).</summary>
    public int? TargetLight { get; init; }
    /// <summary>The actor's map as the original's drop reads it (ARC-COMBAT-010): with it a drop draws its distance and directions and
    /// lands where the original's placement puts it; null: on the holder's cell, without draws.</summary>
    public Arcanum.Simulation.Items.IDropMap? DropMap { get; init; }
    /// <summary>ARC-MAGIC-023: the trigger host the damage step's item events fire through (stunned, going unconscious, target going
    /// unconscious, dying, parent hit, damages opponent and target hit: <see cref="SessionAttackResult.ItemSpells"/>), a host of this
    /// session; null: they fire nothing, as before ARC-MAGIC-023.</summary>
    public ISessionItemTriggers? ItemTriggers { get; init; }
    /// <summary>ARC-DEV-261 (GT198–GT199): the host's taking-damage script (attachment point 0x17) of whoever takes the damage, asked by the damage apply (0x4B4390) right before it, after the attack is resolved: the recipient in, whether the damage goes on out
    /// (false: the script skipped the default, which cancels the whole damage step, <see cref="SessionAttackResult.Vetoed"/>). Null: the damage goes on. The hero has no script data here, so a host answers true for it.</summary>
    public Func<DamageRecipient, bool>? TakingDamage { get; init; }
    /// <summary>ARC-SCRIPT-1483 (CP1–CP3): the host's combat-point scripts (hit 7, critter hits 26, critical hit 34) of a resolved hit (ARC-SCRIPT-2841: and of a critical miss's self-hit that is resolved at once, <see cref="SessionHitScriptEvent.SelfHit"/>), asked before the damage steps (0x4B3770); a shot that flies asks at its landing, not at the shot. Null: none run.</summary>
    public Action<SessionHitScriptEvent>? HitScripts { get; init; }
    /// <summary>ARC-SCRIPT-2828 (0x4B4390, 0x4B47F8): the host's critical-hit scripts (point 34) of the armour a critical damage step on a living critter reaches, asked after its taking-damage script let the damage go on and before the damage is written (<see cref="SessionArmourCriticalEvent"/>). Null: none run.</summary>
    public Action<SessionArmourCriticalEvent>? ArmourScripts { get; init; }
    /// <summary>ARC-COMBAT-1929 (0x45F9D0): the target's facing and awareness of the hero, for a backstab of a melee attack with a wielded weapon (the wielded weapon's art subtype comes with <see cref="HeroWorn"/>). Null: the host knows none, and the attack is no backstab.</summary>
    public SessionBackstabFacts? Backstab { get; init; }
    /// <summary>ARC-COMBAT-1942 (0x4B3170, SC16): the target is the occupant the blow pulled out of a bed it struck (the record's target replaced), so the check carries -30 (<see cref="AttackRequest.TargetWasInBed"/>).</summary>
    public bool TargetWasInBed { get; init; }
}

/// <summary>
/// The result of <see cref="GameSessionOwner.AttackCritter"/>: the resolution (null when refused before the rolls), who took the
/// damage and the life outcome of that step (null when none was dealt), what the target's experience paid the hero for the
/// hit and the kill, and the attack's armour and weapon wear (<see cref="Wear"/>, ARC-COMBAT-007; null when the resolution named no
/// wear or an earlier step was refused). A
/// later step that was refused (an experience, life or item budget, the revision) is <see cref="StepFailure"/>; the steps before it
/// stay applied, as each one is a step of the source's damage sequence.
/// </summary>
public sealed record SessionAttackResult(GameSessionDisposition Disposition, GameSessionFailure Failure, AttackResolution? Resolution,
    DamageRecipient? Recipient, LifeOutcome? Life, SessionExperienceAward? HitAward, SessionExperienceAward? KillAward,
    GameSessionFailure StepFailure, GameSessionVersion Version)
{
    public SessionAttackWearResult? Wear { get; init; }
    /// <summary>ARC-DEV-261 (GT199): the victim's taking-damage script skipped the default and cancelled the damage step: the attack was resolved (its rolls, fate and ammunition are spent) but no damage, experience, critical or wear step followed.</summary>
    public bool Vetoed { get; init; }
    /// <summary>ARC-MAGIC-5736 (PF17), Original only: a shot struck a critter that was dead already: the hit was resolved (its scripts ran, the resolution holds the rolled damage) and nothing of it was applied.</summary>
    public bool Corpse { get; init; }
    /// <summary>ARC-COMBAT-012: the shot's ammunition the hero spent (a hit or a miss alike); null when its weapon takes none.</summary>
    public SessionAmmoUse? Ammunition { get; init; }
    /// <summary>ARC-COMBAT-016: the shot now in flight (<see cref="SessionAttack.Flight"/>, not refused); a hit has no damage yet. The
    /// first of <see cref="Shots"/>.</summary>
    public SessionShot? Shot => Shots.Count > 0 ? Shots[0] : null;
    private readonly IReadOnlyList<SessionShot>? _shots;
    /// <summary>ARC-COMBAT-018: every projectile of the shot now in flight, in launch order: one, or two for a bow at expert training
    /// (0x4B39B0), each striking on its own with the same decided outcome; empty when nothing flies.</summary>
    public IReadOnlyList<SessionShot> Shots { get => _shots ?? Array.Empty<SessionShot>(); init => _shots = value; }
    /// <summary>ARC-COMBAT-018: a missed throw's scattered destination (0x4B39B0, ledger RH2): its shot has no target, flies free from
    /// the start and ends on leaving this tile (<see cref="ProjectileStrikeKind.DestinationEnd"/>) unless it strikes on the way; null
    /// for any other shot.</summary>
    public Arcanum.Simulation.Movement.CellCoord? Scatter { get; init; }
    private readonly IReadOnlyList<SessionCriticalStep>? _criticals;

    /// <summary>The critical item steps (ARC-COMBAT-009) of whoever took the damage, in the original's order: the arm-hit drops, the
    /// helmet and weapon drops and the ammunition effects; empty when the attack had none.</summary>
    public IReadOnlyList<SessionCriticalStep> Criticals { get => _criticals ?? Array.Empty<SessionCriticalStep>(); init => _criticals = value; }
    private readonly IReadOnlyList<SessionItemTriggerFiring>? _itemSpells;

    /// <summary>ARC-MAGIC-023: the executor calls of the damage step's item events, in order (<see cref="SessionAttack.ItemTriggers"/>);
    /// empty without a host or without damage to the target; none from a refused experience or item step on.</summary>
    public IReadOnlyList<SessionItemTriggerFiring> ItemSpells { get => _itemSpells ?? Array.Empty<SessionItemTriggerFiring>(); init => _itemSpells = value; }
    private readonly IReadOnlyList<SessionItemEvent>? _itemEvents;

    /// <summary>ARC-MAGIC-025: the item events of a critical self-hit's life step (its <see cref="SessionLifeResult.ItemEvents"/>: the
    /// fatigue setter's going unconscious, IC4; the hero's damage step has no context to read, IC2), which the host fires
    /// (<see cref="SessionSpellCaster.FireItemEvents"/>); empty otherwise (a hit on the target fires its own damage step,
    /// <see cref="ItemSpells"/>).</summary>
    public IReadOnlyList<SessionItemEvent> ItemEvents { get => _itemEvents ?? Array.Empty<SessionItemEvent>(); init => _itemEvents = value; }
}

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// What the hero attacks with now (null without a hero): its <see cref="Combatant"/> from the character owner (stats under its
    /// poison and crippled legs), its level, the worn items (armour class, resistances, light, weapon), the difficulty-free values
    /// and its life conditions. Its skills are <see cref="QueryHeroSkills"/> (ARC-SKILLS-002): the level and training of the
    /// weapon's skill (firearms a tech skill), dodge and backstab, and the weapon speed with the weapon skill's training.
    /// </summary>
    public SessionHeroAttack? QueryHeroAttack()
    {
        ThrowIfDisposed();
        if (_hero is null) return null;
        var state = _life.Hero!.Value.State;
        var facts = HeroLifeFacts(state);
        var status = LifeRules.Evaluate(state, facts);
        var snapshot = HeroAttackStats(state);
        var aptitude = HeroAptitude();
        var skills = HeroSkills();
        var equipment = EquipmentRules.Evaluate(_equipment.Items(), aptitude, HeroWeaponTraining(skills));
        var combatant = new Combatant
        {
            IsPc = true,
            Level = _hero.State.Level,
            Strength = snapshot.GetEffective(CharacterStat.Strength),
            Perception = snapshot.GetEffective(CharacterStat.Perception),
            ExtraordinaryIntelligence = snapshot.GetEffective(CharacterStat.Intelligence) >= CharacterStatRules.ExtraordinaryThreshold,
            DamageBonus = snapshot.GetEffective(CharacterStat.DamageBonus),
            MagickTechAptitude = aptitude,
            ArmorClass = AttackRules.ArmorClass(0, equipment.ArmorClassAdjustment, snapshot.GetEffective(CharacterStat.AcAdjustment),
                value => snapshot.ApplyEffects(CharacterStat.AcAdjustment, value), _rules.Combat),
            // ARC-MAGIC-027: the hero's durable effects' resistance changes, under the innate effects' (ARC-MAGIC-1700).
            Resistances = CombatantRules.Resistances(HeroStoredResistances().Damage, equipment.Resistances, snapshot.GetEffective(CharacterStat.Constitution), false,
                HeroEffectResistances()),
            Conditions = CombatantRules.Conditions(status, state, facts.Traits, CombatantFlags.None),
            LightEmission = equipment.Light,
            DodgeLevel = skills[Skill.Dodge].Level,
            DodgeTraining = skills[Skill.Dodge].Training,
            BackstabLevel = skills[Skill.Backstab].Level,
            BackstabTraining = skills[Skill.Backstab].Training,
            CriticalHitFateArmed = FateRules.IsArmed(_hero.State.Fate, FateKind.CriticalHit),
            CriticalMissFateArmed = FateRules.IsArmed(_hero.State.Fate, FateKind.CriticalMiss),
            // ARC-COMBAT-009: every pre-made PC's critical-hit body type is 0 (critical census).
            CriticalBody = 0,
            Constitution = snapshot.GetEffective(CharacterStat.Constitution),
            ConstitutionMaximum = CharacterStatRules.Range(_hero.State.Race, CharacterStat.Constitution).Maximum,
            Worn = CombatantRules.WornItems(_equipment.Worn.Keys),
            Scarred = state.Scars > 0,
            // ARC-DEV-358: the body spell the hero's spell flags hold (Body of Earth, Fire, Water, Hardened Hands) adds to its unarmed damage.
            UnarmedBodySpell = UnarmedBodyOf(SessionSpellCaster.Hero, 0),
        };
        var weaponSkill = skills[SkillRules.Of(equipment.Skill)];
        var range = equipment.Weapon.Kind == WeaponKind.Unarmed ? 1 : Math.Max(1, equipment.Weapon.Range);
        return new(combatant, equipment.Weapon, equipment.Skill, weaponSkill.Level, weaponSkill.Training, equipment.WeaponSpeed,
            snapshot.GetEffective(CharacterStat.Speed), range,
            equipment.Skill is CombatSkill.Melee or CombatSkill.Bow or CombatSkill.Firearms or CombatSkill.Throwing);
    }

    // The stats an attack reads of the hero in the life state <paramref name="state"/>.
    private CharacterStatsSnapshot HeroAttackStats(LifeState state) =>
        _hero!.Stats.Query(new(0, state.PoisonLevel, state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth), SpeedShift: HeroTempusFugitShift())).Snapshot!;

    /// <summary>ARC-RENDER-3362: the perception of <see cref="QueryHeroAttack"/>'s combatant, or null for a session without a hero. The AI asks for it with every look at
    /// the hero, many times a frame, and needs none of the rest of the attack (skills, equipment, resistances).</summary>
    public int? QueryHeroPerception()
    {
        ThrowIfDisposed();
        return _hero is null ? null : HeroAttackStats(_life.Hero!.Value.State).GetEffective(CharacterStat.Perception);
    }

    /// <summary>
    /// ARC-UI-124 (OH19): the hit chance the original's combat panel (0x554830) shows the hero for <paramref name="target"/> now, read-only
    /// (no roll, no revision): the hero's wielded weapon and its skill against the NPC's stored values (a follower's levelled sheet first), at
    /// <paramref name="distance"/> tiles with the host's <paramref name="lineOfFire"/> for the skills that read it (<see cref="AttackChanceRules"/>).
    /// A boomerang is checked with its thrown range as in its attack. Null without a hero, for a target whose values do not hold, or for
    /// values the shared check refuses, or for a <paramref name="targetLight"/> outside 0..255 (ARC-WORLD-1149: the light level at the target's cell for the darkness penalty, full light by default). Not modelled, as in the attack: the target's awareness.
    /// </summary>
    public AttackChance? QueryHeroAttackChance(SessionCritterCombat target, int distance, SessionLineOfFire? lineOfFire, int targetLight = AttackRules.MaxLightLevel)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (_hero is null || QueryHeroAttack() is not { } hero) return null;
        if (Resolve(target.Target, out var record, out var facts, out _) != GameSessionFailure.None || targetLight is < 0 or > AttackRules.MaxLightLevel) return null;
        BoomerangHero(ref hero);
        var attack = new SessionAttack(target) { Distance = distance, LineOfFire = lineOfFire, TargetLight = targetLight };
        if (StrikeDefender(attack, target, record, facts!) is not { } defender) return null;
        try { return AttackChanceRules.Preview(StrikeRequest(attack, hero, defender, null, null, null)); }
        catch (ArgumentException) { return null; }
    }

    // The attack's own request with the refusals a player can be told; the reach is left out, since a planned blow is struck after the way to the foe.
    SessionAttemptStrike IActionChancePort.Blow(SessionAttack attack)
    {
        if (_hero is null || QueryHeroAttack() is not { } hero || !HeroActs()) return new(GameSessionFailure.AttackUnavailable);
        if (Resolve(attack.Target.Target, out var record, out var facts, out _) is var resolved && resolved != GameSessionFailure.None) return new(resolved);
        if (HeroStrikes(attack, ref hero, out var thrown) is var refusal && refusal != GameSessionFailure.None) return new(refusal);
        if (LifeRules.Evaluate(record.State, facts!).IsDead && hero.Skill != CombatSkill.Throwing) return new(GameSessionFailure.InvalidLifeTarget);
        if (attack.TargetLight is < 0 or > AttackRules.MaxLightLevel || StrikeDefender(attack, attack.Target, record, facts!) is not { } defender) return new(GameSessionFailure.InvalidAttack);
        var request = StrikeRequest(attack, hero, defender, null, null, thrown);
        return request.AmmunitionShort ? new(GameSessionFailure.AmmoShort) : new(GameSessionFailure.None, request);
    }

    AttackChance? IActionChancePort.PanelChance(SessionAttack attack) =>
        QueryHeroAttackChance(attack.Target, attack.Distance, attack.LineOfFire, attack.TargetLight ?? AttackRules.MaxLightLevel);

    private bool HeroActs() => _life.Hero is { } life && LifeRules.Evaluate(life.State, HeroLifeFacts(life.State)).IsActive;

    // The hero as a wielded weapon strikes: ARC-COMBAT-019: the attack start refuses while the hero's boomerang is away (0x434B00, attacker field 219 bit 0x4);
    // ARC-COMBAT-017: a thrown weapon is checked with the throwing skill and its thrown range (RH1).
    private GameSessionFailure HeroStrikes(SessionAttack attack, ref SessionHeroAttack hero, out string? thrown)
    {
        thrown = null;
        if (HeroBoomerangAway()) return GameSessionFailure.WeaponInFlight;
        if (ThrowingHero(ref hero, attack.Throw, attack.Flight, out thrown) is var failure && failure != GameSessionFailure.None) return failure;
        if (thrown is null) BoomerangHero(ref hero);
        return hero.Supported ? GameSessionFailure.None : GameSessionFailure.AttackUnsupported;
    }

    /// <summary>
    /// The hero attacks an NPC once (ARC-COMBAT-005; the source's hit step of the attack goal, then 0x4B4390): the attack is
    /// resolved (<see cref="AttackResolver.Resolve"/>, under the active rules and difficulty, rolls from the session generator as
    /// <c>combat.*</c>), its damage applied to the target, or to the hero on a critical self-hit (<see cref="ApplyDamage"/>), then an
    /// NPC's hit-point damage takes its share of the experience pool for the hero unless the NPC is stoned
    /// (<see cref="RecordNpcDamage"/>), and a kill pays the hero a fifth of the worth (<see cref="RecordNpcKill"/>); experience calls
    /// are skipped without experience data. A critical rolls the original's critical-effect tables (<see cref="OriginalCriticalEffects"/>,
    /// ARC-COMBAT-009) and their item steps follow (<see cref="SessionAttackResult.Criticals"/>: the arm-hit drops, then the wear, then
    /// the helmet drop, the ammunition and the weapon drop; an NPC's item drops at <see cref="SessionAttack.TargetCell"/>, the hero's
    /// among its placed items, and a critical miss spends the hero's ammunition, ARC-COMBAT-013). The attack's armour and weapon wear (<see cref="ApplyAttackWear"/>, ARC-COMBAT-007)
    /// with the hero as attacker and the NPC as target and the items of <see cref="SessionAttack.HeroWorn"/> and
    /// <see cref="SessionAttack.TargetWorn"/>: the armour of whoever took the damage at the hit location, the critical weapon effects,
    /// the hero's weapon (with the art subtype its <see cref="SessionWearItem"/> carries) or bare hands by the NPC's material. Refused before any roll, in order: no hero
    /// (<see cref="GameSessionFailure.AttackUnavailable"/>), a target whose values do not hold
    /// (<see cref="GameSessionFailure.InvalidLifeTarget"/> …), wear items that do not hold (<see cref="GameSessionFailure.InvalidWear"/>), an
    /// aim at the torso, a distance below 0 or beyond the weapon's reach (a bow's or firearm's beyond 100,000), a line-of-fire cost
    /// outside 0..100,000, a target cell outside 0 .. 2^24 − 1, a throw (<see cref="SessionAttack.Throw"/>) that does not fly, has a
    /// weight outside 0..1,000,000, no wielded weapon or one of another skill than melee, or a distance beyond the weapon's reach
    /// (<see cref="GameSessionFailure.InvalidAttack"/>), the hero's boomerang still away (<see cref="GameSessionFailure.WeaponInFlight"/>,
    /// ARC-COMBAT-019), the version, an exhausted revision
    /// (<see cref="GameSessionFailure.RevisionExhausted"/>). A bow or firearm (ARC-COMBAT-015) is checked with the distance terms of
    /// the shared check (SC8: impossible beyond its range, 5 per tile beyond half the Perception below master, impossible when
    /// <see cref="SessionAttack.LineOfFire"/> is blocked, else its cost as cover) and spends its shot's ammunition (RA3). A thrown weapon
    /// (ARC-COMBAT-017) is checked so with the throwing skill and its thrown range; unless the attack is refused it leaves the hero's
    /// hand in a revision of its own and lies hidden on the hero's cell (<see cref="GameSessionOwner.QueryThrownShot"/>).
    /// A boomerang (ARC-COMBAT-019) stays in the hand and is checked with the throwing skill and the thrown range of its own weight
    /// (the session's weight row, 0x461370 with the hero as holder); its shot flies back (<see cref="ReturnShot"/>).
    /// A resolver refusal (the hero cannot act, the target is dead) is NoChange with the resolution. The resolution's draws are spent
    /// once it ran; a fate the resolver used (ARC-WORLD-054) is cleared in a revision of its own, so such an attack is Changed even
    /// without damage; each later step commits on its own revision.
    /// Not modelled: the target's taking-damage and dying scripts, its reaction and AI, the critical effects listed as not ready
    /// (an NPC's ammunition, the NPC search budget of the drop's path), backstab, the target's awareness (an NPC always sees the hero)
    /// and light (every position is lit).
    /// </summary>
    public SessionAttackResult AttackCritter(GameSessionVersion expected, SessionAttack attack) => CritterAttack(expected, attack, null);

    /// <summary>
    /// ARC-COMBAT-016: the projectile of <paramref name="shot"/> strikes an NPC (0x4B2870 → 0x4B2F60, ledger PF rows): the shot's own
    /// target when the shot hit, with the hit decided at the shot (its location, aim, critical and weapon magic), or any other NPC as
    /// a forced hit (a stray strike or an obstruction: torso, no critical, no roll of the check). The damage is rolled now on the NPC
    /// as it is now with the shot's weapon, then every step of <see cref="AttackCritter"/> after the resolution follows (damage,
    /// experience, criticals, wear); the shot is gone afterwards. Nothing of the shot is spent again (fate, concealment, ammunition).
    /// <see cref="SessionAttack.Distance"/>, <see cref="SessionAttack.LineOfFire"/> and <see cref="SessionAttack.Flight"/> are not
    /// read. Refused as <see cref="AttackCritter"/> is, and with <see cref="GameSessionFailure.InvalidAttack"/> for a shot not in
    /// flight, a missed shot striking its own target or a thrown shot that struck already; a target dead now is NoChange with the
    /// refusal, and the shot is gone (a thrown shot waits for its item's landing, <see cref="LandThrownItem"/>). ARC-COMBAT-019: a
    /// boomerang's shot turns back at its strike instead (0x4B2690 before the hit, PF8) and flies back to the hero, striking nothing
    /// more (a second strike is refused), until its flight ends (<see cref="EndShot"/>).
    /// </summary>
    public SessionAttackResult LandShot(GameSessionVersion expected, SessionShot shot, SessionAttack attack) => CritterAttack(expected, attack, shot);

    /// <summary>
    /// ARC-COMBAT-1929 (0x45F9D0 from the context builder 0x4B2210): whether a melee strike of a critter on a critter is a backstab,
    /// from the attacker's backstab level and training, the wielded weapon's art subtype and what the host knows of the target
    /// (<see cref="AttackRules.Backstab"/>). Other skills (bow, throwing) never are (the resolver refuses them); no host facts, no backstab.
    /// </summary>
    private static BackstabKind BackstabOf(Combatant attacker, CombatSkill skill, CombatWeapon weapon, SessionBackstabFacts? facts) =>
        facts is null || skill != CombatSkill.Melee ? BackstabKind.None
        : AttackRules.Backstab(attacker.BackstabLevel, attacker.BackstabTraining, weapon.Kind, weapon.ArtSubtype, facts.TargetFacesAttacker, facts.TargetPerceivesAttacker);

    // The struck critter as it defends (null: its facts are invalid): a follower the session levelled defends with its saved sheet's skills and level (ARC-SKILLS-002). Shared by the attack and the hero throw's preflight (ARC-COMBAT-2176).
    private Combatant? StrikeDefender(SessionAttack attack, SessionCritterCombat target, SessionLifeRecord record, LifeFacts facts)
    {
        Combatant defender;
        try { defender = Levelled(target).Combatant(LifeRules.Evaluate(record.State, facts), record.State, _rules.Combat); }
        catch (ArgumentException) { return null; }
        // ARC-COMBAT-009: the items the critical-hit procedure looks at are the ones the host says the NPC wears now (an earlier
        // critical may have dropped or destroyed some of its map data's).
        if (attack.TargetWorn is { } targetWorn) defender = defender with { Worn = CombatantRules.WornItems(targetWorn.Keys) };
        // ARC-WORLD-1149: the light at the target's cell, for the darkness penalty (full light without a host that knows it).
        if (attack.TargetLight is { } targetLight) defender = defender with { LightLevel = targetLight };
        return defender;
    }

    // The resolver's request of an attack on a critter (shared with the hero throw's preflight, ARC-COMBAT-2176).
    private AttackRequest StrikeRequest(SessionAttack attack, SessionHeroAttack hero, Combatant defender, FlightDomain.PendingShot? pending, PackThrow? pack, string? thrown) => new()
    {
        Attacker = hero.Combatant,
        Target = defender,
        Weapon = hero.Weapon,
        Skill = hero.Skill,
        SkillLevel = hero.SkillLevel,
        Training = hero.Training,
        AimedLocation = pending is null ? attack.Aim : null,
        Distance = pending is null ? attack.Distance : 1,
        CoverRating = pending is null ? attack.LineOfFire?.Cost ?? 0 : 0,
        LineOfFireBlocked = pending is null && (attack.LineOfFire?.Blocked ?? false),
        Difficulty = _difficulty,
        // ARC-COMBAT-023: a thrown pack item takes no ammunition of the wielded weapon.
        AmmunitionShort = pending is null && pack is null && ShotAmmunition() is { Short: true },
        DeferHit = pending is null && attack.Flight,
        Projectile = pending is null && (attack.Flight || thrown is not null || FlightDomain.HasProjectileArt(attack.HeroWorn, hero.Weapon, hero.Skill, hero.Range)),
        // ARC-COMBAT-1929: a melee strike (not a shot's landing or a throw) may be a backstab.
        Backstab = pending is null && thrown is null ? BackstabOf(hero.Combatant, hero.Skill, hero.Weapon, attack.Backstab) : BackstabKind.None,
        TargetWasInBed = attack.TargetWasInBed,
    };

    private SessionAttackResult CritterAttack(GameSessionVersion expected, SessionAttack attack, SessionShot? landing, PackThrow? pack = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(attack);
        if (_hero is null) return RejectAttack(GameSessionFailure.AttackUnavailable);
        var target = attack.Target;
        var resolved = Resolve(target.Target, out var record, out var facts, out _);
        if (resolved != GameSessionFailure.None) return RejectAttack(resolved);
        FlightDomain.PendingShot? pending = null;
        if (landing is { } id && (!_flights.Shots.TryGetValue(id, out pending) || pending.Struck || pending.Returning || FlightDomain.TurnedBack(pending.Check) || !pending.Hit && pending.Entity == target.Entity))
            return RejectAttack(GameSessionFailure.InvalidAttack);
        // ARC-COMBAT-023: a pack item's throw strikes with the item at its thrown range (ThrowHeroItem).
        var hero = pack?.Hero ?? QueryHeroAttack()!;
        // ARC-COMBAT-016: the projectile carries its weapon (field 0x50) and skill to the strike.
        if (pending is not null) hero = hero with { Weapon = pending.Facts.Weapon, Skill = pending.Facts.Skill, SkillLevel = pending.Facts.SkillLevel, Training = pending.Facts.Training };
        var heroSide = new SessionWearSide { Life = SessionLifeTarget.Hero, Worn = attack.HeroWorn };
        // The weapon's art subtype is item data, passed with its baseline (the session saves none of it).
        if (pending is null && pack is null && attack.HeroWorn?.TryGetValue(EquipmentSlot.Weapon, out var wielded) == true && hero.Weapon.Kind == WeaponKind.Weapon)
            hero = hero with { Weapon = hero.Weapon with { ArtSubtype = wielded.ArtSubtype } };
        var targetSide = new SessionWearSide { Life = target.Target, Worn = attack.TargetWorn };
        if (!ValidWear(heroSide, targetSide, targetBroken: false, wear: null)) return RejectAttack(GameSessionFailure.InvalidWear);
        if (attack.Aim is HitLocation.Torso || attack.Aim is { } aim && !Enum.IsDefined(aim) || pending is null && !AttackDistanceFits(hero, attack.Distance) ||
            attack.LineOfFire is { Cost: < 0 or > AttackResolver.MaxMagnitude } || attack.TargetCell is { } cell && !DropCellFits(cell) ||
            attack.TargetLight is < 0 or > AttackRules.MaxLightLevel)
            return RejectAttack(GameSessionFailure.InvalidAttack);
        // ARC-COMBAT-023: the throw starter (0x434F80) makes none of the wielded weapon's tests.
        var thrown = pack?.Item;
        if (pending is null && pack is null && HeroStrikes(attack, ref hero, out thrown) is var strikes && strikes != GameSessionFailure.None) return RejectAttack(strikes);
        // ARC-COMBAT-018: a missed throw scatters from its target location (RH2).
        var scatterFrom = thrown is null ? null : pack?.Target ?? attack.Throw!.Target ?? attack.TargetCell;
        if (thrown is not null && (scatterFrom is not { } from || !DropCellFits(from))) return RejectAttack(GameSessionFailure.InvalidAttack);
        if (pending is null && attack.Flight && ShotsInFlight > MaxShotsInFlight - ShotProjectiles(hero)) return RejectAttack(GameSessionFailure.BudgetExceeded);
        if (!IsCurrent(expected)) return RejectAttack(GameSessionFailure.StaleVersion);
        // A throw may take three revisions before the damage (the fate, the concealment, the item leaving the hand).
        if (_revision >= long.MaxValue - (thrown is null ? 0 : 2)) return RejectAttack(GameSessionFailure.RevisionExhausted);

        var targetStatus = LifeRules.Evaluate(record.State, facts!);
        var defending = Levelled(target);
        var defender = StrikeDefender(attack, target, record, facts!);
        if (defender is null) return RejectAttack(GameSessionFailure.InvalidAttack);
        var request = StrikeRequest(attack, hero, defender, pending, pack, thrown);
        var rolls = new TrialCombatRolls(new SeededRandom(_random.Seed, _random.Draws));
        AttackResolution resolution;
        int? scatterRotation = null;
        try
        {
            resolution = pending is null ? AttackResolver.Resolve(request, rolls, OriginalCriticalEffects.Instance, _rules.Combat)
                : AttackResolver.LandHit(request, pending.Hit && pending.Entity == target.Entity ? pending.Check : AttackResolver.ForcedHit(pending.Check.WeaponMagicCancelled),
                    rolls, OriginalCriticalEffects.Instance, _rules.Combat);
            // ARC-COMBAT-018: the ranged path draws a missed throw's direction after the dispatcher's decisions (0x4B39B0, 0x4CEF00(0, 7)).
            if (thrown is not null && resolution.Refusal == AttackRefusal.None && resolution.Outcome == AttackOutcome.Miss)
                scatterRotation = rolls.Roll(CombatRollPurpose.ThrowScatter, 0, ThrowRules.ScatterDirections - 1);
        }
        catch (TrialCombatRolls.ExhaustedException) { return RejectAttack(GameSessionFailure.RandomExhausted); }
        catch (ArgumentException) { return RejectAttack(GameSessionFailure.InvalidAttack); }
        _random = rolls.Trial;
        if (landing is { } landed) EndStrike(landed, pending!);
        // The fate the resolver used (FT6) is cleared at once, in a revision of its own before the damage steps.
        if (resolution.Fate != FateUse.None && pending is null)
        {
            ClearUsedAttackFate(resolution.Fate);
            Revise();
        }
        // ARC-SKILLS-008 (ST4): the attack event on an NPC the hero leads ends a concealed hero's concealment and that of the followers in
        // its follower list (a waiting one keeps its own), in the same revision as the fate's or one of its own.
        var concealmentEnded = pending is null && resolution.Refusal == AttackRefusal.None && target.Target.Entity is { } victim
            && EndConcealmentForAttackOn(SessionCombatant.Critter(victim));
        if (concealmentEnded && resolution.Fate == FateUse.None) Revise();
        // ARC-COMBAT-4112: with the fate's revision committed above, the host is told here, before anything this attack starts.
        if (concealmentEnded) TellConcealment();
        var throwing = thrown is not null && resolution.Refusal == AttackRefusal.None;
        // ARC-UI-086, ARC-UI-094: an ammunition or gold throw splits its units or coins off the stack at the moment the item leaves (checked by ThrowHeroItem).
        if (throwing && pack?.Split is { } split) thrown = SplitForThrow(pack.Item, split.Count, split.Kind);
        if (throwing) heroSide = heroSide with { Worn = Throw(thrown!, attack.HeroWorn) };
        // ARC-COMBAT-012: the shot's ammunition goes for a hit or a miss (the original takes it before every roll).
        // ARC-COMBAT-2415 (TW8): a pack item that is a weapon with an ammunition type takes its units from the hero's stack here (the check passed at ThrowHeroItem).
        var ammunition = pending is null && resolution.Refusal == AttackRefusal.None
            ? pack is null ? SpendShot() : pack.Ammo is { } packAmmo ? SpendAmmo(Version, SessionAmmoHolder.Hero, packAmmo.Type, packAmmo.Count) : null
            : null;
        if (ammunition is { Disposition: GameSessionDisposition.Rejected } refusedSpend)
            return new(GameSessionDisposition.Changed, GameSessionFailure.None, resolution, null, null, null, null, refusedSpend.Failure, Version) { Ammunition = refusedSpend };
        var spent = ammunition is { Disposition: GameSessionDisposition.Changed };
        // ARC-COMBAT-016: a shot that flies is in flight from now on, hit or miss (a critical miss has turned on the hero already);
        // ARC-COMBAT-018: as two projectiles for a bow at expert, and a missed throw without its target, toward its scattered tile.
        var scatter = scatterRotation is { } rotation ? ScatterThrow(scatterFrom!.Value, hero.SkillLevel, rotation, attack.DropMap) : (Arcanum.Simulation.Movement.CellCoord?)null;
        var flying = pending is null && attack.Flight && resolution.Refusal == AttackRefusal.None
            ? Launch(new FlightDomain.PendingShot(FlightDomain.ShotFacts.Of(hero), resolution, resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit, scatter is null ? target.Entity : null, null)
                { Thrown = throwing ? new SessionThrownShot(thrown!, hero.Weapon.Range) : null, Boomerang = Boomerang(hero, thrown), WeaponItem = throwing ? thrown : WieldedEntity() },
                ShotProjectiles(hero)) : [];
        // ARC-SCRIPT-1483 (CP1–CP3): the hit's combat-point scripts run before the damage step (0x4B3770), at the landing for a shot that flew.
        // ARC-SCRIPT-4204: a miss resolved at once asks for the weapon's miss script here too.
        // ARC-SCRIPT-2841 (TQ31): a critical miss's self-hit asks them too, before its damage step, but only where the attack is resolved at once: a shot or a throw that flies runs no hit step on the self-hit (the projectile ends on the attacker's own tile).
        if (attack.HitScripts is { } hitScripts && HitScriptSteps.HitScriptEventOf(resolution, !(pending is null && attack.Flight), !(attack.Flight || throwing),
                new(pending is null ? WieldedEntity() : pending.WeaponItem, false, pending is not null, pending?.Thrown is not null)) is { } hitEvent)
            hitScripts(hitEvent);
        var left = HitScriptSteps.TargetLeft(this, target.Target, resolution);
        if (!HitScriptSteps.AsksDamageScript(this, left == HitTargetLeft.Standing)) attack = attack with { TakingDamage = null };
        // ARC-DEV-261 (GT198): the victim's script comes before the invulnerable gate, so a prevented damage asks it too; its answer cannot change the outcome.
        if (resolution.Refusal == AttackRefusal.None && resolution.Damage is { Prevented: not DamagePrevention.None } blocked) attack.TakingDamage?.Invoke(blocked.Recipient);
        if (resolution.Refusal != AttackRefusal.None || LifeDamage.FromAttack(resolution) is not { } damage)
            return new(resolution.Fate != FateUse.None && pending is null || concealmentEnded || spent || throwing ? GameSessionDisposition.Changed : GameSessionDisposition.NoChange,
                GameSessionFailure.None, resolution, null, null, null, null, GameSessionFailure.None, Version) { Ammunition = ammunition, Shots = flying, Scatter = scatter };

        var recipient = resolution.Damage!.Recipient;
        // ARC-MAGIC-023: the hero's worn items and the context's weapon (0x4B2210: the wielded weapon, or the projectile's item) for the
        // damage step's item events, as they are before the step.
        var heroWorn = _equipment.Worn.Values.OrderBy(item => item.Slot).Select(item => item.Entity).ToArray();
        var contextWeapon = pending is null ? WieldedEntity() : pending.WeaponItem;
        // ARC-DEV-261 (GT198–GT199): the victim's taking-damage script comes first in the damage apply; a veto ends the whole step (the rolls and the ammunition stay spent).
        // ARC-MAGIC-5736 (PF17; dead test 0x4B4784): so does a target that is dead or destroyed by now, whatever its script answers.
        if (attack.TakingDamage is { } asks && !asks(recipient) || left != HitTargetLeft.Standing)
            return new(resolution.Fate != FateUse.None && pending is null || concealmentEnded || spent || throwing ? GameSessionDisposition.Changed : GameSessionDisposition.NoChange,
                GameSessionFailure.None, resolution, left == HitTargetLeft.Dead ? null : recipient, null, null, null, GameSessionFailure.None, Version)
            { Ammunition = ammunition, Shots = flying, Scatter = scatter, Vetoed = left != HitTargetLeft.Dead, Corpse = left == HitTargetLeft.Dead };
        // ARC-SCRIPT-2828 (0x4B47F8): the victim's worn armour runs its critical-hit script after the victim's own and before the hit points are written.
        HitScriptSteps.NotifyArmourCritical(attack.ArmourScripts, resolution, recipient == DamageRecipient.Target ? attack.TargetWorn : attack.HeroWorn,
            QueryLife(recipient == DamageRecipient.Target ? target.Target : SessionLifeTarget.Hero).View?.Status);
        // ARC-DEV-312: the hero is the killer of a target it kills (its critical self-hit has none).
        var applied = ApplyDamage(Version, recipient == DamageRecipient.Target ? target.Target : SessionLifeTarget.Hero, damage, killer: recipient == DamageRecipient.Target ? SessionSpellCaster.Hero : null);
        if (applied.Disposition == GameSessionDisposition.Rejected)
            return new(GameSessionDisposition.Changed, GameSessionFailure.None, resolution, recipient, null, null, null, applied.Failure, Version)
            { Ammunition = ammunition, Shots = flying, Scatter = scatter };
        var outcome = applied.Outcome!;
        SessionExperienceAward? hitAward = null, killAward = null;
        var stepFailure = GameSessionFailure.None;
        if (recipient == DamageRecipient.Target && _experience.Rules is not null)
        {
            if (outcome.HitPointDamage > 0 && !facts!.Traits.HasFlag(LifeTraits.Stoned))
            {
                var hit = RecordNpcDamage(Version, target.Experience, Math.Min(outcome.HitPointDamage, LifeLimits.MaxAmount),
                    Math.Clamp(targetStatus.MaxHitPoints, 1, LifeLimits.MaxAmount), byHero: true);
                hitAward = hit.Award;
                if (hit.Disposition == GameSessionDisposition.Rejected) stepFailure = hit.Failure;
            }
            if (stepFailure == GameSessionFailure.None && outcome.Events.HasFlag(LifeEvents.Died) && !applied.DeathStopped)
            {
                var kill = RecordNpcKill(Version, target.Experience, creditsHero: true);
                killAward = kill.Award;
                if (kill.Disposition == GameSessionDisposition.Rejected) stepFailure = kill.Failure;
            }
        }
        // ARC-COMBAT-2873: the kill step's alignment step (0x45DC90, flag 1) follows the award and comes before the kill log (the hero is the killer's PC leader); it needs no experience data.
        if (stepFailure == GameSessionFailure.None && recipient == DamageRecipient.Target && outcome.Events.HasFlag(LifeEvents.Died) && !applied.DeathStopped)
            stepFailure = RunKillAlignment(target);
        // ARC-UI-097: the hero's kill and injury log (0x4F5330 after the death's experience, 0x4F5690 in the damage function): the NPC the hero
        // killed, or the hero's own critical self-hit (the attacker is the victim: the self-inflicted cause).
        if (stepFailure == GameSessionFailure.None && recipient == DamageRecipient.Target && outcome.Events.HasFlag(LifeEvents.Died) && !applied.DeathStopped)
            stepFailure = RecordKillLog(defending);
        else if (stepFailure == GameSessionFailure.None && recipient == DamageRecipient.Attacker)
            stepFailure = RecordHeroInjuries(outcome.Events, SelfInflictedCause);
        // ARC-SCRIPT-2859: the kill step's leader-killing loop (point 20) follows the award and the kill log; the hero is the killer's PC leader.
        if (stepFailure == GameSessionFailure.None && recipient == DamageRecipient.Target && outcome.Events.HasFlag(LifeEvents.Died) && !applied.DeathStopped)
            RunLeaderKilling(target.Entity);
        SessionAttackWearResult? wear = null;
        var criticals = new List<SessionCriticalStep>();
        // ARC-MAGIC-023: the damage step's item events (IC2). The parent hit's melee bit (0x4CBAD0) reads an attack entry's context and
        // the range of the weapon the swing or shot carries (0x465E30): the reach, which a throw keeps (its thrown range is the weapon's
        // Range only for the check).
        var (strikerWeapon, strikerRange) = pending is not null ? (pending.Facts.Weapon, pending.Facts.Range) : (hero.Weapon, hero.Range);
        var itemSteps = recipient == DamageRecipient.Target && stepFailure == GameSessionFailure.None && attack.ItemTriggers is not null
            ? ItemSpellTriggerRules.DamageStep(facts!, damage, outcome, attacker: true, killer: true,
                ItemSpellTriggerRules.MeleeHit(attackEntry: true, strikerWeapon.Kind == WeaponKind.Unarmed ? null : strikerRange))
            : [];
        var npcWorn = attack.TargetWorn?.OrderBy(pair => pair.Key).Select(pair => pair.Value.Entity).ToArray() ?? [];
        // The stun's and the knockdown's walks come before the step's drops and wear (IC3), the others after them.
        var itemSpells = FireDamageStepItems(attack.ItemTriggers, itemSteps.Where(step => BeforeItemSteps(step, outcome)), target.Entity, npcWorn,
            SessionEventKinds.PlayerEntity, heroWorn, contextWeapon).ToList();
        if (stepFailure == GameSessionFailure.None)
            (wear, stepFailure) = CriticalAndWearSteps(resolution, outcome, heroSide, targetSide, recipient == DamageRecipient.Target ? target : null,
                attack.TargetCell, attack.DropMap, criticals);
        if (stepFailure == GameSessionFailure.None)
            itemSpells.AddRange(FireDamageStepItems(attack.ItemTriggers, itemSteps.Where(step => !BeforeItemSteps(step, outcome)), target.Entity,
                StillWorn(npcWorn, wear, criticals), SessionEventKinds.PlayerEntity, heroWorn, contextWeapon));
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, resolution, recipient, outcome, hitAward, killAward, stepFailure, Version)
        {
            Wear = wear,
            Criticals = criticals,
            Ammunition = ammunition,
            Shots = flying,
            Scatter = scatter,
            ItemSpells = itemSpells,
            ItemEvents = recipient == DamageRecipient.Attacker ? applied.ItemEvents : [],
        };
    }

    private string? WieldedEntity() => _equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var wielded) ? wielded.Entity : null;

    /// <summary>ARC-COMBAT-015: a melee weapon strikes within its reach; a bow or firearm also beyond its range, where the shared check's
    /// range limit makes the shot impossible (SC8: the original's attack goal shoots within range, the target may have moved since).</summary>
    private static bool AttackDistanceFits(SessionHeroAttack hero, int distance) =>
        distance >= 0 && distance <= (hero.RangedSkill ? AttackResolver.MaxMagnitude : hero.Range);

    /// <summary>The hero's wielded weapon has too little ammunition for one attack: the attack is refused before its event and its check (0x4B65D0).</summary>
    public bool HeroLacksAmmunition => ShotAmmunition() is { Short: true };

    /// <summary>ARC-COMBAT-012 (A): the shot's ammunition of the hero's wielded weapon (the dispatcher's 0x4B65D0, ledger RA1–RA3): its
    /// ammunition type and per-shot consumption (fields 125 and 126), and whether the hero carries fewer units of that type; null for
    /// a weapon without an ammunition type (the hero is a PC, so it always needs it). A type outside 0..3 names no stack (AMA3).</summary>
    private (int Type, int Count, bool Short)? ShotAmmunition()
    {
        if (!_equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var wielded) || wielded.Item.Weapon is not { AmmoType: { } type } weapon) return null;
        var units = type is >= 0 and < SessionAmmoRecord.AmmoTypes && HeroStackOfType(type) is { } stack ? stack.Units : 0;
        return (type, weapon.AmmoConsumption, units < weapon.AmmoConsumption);
    }

    /// <summary>ARC-COMBAT-012 (A): spends the shot's ammunition after an attack the resolver did not refuse (a hit or a miss): the
    /// weapon's consumption from the hero's stack of its type, all or nothing; null for a weapon without one or a consumption of 0.</summary>
    private SessionAmmoUse? SpendShot() =>
        ShotAmmunition() is { Count: > 0 } shot ? SpendAmmo(Version, SessionAmmoHolder.Hero, shot.Type, shot.Count) : null;

    /// <summary>
    /// The item steps after the life step of an attack on a critter or a critical self-hit (ARC-COMBAT-007, ARC-COMBAT-009), in the
    /// original's relative order (0x4B4390), after the whole life step: the arm-hit drops of whoever took the damage, the wear (its
    /// armour, its weapon's critical damage and destruction, the attacker's side), its helmet drop, the ammunition effects of a
    /// critical miss and its weapon drop. An NPC's item drops at <paramref name="recipientCell"/>, the hero's at its own cell among its
    /// placed items (ARC-WORLD-059); a critical miss spends the hero's ammunition of the attack's weapon (ARC-COMBAT-013).
    /// </summary>
    private (SessionAttackWearResult? Wear, GameSessionFailure StepFailure) CriticalAndWearSteps(AttackResolution resolution, LifeOutcome life,
        SessionWearSide attacker, SessionWearSide target, SessionCritterCombat? npc, Arcanum.Simulation.Movement.CellCoord? recipientCell,
        Arcanum.Simulation.Items.IDropMap? dropMap, List<SessionCriticalStep> criticals, (int? Type, int Consumption)? npcWeapon = null)
    {
        var damage = resolution.Damage!;
        var whose = damage.Recipient;
        var recipient = whose == DamageRecipient.Target ? target : attacker;
        var failure = GameSessionFailure.None;
        // The attack's weapon, before a step of this attack breaks or drops it: the damage step's ammunition use reads it (CR15).
        // ARC-WORLD-092: only the attacker's own weapon (a hero hit by an NPC is no attacker).
        (int? Type, int Consumption)? attackWeapon = whose == DamageRecipient.Attacker && recipient.Life is { IsHero: true } && _equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var wielded) && wielded.Item.Weapon is { } heroWeapon
            ? (heroWeapon.AmmoType, heroWeapon.AmmoConsumption) : whose == DamageRecipient.Attacker ? npcWeapon : null;
        if (life.Events.HasFlag(LifeEvents.ArmHitDropsItems))
            recipient = ArmHitDrops(whose, recipient, npc, recipientCell, dropMap, criticals, ref failure);
        if (failure != GameSessionFailure.None) return (null, failure);
        SessionAttackWearResult? wear = null;
        if (resolution.Wear is { Any: true })
        {
            wear = WearSteps(new SessionAttackWear
            {
                Resolution = resolution,
                Attacker = whose == DamageRecipient.Attacker ? recipient : attacker,
                Target = whose == DamageRecipient.Target ? recipient : target,
            });
            failure = wear.Disposition == GameSessionDisposition.Rejected ? wear.Failure : wear.StepFailure;
            if (failure != GameSessionFailure.None) return (wear, failure);
        }
        if (damage.HitEffects.HasFlag(CriticalHitEffects.DropHelmet))
            recipient = CriticalDrop(SessionCriticalStepKind.DropHelmet, whose, recipient, EquipmentSlot.Helmet, recipientCell, dropMap, criticals, ref failure);
        AmmunitionSteps(damage, recipient, attackWeapon, criticals, ref failure);
        if (damage.HitEffects.HasFlag(CriticalHitEffects.DropWeapon))
            CriticalDrop(SessionCriticalStepKind.DropWeapon, whose, recipient, EquipmentSlot.Weapon, recipientCell, dropMap, criticals, ref failure);
        return (wear, failure);
    }

    /// <summary>Whether an NPC is dead in this session: its saved record holds the pinned death damage (every death through the
    /// life domain pins it). An NPC the session never changed is as its map data says (false here).</summary>
    public bool QueryNpcKilled(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return KilledNpc(entity);
    }

    private bool KilledNpc(string entity) =>
        _life.Critters.TryGetValue(entity, out var record) && record.State.HitPointDamage >= LifeLimits.DeathHitPointDamage;

    private SessionAttackResult RejectAttack(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, null, null, null, null, null, GameSessionFailure.None, new(_identity, _revision));
}
