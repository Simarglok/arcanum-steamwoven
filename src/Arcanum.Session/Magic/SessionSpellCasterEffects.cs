using Arcanum.Data.Magic;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-303 (magic plan MT13, the Effect component of the hold spells; the T2b slice of the bug triage): the Effect component (0x451F20) on the hero, and the entangle's re-resistance
/// on each hit of its target (the hit effect 0x459A30 and 0x459C10, ledger RS10, EF9). Entangle (spell 51) adds the effect rule 62 (the speed stat −5, the "speed -5" of the rules'
/// effect table, shared with Body of Water and Plague of Insects) at its BEGIN and takes it off at its END beside the flag.
/// </summary>
public sealed partial class SessionSpellCaster
{
    // The type the run processing last cached for a target object (0x5E75AC): null is the original's −1 (reset at each action, no target object met since).
    private SpellTargetKind? _cachedTargetKind;

    /// <summary>
    /// The effect rule of a number (<see cref="SessionEffectDefinition.FromRule"/> over the effect tables, none for a number without one): the viewer sets it. Without it an Effect component
    /// that adds is not ready.
    /// </summary>
    public Func<int, SessionEffectDefinition?>? EffectDefinitions { get; set; }

    /// <summary>
    /// ARC-MAGIC-1644: the host that runs the item event scripts of an NPC's worn items (<see cref="GameSessionOwner"/>'s item script runs: the script files, the items' attachments, the effect rules) when a TraitIdx write of magick or
    /// tech points runs the rewield (0x465530, ledger RM3c); null answers none (the host's call). Without one, or when it answers null, a component for an NPC wearing an item with a wield script (24 or 25) is not ready.
    /// </summary>
    public Func<ISessionItemScriptHost?>? ItemScripts { get; set; }

    /// <summary>
    /// MG48: the cached target type is also written by a component's re-aim (0x453D40: the type of the parent for the self bit, of the source for the source bit; the last one written wins) and by the
    /// source swap after the targets (0x45148C: the type of the replaced source). A bit whose object is absent writes nothing.
    /// </summary>
    private void CacheReAimedKind(ulong apply, SpellTargetObject? self, SpellTargetObject? source)
    {
        if ((apply & 0x1) != 0 && self is not null) _cachedTargetKind = KindOf(self.Id);
        if ((apply & 0x2) != 0 && source is not null) _cachedTargetKind = KindOf(source.Id);
    }

    void ISpellRunHost.SourceSwappedBack(SpellRun run, SpellRunObject replaced) => _cachedTargetKind = KindOf(replaced.Id);

    private SpellTargetKind KindOf(string id) =>
        id == Hero ? SpellTargetKind.Pc : _map.Critter(id) is not null ? SpellTargetKind.Npc : SpellTargetKind.Other;

    // A critter of the run's object list that the cast map does not hold, for the run's END: the original's handle reaches it wherever it stands on the map, the cast map holds the loaded window's objects only.
    // It stands for the critter with no place and no flags, and only while the session holds an effect list for it: taking an effect off is all an END can do to it here.
    private SpellTargetObject? OutOfWindow(SpellRun run, SpellRunObject who) =>
        run.Action == SpellRunAction.End && who.Type == SpellTargetObject.Npc && run.ObjectList.Holds(who.Id) && _owner.QueryHeldNpcEffects(who.Id) is not null ? new(who.Id, who.Type, SpellLocation.None) : null;

