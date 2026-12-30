using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4746 (S4, docs/research/viewer-rules-inventory.md 2.4): the script hooks of a fight and of a critter's things that the AI host, the session and the cast host ask: the thief and will-KOS scripts, the item use,
/// drop, taking-damage, armour, hit, raise, use and leader-killing scripts. Each is a call of the use-script host (it decides the run); what is decided here is whether it is asked at all and what its answer means.
/// </summary>
public sealed partial class AreaScriptHooks
{
    private static bool IsHero(string id) => id == SessionSpellCaster.Hero || id == AiSchedulerRules.Pc;

    private ScrObjectRef CastRef(AreaUseScriptHost host, string id) => IsHero(id) ? host.Pc : new(live.Map, live.CastCode(id));

    /// <summary>ARC-DEV-246 (GT208): the victim's catching-thief script (point 11) of a noticed NPC pick pocket, the NPC thief as the triggerer; true when the consequences go on (run default, or no script), false when the script's answer stopped them or the run could not finish.</summary>
    public bool CatchingThief(string victim, string thief)
    {
        if (victim == AiSchedulerRules.Pc || live.Session is not { } session || live.Use is not { } host || live.RowOf(victim) is not { } row
            || host.Slot(new(live.Map, victim), AreaUseScriptHost.CatchingThiefPoint) is not { Script: > 0 }) return true;
        var ran = live.Awarded(host, host.RunCatchingThief(row, session.Rules.Scripts, new(live.Map, thief)));
        live.Trace(null, $"ARC-DEV-246 catching-thief victim={victim} thief={thief} outcome={ran.Outcome} run={ran.Run?.Outcome} detail={ran.Detail}");
        // As the hero's thief (AreaPickPocket.Caught): a script that ran and skipped the default stops the consequences, and so does one that cannot finish (Not ready, nothing applied).
        return ran.Outcome == AreaScriptedUseOutcome.NoTeleport && ran.Run?.Outcome != ScrOutcome.SkipDefault;
    }

    /// <summary>ARC-AI-2084: a guard witness's catching-thief script (point 11) at an act on <paramref name="guarded"/>: the witness is the attachee, the actor the triggerer (the hero when it is the actor) and the guarded object the extra object. True when the witness goes on.</summary>
    public bool GuardCatchingThief(string witness, string actor, string guarded)
    {
        if (live.Session is not { } session || live.Use is not { } host || live.RowOf(witness) is not { } row
            || host.Slot(new(live.Map, witness), AreaUseScriptHost.CatchingThiefPoint) is not { Script: > 0 }) return true;
        ScrObjectRef? thief = actor == AiSchedulerRules.Pc ? null : new(live.Map, actor);
        var ran = live.Awarded(host, host.RunCatchingThief(row, session.Rules.Scripts, thief, new ScrObjectRef(live.Map, guarded)));
        live.Trace(null, $"ARC-AI-2084 guard catching-thief witness={witness} actor={actor} object={guarded} outcome={ran.Outcome} run={ran.Run?.Outcome} detail={ran.Detail}");
        return ran.Outcome == AreaScriptedUseOutcome.NoTeleport && ran.Run?.Outcome != ScrOutcome.SkipDefault;
    }

    /// <summary>ARC-SCRIPT-2858 (TQ16, 0x4C7160): the NPC thief's caught-thief script (point 33) of a noticed failed pick pocket, the victim (the hero is "pc") as the triggerer; the original ignores its answer.</summary>
    public void CaughtThief(string thief, string victim)
    {
        if (live.Session is not { } session || live.Use is not { } host || host.Slot(new(live.Map, thief), AreaUseScriptHost.CaughtThiefPoint) is not { Script: > 0 }) return;
        var who = victim == AiSchedulerRules.Pc ? host.Pc : new ScrObjectRef(live.Map, victim);
        var ran = live.Taken(host, host.RunCaughtThief(thief, who, session.Rules.Scripts));
        live.Trace(null, $"ARC-SCRIPT-2858 caught-thief thief={thief} victim={victim} outcome={ran.Outcome} run={ran.Run?.Outcome} detail={ran.Detail}");
    }

