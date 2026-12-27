using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.World;

/// <summary>ARC-DEV-4751: what the script writes on a critter need from a live side (the Godot viewer, the headless quest kit). The writes themselves are <see cref="AreaScriptCritterWrites"/>'.</summary>
public interface IScriptWritesLive
{
    /// <summary>The session of the moment, null while none is running.</summary>
    GameSessionOwner? Session { get; }

    /// <summary>The shown map (runtime number).</summary>
    int Map { get; }

    /// <summary>A script's combat read of an NPC (<see cref="WorldAssembly.ScriptNpcBuild"/>), null without combat values.</summary>
    SessionCritterCombat? NpcCombat(string npc);

    /// <summary>A follower's own combat read, by identity (its near-death test), null without combat values.</summary>
    SessionCritterCombat? FollowerCombat(string id);

    /// <summary>The cast host of the shown map, null while there is none; its damage step takes a script's damage and keeps a script's kill for the floaters.</summary>
    SessionSpellCaster? Caster { get; }

    /// <summary>The cast map's id of a door, window, container, scenery or trap that a script names by its session entity; any other victim as it is.</summary>
    string CastIdOf(string victim);

    /// <summary>The worn items (with their durability values) of the hero or an NPC, null when they cannot be read.</summary>
    IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? Worn(string id);

    /// <summary>The AI host of the shown map (a follower's near-death line), null while none is built.</summary>
    AreaAiHost? Ai { get; }

    /// <summary>An NPC died of a script's write (the live side draws the death's pose).</summary>
    void Died(string id, DeathAnimation death);

    /// <summary>A script's damage reached the objects' and items' hit logs.</summary>
    void DamageLogged();

    /// <summary>A script's damage left the hero down.</summary>
    void HeroDown(GameSessionOwner session);

    /// <summary>Hit points, fatigue or poison changed.</summary>
    void LifeChanged();

    /// <summary>A critter's life changed in a way that moves who stands (a knocked-down or dead body).</summary>
    void BodiesChanged();

    /// <summary>Makes a just-created critter known to the combat host and the AI host.</summary>
    void SyncCreated(GameSessionOwner session);

    void Trace(string line);
}

/// <summary>
/// ARC-DEV-4751 (S4, docs/research/viewer-rules-inventory.md 2.4), moved out of the viewer: a script's writes on a critter: damage (60, 138) and what it does beyond the hit points, the heals (75, heal fatigue, heal poison), the kill (58),
/// the vitals a script reads and the percentages a transform carries over. Each is a step of the session or of the cast host; which one is asked and what its answer means is decided here.
/// </summary>
public sealed class AreaScriptCritterWrites(IScriptWritesLive live)
{
    private SessionLifeTarget? TargetOf(string victim) => victim == AiSchedulerRules.Pc ? SessionLifeTarget.Hero : live.NpcCombat(victim)?.Target;

    /// <summary>ARC-WORLD-114: whether a script's kill can be applied: an NPC of the shown map whose combat values read.</summary>
    public bool CanKill(ScrObjectRef obj) => live.Session is not null && WorldAssembly.CanKillByScript(live.Map, obj, live.NpcCombat);

    /// <summary>ARC-WORLD-114: a script's kill (58) of an NPC of the shown map: a death with no killer through the session's life domain (no experience, no killer's notification), drawn with the plain fall and its damage floated (ARC-UI-5915);
    /// false when it has no combat values or the session refuses.</summary>
    public bool Kill(ScrObjectRef obj)
    {
        if (live.Session is not { } session || WorldAssembly.KillByScript(session, live.Map, obj, live.NpcCombat) is not { } killed) return false;
        live.Trace($"ARC-WORLD-114 script-kill npc={obj.Code} disposition={killed.Disposition} failure={killed.Failure} events={killed.Outcome?.Events}");
        // The kill's damage step floats the hit points it took. (0x45D900 → 0x4B4390; ARC-UI-5915.)
        live.Caster?.KeepOwnStep(obj.Code, killed, fromScript: true);
        if (killed.Outcome is { } outcome && outcome.Events.HasFlag(LifeEvents.Died)) live.Died(obj.Code, outcome.Death);
        return WorldAssembly.Killed(killed);
    }

    /// <summary>A script's kill (58) of the PC, which the session applied (<see cref="ScrEffectApplier.KillHero"/>): its damage step floats as an NPC's does. (ARC-UI-5915.)</summary>
    public void HeroKilled(SessionLifeResult killed) => live.Caster?.KeepOwnStep(SessionSpellCaster.Hero, killed, fromScript: true);