    /// <summary>
    /// The Effect component (0x451F20, EF9) on its target object: the entry count is <c>Count:</c> plus, for a <c>Scaled:</c> above 0 and a PC or NPC parent, <c>Scaled × the parent's
    /// aptitude cached with the run / 100</c> (toward zero; 100 when the PC's armed "spell at maximum" fired, the run's parent carries it); a count of 0 or less does nothing. An add runs the
    /// effect add (0x4E9F70) that many times with the record's cause, a removal the typed removal (0x4EA100: the first entry of the number, whoever added it) that many times. A null target does nothing.
    /// The hero and every NPC have an effect list in the session (ARC-DEV-348, <see cref="GameSessionOwner.AddNpcEffect"/>); an object that is no critter takes nothing (the effect
    /// functions test the critter themselves). The session's refusals (a full list, a rule it does not admit) are logged and the spell goes on, as the original's add has no error answer.
    /// </summary>
    [OriginalFunction(0x451F20, OriginalFunctionScope.Partial)]
    private bool EffectComponent(SpellRun run, SessionSpellComponent component, SpellRunTarget target)
    {
        if (component.Effect is not { } data) return false;
        if (target.Object is not { } obj) return true;
        var count = SpellEffectRules.Count(data.Count, data.Scaled, run.Parent);
        if (count <= 0) return true;
        var isHero = obj.Id == Hero;
        // ARC-MAGIC-027 (MA-2): an NPC target has its own list since ARC-DEV-348; an object that is no critter takes nothing (the effect functions test the critter themselves).
        var npc = isHero ? null : _map.Critter(obj.Id);
        var away = !isHero && npc is null && !data.Add && _map.Object(obj.Id) is null && OutOfWindow(run, obj) is not null;
        if (!isHero && npc is null && !away) return KindOf(obj.Id) == SpellTargetKind.Other;
        if (data.Add)
        {
            var cause = Enum.IsDefined((EffectCause)data.Cause) ? (EffectCause)data.Cause : EffectCause.Spell;
            if (EffectDefinitions?.Invoke(data.Effect) is not { } definition) return false;
            var added = isHero ? _owner.AddHeroEffect(_owner.Version, definition, cause, count) : _owner.AddNpcEffect(_owner.Version, npc!.Combat.Target, definition, cause, count);
            _log.Add(added.Disposition == GameSessionDisposition.Changed ? new(SpellCastEventKind.EffectAdded, run.Id, data.Effect, obj.Id, count)
                : new(SpellCastEventKind.EffectNotSaved, run.Id, (int)added.Failure, obj.Id, data.Effect));
            return true;
        }
        var removed = isHero ? _owner.RemoveHeroEffect(_owner.Version, data.Effect, count)
            : away ? _owner.RemoveHeldNpcEffect(_owner.Version, obj.Id, data.Effect, count) : _owner.RemoveNpcEffect(_owner.Version, npc!.Combat.Target, data.Effect, count);
        if (removed.Disposition == GameSessionDisposition.Changed) _log.Add(new(SpellCastEventKind.EffectRemoved, run.Id, data.Effect, obj.Id, count));
        else if (removed.Disposition == GameSessionDisposition.Rejected) _log.Add(new(SpellCastEventKind.EffectNotSaved, run.Id, (int)removed.Failure, obj.Id, data.Effect));
        return true;
    }

    private const int NoRun = -1;

    /// <summary>The run finder (0x459170, ER6) as far as it is modelled: the first active run (table order) whose target is <paramref name="victim"/> and whose record sets every bit of <paramref name="flag"/>; the runs' object lists (+0x130, +0x134) are not modelled.</summary>
    private SpellRun? RunProvidingFlag(string victim, int flag) =>
        _owner.LiveSpellRuns().Runs.FirstOrDefault(r => (r.Flags & SpellRunFlags.Active) != 0 && r.Target?.Id == victim
            && _records(r.Spell) is { } record && (unchecked((int)record.Data.SpellFlagsSet) & flag) == flag);