    /// <summary>ARC-AI-2821 (TQ14, 0x4AE120): the will-KOS script (point 22) of <paramref name="npc"/> with <paramref name="candidate"/> ("pc" is the hero) as the triggerer. True lets the kill-on-sight evaluation go on (run default, or no script that runs); false when the script skipped the default.</summary>
    public bool WillKos(string npc, string candidate)
    {
        if (live.Session is not { } session || live.Use is not { } host) return true;
        if (host.Slot(new(live.Map, npc), ScrPoint.WillKos) is not { Script: > 0 } || live.RowOf(npc) is not { } row) return true;
        var ran = live.Taken(host, host.RunWillKos(row, new(live.Map, candidate), session.Rules.Scripts));
        if (ran.Outcome != AreaScriptedUseOutcome.NoTeleport) return true;   // ARC-SCRIPT-3555: the run-time record has the refusal
        var veto = AreaUseScriptHost.WillKosVetoes(ran);
        live.Trace($"kos|{npc}|{candidate}|{veto}|{ran.Run!.Script}", $"ARC-AI-2821 will-kos npc={npc} candidate={candidate} script={ran.Run.Script} outcome={ran.Run.Outcome} veto={veto}");
        return !veto;
    }

    /// <summary>ARC-SCRIPT-1590 (0x462CC0, IU2, VT8): the use script of an item an NPC holds, the NPC the user and triggerer and the target the extra object. True lets the use go on (<see cref="AreaUseScriptHost.NpcItemUseGoesOn"/>).</summary>
    public bool NpcItemUse(string npc, string item, string? target)
    {
        if (live.Session is not { } session || live.Use is not { } host) return true;
        var ran = live.Awarded(host, host.RunItemUse(live.Map, item, session.Rules.Scripts, target, new(live.Map, npc)));
        // ARC-SCRIPT-3555: the run-time record has a refusal.
        if (ran.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)
            live.Trace(null, $"ARC-SCRIPT-1590 item-use npc={npc} item={item} script={ran.Run!.Script} outcome={ran.Run.Outcome} states={string.Join(",", ran.Run.Effects.ObjectStates.Select(s => $"{s.Change}:{s.Object.Code}"))}");
        return AreaUseScriptHost.NpcItemUseGoesOn(ran);
    }

    /// <summary>ARC-DEV-254 (GT198-GT203): the victim's taking-damage script (point 0x17): true when the damage goes on, false when the script skipped the default or destroyed the victim. The PC has no script, so its damage always goes on.</summary>
    public bool TakingDamageGoesOn(string victim, string? attacker)
    {
        if (victim == SessionSpellCaster.Hero || live.Session is not { } owner || live.Use is not { } host) return true;
        var ran = live.Taken(host, host.RunTakingDamage(live.CastCode(victim), attacker is null ? null : new ScrObjectRef(live.Map, live.CastCode(attacker)), owner.Rules.Scripts));
        // ARC-SCRIPT-3941 (TZ51): a victim its script destroyed (a transform) takes none of the pending damage either.
        var vetoed = host.TakingDamageStops(ran, live.CastCode(victim));
        if (ran.Run is not null || ran.Detail.StartsWith("nested", StringComparison.Ordinal))
            live.Trace(null, $"ARC-DEV-254 taking-damage victim={victim} attacker={attacker ?? "-"} outcome={ran.Outcome} run={ran.Run?.Outcome} stop={ran.Run?.Stop} vetoed={vetoed} detail={ran.Detail}");
        return !vetoed;
    }

    /// <summary>ARC-SCRIPT-2853 (PI1, VP6, TQ19; 0x461AB0): the drop script (point 5) of an item a critter drops, the holder the triggerer and the item the attachee. Skip default refuses the drop; a run the host cannot apply leaves it unapplied.</summary>
    public SessionDropScriptAnswer ItemDrop(SessionDropScriptRequest request)
    {
        if (request.Map != live.Map || live.Session is not { } owner || live.Use is not { } host) return SessionDropScriptAnswer.NotModelled;
        var holder = request.Holder == SessionSpellCaster.Hero ? host.Pc : new ScrObjectRef(live.Map, live.CastCode(request.Holder));
        var ran = live.Taken(host, host.RunItemDrop(new(request.ItemMap, request.Item), holder, owner.Rules.Scripts));
        var refuses = AreaUseScriptHost.ItemDropRefuses(ran);
        if (ran.Run is not null)
            live.Trace(null, $"ARC-SCRIPT-2853 item-drop-script item={request.Item} holder={request.Holder} outcome={ran.Outcome} run={ran.Run.Outcome} stop={ran.Run.Stop} refuses={refuses} detail={ran.Detail}");
        return !AreaUseScriptHost.ItemDropModelled(ran) ? SessionDropScriptAnswer.NotModelled : refuses ? SessionDropScriptAnswer.SkipDefault : SessionDropScriptAnswer.RunDefault;
    }