    /// <summary>ARC-DEV-233 (S14b, GT162): a script's heal fatigue of an NPC of the shown map: the fatigue damage falls by <paramref name="amount"/> through the session's life step, which starts the
    /// get-up of a critter that comes round; false when it has no combat values or the session refuses.</summary>
    public bool HealFatigue(ScrObjectRef obj, int amount)
    {
        if (live.Session is not { } session || obj.Map != live.Map || live.NpcCombat(obj.Code) is not { } combat) return false;
        var healed = session.Heal(session.Version, combat.Target, new LifeHeal { Fatigue = amount });
        live.Trace($"ARC-DEV-233 script-heal-fatigue npc={obj.Code} amount={amount} disposition={healed.Disposition} failure={healed.Failure} events={healed.Outcome?.Events}");
        return healed.Disposition != GameSessionDisposition.Rejected;
    }

    /// <summary>ARC-DEV-243 (S14g, GT194–GT195): a script's damage (60) or unresistable damage (138) to the PC (the scheduler id) or an NPC of the shown map, through the cast host's damage step (no attacker; resistance
    /// unless unresistable) and the session's life step; an NPC it kills falls with the death's pose, as a script's kill does. The text says what happened.</summary>
    public string Damage(string victim, int amount, int type, bool unresistable)
    {
        if (live.Caster is not { } caster || live.Session is not { } session) return "no cast host";
        // ARC-DEV-255: a door, window, container, scenery or trap is named by its session entity; the cast map knows it by its row.
        var id = victim == AiSchedulerRules.Pc ? SessionSpellCaster.Hero : live.CastIdOf(victim);
        var hit = caster.ApplyScriptDamage(id, amount, type, unresistable);
        live.Trace($"ARC-DEV-243 script-damage victim={victim} amount={amount} type={type} unresistable={unresistable} applied={hit.Applied} hp={hit.HitPointDamage} events={hit.Outcome?.Events}");
        live.DamageLogged();
        if (hit.Outcome is { } outcome && outcome.Events.HasFlag(LifeEvents.Died) && id != SessionSpellCaster.Hero) live.Died(id, outcome.Death);
        // A hero knocked down or out stops its walk and attack, as an NPC's hit does (its fall is not drawn yet).
        if (id == SessionSpellCaster.Hero && session.QueryHeroLife() is { Status.IsActive: false }) live.HeroDown(session);
        var aftermath = hit.Applied && hit.Outcome is not null ? Aftermath(session, id, hit) : "";
        live.BodiesChanged();
        live.LifeChanged();
        return hit.Applied ? $"damaged {hit.HitPointDamage}{aftermath}" : hit.Vetoed ? "cancelled by the victim's taking-damage script" : "nothing applied";
    }

    /// <summary>
    /// ARC-DEV-245 (MIG13 S14i, GT195): what a script's damage does to a critter beyond its hit points: fire damage above 0 after resistance (<see cref="AttackDamage.DamagesArmor"/>) wears the torso armour by 10 (the session's armour wear
    /// with the critter's worn items; an NPC's broken item is no longer worn), and a follower of the PC that falls from 20 % or more to below it floats its near-death line toward its leader (<see cref="FollowerRules.NearDeathOfHit"/>:
    /// lines 5500–5599, floated over the follower through the AI host's follower speech, ARC-AI-1527; the answer's text names the range as well). The text says what happened ("" for nothing).
    /// </summary>
    private string Aftermath(GameSessionOwner session, string id, SessionScriptHit hit)
    {
        var hero = id == SessionSpellCaster.Hero;
        var text = "";
        if (hit.Step is { DamagesArmor: true })
        {
            var worn = live.Worn(id);
            var target = hero ? SessionLifeTarget.Hero : live.NpcCombat(id)?.Target;
            if (worn is not null && target is { } life)
            {
                var wear = session.ApplyArmorWear(session.Version, new SessionWearSide { Life = life, Worn = worn });
                var step = wear.Steps.FirstOrDefault();
                live.Trace($"ARC-DEV-245 script-armour-wear victim={id} disposition={wear.Disposition} failure={wear.Failure} item={step?.Entity} skip={step?.Skip} break={step?.Item?.Break}");
                if (step?.Item is { } done) text += done.Break is ItemBreakStep.Broken or ItemBreakStep.Deleted ? ", the armour breaks" : ", the armour wears";
            }
        }
        if (!hero && FollowerHurt(session, live.Ai, () => live.FollowerCombat(id), id, hit.Outcome) is { } comment)
        {
            live.Trace($"ARC-DEV-245 script-near-death follower={comment.Speaker} lines={comment.Lines.First}-{comment.Lines.Last}");
            text += $", near-death lines {comment.Lines.First}-{comment.Lines.Last}";
        }
        return text;
    }

