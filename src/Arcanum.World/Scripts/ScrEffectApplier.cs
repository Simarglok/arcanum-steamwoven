using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-3525 (slice 2a of epic #3523): the one applier of a script run's session-state effects (global flags, stores, story and quest
/// requests, newspaper queue, deferred calls; sound-scheme requests stay in the hosts), shared by the use host (<see cref="AreaUseScriptHost"/>) and the dialog
/// host (<see cref="AreaScriptHost"/>), so the two cannot drift apart. The steps keep the original's apply-as-it-goes order: a step that fails
/// leaves the earlier steps applied and stops the later ones. Each method returns null on success, else the reason the session refused.
/// </summary>
internal static class ScrEffectApplier
{
    /// <summary>
    /// ARC-SCRIPT-3587: the actions whose effects the use host applies that a host which hands its run to it (<see cref="AreaUseScriptHost.ApplyThrownRun"/>) admits: sounds, readings, fades, end game, creations, the sector and generator toggles,
    /// ammunition units, auto level schemes, schematic windows, use item with skill, teleports, lines, float lines, eye candies and every object-state action (<see cref="SessionItemScripts.HandedUpObjectActions"/>, toggle state, change art number, rename).
    /// </summary>
    public static IReadOnlyList<int> HostEffectActions { get; } =
    [
        ScrCatalogue.Action.PlaySound, ScrCatalogue.Action.PlaySoundOn, ScrCatalogue.Action.PlaySoundScheme, ScrCatalogue.Action.ShowBook, ScrCatalogue.Action.ShowPicture, ScrCatalogue.Action.ShowPlaque,
        ScrCatalogue.Action.Fade, ScrCatalogue.Action.EndGame, ScrCatalogue.Action.CreateObject, ScrCatalogue.Action.ToggleSectorBlocked, ScrCatalogue.Action.ToggleMonsterGenerator, ScrCatalogue.Action.UseAmmoUnits,
        ScrCatalogue.Action.SetAutoLevelScheme, ScrCatalogue.Action.StartSchematicUi, ScrCatalogue.Action.UseItemWithSkill, ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport,
        ScrCatalogue.Action.PrintLine, ScrCatalogue.Action.FloatLine, ScrCatalogue.Action.PlayScriptEyeCandy, ScrCatalogue.Action.PlaySpellEyeCandy, ScrCatalogue.Action.StopScriptEyeCandy,
        ScrCatalogue.Action.ToggleState, ScrCatalogue.Action.ChangeArtNumber, ScrCatalogue.Action.Rename, .. SessionItemScripts.HandedUpObjectActions,
    ];

    /// <summary>Global flags, global variables and the hero's variables and flags, story state and quest/area/rumor/reputation requests, newspaper queue, in action order.</summary>
    public static string? ApplyState(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, Action<SessionExperienceAward> award,
        Func<SessionBlessingKind, int, SessionEffectDefinition?>? blessingEffect, Func<ScrObjectRef, int, int, bool>? adjustOther,
        Func<ScrObjectRef, SessionQuestState, bool>? questGiver = null)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects);
        foreach (var write in effects.GlobalFlags)
        {
            var flags = session.Flags;
            var receipt = flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(write.Index), write.Value));
            if (receipt.Disposition is not (GlobalFlagWriteDisposition.Applied or GlobalFlagWriteDisposition.NoChange)) return "a global flag write was rejected";
        }
        // ARC-DEV-100: the global variables and the hero's variables and flags.
        if (!session.ApplyScriptStores(effects)) return "the session refused the stores";
        // ARC-SCRIPT-019: the story-state number and the quest, area, rumor and reputation requests, for the PC.
        if (!AreaScriptStory.Apply(session, effects, isPc, award, blessingEffect, adjustOther, questGiver)) return "the session refused the story step";
        // ARC-SCRIPT-1764 (NP9): the queue newspaper requests, in action order, by the rule of the original's queue (0x4BF140).
        if (!AreaScriptNewspaper.Queue(session, effects)) return "the session refused the newspaper request";
        return null;
    }

    /// <summary>ARC-SCRIPT-3717 (WE1, 0x4E9F70, 0x4EA100): the add effect and remove effect requests in action order: the PC's on the hero's list, another critter's on its list through <paramref name="npc"/>'s life target; an add takes the rule
    /// <paramref name="definition"/> answers and the request's cause, a removal takes the first entry of the number (none left: nothing).</summary>
    public static string? ApplyEffectChanges(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, Func<int, SessionEffectDefinition?> definition, Func<ScrObjectRef, SessionLifeTarget?> npc)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects);
        foreach (var change in effects.EffectChanges)
        {
            var pc = isPc(change.Object);
            var target = pc ? null : npc(change.Object);
            if (!pc && target is null) return "an effect names a critter without a life target";
            SessionEffectResult result;
            if (change.Change == ScrEffectChange.Add)
            {
                if (definition(change.Effect) is not { } rule) return "an effect has no rule";
                var cause = (Arcanum.Simulation.Character.EffectCause)change.Cause;
                result = pc ? session.AddHeroEffect(session.Version, rule, cause) : session.AddNpcEffect(session.Version, target!, rule, cause);
            }
            else result = pc ? session.RemoveHeroEffect(session.Version, change.Effect) : session.RemoveNpcEffect(session.Version, target!, change.Effect);
            if (result.Disposition == GameSessionDisposition.Rejected) return "the session refused an effect change";
        }
        return null;
    }

    /// <summary>Deferred-call requests (schedule and remove) go to the session's queue in action order; a refused request stops the later steps.</summary>
    public static string? ApplyCalls(GameSessionOwner session, ScrEffects effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return ApplyCalls(session, effects.Calls);
    }

    public static string? ApplyCalls(GameSessionOwner session, IReadOnlyList<ScrCallRequest> calls)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(calls);
        foreach (var request in calls)
        {
            var queued = request.Kind == ScrCallKind.Schedule
                ? session.ScheduleScriptCall(session.Version, new(request.Script, request.Line, AreaScriptHost.Role(request.Triggerer), AreaScriptHost.Role(request.Attachee)), request.DelayMs)
                : session.RemoveScriptCall(session.Version, request.Script, AreaScriptHost.Role(request.Attachee));
            if (queued.Disposition == GameSessionDisposition.Rejected) return "the session rejected a queued request";
        }
        return null;
    }

    /// <summary>
    /// ARC-SCRIPT-3565 (slice 2f of epic #3523): each use ammunition units request (135) in action order. The original ignores the answer of the unit use: a holder with too few units loses none and
    /// the script goes on, and so it does for an object the session holds no ammunition for (not the hero, not an NPC it lists): nothing is spent. Only a session limit (the record budget, the revision) stops the later steps, as a refused call request does.
    /// </summary>
    public static string? ApplyAmmo(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc);
        foreach (var use in effects.AmmoUses)
        {
            var holder = isPc(use.Holder) ? SessionAmmoHolder.Hero : new SessionAmmoHolder(use.Holder.Code);
            var spent = session.SpendAmmo(session.Version, holder, use.AmmoType, use.Count);
            if (spent.Disposition == GameSessionDisposition.Rejected
                && spent.Failure is GameSessionFailure.BudgetExceeded or GameSessionFailure.RevisionExhausted) return "the budget or revision of the session ran out";
        }
        return null;
    }

    /// <summary>
    /// ARC-SCRIPT-016, ARC-SCRIPT-3565: each set auto level scheme request in action order: the PC's own scheme, or an NPC's record with the sheet <paramref name="npc"/> reads from its map data; any other
    /// object is ignored (0x4A6D90). A number the session refuses (outside 0..199, a documented deviation) or a PC without a hero changes nothing and stops nothing, as the original's run goes on; a session
    /// that cannot take the change (the record budget, the revision) stops the later steps, as a refused call request does.
    /// </summary>
    public static string? ApplySchemes(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, Func<ScrObjectRef, SessionNpcAdvancement?> npc)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc); ArgumentNullException.ThrowIfNull(npc);
        foreach (var request in effects.Schemes)
        {
            var target = isPc(request.Object) ? SessionSchemeTarget.Hero : npc(request.Object) is { } sheet ? SessionSchemeTarget.ForNpc(sheet) : null;
            if (target is not null && AreaScriptHost.SchemeRefusalStops(session.SetAutoLevelScheme(session.Version, target, request.Scheme).Failure)) return "the auto-level scheme was refused";
        }
        return null;
    }

    /// <summary>
    /// ARC-TECHNOLOGY-005 (SW8, TC2 both fixed), ARC-SCRIPT-3565: each start schematic UI request (129) in action order, resolved now (<see cref="AreaScriptHost.ResolveSchematic"/>) and left for the viewer; it changes no session state, so it neither stops nor is stopped by a later step.
    /// </summary>
    public static void ApplySchematics(ScrEffects effects, Func<ScrObjectRef, bool> isPc, Func<ScrObjectRef, ScrObjectRef?> pcLeader, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc); ArgumentNullException.ThrowIfNull(pcLeader); ArgumentNullException.ThrowIfNull(outputs);
        foreach (var request in effects.Schematics)
        {
            var pc = isPc(request.Object);
            if (AreaScriptHost.ResolveSchematic(request.Object, pc, pc ? null : pcLeader(request.Object)) is { } open) outputs.Schematics.Add(open);
        }
    }

    /// <summary>
    /// ARC-SCRIPT-2752 (SX3), ARC-SCRIPT-3565: each use item with skill request (79) in action order through <paramref name="start"/> (the shown map's use host, which planned it, starts the goal); the original ignores the starter's answer.
    /// </summary>
    public static void ApplySkillUses(ScrEffects effects, Action<ScrSkillUse> start)
    {
        ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(start);
        foreach (var use in effects.SkillUses) start(use);
    }

    /// <summary>
    /// ARC-SCRIPT-3565 (E3, 0x441980): the run's own attachee, a trap object whose script became 0, is destroyed through <paramref name="destroy"/> (the use host's object destroy, 0x43CCA0: its destroy point first); the run keeps no writeback.
    /// </summary>
    public static bool ApplyTrapDestroy(ScrObjectRef trap, Func<ScrObjectRef, bool> destroy)
    {
        ArgumentNullException.ThrowIfNull(destroy);
        return destroy(trap);
    }

    /// <summary>
    /// Sound requests in action order (no point, PC or conversation gate in the original, ARC-SCRIPT-3561): a scheme pair is the session's request (the session drops
    /// it when sound is locked, as the original does, or refuses a negative id: nothing changes and nothing stops); every other sound waits in <paramref name="outputs"/> for the viewer.
    /// </summary>
    public static void ApplySounds(GameSessionOwner session, ScrEffects effects, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(outputs);
        foreach (var sound in effects.Sounds)
            if (sound.Kind == ScrSoundKind.Scheme) session.PlaySoundScheme(session.Version, sound.Id, sound.Ambient);
            else outputs.Sounds.Add(sound);
    }

    /// <summary>
    /// Readings, fades and end game of a run (ARC-UI-049, ARC-SCRIPT-1241, ARC-RENDER-1171; actions 64/65, 103, 132 carry no point gate, ARC-SCRIPT-3561): a reading goes to the viewer only
    /// when the PC is its viewer; each fade's clock jump is the session's, its movie waits for the viewer, and a fade without a movie plays its sound as an effect sound; the end-game
    /// request is kept even when a later clock jump is refused (the original runs 132 inline). False when the session's clock refused a jump: the later steps stop, the earlier stay.
    /// </summary>
    public static bool ApplyShow(GameSessionOwner session, ScrEffects effects, Func<ScrObjectRef, bool> isPc, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(effects); ArgumentNullException.ThrowIfNull(isPc); ArgumentNullException.ThrowIfNull(outputs);
        foreach (var request in effects.Readings)
            if (isPc(request.Viewer)) outputs.Readings.Add(request);
        outputs.FadeClears += effects.Fades.Count;
        var fadesApplied = true;
        foreach (var fade in effects.Fades)
            if (!(fadesApplied = JumpFade(session, fade, outputs))) break;
        if (effects.Slides.Any(request => request.Kind == ScrSlideKind.EndGame)) outputs.EndGame = true;
        return fadesApplied;
    }

    /// <summary>ARC-SCRIPT-4092 (ledger IAD1): one fade applied inside its action: the clock jump and what the viewer shows or plays. False when the session's clock refuses the jump
    /// (nothing is then kept: the fade stays the run's to apply).</summary>
    public static bool ApplyFadeAtAction(GameSessionOwner session, ScrFade fade, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(outputs);
        if (!JumpFade(session, fade, outputs)) return false;
        outputs.FadeClears++;
        return true;
    }

    private static bool JumpFade(GameSessionOwner session, ScrFade fade, ScrEffectOutputs outputs)
    {
        if (AreaScriptFades.Apply(session, fade) is not { } applied) return false;
        if (applied.HasContent) { if (applied.Movie != 0) outputs.Fades.Add(applied); else outputs.Sounds.Add(new(ScrSoundKind.Effect, applied.Sound)); }
        return true;
    }

    /// <summary>
    /// ARC-SCRIPT-3567, ARC-SCRIPT-3586: what is left to apply of a committed item run the session handed up (<see cref="GameSessionOwner.TakeItemScriptHandUps"/>), by the steps above and below in the use host's order: ammunition units, sounds,
    /// auto-level schemes, schematic windows, readings, fades and end game, creations (through <paramref name="create"/>, which answers false when the host or the session cannot make one) and the sector toggles of the run's map (the session
    /// applied the generator toggles itself), then the object states, (ARC-SCRIPT-3598) the use item with skill requests (<see cref="ApplySkillUses"/>, each through <paramref name="skillUse"/>, which checks and starts it) and the teleports
    /// (<paramref name="teleports"/> records them). Null on success, else the first reason; a refused ammunition, scheme, fade or toggle stops the later steps, the earlier stay, except that the sector toggles are applied after a creation that fails too,
    /// and a refused creation, object state or skill use stops nothing after it.
    /// </summary>
    public static string? ApplyItemHandUp(GameSessionOwner session, SessionItemScriptHandUp handUp, Func<ScrObjectRef, bool> isPc, Func<ScrObjectRef, ScrObjectRef?> pcLeader,
        Func<ScrObjectRef, SessionNpcAdvancement?> npc, Func<ScrEffects, bool> create, Func<IReadOnlyList<ScrObjectStateRequest>, string?> objectStates, Func<ScrSkillUse, string?> skillUse, Func<IReadOnlyList<ScrTeleport>, string?> teleports, ScrEffectOutputs outputs)
    {
        ArgumentNullException.ThrowIfNull(handUp); ArgumentNullException.ThrowIfNull(create); ArgumentNullException.ThrowIfNull(skillUse); ArgumentNullException.ThrowIfNull(teleports);
        var effects = handUp.Effects;
        if (ApplyAmmo(session, effects, isPc) is { } ammo) return ammo;
        ApplySounds(session, effects, outputs);
        if (ApplySchemes(session, effects, isPc, npc) is { } scheme) return scheme;
        ApplySchematics(effects, isPc, pcLeader, outputs);
        if (!ApplyShow(session, effects, isPc, outputs)) return "the session's clock refused a fade";
        // A creation that cannot be made any more (the shown map or a budget changed since the move) stops no toggle: the original ignores the create's answer, and later moves planned over these toggles.
        var made = create(effects);
        if (!ApplyWorldChanges(session, effects, handUp.Map, generators: false)) return "the session refused a sector toggle";
        // ARC-SCRIPT-3597: the object-state requests the session planned nothing for, after the creations and toggles as in a use run.
        var left = handUp.ObjectStates.Count > 0 ? objectStates(handUp.ObjectStates) : null;
        // ARC-SCRIPT-3598: the skill uses and then the teleports, as a use run starts them after its other effects; the original ignores the starter's answer and only records a teleport.
        ApplySkillUses(effects, use => { var why = skillUse(use); left ??= why; });
        if (effects.Teleports.Count > 0 && teleports(effects.Teleports) is { } stayed) left ??= stayed;
        return left ?? (made ? null : "a create object was not made");
    }

    /// <summary>
    /// ARC-SCRIPT-3562: the weights, script arrays and no-drop flags of the prototypes an item a script creates reads until its first write (ARC-DEV-097, MIG8 SA4); not saved, so attached before the creations.
    /// </summary>
    public static void AttachCreationData(GameSessionOwner session, AreaScriptWorld world)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(world);
        session.AttachItemWeights(prototype => world.Item(prototype - AreaPrototypeItems.PrototypeOffset)?.Weight);
        session.AttachItemScripts(prototype => world.Item(prototype - AreaPrototypeItems.PrototypeOffset)?.Scripts);
        session.AttachItemNoDrop(prototype => world.Item(prototype - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
    }

    /// <summary>
    /// ARC-WORLD-081, ARC-DEV-371 (PG1): each create object in action order, next to the object it names on the shown map: an item prototype adds its item to the ground, a critter prototype makes a critter on the same tile search; the
    /// action ignores the result, so only a session rejection stops the later steps (false). A run with creations and no shown map is refused by the callers' check beforehand.
    /// </summary>
    public static bool ApplyCreations(GameSessionOwner session, ScrEffects effects, ScrCreationHost? host)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return ApplyCreations(session, effects.Creations, host);
    }

    /// <summary>ARC-SCRIPT-4358: the same creation step over a list of requests (one create object applied at its line, or a run's).</summary>
    public static bool ApplyCreations(GameSessionOwner session, IReadOnlyList<ScrCreateRequest> creations, ScrCreationHost? host)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(creations);
        if (creations.Count == 0) return true;
        if (host is null) return false;
        var world = host.World;
        foreach (var request in creations)
        {
            if (world.Item(request.Prototype) is null)
            {
                var made = session.CreateCritterNear(session.Version, request.Prototype + AreaPrototypeItems.PrototypeOffset, new SessionMapId(host.ShownMap), host.Place(request.Near)!.Value,
                    world.DropMap()!, host.OwnerOf(request.Near));
                host.Made(new(request.Prototype, request.Near, new(made.Disposition, made.Failure, made.Object?.Entity, null, made.Version)) { Critter = made.Object?.Entity, Cell = made.Object?.Cell });
                if (made.Disposition == GameSessionDisposition.Rejected) return false;
                if (made.Object is { } critter) world.CritterMade(critter.Entity);
                continue;
            }
            var item = world.Item(request.Prototype)!;
            var result = session.CreateGroundItem(session.Version, item.Kind, new SessionMapId(host.ShownMap), host.Place(request.Near)!.Value, world.DropMap()!, host.OwnerOf(request.Near));
            host.Made(new(request.Prototype, request.Near, result));
            if (result.Disposition == GameSessionDisposition.Rejected) return false;
        }
        return true;
    }

    /// <summary>
    /// ARC-SCRIPT-3563 (slice 2d of epic #3523): the object-state requests of a run in action order, each through the host's <paramref name="apply"/> (the use host's one per-request path, which the dialog host reaches too); a request the session
    /// refuses stops the later ones (false) and leaves the earlier applied, as the original applies as it goes. <paramref name="skip"/> leaves out the requests an earlier step already applied (a transform in a talk run).
    /// </summary>
    public static bool ApplyObjectStates(ScrEffects effects, Func<ScrObjectStateRequest, bool> apply, int skip = 0)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return ApplyObjectStates(effects.ObjectStates, apply, skip);
    }

    /// <summary>
    /// ARC-SCRIPT-3915 (slice 3d of epic #3523, ledger TI5, TZ2): the object-state requests of a run with a transform (40), in action order: the requests before it through <paramref name="apply"/>, the transform through <paramref name="transform"/>
    /// (which answers the made object, or null when it could not be made: the later steps stop, the earlier stay), and every later request that names the made object (the interpreter's placeholder, <see cref="ScrTransformedObject"/>), rebound to it,
    /// through <paramref name="applyMade"/>, which can plan it only now that the object exists. The other requests go through <paramref name="apply"/>.
    /// </summary>
    public static bool ApplyTransformingStates(IReadOnlyList<ScrObjectStateRequest> states, Func<ScrObjectStateRequest, bool> apply, Func<ScrObjectStateRequest, ScrObjectRef?> transform, Func<ScrObjectStateRequest, bool> applyMade)
    {
        ArgumentNullException.ThrowIfNull(states); ArgumentNullException.ThrowIfNull(apply); ArgumentNullException.ThrowIfNull(transform); ArgumentNullException.ThrowIfNull(applyMade);
        (ScrObjectRef Placeholder, ScrObjectRef Made)? bound = null;
        foreach (var request in states)
        {
            if (request.Change == ScrObjectStateChange.Transform && bound is null)
            {
                if (transform(request) is not { } made) return false;
                bound = (ScrTransformedObject.Placeholder(request.Object.Map, 1), made);
            }
            else if (bound is { } to && (request.Object == to.Placeholder || request.Other == to.Placeholder))
            {
                if (!applyMade(request with { Object = request.Object == to.Placeholder ? to.Made : request.Object, Other = request.Other == to.Placeholder ? to.Made : request.Other })) return false;
            }
            else if (!apply(request)) return false;
        }
        return true;
    }

    /// <summary>ARC-SCRIPT-3597: the same over a list of requests (those a committed item run handed up).</summary>
    public static bool ApplyObjectStates(IReadOnlyList<ScrObjectStateRequest> states, Func<ScrObjectStateRequest, bool> apply, int skip = 0)
    {
        ArgumentNullException.ThrowIfNull(states); ArgumentNullException.ThrowIfNull(apply);
        for (var i = skip; i < states.Count; i++)
            if (!apply(states[i])) return false;
        return true;
    }

    /// <summary>ARC-SCRIPT-3929 (0x4488E8, 0x45D900): a script's kill (58) of the PC, a death with no killer through the session's life step; the shown hero's dying animation and death event
    /// follow from the session's life state, as after any other death. <paramref name="killed"/> is told the life step (ARC-UI-5915: its damage floats). False when the session rejects it.</summary>
    public static bool KillHero(GameSessionOwner session, Action<SessionLifeResult>? killed = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var result = session.Kill(session.Version, SessionLifeTarget.Hero);
        killed?.Invoke(result);
        return result.Disposition != GameSessionDisposition.Rejected;
    }

    /// <summary>ARC-SCRIPT-1164 (WO5, WO9): the sector and generator toggles, each to the state the run left it in; a session rejection stops the later steps (false).</summary>
    public static bool ApplyWorldChanges(GameSessionOwner session, ScrEffects effects, int shownMap, bool generators = true)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return ApplyWorldChanges(session, effects.WorldChanges, shownMap, generators);
    }

    public static bool ApplyWorldChanges(GameSessionOwner session, IReadOnlyList<ScrWorldRequest> changes, int shownMap, bool generators = true)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(changes);
        foreach (var change in changes)
        {
            if (change.Change == ScrWorldChange.SectorBlocked)
            {
                if (session.SetSectorBlocked(session.Version, new SessionMapId(shownMap), change.A, change.B, change.Blocked).Disposition == GameSessionDisposition.Rejected) return false;
            }
            else if (generators && session.QueryGeneratorSlot(change.A) is { } slot && slot.Blocked != change.Blocked
                && session.ToggleGeneratorBlock(session.Version, change.A).Disposition == GameSessionDisposition.Rejected) return false;
        }
        return true;
    }
}

/// <summary>ARC-SCRIPT-3562: what a host gives the shared creation step: its shown map, the world's prototypes, the place and drop owner of the object a creation names, and where the made creation is recorded.</summary>
internal sealed record ScrCreationHost(int ShownMap, AreaScriptWorld World, Func<ScrObjectRef, CellCoord?> Place, Func<ScrObjectRef, DropOwner> OwnerOf, Action<AreaScriptCreation> Made);