    /// <summary>ARC-SCRIPT-2828 (TQ23; 0x4B4390, 0x4B47F8): the critical-hit script (point 34) of each armour piece the critter that takes a critical damage step wears; the attacker is the triggerer, that critter the extra object. The answers cancel nothing.</summary>
    public void ArmourScripts(string attacker, string victim, SessionArmourCriticalEvent armour)
    {
        if (live.Session is not { } owner || live.Use is not { } host) return;
        var struck = armour.Recipient == DamageRecipient.Target ? victim : attacker;
        var carried = IsHero(struck) ? owner.QueryPcInventory() : null;
        var pieces = armour.Worn.Select(entity => new ScrObjectRef(carried?.FirstOrDefault(held => held.Entity == entity) is { Entity: not null } held ? held.Origin.RuntimeMap : live.Map, entity)).ToArray();
        foreach (var one in host.RunArmourCritical(pieces, CastRef(host, attacker), CastRef(host, struck), owner.Rules.Scripts))
        {
            var ran = live.Taken(host, one);
            if (ran.Run is not null)
                live.Trace(null, $"ARC-SCRIPT-2828 armour-critical attacker={attacker} victim={struck} outcome={ran.Outcome} run={ran.Run.Outcome} stop={ran.Run.Stop} detail={ran.Detail}");
        }
    }

    /// <summary>ARC-MAGIC-1167 (RZ1-RZ3): the dead target's raise script (point 0x12) of a Heal with the raise bit: false when the script skipped the default and refuses it. A raise of the hero always goes on.</summary>
    public bool RaiseGoesOn(string target, string? healer)
    {
        if (target == SessionSpellCaster.Hero || live.Session is not { } owner || live.Use is not { } host) return true;
        ScrObjectRef? triggerer = healer is null ? null : healer == SessionSpellCaster.Hero ? host.Pc : new ScrObjectRef(live.Map, live.CastCode(healer));
        var ran = live.Taken(host, host.RunRaise(live.CastCode(target), triggerer, owner.Rules.Scripts));
        var refused = AreaUseScriptHost.RaiseRefuses(ran);
        if (ran.Run is not null || ran.Detail.StartsWith("nested", StringComparison.Ordinal))
            live.Trace(null, $"ARC-MAGIC-1167 raise-script target={target} healer={healer ?? "-"} outcome={ran.Outcome} run={ran.Run?.Outcome} stop={ran.Run?.Stop} refused={refused} detail={ran.Detail}");
        return !refused;
    }