    /// <summary>
    /// The hit effect (0x459A30, called by every hit that reaches a PC or NPC: the attack end 0x4B6930 and the damage effect 0x433020). For each of the spell flags shielded (0x400), magnetic inversion
    /// (0x400000) and entangled (0x1000000) the critter has now it looks for the first active run whose object it is and whose record sets that flag (the run finder 0x459170, ER6, SFR3).
    /// <b>Shielded and magnetic inversion</b> (ARC-MAGIC-045): the run's spell plays its hit eye candy (entry 6 × spell + 5, no play flags, caused by the run) on the critter, an
    /// <see cref="SpellCastEventKind.EyeCandyAdded"/> the host draws; no run found plays nothing for shielded (the original prints an assertion text), and for magnetic inversion the fixed entry
    /// <see cref="MagneticInversionFixedEyeCandyEntry"/> with no run (-1). No state changes. <b>Entangled</b> (RS10): that run's save is asked again
    /// (<see cref="SpellResistanceRules.ReResist"/>, 0x459C10). A critter that resists again plays "resisted" (0x45A520) and the run ends by event (0x4571E0): the END clears the flag and takes the speed
    /// effect off. One that does not keeps the hold. The cached target type the save reads is the run processing's last (<see cref="MagicAnomalyProfile.ReResistReadsCachedTargetType"/>,
    /// MG48) or the critter's own. The one prototype whose hit plays a fixed entry (0x4EB, a packet field not read yet) is not modelled. Returns whether the
    /// critter's entangle ended now.
    /// </summary>
    [OriginalFunction(0x459A30, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x459170, OriginalFunctionScope.Partial)]
    public bool CritterHit(string victim)
    {
        ArgumentNullException.ThrowIfNull(victim);
        var flags = CurrentFlags(victim, SessionObjectFlagField.Spell);
        if ((flags & (ShieldedSpellFlag | MagneticInversionSpellFlag | EntangledSpellFlag)) == 0) return false;
        // Shielded first, then magnetic inversion (the order of 0x459A30): the eye candy goes to the host before the entangled branch's save.
        if ((flags & ShieldedSpellFlag) != 0 && RunProvidingFlag(victim, ShieldedSpellFlag) is { } shield)
            _log.Add(new(SpellCastEventKind.EyeCandyAdded, shield.Id, SpellEyeCandyRules.EntryIndex(shield.Spell, SpellEyeCandyRules.Hit), victim, 0));
        if ((flags & MagneticInversionSpellFlag) != 0)
        {
            if (RunProvidingFlag(victim, MagneticInversionSpellFlag) is { } magnet)
                _log.Add(new(SpellCastEventKind.EyeCandyAdded, magnet.Id, SpellEyeCandyRules.EntryIndex(magnet.Spell, SpellEyeCandyRules.Hit), victim, 0));
            else _log.Add(new(SpellCastEventKind.EyeCandyAdded, NoRun, MagneticInversionFixedEyeCandyEntry, victim, 0));
        }
        if ((flags & EntangledSpellFlag) == 0) return false;
        var run = RunProvidingFlag(victim, EntangledSpellFlag);
        if (run is null || RunObject(victim) is null) return false; // 0x459C8F: no object, the save holds before any die is rolled
        var target = ResistTarget(run.Spell, run.Parent?.Id, RunObject(victim));
        var cached = Profile.ReResistReadsCachedTargetType ? _cachedTargetKind ?? SpellTargetKind.Other : target.Kind;
        var answer = SpellResistanceRules.ReResist(ResistRecord(run.Spell), target, cached, (run.Flags & SpellRunFlags.Unresistable) != 0, Rolls, FateSave, Profile);
        if (answer.Holds)
        {
            _log.Add(new(SpellCastEventKind.EntangleHeld, run.Id, 0, victim));
            return false;
        }
        _log.Add(new(SpellCastEventKind.Resisted, run.Id, 0, victim));
        PlayResisted(victim);
        _log.Add(new(SpellCastEventKind.EntangleBroken, run.Id, 0, victim));
        // 0x4571E0 only queues the run's interrupt: while the run rules are under way (a hit inside a spell's damage) the ending waits for the outer action, as the other endings do.
        // An ending of the slot's run that waits already is brought up to date: the slot may hold a later run by now (ARC-MAGIC-6856).
        var ending = (SessionSpellRunActionKind.EndByEvent, victim, run.Id, _owner.SpellRunStarts);
        var waiting = _goneObjects.FindIndex(g => g.Kind == SessionSpellRunActionKind.EndByEvent && g.Processing == run.Id);
        if (waiting >= 0) _goneObjects[waiting] = ending;
        else if (_goneObjects.Count < MaxPendingRunEnds) _goneObjects.Add(ending);
        FirePendingItems();
        return true;
    }

