using Arcanum.Data.Area;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4420: what a cast host of a shown map is wired to. Every member is required, so the viewer and the headless quest kit each say what they give it; a null is "this host has none".
/// </summary>
public sealed record AreaSpellCasterHooks
{
    /// <summary>The combat world of the shown map: the host's own life steps and the goals of the casts a component starts play in it.</summary>
    public required ISessionCombatWorld Combat { get; init; }
    /// <summary>The shown map's AI host as of now (null while none is built).</summary>
    public required Func<AreaAiHost?> Ai { get; init; }
    /// <summary>The victim's taking-damage script (point 0x17) before a script's damage.</summary>
    public required Func<string, string?, bool>? TakingDamage { get; init; }
    /// <summary>A dead target's raise script (point 0x12) before a Heal that raises.</summary>
    public required Func<string, string?, bool>? RaiseScript { get; init; }
    /// <summary>The Use component: the target runs its own use script.</summary>
    public required Func<string, bool>? UseObject { get; init; }
    /// <summary>The violence filter a hit's blood reads.</summary>
    public required Func<bool>? ViolenceFilter { get; init; }
    /// <summary>A spell's, trap's or burn's damage step as it lands.</summary>
    public required Action<SessionSpellDamageStep>? DamageStepApplied { get; init; }
    /// <summary>The end of a spell's damage step (<see cref="SessionSpellCaster.DamageStepEnded"/>): the hero's weapon switch after a spell took its weapon.</summary>
    public required Action<SessionSpellDamageStep>? DamageStepEnded { get; init; }
    /// <summary>A trap's shot flies as a projectile.</summary>
    public required Func<SessionTrapShotLaunch, bool>? LaunchTrapShot { get; init; }
    /// <summary>A native trap run begins (<see cref="SessionSpellCaster.TrapFires"/>).</summary>
    public required Action<SessionTrapFiring>? TrapFires { get; init; }
    /// <summary>A victim of the run was handled (<see cref="SessionSpellCaster.TrapVictimHandled"/>).</summary>
    public required Action<SessionTrapFiring, string>? TrapVictimHandled { get; init; }
    /// <summary>The teleport types of the Movement component.</summary>
    public required ISpellTeleportHost? Teleport { get; init; }
    /// <summary>The rule of an effect number (the Effect component).</summary>
    public required Func<int, SessionEffectDefinition?>? EffectDefinitions { get; init; }
    /// <summary>The item script host (the TraitIdx rewield).</summary>
    public required Func<ISessionItemScriptHost?>? ItemScripts { get; init; }
    /// <summary>The module's prototype reader as of now (null while none is open): the death charges of our own creatures.</summary>
    public required Func<Func<int, Arcanum.Data.Characters.PrototypeFile>?> Prototypes { get; init; }
    /// <summary>Gives the host what the Summon component needs on this map.</summary>
    public required Action<SessionSpellCaster>? Summon { get; init; }
}

/// <summary>ARC-DEV-4420: the wiring of a shown map's cast host, written once for the viewer (<c>SpellCasterNow</c>) and the headless quest kit.</summary>
public static class AreaSpellCasterHost
{
    /// <summary>ARC-DEV-4766: the effect definitions a spell's Effect component asks for, from the hero's effect tables (<c>effect.mes</c>, the module's <c>gameeffect.mes</c>); a rule the session refuses is none.</summary>
    public static SessionEffectDefinition? EffectDefinition(Func<int, Arcanum.Data.Characters.EffectRule?>? rules, int number)
    {
        try { return rules?.Invoke(number) is { } rule ? SessionEffectDefinition.FromRule(rule) : null; }
        catch (ArgumentException) { return null; }
    }