    /// <summary>
    /// ARC-AI-1527 (0x4AEAB0): what a hit did to <paramref name="id"/> as the damage step's near-death test reads it: a follower of the PC that fell from 20 % or more of its hit points to below says its near-death line. Returns
    /// the comment, or null. <paramref name="combat"/> is the follower's own combat read, asked only for a follower of the PC.
    /// </summary>
    public static FollowerComment? FollowerHurt(GameSessionOwner session, AreaAiHost? ai, Func<SessionCritterCombat?> combat, string id, LifeOutcome? life)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (life is null || id == AiSchedulerRules.Pc || ai is null || !session.QueryCompanion(id).LedByPc || combat() is not { } follower || session.QueryLife(follower.Target).View is not { } view) return null;
        // ARC-AI-1638: the hit points before and after are the outcome's own (maximum minus the state's damage), so a second step queued in the same frame does not skew the first one's ratios.
        var max = view.Status.MaxHitPoints;
        return ai.Hurt(id, max - life.Before.HitPointDamage, max - life.After.HitPointDamage, max, life.Events.HasFlag(LifeEvents.Died));
    }

    /// <summary>ARC-DEV-243 (S14g, GT196): a script's heal of hit points (75) of the PC or an NPC of the shown map by the session's heal (no resurrection: a dead critter does nothing); an amount of 0 or less does nothing.</summary>
    public string HealHitPoints(string victim, int amount)
    {
        if (live.Session is not { } session) return "no session";
        if (amount <= 0) return "nothing to heal";
        if (TargetOf(victim) is not { } who) return "no combat values";
        var healed = session.Heal(session.Version, who, new LifeHeal { HitPoints = amount });
        live.Trace($"ARC-DEV-243 script-heal-hp victim={victim} amount={amount} disposition={healed.Disposition} failure={healed.Failure} events={healed.Outcome?.Events}");
        live.LifeChanged();
        return Healed(healed);
    }

    /// <summary>ARC-SCRIPT-1481 (VT2, VT3): a script's heal of fatigue (the hero's; an NPC's goes through <see cref="HealFatigue"/>) and of poison of the PC (the scheduler id) or an NPC of the shown map by the session's heal: the fatigue damage and the
    /// poison level fall by the amounts to 0 at most (the heal applier's poison write, 0x4B5DF4, is the stat setter's, as heal poison's 0x44A77E: the poison timer event follows the level).</summary>
    public string HealLife(string victim, int fatigue, int poison)
    {
        if (live.Session is not { } session) return "no session";
        if (TargetOf(victim) is not { } who) return "no combat values";
        // ARC-SCRIPT-1593 (VT3): a negative heal poison amount raises the level by its size (the setter takes the level minus the amount).
        var healed = poison < 0 ? session.RaisePoisonLevel(session.Version, who, -(long)poison) : session.Heal(session.Version, who, new LifeHeal { Fatigue = fatigue, Poison = poison });
        live.Trace($"ARC-SCRIPT-1481 script-heal-life victim={victim} fatigue={fatigue} poison={poison} disposition={healed.Disposition} failure={healed.Failure} events={healed.Outcome?.Events}");
        live.LifeChanged();
        return Healed(healed);
    }

    private static string Healed(SessionLifeResult healed) => healed.Disposition == GameSessionDisposition.Rejected ? $"not healed: {healed.Failure}"
        : healed.Outcome is { } done && done.Events.HasFlag(LifeEvents.AlreadyDead) ? "nothing healed: dead" : "healed";

    /// <summary>ARC-SCRIPT-1481 (VT1, VT2, VT5): the vitals of an NPC of the shown map (current and maximum hit points and fatigue, the poison level) from the session's life of its combat values; null without them.</summary>
    public AreaScriptVitals? Vitals(string npc)
    {
        if (live.Session is not { } session || live.NpcCombat(npc)?.Target is not { } target) return null;
        return session.QueryLife(target).View is { } life
            ? new(life.Status.HitPoints, life.Status.MaxHitPoints, life.Status.Fatigue, life.Status.MaxFatigue, life.Record.State.PoisonLevel) : null;
    }

    /// <summary>ARC-SCRIPT-2506 (TI5, F3, 0x43D530): sets the critter a script's transform made to the old NPC's hit-point and fatigue percentages: the new critter is synced into the hosts first, its maxima come from its own life facts and the
    /// damage (<see cref="AreaUseScriptHost.TransformDamage"/>) goes through the session's life step as a plain packet (no resistance, no script, no floater). False when the critter has no combat values or the session refuses.</summary>
    public bool CarryTransformVitals(GameSessionOwner session, string entity, int hitPointPercent, int fatiguePercent)
    {
        ArgumentNullException.ThrowIfNull(session);
        live.SyncCreated(session);
        if (live.NpcCombat(entity)?.Target is not { } target || session.QueryLife(target).View is not { } life) return false;
        var (hitPoints, fatigue) = AreaUseScriptHost.TransformDamage(hitPointPercent, life.Status.MaxHitPoints, fatiguePercent, life.Status.MaxFatigue);
        var hit = session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = hitPoints, Fatigue = fatigue });
        live.Trace($"ARC-SCRIPT-2506 transform-vitals entity={entity} hp%={hitPointPercent} fatigue%={fatiguePercent} damage={hitPoints}/{fatigue} disposition={hit.Disposition} failure={hit.Failure}");
        return hit.Disposition != GameSessionDisposition.Rejected;
    }
}