    /// <summary>Critter flags 2 (field 0xDB) bit 0x100: the damage effect (0x433020) returns before it reaches the hit effect for such a critter (the "no blood splotch" bit), so no re-resistance follows.</summary>
    public const int NoDamageEffectCritterFlag2 = 0x100;

    /// <summary>ARC-RENDER-1794: the violence filter setting (the animation module's global 0x5DE6A4) as it stands now, read at each damage effect; null reads as off.</summary>
    public Func<bool>? ViolenceFilter { get; set; }

    /// <summary>
    /// ARC-MAGIC-1143 (ledger RH1–RH5), ARC-RENDER-1794 (OH2): the damage effect of a hit on a PC or NPC (0x433020) of <paramref name="kind"/> (1: the hit's gore) for a packet that dealt <paramref name="packetDamage"/> hit points
    /// (the packet's field 0x5C), which ends by calling the hit effect (0x459A30, <see cref="CritterHit"/>). It returns first (no blood, no hit effect, so no re-resistance) for a critter that is destroyed or switched off (object flags
    /// 0x1, 0x2) and for one whose critter flags 2 hold <see cref="NoDamageEffectCritterFlag2"/>; the multiplayer gate does not apply here. Otherwise it asks the blood eye candy of the animation list at the index
    /// <see cref="HitGoreRules.Index"/> picks (<see cref="SpellCastEventKind.HitGore"/>), then runs the hit effect. Returns whether the critter's entangle ended now.
    /// </summary>
    private bool DamageEffect(string victim, int kind = 1, int packetDamage = 0)
    {
        if ((CurrentFlags(victim, SessionObjectFlagField.Object) & (SpellTargetObject.Destroyed | SpellTargetObject.Off)) != 0) return false;
        if ((CurrentFlags(victim, SessionObjectFlagField.Critter2) & NoDamageEffectCritterFlag2) != 0) return false;
        var index = HitGoreRules.Index(kind, ViolenceFilter?.Invoke() ?? false, unchecked((uint)CurrentFlags(victim, SessionObjectFlagField.Critter)),
            unchecked((uint)CurrentFlags(victim, SessionObjectFlagField.Spell)), packetDamage);
        if (EyeCandyEntryRef.Make(EyeCandyList.Anim, index) is { } entry) _log.Add(new(SpellCastEventKind.HitGore, NoRun, entry, victim, HitGoreRules.PlayLimit));
        return CritterHit(victim);
    }

    /// <summary>
    /// ARC-RENDER-1990, ARC-RENDER-2011: the host's add of an eye candy of the weapon list (0x5DE610) on a critter for the weapon's own effect (0x4377C0 → the add 0x4CCF70): the owner the effect goes on (the victim of a hit, the attacker of a begin or a swing),
    /// the entry (<see cref="EyeCandyEntryRef"/> of the weapon list), the add's limit (<see cref="WeaponHitEffectRules.AddLimit"/>) and the art rotation (the request's art modifier: the attacker's facing for a begin or a swing, 0 for a hit); true when an eye
    /// candy of the entry holds on the owner now (the host played it). The host plays at once, since the answer of a hit vetoes what follows in the attack end; null (no host) plays nothing, so no weapon has an effect.
    /// </summary>
    public Func<string, int, int, int, bool>? WeaponEyeCandyAdd { get; set; }