    /// <summary>ARC-WORLD-5360: gives the session the rules of the effects its NPCs' data stores (<see cref="GameSessionOwner.NpcEffectRules"/>), from the same tables; none without them. Not saved: every new, loaded or carried session gets it before its first change.</summary>
    public static void AttachNpcEffectRules(GameSessionOwner session, Func<int, Arcanum.Data.Characters.EffectRule?>? rules)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.NpcEffectRules = rules is null ? null : number => EffectDefinition(rules, number);
    }

    public static void Wire(SessionSpellCaster caster, AreaSpellCasterHooks hooks)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(hooks);
        var ai = hooks.Ai;
        // ARC-UI-031: the host's own life steps (a spell's damage, a payment's fatigue, its passes) fire the worn items' spells.
        caster.ItemTriggers = new SessionItemTriggers(caster, hooks.Combat);
        // ARC-MAGIC-049 (E4-e): the goals of the casts a Cast component starts (goal 73) play in the same combat world (the action points of a turn-based round).
        caster.CastCombat = hooks.Combat;
        caster.TakingDamage = hooks.TakingDamage; // ARC-DEV-254
        caster.ViolenceFilter = hooks.ViolenceFilter; // ARC-RENDER-1794 (OH2)
        caster.RaiseScript = hooks.RaiseScript; // ARC-MAGIC-1167 (MA-10)
        caster.DamageStepApplied = hooks.DamageStepApplied; // ARC-AI-1680: the follower's near-death line (0x4AEAB0), as the damage step 0x4B4390 asks it
        caster.DamageStepEnded = hooks.DamageStepEnded; // the tail of 0x4B4390 asks 0x4B83E0
        caster.UseObject = hooks.UseObject; // ARC-MAGIC-048 (E4-c)
        // ARC-DEV-281 (B08): an aggressive spell tells the AI of its target that the caster attacked it (the attack event), before the damage lands.
        caster.AiNotice = (attacker, victim) => ai()?.SpellAttacked(attacker, victim);
        // ARC-DEV-292: and a damage that took effect on an NPC gives it its immediate AI pass (0x4B52FC), after the life step.
        caster.AiStruck = victim => ai()?.Struck(victim);
        // ARC-AI-2402: a worn mana store drained to 0 drops the payer's slot of the AI list cache (0x4CCC40), as the original's payment does.
        caster.ManaStoreEmptied = (payer, item) => ai()?.ManaStoreEmptied(payer, item);
        caster.LaunchTrapShot = hooks.LaunchTrapShot; // ARC-TECHNOLOGY-1635 (TT15)
        caster.TrapFires = hooks.TrapFires;
        caster.TrapVictimHandled = hooks.TrapVictimHandled;
        // ARC-MAGIC-035 (MA-4): the social and AI flags (charm and mind control's reactions and peace, fear's flight) run through the AI host.
        caster.Social = new AreaSpellSocial(ai);
        caster.Teleport = hooks.Teleport; // ARC-MAGIC-038
        caster.EffectDefinitions = hooks.EffectDefinitions; // ARC-DEV-303 (EF9)
        caster.ItemScripts = hooks.ItemScripts; // ARC-MAGIC-1644
        Func<int, SessionDeathCharge?> charges = prototype => AreaDeathCharges.Of(hooks.Prototypes(), prototype);
        caster.DeathCharges = () => hooks.Prototypes() is null ? null : charges;
        hooks.Summon?.Invoke(caster); // ARC-DEV-352 (E1-b)
    }

    /// <summary>
    /// ARC-DEV-352 (EC11, EC14): a run that can only be waiting for an eye candy callback no overlay run will give (its runs were given up with a map or window, cut from a save, or nothing draws) is called
    /// back after two calls without one. <paramref name="awaited"/> says an overlay run still holds the callback; <paramref name="frames"/> is the caller's count per run, kept between frames.
    /// Returns whether a callback acted (the cast log has new entries).
    /// </summary>
    public static bool CallOrphans(SessionSpellCaster caster, GameSessionOwner session, Func<int, bool> awaited, Dictionary<int, int> frames, Action<int, int, SessionSpellRunResult?>? called = null)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(awaited);
        ArgumentNullException.ThrowIfNull(frames);
        var acted = false;
        foreach (var run in session.QuerySpellRuns().Runs.Select(r => r.Id).ToArray())
        {
            if (caster.AwaitedCallback(run) is not { } phase || awaited(run)) { frames.Remove(run); continue; }
            var seen = frames[run] = frames.GetValueOrDefault(run) + 1;
            if (seen < 2) continue;
            frames.Remove(run);
            var result = caster.EyeCandyCallback(run, phase);
            acted |= result is not null;
            called?.Invoke(run, phase, result);
        }
        foreach (var gone in frames.Keys.Where(run => session.QuerySpellRuns()[run] is null).ToArray()) frames.Remove(gone);
        return acted;
    }

    /// <summary>
    /// Where the cast map finds the shown map's rows that are not on their map cell: the AI host's movers, a created critter on its creation cell until the host moves it (ARC-MAGIC-053), the hero's companions and (ARC-WORLD-5729) the <paramref name="fallen"/> the group no longer holds (<see cref="AreaInventoryHost.FallenHere"/>), each where it lies.
    /// </summary>
    public static Dictionary<AreaObjectKey, (long X, long Y)?> Placed(AreaAiHost? ai, int map, IEnumerable<(SessionCreatedObject Made, AreaObjectRecord Row)> created, AreaCompanionGroup? group,
        IReadOnlyList<(string Entity, AreaObjectRecord Row)>? fallen = null)
    {
        ArgumentNullException.ThrowIfNull(created);
        var placed = new Dictionary<AreaObjectKey, (long X, long Y)?>();
        if (ai is not null && ai.Scene.RuntimeMap == map)
            foreach (var mover in ai.Movers.All) placed[mover.Key] = (mover.Cell.X, mover.Cell.Y);
        foreach (var (made, row) in created) if (!placed.ContainsKey(row.Key)) placed[row.Key] = (made.Cell.X, made.Cell.Y);
        if (group is not null && group.Map.RuntimeMap == map) group.PlaceForCast(placed);
        foreach (var (_, row) in fallen ?? []) if (row is { WorldX: { } x, WorldY: { } y }) placed.TryAdd(row.Key, (x, y));
        return placed;
    }
}