    /// <summary>
    /// ARC-SCRIPT-1483 (CP1-CP5; 0x4B3770, 0x4B2F60): the combat-point scripts of a hit, asked before the damage step, in the original's order: the weapon's hit script (7; not for a hero's thrown item, whose hit script is the
    /// thrown-item host's) and, for a critical hit, its critical-hit script (34), then the attacker's critter-hits script (26; NPC attacker only). The answers cancel nothing.
    /// ARC-SCRIPT-4204: a missed swing or instant shot runs the weapon's miss script (8) only, through the path of the shot ends.
    /// </summary>
    public void HitScripts(string attacker, string victim, SessionHitScriptEvent hit)
    {
        if (live.Session is not { } owner || live.Use is not { } host) return;
        var attackerRef = CastRef(host, attacker);
        var victimRef = CastRef(host, victim);
        void Run(int point, ScrObjectRef attachee, ScrObjectRef? triggerer, ScrObjectRef? extra)
        {
            var ran = live.Taken(host, host.RunCombatPoint(point, attachee, triggerer, extra, owner.Rules.Scripts));
            if (ran.Run is not null)
                live.Trace(null, $"ARC-SCRIPT-1483 combat-point point={point} attacker={attacker} victim={victim} attachee={attachee.Code} outcome={ran.Outcome} run={ran.Run.Outcome} stop={ran.Run.Stop} detail={ran.Detail}");
        }
        if (hit.Weapon is { } weapon)
        {
            // A carried item's row is read by identity from the map the hero took it on; an NPC's weapon is a row of the shown map.
            var weaponMap = IsHero(attacker) && owner.QueryPcInventory().FirstOrDefault(held => held.Entity == weapon) is { Entity: not null } carried ? carried.Origin.RuntimeMap : live.Map;
            var weaponRef = new ScrObjectRef(weaponMap, weapon);
            if (hit.Miss)
            {
                live.WeaponMissScripts(AreaShotEndScripts.Points(destination: false, critical: false, weapon: true, thrownByHero: false), weaponRef, attackerRef, victimRef,
                    $"ARC-SCRIPT-4204 weapon-miss-script attacker={attacker} weapon={weapon} target={victim}");
                return;
            }
            if (!(hit.Thrown && IsHero(attacker))) Run(ScrPoint.Hit, weaponRef, attackerRef, victimRef);
            // 0x4B2F60 (CP2): on the projectile path the critical-hit script runs only for a weapon item (object type 5): a thrown potion, ammunition or junk item runs none. An NPC's thrown item is its wielded weapon, but for a
            // generic item (a grenade, ARC-SCRIPT-2724: the event's SessionHitScriptEvent.Generic); the hero's item is read from its list (an item not found counts as the wielded weapon).
            var isWeapon = !IsHero(attacker) || owner.QueryPcInventory().FirstOrDefault(held => held.Entity == weapon) is not { Entity: not null } kindHolder || kindHolder.Kind.Type == SessionItemType.Weapon;
            if (hit.RunsCriticalHitPoint(isWeapon)) Run(ScrPoint.CriticalHit, weaponRef, attackerRef, victimRef);
        }
        if (!IsHero(attacker)) Run(ScrPoint.CritterHits, attackerRef, victimRef, null);
    }

    /// <summary>ARC-MAGIC-048 (CN6; 0x452ED0): the Use component's call of the target's own use script, the target also the triggerer and extra object. True when a script ran and applied.</summary>
    public bool UseScriptOfCast(string target)
    {
        if (target == SessionSpellCaster.Hero || live.Session is not { } owner || live.Use is not { } host) return false;
        var code = live.CastCode(target);
        var ran = live.Awarded(host, host.RunUseScript(code, new ScrObjectRef(live.Map, code), new ScrObjectRef(live.Map, code), owner.Rules.Scripts));
        if (ran.Dialog is { } talk) live.Flow.AskTalk(talk);
        // True when a script ran and its effects applied (a refused or rejected run is not one).
        var applied = ran.Run is not null && ran.Outcome == AreaScriptedUseOutcome.NoTeleport;
        if (ran.Run is not null) live.Trace(null, $"ARC-MAGIC-048 use-component target={target} outcome={ran.Outcome} run={ran.Run.Outcome} stop={ran.Run.Stop} detail={ran.Detail}");
        return applied;
    }

    /// <summary>ARC-SCRIPT-2859 (LK1-LK3): the leader-killing script (point 20) of one follower of the hero, the dead NPC as the triggerer and the hero as the extra object; the answer is ignored.</summary>
    public void LeaderKilling(SessionLeaderKillingRequest request)
    {
        if (live.Session is not { } owner || request.Map != live.Map || live.Use is not { } host) return;
        var ran = live.Taken(host, host.RunLeaderKilling(request.Follower, request.Victim, host.Pc, owner.Rules.Scripts));
        if (ran.Run is not null)
            live.Trace(null, $"ARC-SCRIPT-2859 leader-killing victim={request.Victim} follower={request.Follower} outcome={ran.Outcome} run={ran.Run.Outcome} stop={ran.Run.Stop} detail={ran.Detail}");
    }
}