    /// <summary>
    /// ARC-RENDER-1794 (ledger ER5, TT14), ARC-RENDER-1990: the attack end (0x4B6930) of a weapon's hit on the PC or NPC <paramref name="victim"/> that dealt <paramref name="damage"/> (the resolution's damage step, null when it has none).
    /// It asks the weapon's own hit effect first (0x4377C0, kind 3, <see cref="WeaponHitEffect"/>) for <paramref name="weapon"/>, the prototype number of the attack's weapon (its prototype file's number; null: unarmed, or a weapon the host does not name): when an
    /// eye candy of the weapon list's hit entry plays on the victim, the attack end ends there (no blood, no hit effect, so no re-resistance of an entangled victim). Otherwise a hit with a positive slot runs the damage effect of kind
    /// 1 + the slot's type (<see cref="HitGoreRules.AttackEndKind"/>: the blood of the hit, then the hit effect); a hit with none, and a critical hit, calls the hit effect (<see cref="CritterHit"/>) directly. The caller has made the gates that
    /// come before it (a hit that reached its victim). Returns whether the critter's entangle ended now. Not modelled: the second add of the weapon effect (its index is the next weapon's begin entry, empty in the installed data), the packet flag
    /// 0x80 that skips the damage effect, the multiplayer client gate. ARC-MAGIC-5736 (PF17): on a <paramref name="corpse"/> the packet's dealt damage is still 0, so the blood is the smallest.
    /// </summary>
    public bool AttackEnd(string victim, AttackDamage? damage, bool critical, int? weapon = null, bool corpse = false)
    {
        ArgumentNullException.ThrowIfNull(victim);
        if (weapon is { } prototype && WeaponHitEffect(victim, prototype)) return false;
        return damage is not null && HitGoreRules.AttackEndKind(critical, damage.Final) is { } kind ? DamageEffect(victim, kind, corpse ? 0 : damage.HitPointDamage) : CritterHit(victim);
    }

    /// <summary>
    /// ARC-RENDER-1990 (kind 3 of the weapon effect, <see cref="WeaponEffect"/>): the weapon's own hit effect on the victim: the entry <see cref="WeaponHitEffectRules.Index"/> names in the weapon list is added to the victim (<see cref="WeaponEyeCandyAdd"/>, limit
    /// <see cref="WeaponHitEffectRules.AddLimit"/>), which the add refuses for a destroyed victim (object flag 0x1), an entry without art, no free place and a duplicate past the limit. True when it played (the attack end's veto).
    /// </summary>
    private bool WeaponHitEffect(string victim, int prototype) => WeaponEffect(victim, prototype, WeaponHitEffectRules.Hit, 0);

    /// <summary>
    /// ARC-RENDER-2011 (ledger RH9: the weapon effect's kinds 0 and 1): the weapon's own effect on the attacking critter <paramref name="attacker"/> for <paramref name="weapon"/>, the prototype number of its weapon (its prototype file's number; null: unarmed, or a weapon
    /// the host does not name, which has none): kind <see cref="WeaponHitEffectRules.Begin"/> at the start of the attack animation, <see cref="WeaponHitEffectRules.Swing"/> in the strike at the action frame (every attack, hit or miss, its answer
    /// ignored). The entry goes on the attacker with the add's limit 2 and the art rotated to <paramref name="facing"/>, the attacker's facing as the object rotation 0..7 (the add's art modifier of the attacker). True when it played. The caller makes the gates that
    /// come before the call (a refused action, a stoned or paralysed attacker, an attack out of ammunition).
    /// </summary>
    public bool WeaponAttackEffect(string attacker, int kind, int? weapon, int facing)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        return kind is WeaponHitEffectRules.Begin or WeaponHitEffectRules.Swing && weapon is { } prototype && WeaponEffect(attacker, prototype, kind, facing);
    }

    [OriginalFunction(0x4377C0, OriginalFunctionScope.Partial)]
    private bool WeaponEffect(string owner, int prototype, int kind, int rotation)
    {
        if (WeaponEyeCandyAdd is not { } add || WeaponHitEffectRules.Index(prototype, kind) is not { } index || EyeCandyEntryRef.Make(EyeCandyList.Weapon, index) is not { } entry) return false;
        if ((CurrentFlags(owner, SessionObjectFlagField.Object) & SpellTargetObject.Destroyed) != 0) return false;
        return add(owner, entry, WeaponHitEffectRules.AddLimit, rotation);
    }

    /// <summary>
    /// ARC-MAGIC-1143 (RH1, RH3): the tail of a spell's Damage component (0x4518D0, call 0x451AE2) for the critter <paramref name="victim"/> whose damage step just ran: when the step dealt damage
    /// (the packet's "damage dealt" flag 0x200000, which the damage step 0x4B4390 sets for a PC or NPC whose hit-point or fatigue damage is above 0; a poison amount does not count) and the victim is not
    /// destroyed or off, the damage effect runs (<see cref="DamageEffect"/>), so an entangled victim asks its save again as for a weapon hit. A step that dealt nothing (a prevented, vetoed or dead
    /// victim, or damage resisted down to 0) runs nothing. Returns whether the critter's entangle ended now.
    /// </summary>
    public bool SpellDamageHit(string victim, AttackDamage step)
    {
        ArgumentNullException.ThrowIfNull(victim);
        ArgumentNullException.ThrowIfNull(step);
        return step.Prevented == DamagePrevention.None && (step.HitPointDamage > 0 || step.FatigueDamage > 0) && DamageEffect(victim, 1, step.HitPointDamage);
    }

    /// <summary>
    /// ARC-MAGIC-1143 (RH4): the attack end (0x4B6930) a native trap's damage runs through its context flag 0x80000 (TT13; set for the damage scripts 30001 and 30003..30006), inside the damage step on the critter
    /// <paramref name="victim"/>: after the immunity zeroing and the resistance step (0x4B6860) but before the dead test, so it reads the per-type amounts that are left (<see cref="AttackDamage.Final"/>: normal, poison,
    /// electrical, fire). An amount above 0 in any of them runs the damage effect (<see cref="DamageEffect"/>); none (fully resisted or immune) calls the hit effect directly (<see cref="CritterHit"/>). The caller has made
    /// the gates that come before it in the original (the victim's taking-damage script, the invulnerable and destroyed gate). The packet's hit-point field 0x5C is still 0 here (the damage step writes it after this attack end), so a
    /// trap's blood is never a damage tier (ARC-RENDER-1794). Returns whether the critter's entangle ended now.
    /// </summary>
    public bool TrapDamageHit(string victim, AttackDamage step)
    {
        ArgumentNullException.ThrowIfNull(victim);
        ArgumentNullException.ThrowIfNull(step);
        return HitGoreRules.AttackEndKind(false, step.Final) is { } kind ? DamageEffect(victim, kind, 0) : CritterHit(victim);
    }

    /// <summary>The kind the poison event (0x4B1170) passes to the damage effect: 2, the poison splotch (index 1 of the animation list).</summary>
    public const int PoisonDamageEffectKind = 2;

    /// <summary>
    /// ARC-RENDER-1991 (ledger RH2, RH7): the tail of the poison tick (the event 0x4B1170) of a life timer that ran in a pass: when the tick's damage step dealt hit-point damage (the packet's "damage dealt"
    /// flag 0x200000, RH1: not set for a vetoed, invulnerable or already dead victim), the damage effect of kind 2 runs on the victim (<see cref="DamageEffect"/>: the poison blood, then the hit effect, so an entangled victim asks
    /// its save again). Kind 2 never reads the violence filter or the critter's undead and mechanical flags (they only change kind 1), so the blood is index 1 whatever they say. It runs after the pass, not between the
    /// tick and the next event. ARC-UI-5915: before the effect the tick's damage step is queued for the floaters (<see cref="KeepOwnStep"/>). Not a poison damage firing, or one that dealt nothing, runs nothing. Returns whether the critter's entangle ended now.
    /// </summary>
    private bool PoisonTickHit(SessionLifeFiring firing)
    {
        if (firing.Event.Kind is not (SessionEventKinds.HeroPoisonDamage or SessionEventKinds.NpcPoisonDamage)) return false;
        var entities = firing.Event.Payload.Entities;
        var victim = firing.Event.Kind == SessionEventKinds.HeroPoisonDamage ? Hero : entities.IsEmpty ? null : entities[0].Code;
        if (victim is null) return false;
        KeepOwnStep(victim, firing.Life, fromScript: false);
        return firing.Life.Outcome is { HitPointDamage: > 0 } outcome && DamageEffect(victim, PoisonDamageEffectKind, outcome.HitPointDamage);
    }
}
