// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// ARC-SKILLS-1156 (ledger TT5): a new item of the basic prototype <paramref name="prototype"/> (a script's create-object number, as a disarmed trap's device
    /// is named; the world's item lookup adds the 20 of the file, <see cref="AreaPrototypeItems.ScriptItem"/>) in the hero's pack (<see cref="GameSessionOwner.CreateItemForHero"/>), with its prototype's weight, scripts and ammunition facts. Null when the world has
    /// no item data for the number.
    /// </summary>
    public InventoryMutationResult? GiveHeroPrototypeItem(int prototype, SessionInsertCheck insertCheck)
    {
        if (_world?.Item(prototype) is not { } item) return null;
        _session.AttachItemWeights(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Weight);
        _session.AttachItemScripts(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Scripts);
        _session.AttachItemNoDrop(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
        return _session.CreateItemForHero(_session.Version, item.Kind, insertCheck, ItemScripts, item.Ammo);
    }

    /// <summary>
    /// ARC-COMBAT-1878 (ledger TT5; 0x4BC7B0 → 0x4617F0): a new item of the prototype <paramref name="prototype"/> in the pack of the NPC <paramref name="npc"/> (<see cref="GameSessionOwner.AddItemToNpc"/>), as a follower's expert disarm makes the device for itself,
    /// with the same weight, script and no-drop facts as <see cref="GiveHeroPrototypeItem"/>. Null when the world has no item data for the number. <paramref name="insertCheck"/> is the check of the NPC's pack (the viewer passes its diagnostic one, which accepts any item). A pack that refuses (no room, the insert check) is the result's refusal; the original's device then stays at the NPC's feet (not modelled).
    /// </summary>
    public InventoryMutationResult? GiveNpcPrototypeItem(string npc, int prototype, SessionInsertCheck insertCheck)
    {
        ArgumentNullException.ThrowIfNull(npc);
        if (_world?.Item(prototype) is not { } item) return null;
        _session.AttachItemWeights(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Weight);
        _session.AttachItemScripts(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Scripts);
        _session.AttachItemNoDrop(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
        return _session.AddItemToNpc(_session.Version, npc, item.Kind, insertCheck, item.Ammo, ItemScripts);
    }

    /// <summary>ARC-SCRIPT-3526: a talk run's add effect and remove effect requests through the shared applier (<see cref="TalkStateRefusal"/> planned them).</summary>
    internal bool ApplyEffectChangesOfRun(ScrEffects effects) => ScrEffectApplier.ApplyEffectChanges(_session, effects, IsPc, EffectDefinition, NpcEffectTarget) is null;

    // ARC-SCRIPT-4217: the step of the last apply that failed, in the session's or the applier's words.
    private string? _applyRefused;

    /// <summary>ARC-SCRIPT-4217: the request the last planner refused (null when it planned none or knows no request).</summary>
    internal object? RefusedRequest { get; private set; }

    private bool ApplyFailed(string why) { _applyRefused = why; return false; }

    private bool Apply(ScrEffects effects, Func<ScrWriteback, bool> writeSlot)
    {
        // The effect rule of every blessing or curse the run adds is known before anything applies (a missing rule refuses the run whole).
        if (!AreaScriptStory.BlessingRulesResolve(_session, effects, IsPc, BlessingEffects)) return ApplyFailed("a blessing the rules do not resolve");
        // ARC-SCRIPT-3587: from here a failure leaves earlier steps applied.
        if (_thrown is { } thrown) thrown.Reached = true;
        if (ScrEffectApplier.ApplyState(_session, effects, IsPc, _awards.Add, BlessingEffects, AdjustNpcStat, QuestGiverReaction) is { } stateWhy) return ApplyFailed(stateWhy);
        // ARC-SCRIPT-3717 (WE1): the add effect and remove effect requests in action order (EffectChangeRefusal checked them).
        if (ScrEffectApplier.ApplyEffectChanges(_session, effects, IsPc, EffectDefinition, NpcEffectTarget) is { } effectWhy) return ApplyFailed(effectWhy);
        // ARC-SCRIPT-3565: ammunition units before the deferred calls, as the dialog host orders them.
        if (ScrEffectApplier.ApplyAmmo(_session, effects, IsPc) is { } ammoWhy) return ApplyFailed(ammoWhy);
        // Sounds are the shared applier's: scheme pairs go to the session, effect sounds wait for the viewer (ARC-SCRIPT-3561: the original gates no sound by point).
        ScrEffectApplier.ApplySounds(_session, effects, _outputs);
        if (ScrEffectApplier.ApplyCalls(_session, effects) is { } callsWhy) return ApplyFailed(callsWhy);
        // ARC-SCRIPT-3565: the auto-level schemes (an NPC of the shown map by its own sheet) and the schematic window requests.
        if (ScrEffectApplier.ApplySchemes(_session, effects, IsPc, obj => StandsHere(obj) ? AdvancementOf(obj) : null) is { } schemeWhy) return ApplyFailed(schemeWhy);
        ScrEffectApplier.ApplySchematics(effects, IsPc, obj => _session.QueryPcLeader(obj.Code) is not null || FollowsPc(obj) ? Pc : null, _outputs);
        // Readings, fades and the end game: the shared applier (ARC-UI-049, ARC-SCRIPT-1241, ARC-RENDER-1171).
        var fadesApplied = ScrEffectApplier.ApplyShow(_session, effects, IsPc, _outputs);
        if (!fadesApplied) return ApplyFailed("a fade the session refused");
        // ARC-WORLD-081, ARC-SCRIPT-3562: creations and the sector and generator toggles go through the shared applier (Creatable and ObjectStateRefusal checked them).
        if (!ApplyCreationsAndWorldChanges(effects)) return ApplyFailed("a creation or a world toggle the session refused");
        // ARC-WORLD-114: toggle state and kill in action order (ObjectStateRefusal checked them); ARC-SCRIPT-052: destroy and stop attacking; ARC-SCRIPT-3915: the transform and the requests on the made critter.
        if (!ApplyStatesOfRun(effects)) return ApplyFailed(RefusedRequest is ScrObjectStateRequest failed ? $"{failed.Change} of {failed.Object.Code} failed" : "an object-state change failed");
        // ARC-SCRIPT-046: the slots a called script's dialog action stored (an object's use slot), and (ARC-SCRIPT-047) the slots call-ex
        // runs changed, as map changes.
        foreach (var stored in effects.SlotWrites)
            if (IsThrownItemSlot(stored) ? !WriteThrownSlot(stored, _thrown!.Item, stored.Point, _thrown.LoadedAt(stored.Point))
                : stored.Attachee is not { } owner || !WriteObjectSlot(stored, owner))
            {
                RefusedRequest = stored;
                return ApplyFailed($"the slot of point {stored.Point} of {stored.Attachee?.Code ?? "no object"} could not be written");
            }
        // ARC-SCRIPT-2752 (SX3): the use-item-with-skill starter of each request in order, after the run's other effects (SkillUseRefusal checked them; a slot write that fails after it leaves the goal started); the original ignores the starter's answer, so a refusal of the gate or the table goes on.
        ScrEffectApplier.ApplySkillUses(effects, use => StartSkillUse(use));
        // ARC-SCRIPT-3565 (E3): a trap object whose script became 0 is destroyed in place of its writeback (TrapDestroyRefusal checked it).
        if (effects.DestroyTrapObject is { } trap) return ScrEffectApplier.ApplyTrapDestroy(trap, DestroyScenery) || ApplyFailed($"the trap object {trap.Code} could not be destroyed");
        // ARC-SCRIPT-3915 (TZ1, TZ9): after a transform the run's write-back goes to the old object: a destroyed one's is read by nothing (none is stored), one its destroy script kept takes it.
        if (effects.Writeback is { Attachee: { } old } && (_transforming?.Made is not null && AlreadyDestroyed(old)
            // ARC-SCRIPT-3941: a removed created critter keeps no slot.
            || SessionCreatedObject.KindOf(old.Code) == SessionCreatedKind.Critter && _session.QueryCreatedObject(old.Code) is null)) return true;
        // ARC-SCRIPT-1481: the item in use that the run destroyed keeps no slot (a counter raised after the destroy would be an orphan map change).
        if (_itemUse is { } gone && _session.IsItemDestroyed(gone.Code)) return true;
        return effects.Writeback is not { } writeback || writeSlot(writeback) || ApplyFailed($"the run's own slot of point {writeback.Point} could not be written");
    }

    // ARC-SCRIPT-3208: the planned NPC-line step of a float line with an action string, or null when this host cannot run it: the string holds more
    // than a reaction change, the speaker is no NPC of the shown map (the hero included: no installed use-host line floats one with a string), no AI
    // host is there, or the text is generated.
    private (DialogConversation Conversation, string Text)? PrepareFloatReaction(ScrFloatLine line, DlgDocument document)
    {
        var speaker = line.Speaker;
        if (_world?.ScriptReaction is not { } react || !StandsHere(speaker) || Row(speaker) is not { } row) return null;
        var ports = new AreaUseFloatPorts((value, set) => LastReaction = react(speaker.Code, value, set));
        var participants = new DialogParticipants(new DialogId(line.Script), AreaConversationState.PcParticipant, AreaConversationState.Npc(0));
        var request = new DialogConversationRequest(new DialogNodeId(line.Line), participants, new DialogScriptLine(0), AreaConversationProfile.Diagnostic.Pc,
            AreaDialogNames.For(_session, AreaConversationProfile.Diagnostic.Names, AreaDialogNames.NpcName(NpcName, row)));
        var conversation = DialogConversation.PrepareNpcLine(document, request, new DialogConversationPorts(ports, ports, _session.Flags, World: ports));
        return conversation.NpcLineChangesReactionsOnly && conversation.NpcLine is { } npc ? (conversation, npc.Text) : null;
    }

    private bool ReactsHere(ScrObjectStateRequest request) => _world?.ScriptReaction is not null && StandsHere(request.Object) && request.Other is { } who && IsPc(who);

    private void ApplyReaction(ScrObjectStateRequest request) =>
        LastReaction = _world!.ScriptReaction!(request.Object.Code, request.Value, request.Change == ScrObjectStateChange.SetReaction);

    /// <summary>ARC-SCRIPT-3563 (slice 2d of epic #3523): one object-state request of a run, applied as the use host applies it in action order (<see cref="ObjectStateRefusal"/> planned it); the dialog host's talk run hands every request but a transform to it through <see cref="AreaScriptHost.Apply"/>, so the two hosts cannot drift apart. False when the session refuses (the later requests do not apply).</summary>
    internal bool ApplyObjectState(ScrObjectStateRequest request)
    {
        if (_thrown is { } thrown && thrown.Owns(request)) return thrown.Apply(request);
        if (request.Change is ScrObjectStateChange.SetLockState or ScrObjectStateChange.ToggleOpenClosed or ScrObjectStateChange.CreateItem
            or ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed or ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.ToggleItemInventoryDisplay)
        {
            if (!ApplyWorldObject(request)) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.Kill && IsPc(request.Object)) return ScrEffectApplier.KillHero(_session);
        if (request.Change == ScrObjectStateChange.Kill) { if (!_world!.Kill!(Here(request.Object))) return false; return true; }
        // ARC-SCRIPT-3646 (ledger TZ4, 0x43CCA0): the thrown item that destroys itself leaves the ground and is deleted at the action; the hosts end its goal and spell runs.
        if (request.Change == ScrObjectStateChange.Destroy && _thrown is { } flying && flying.Item == request.Object)
        {
            if (_session.IsItemDestroyed(request.Object.Code)) return true;
            if (_session.DestroyLyingItem(_session.Version, request.Object.Code).Disposition == GameSessionDisposition.Rejected) return false;
            _world?.ObjectDestroyed?.Invoke(request.Object);
            return true;
        }
        if (request.Change == ScrObjectStateChange.Destroy)
        {
            // ARC-SCRIPT-1481 (VT6): the item being used goes out of the PC's list (0x43CCA0 through the session's used-item destruction).
            if (_itemUse is { } used && used.Equals(request.Object))
            {
                if (_session.IsItemDestroyed(used.Code)) return true;
                // ARC-DEV-1591 (VT8, exe read 2026-12-21: 0x43CCA0 only marks the object destroyed and takes it out of the holder, 0x461540 reads its complexity afterwards): the food script reads its power ratio (action 91) after its own destroy, so the complexity is kept for the rest of the run.
                _destroyedUseComplexity = (used, ComplexityOf(used));
                // ARC-SCRIPT-1590: an NPC's food leaves its own list (the item destruction 0x43CCA0, as its spent food does).
                var removed = _itemUser is { } eater ? _session.RemoveItemFromNpc(_session.Version, eater.Code, used.Code, ItemScripts) : _session.DestroyUsedItemWithLines(_session.Version, used.Code, ItemScripts);
                if (removed.Disposition == GameSessionDisposition.Rejected) return false;
                _removalMessages.AddRange(removed.Messages);
                return true;
            }
            // ARC-SCRIPT-2323 (KV6, 0x43CCA0): an item lying on the shown map is destroyed where it lies.
            if (LyingScriptItem(request.Object))
            {
                if (_session.IsItemDestroyed(request.Object.Code)) return true;
                if (_session.DestroyLyingItem(_session.Version, request.Object.Code).Disposition == GameSessionDisposition.Rejected) return false;
                _world?.ObjectDestroyed?.Invoke(request.Object);
                return true;
            }
            // ARC-SCRIPT-2501 (BS3): a scenery of the shown map; ARC-WORLD-2502: a container of it (its destroy point first, then the destroy with the drop of its invulnerable items).
            if (ShownScenery(request.Object) || ShownContainer(request.Object) || ShownTrapObject(request.Object))
            {
                if (!DestroyScenery(request.Object)) return false;
                return true;
            }
            // TD2: an NPC already destroyed is left as it is.
            if (AlreadyDestroyed(request.Object)) return true;
            // ARC-SCRIPT-3941: a created critter goes by the session's removal of it (installed: the first heartbeat 1525 of the critter 1528 makes, the heartbeat 1338).
            if (CreatedCritter(request.Object)) return RemoveCreatedCritter(request.Object, Place(request.Object));
            // ARC-WORLD-2493 (0x43CCA0 → 0x4639E0): the NPC's invulnerable items are dropped on its cell with the destroy; an NPC with no cell of its own is destroyed with its list.
            // ARC-SCRIPT-4119: a companion carried from another map is destroyed on the map that keeps its record, its items dropped where it stands.
            var kept = new SessionMapId(StateMap(request.Object));
            var away = CarriedFromAway(request.Object);
            // ARC-SCRIPT-2963 (0x43CCA0 at 0x43CD0E, TD2, CC1): the NPC's destroy point (2) runs before the leave and the drop; an answer 0 keeps the NPC, a run that did not apply destroys nothing on a guess. A companion's point runs too (the disband comes after it).
            if (!away && !_nesting.IsRunning(ScrPoint.Destroy, request.Object.Code))
            {
                switch (RunDestroyPointGate(request.Object, false))
                {
                    case DestroyPointFate.Failed: return false;
                    case DestroyPointFate.Kept: return true;
                }
                if (AlreadyDestroyed(request.Object)) return true;
            }
            var destroyed = Place(request.Object) is { } cell
                ? NotedRemoval(_session.DestroyMapNpc(_session.Version, kept, request.Object.Code, cell, scripts: ItemScripts, dropMap: DropMapOfCarried(request.Object)))
                : _session.ApplyChanges(_session.Version, null,
                    [new(kept, MapChangeKey.ForEntity(request.Object.Code, DestroyedProperty), 1)]);
            if (destroyed.Disposition == GameSessionDisposition.Rejected) return false;
            NpcDestroyed(away ? new(_shownMap, request.Object.Code) : request.Object);
            return true;
        }
        if (request.Change == ScrObjectStateChange.StopAttacking) { if (!StopAttacking(request.Object)) return false; return true; }
        if (request.Change == ScrObjectStateChange.PerformAnimation)
        {
            // GT155 has no type test and GT173 makes a non-critter art ignore the action; the PC and other maps are not modelled: such a target is left as it is, the run's other effects apply.
            if (StandsHere(request.Object)) LastAnimation = _world!.ScriptAnimate!(request.Object.Code, request.Value);
            return true;
        }
        if (request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable) { ApplyScriptDamage(request); return true; }
        if (request.Change == ScrObjectStateChange.Attack) { ApplyScriptAttack(request); return true; }
        if (request.Change == ScrObjectStateChange.MakeFollow) { if (!ApplyMakeFollow(request)) return false; return true; }
        if (request.Change == ScrObjectStateChange.GiveSpellMastery)
        {
            // SC5: the PC, or an NPC of the shown map (ObjectStateRefusal checked its sheet); any other object does nothing in the original. The spell-book rule decides, the run goes on.
            if (IsPc(request.Object) ? !AreaScriptSpells.GiveMastery(_session, null, request.Value)
                : StandsHere(request.Object) && AdvancementOf(request.Object) is { } npc && !AreaScriptSpells.GiveMastery(_session, npc, request.Value)) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.HealHitPoints) { ApplyScriptHeal(request); return true; }
        if (request.Change == ScrObjectStateChange.CastSpell) { ApplyScriptCast(request); return true; }
        if (request.Change == ScrObjectStateChange.StopSpell)
        {
            // RM6 (0x4593F0): the PC or any object of the shown map; the lookup finds a run only where one holds the object, and the run goes on whatever it answers.
            LastStopSpell = null;
            if (IsPc(request.Object) || OnShownMap(request.Object))
                LastStopSpell = _world!.ScriptStopSpell!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value);
            return true;
        }
        if (request.Change == ScrObjectStateChange.BecomeProne)
        {
            // GT187: an NPC of the shown map; the PC and any other object are left as they are (the run's other effects apply).
            if (StandsHere(request.Object)) LastProne = _world!.ScriptProne!(request.Object.Code);
            return true;
        }
        if (request.Change == ScrObjectStateChange.StealCoins)
        {
            // GT164: a thief that is an NPC of the shown map; the victim an NPC of the shown map or the PC; any other pair is left as it is. The thief's type is not checked in the original.
            if (StandsHere(request.Object) && request.Other is { } victim && (IsPc(victim) || StandsHere(victim)))
                LastSteal = _world!.ScriptSteal!(request.Object.Code, IsPc(victim) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : victim.Code);
            return true;
        }
        if (request.Change == ScrObjectStateChange.HealFatigue)
        {
            // GT162: a negative amount raises the damage in the original (not modelled); the session's refusal does not stop the run (GT154).
            // ARC-SCRIPT-1481: the PC's fatigue damage falls through the session's life step too (VT2).
            if (request.Value > 0 && IsPc(request.Object)) LastHealLife = _world!.ScriptHealLife!(Arcanum.Simulation.Ai.AiSchedulerRules.Pc, request.Value, 0);
            else if (request.Value > 0 && StandsHere(request.Object)) _world!.HealFatigue!(Here(request.Object), request.Value);
            return true;
        }
        if (request.Change == ScrObjectStateChange.HealPoison)
        {
            // VT3: the PC or an NPC of the shown map; the level falls by the amount to 0 at most through the session's life step (the stat setter's timer event, ledger PZ1, PZ3); a negative amount raises it (ARC-SCRIPT-1593).
            if (request.Value != 0 && (IsPc(request.Object) || StandsHere(request.Object) && !AlreadyDestroyed(request.Object)))
                LastHealLife = _world!.ScriptHealLife!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, 0, request.Value);
            return true;
        }
        if (request.Change is ScrObjectStateChange.WalkTo or ScrObjectStateChange.RunTo)
        {
            // GT154: fire and forget. GT158: a negative X gives the original's Y = -1 (an off-map tile) and a negative Y is off the map too: nothing is started (a project choice, the walk's result is never seen).
            if (request.Value >= 0 && request.Value2 >= 0 && StandsHere(request.Object))
                LastWalk = _world!.ScriptWalk!(request.Object.Code, new CellCoord(request.Value, request.Value2), request.Change == ScrObjectStateChange.RunTo);
            return true;
        }
        if (request.Change == ScrObjectStateChange.Disband)
        {
            // NS1: a follower or waiting NPC of the PC, or (ARC-SCRIPT-1842) a follower of an NPC, is let go (the session's leave with the follow check skipped); a free object, the PC and any object that follows no one do nothing. The AI host sees the leave on its next tick.
            if (IsPc(request.Object)) return true;
            var left = _session.LeaveParty(_session.Version, request.Object.Code, new PartyLeave(Force: true));
            if (left.Disposition == GameSessionDisposition.Rejected && left.Failure != GameSessionFailure.InvalidCompanion) return false;
            return true;
        }
        if (request.Change is ScrObjectStateChange.SetReaction or ScrObjectStateChange.AdjustReaction)
        {
            // NS2: any pair but an NPC of the shown map toward the PC is left as it is (the original acts for an NPC and a PC only, and this viewer's facts are the shown map's).
            if (ReactsHere(request)) ApplyReaction(request);
            return true;
        }
        if (request.Change == ScrObjectStateChange.ChangeArtNumber)
        {
            if (!ApplyArt(request)) return false;
            return true;
        }
        if (request.Change is ScrObjectStateChange.SetDayStandpoint or ScrObjectStateChange.SetNightStandpoint)
        {
            // NS3: an NPC (type 16) of the shown map takes the location as its standpoint (the record is kept even when it equals the row's); any other object is left as it is. The extended actions also write the teleport map.
            if (!StandsHere(request.Object)) return true;
            var day = request.Change == ScrObjectStateChange.SetDayStandpoint;
            var packed = SessionNpcStandpoint.Pack(unchecked((uint)request.Value), unchecked((uint)request.Value2));
            var set = _session.SetMapChange(_session.Version, new SessionMapId(StateMap(request.Object)), SessionNpcStandpoint.Key(request.Object.Code, day), packed);
            if (set.Disposition == GameSessionDisposition.Rejected) return false;
            if (request.Map is { } catalogueMap)
            {
                var teleport = _session.SetTeleportMap(_session.Version, request.Object.Code, new SessionMapId(unchecked(catalogueMap - 4999)));
                if (teleport.Disposition == GameSessionDisposition.Rejected) return false;
            }
            return true;
        }
        if (request.Change == ScrObjectStateChange.SetFaction)
        {
            // HW4: an NPC only (ObjectStateRefusal checked the map); a faction equal to its map data's clears the key.
            if (IsPc(request.Object) || Row(request.Object) is not { Type: NpcType } npc) return true;
            var loaded = AreaConversationHost.Scope(npc).Faction;
            var set = _session.ApplyChanges(_session.Version, null, [new(new SessionMapId(StateMap(request.Object)),
                MapChangeKey.ForEntity(request.Object.Code, FactionProperty), request.Value == loaded ? null : request.Value)]);
            if (set.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.ToggleInvulnerability)
        {
            // CQ4: the flag 0x400000 of the hero or an NPC (ObjectStateRefusal checked the object) is flipped over the state the session has now, so the writes of a run with the same object twice follow each other.
            var stored = IsPc(request.Object) ? 0 : unchecked((int)(Number(Row(request.Object)!, ObjectFlagsSlot) ?? 0));
            var flipped = _session.WriteObjectFlag(_session.Version, request.Object.Code, SessionObjectFlagField.Object, unchecked((int)InvulnerableObjectFlag), IsInvulnerable(request.Object) != true,
                dataHas: (unchecked((uint)stored) & InvulnerableObjectFlag) != 0);
            if (flipped.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        if (request.Change == ScrObjectStateChange.Rename)
        {
            // CQ5: an NPC's name number (ObjectStateRefusal checked the object); a number equal to its map data's clears the key.
            if (Row(request.Object) is not { Type: NpcType } renamed) return true;
            var written = _session.ApplyChanges(_session.Version, null, [new(new SessionMapId(StateMap(request.Object)),
                SessionNpcName.Key(request.Object.Code), request.Value == NameOf(renamed) ? null : request.Value)]);
            if (written.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        // ARC-SCRIPT-1360: the original flips the object flag "off" itself. An NPC the map data stores off is switched on (and off again) through the session's object-flag change over
        // the data's; one the data stores on keeps the toggle key.
        if (Row(request.Object) is { Type: NpcType } toggledNpc && ((Number(toggledNpc, ObjectFlagsSlot) ?? 0) & OffObjectFlag) != 0)
        {
            var data = Number(toggledNpc, ObjectFlagsSlot) ?? 0;
            var flipped = _session.WriteObjectFlag(_session.Version, request.Object.Code, SessionObjectFlagField.Object, OffObjectFlag, !NpcOff(_session, StateMap(request.Object), request.Object.Code, data), dataHas: true);
            if (flipped.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        // ARC-SCRIPT-2324 (OT8): a scenery of the shown map flips the off flag it reads now (the map data's, or an earlier toggle's record): the record keeps 1 for off and 0 for on over a data that stores it off,
        // and is cleared when the flag is back to what the data stores, so an even number of toggles leaves no record.
        if (ShownScenery(request.Object) && Row(request.Object) is { } toggledScenery)
        {
            var dataOff = ((Number(toggledScenery, ObjectFlagsSlot) ?? 0) & OffObjectFlag) != 0;
            var willBeOff = !_session.QueryObjectOff(new SessionMapId(request.Object.Map), request.Object.Code, dataOff);
            var flipped = _session.ApplyChanges(_session.Version, null,
                [new(new SessionMapId(request.Object.Map), SessionItemOff.Key(request.Object.Code), willBeOff == dataOff ? null : willBeOff ? 1 : 0)]);
            if (flipped.Disposition == GameSessionDisposition.Rejected) return false;
            return true;
        }
        var key = MapChangeKey.ForEntity(request.Object.Code, OffProperty);
        var toggled = _session.ApplyChanges(_session.Version, null,
            [new(new SessionMapId(StateMap(request.Object)), key, SwitchedOff(_session, request.Object.Map, request.Object.Code) ? null : 1)]);
        if (toggled.Disposition == GameSessionDisposition.Rejected) return false;
        return true;
    }

    /// <summary>ARC-SCRIPT-1164 (WO1): what the session answered to the last create item a run applied (smoke and test seam; null before any).</summary>
    public InventoryMutationResult? LastCreatedItem { get; private set; }

    /// <summary>ARC-SCRIPT-1164 (WO1): the insert check the created item's holder answers (the viewer's inventory host's); null: every item is taken.</summary>
    public SessionInsertCheck? InsertCheck { get; init; }

    /// <summary>ARC-MAGIC-1823 (ledger IE3, IE4, IE6): the shown map's item script host; with it a script's transfer item from the hero to an NPC or container runs the item's wield-off, remove-item and insert-item scripts as the hero's give does
    /// (<see cref="GameSessionOwner.TransferNamedItem"/>), and (ARC-MAGIC-2252) so does the take from an NPC or container (the hero's transfer script, remove item, insert item); the plan makes a dry run of the move through it. Null: such an item is refused when the run is planned.</summary>
    public ISessionItemScriptHost? ItemScripts { get; init; }

    // ARC-SCRIPT-1164 (E5-b): set lock state (53, 0x441DD0), toggle open or closed (88, 0x4EEF80 and the container's 0x4EEF20, 0x4EEEC0) and create item (66) on what ObjectStateRefusal admitted. False when the session refuses.
    private bool ApplyWorldObject(ScrObjectStateRequest request)
    {
        if (request.Change is ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed or ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.ToggleItemInventoryDisplay)
            return ApplyItemAction(request);
        if (request.Change == ScrObjectStateChange.CreateItem)
        {
            var item = _world!.Item(request.Value)!;
            _session.AttachItemWeights(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Weight);
            _session.AttachItemScripts(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.Scripts);
            _session.AttachItemNoDrop(number => _world.Item(number - AreaPrototypeItems.PrototypeOffset)?.NoDrop == true);
            var check = InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck;
            // ARC-SCRIPT-2912, ARC-SCRIPT-2910 (TQ19): a new item runs its get and insert-item scripts with the hero or the NPC as the triggerer; their lines join the run's.
            var created = IsPc(request.Object) ? NotedRemoval(_session.CreateItemForHero(_session.Version, item.Kind, check, scripts: ItemScripts)) : NotedRemoval(_session.AddItemToNpc(_session.Version, request.Object.Code, item.Kind, check, scripts: ItemScripts));
            LastCreatedItem = created;
            // A full list or an insert check that says no leaves the item not taken (the hero's path drops it to the ground); the run's other effects stay applied, so this is no refusal of the run (review of ARC-SCRIPT-1164).
            return created.Disposition != GameSessionDisposition.Rejected || created.Failure is GameSessionFailure.BudgetExceeded or GameSessionFailure.InsertRefused;
        }
        // Any other object type (and the PC) does nothing, as in the original (WO3, WO4).
        if (IsPc(request.Object) || Row(request.Object) is not { Type: PortalObjectType or ContainerObjectType } || OpenableOf(request.Object) is not { } facts) return true;
        if (request.Change == ScrObjectStateChange.SetLockState)
        {
            // WO3: the value 1 locks and 0 unlocks, both as a key or script does (the Lock event an hour after unlocking a locked object); any other value clears the locked bit with a plain write, no event (0x441DD0).
            var locked = request.Value == 1 ? _session.SetOpenableLocked(_session.Version, facts.Openable, facts.Baseline, true)
                : request.Value == 0 ? _session.SetOpenableLocked(_session.Version, facts.Openable, facts.Baseline, false)
                : _session.WriteOpenableFlag(_session.Version, facts.Openable, facts.Baseline, Arcanum.Simulation.Locks.LockRules.LockedBit, false);
            return locked.Disposition != GameSessionDisposition.Rejected;
        }
        // WO4: a destroyed object is left as it is; a portal goes to the frame its steps end on (LK10), a container opens to its next frame or closes to 0.
        if (AlreadyDestroyed(request.Object)) return true;
        var frame = _session.QueryOpenable(facts.Openable, facts.Baseline).Frame;
        var target = facts.ToggledFrame(frame);
        return target == frame || _session.SetOpenableFrame(_session.Version, facts.Openable, facts.Baseline, target).Disposition != GameSessionDisposition.Rejected;
    }

    /// <summary>ARC-SCRIPT-1279 (WO2, WO7): what the session answered to the last transfer item or destroy item named a run applied (smoke and test seam; null before any).</summary>
    public InventoryMutationResult? LastNamedItem { get; private set; }

    // ARC-SCRIPT-1279: transfer item (41), destroy item named (126), set written start (94) and toggle item inventory display (127) on what ObjectStateRefusal admitted. False when the session refuses.
    private bool ApplyItemAction(ScrObjectStateRequest request)
    {
        switch (request.Change)
        {
            case ScrObjectStateChange.DestroyItemNamed:
            {
                var destroyed = NotedRemoval(_session.DestroyNamedItem(_session.Version, HolderOf(request.Object), request.Value, ItemScripts));
                LastNamedItem = destroyed;
                return destroyed.Disposition != GameSessionDisposition.Rejected;
            }
            case ScrObjectStateChange.TransferItem:
            {
                var moved = _session.TransferNamedItem(_session.Version, HolderOf(request.Object), HolderOf(request.Other!.Value), request.Value, InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck, ItemScripts);
                LastNamedItem = moved;
                // A holder's insert check that says no, or a full list, leaves the item where it was and the run goes on (0x461810 returns without moving it). The session's own budgets (its NPC item total, ammunition and durability records, a 32-bit sum) answer the same way: the item stays and the run goes on (ledger WO17).
                return moved.Disposition != GameSessionDisposition.Rejected || moved.Failure is GameSessionFailure.BudgetExceeded or GameSessionFailure.InsertRefused || moved.Failure == GameSessionFailure.ItemNotDroppable && HolderOf(request.Other!.Value) is null;
            }
            case ScrObjectStateChange.SetWrittenStart:
                return ItemFieldTarget(request.Object, writtenOnly: true) is not { } written || _session.SetItemWrittenStart(_session.Version, written, request.Value).Disposition != GameSessionDisposition.Rejected;
            default:
                return ItemFieldTarget(request.Object, writtenOnly: false) is not { } shown || _session.ToggleItemDisplay(_session.Version, shown).Disposition != GameSessionDisposition.Rejected;
        }
    }

    /// <summary>ARC-DEV-231: what the AI host answered to the last walk to or run to a run applied (smoke and test seam; null before any).</summary>
    public string? LastWalk { get; private set; }

    /// <summary>ARC-DEV-233: what the AI host answered to the last perform animation a run applied (smoke and test seam; null before any).</summary>
    public string? LastAnimation { get; private set; }

    /// <summary>ARC-DEV-234: what the AI host answered to the last try to steal 100 coins a run applied (smoke and test seam; null before any).</summary>
    public string? LastSteal { get; private set; }

    /// <summary>ARC-DEV-243: what the viewer answered to the last script damage a run applied (smoke and test seam; null before any or when nothing was applied).</summary>
    public string? LastDamage { get; private set; }

    /// <summary>ARC-DEV-243: what the viewer answered to the last script heal of hit points a run applied (smoke and test seam).</summary>
    public string? LastHeal { get; private set; }

    /// <summary>ARC-DEV-241: what the AI host answered to the last script cast a run applied (smoke and test seam; null before any).</summary>
    public string? LastCast { get; private set; }

    /// <summary>ARC-SCRIPT-1481: what the life step answered to the last heal of fatigue (the PC's) or poison a run applied (test and smoke seam; null before any).</summary>
    public string? LastHealLife { get; private set; }

    /// <summary>ARC-DEV-236: what the AI host answered to the last become prone a run applied (smoke and test seam; null before any).</summary>
    public string? LastProne { get; private set; }

    /// <summary>ARC-SCRIPT-1294: what the viewer answered to the last script stop spell a run applied (smoke and test seam; null before any).</summary>
    public string? LastStopSpell { get; private set; }

    /// <summary>ARC-SCRIPT-1163 (NS2): what the AI host answered for the last reaction change a run applied (null: none yet).</summary>
    public string? LastReaction { get; private set; }

    /// <summary>ARC-SCRIPT-1620 (TI6): what the AI host answered to the last script attack a run applied (the stop of the attack event's plan; smoke and test seam; null before any or when nothing was raised).</summary>
    public string? LastAttack { get; private set; }

    /// <summary>
    /// One attack (36) request of a run, applied (<see cref="AttackRefusal"/> said it can be): the attack event (0x4A9650, flags 2, loudness 1) of the attacker on the victim in the AI host. A victim that is neither the PC nor an NPC standing here (a carried
    /// follower counts by identity, <see cref="StandsHere"/>) is left as it is (the host holds no such object: the event's early exit); the answer is the stop of the event's plan. Shared by the dialog host (<see cref="AreaScriptHost.Apply"/>).
    /// </summary>
    public void ApplyScriptAttack(ScrObjectStateRequest request)
    {
        LastAttack = null;
        if (request.Other is { } attacker && (IsPc(request.Object) || StandsHere(request.Object))) LastAttack = _world!.ScriptAttack!(attacker.Code, request.Object.Code);
    }

    /// <summary>
    /// ARC-SCRIPT-1842 (#1322, TI6): one make follow (21) request of a run, applied (<see cref="MakeFollowRefusal"/> said it can be): the session's forced join under the leader (<see cref="GameSessionOwner.ForceJoinLeader"/>, 0x45DE90 with force 1): the
    /// follower leaves any leader it had, the hero's party or an NPC's array, and joins the leader's array at its end. The PC as the follower does nothing (the original's NPC test). A join the session refuses as a follower of itself or a cycle of leaders
    /// (a project choice: the original would write the cycle), or over the session's bounds (the hero's companion limit, 256 followers of an NPC, the written-flags bound: the original's forced join has no limit), joins nothing and leaves
    /// the run going on; any other refusal (a stale version) stops it. The join's concealment call reaches the AI host at the write (ARC-COMBAT-4112); its other bookkeeping sees the new leader on its next look.
    /// </summary>
    public bool ApplyMakeFollow(ScrObjectStateRequest request)
    {
        if (IsPc(request.Object) || request.Other is not { } leader) return true;
        var joined = _session.ForceJoinLeader(_session.Version, request.Object.Code, IsPc(leader) ? AreaScriptHost.PcCode : leader.Code);
        return joined.Disposition != GameSessionDisposition.Rejected || joined.Failure is GameSessionFailure.InvalidCompanion or GameSessionFailure.BudgetExceeded;
    }

    /// <summary>
    /// One cast request of a run (the six cast actions 48, 61, 118, 121, 122, 136), applied (ARC-SCRIPT-1168: shared by the dialog host, <see cref="AreaScriptHost.Apply"/>). GT183/GT184: the target an NPC of the shown map or the PC; the caster an NPC of the
    /// shown map, the PC (ARC-DEV-244: the hero's casting goal) or none (a missing caster handle, 61 and 136). Another map's object and a non-NPC caster are left as they are.
    /// </summary>
    public void ApplyScriptCast(ScrObjectStateRequest request)
    {
        LastCast = null;
        var free = (request.Value2 & (int)ScrCastFlags.Free) != 0;
        var unresistable = (request.Value2 & (int)ScrCastFlags.Unresistable) != 0;
        // ARC-SCRIPT-2323 (KV4, KV5): a cast with no caster at an item lying on the shown map (the detonator's explosion at each plastique): the cast host's invocation check keeps the item or moves the run to a tile.
        if ((IsPc(request.Object) || StandsHere(request.Object) || request.Other is null && LyingScriptItem(request.Object)) && (request.Other is not { } by || IsPc(by) || StandsHere(by)))
            LastCast = _world!.ScriptCast!(request.Other is { } caster ? IsPc(caster) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : caster.Code : null, IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value, free, unresistable);
    }

    /// <summary>
    /// One damage (60) or apply unresistable damage (138) request of a run, applied (ARC-SCRIPT-1563: shared by the dialog host, <see cref="AreaScriptHost.Apply"/>). GT194: an NPC of the shown map, the PC, or (ARC-DEV-255, GT195) a door, window, container, scenery or trap
    /// of the shown map; any other object is left as it is, and a destroyed object takes none (object flags 0x400001, GT195). The victim's taking-damage script is asked (GT198) through the world's damage; a destroyed object is asked all the same.
    /// </summary>
    public void ApplyScriptDamage(ScrObjectStateRequest request)
    {
        LastDamage = null;
        if (IsPc(request.Object) || (StandsHere(request.Object) || ShownDamageable(request.Object)) && !AlreadyDestroyed(request.Object))
            LastDamage = _world!.ScriptDamage!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value, request.Value2,
                request.Change == ScrObjectStateChange.DamageUnresistable);
        // ARC-DEV-261 (GT198): the taking-damage script comes before the destroyed gate, so a destroyed object is asked all the same (its answer cannot change the outcome: it takes none).
        else if (StandsHere(request.Object) || ShownDamageable(request.Object)) _world!.ScriptDamageAsk?.Invoke(request.Object.Code);
    }

    /// <summary>One heal hit points (75) request of a run, applied (GT196: a living PC or NPC of the shown map; any other object does nothing in the original). ARC-SCRIPT-1563: shared by the dialog host.</summary>
    public void ApplyScriptHeal(ScrObjectStateRequest request)
    {
        LastHeal = null;
        if (IsPc(request.Object) || StandsHere(request.Object) && !AlreadyDestroyed(request.Object))
            LastHeal = _world!.ScriptHeal!(IsPc(request.Object) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : request.Object.Code, request.Value);
    }

    // The change of one request, written as the object's art id (the data's id returns the object to its baseline) and, for a door, window or container, the closed frame (AD1). False when the session refuses.
    private bool ApplyArt(ScrObjectStateRequest request)
    {
        var plan = ArtPlan(request);
        if (plan.Art is not { } art) return true;
        var set = _session.SetObjectArt(_session.Version, new SessionMapId(StateMap(request.Object)), request.Object.Code, art, plan.Baseline);
        if (set.Disposition == GameSessionDisposition.Rejected) return false;
        if (plan.Openable is not { } openable) return true;
        return _session.SetOpenableFrame(_session.Version, openable.Openable, openable.Baseline, 0).Disposition != GameSessionDisposition.Rejected;
    }

    // ARC-SCRIPT-052 (TD3): the session's stop attacking for the PC (each follower) or an NPC, with the world's facts for each NPC it reaches,
    // then the host's part of each step.
    private bool StopAttacking(ScrObjectRef obj)
    {
        var hero = IsPc(obj);
        var facts = StopFacts(obj);
        var stop = _session.StopAttacking(_session.Version, new SessionStopAttackingRequest
            { Combatant = hero ? SessionCombatant.Hero : SessionCombatant.Critter(obj.Code), Facts = facts });
        if (stop.Disposition == GameSessionDisposition.Rejected) return false;
        foreach (var step in stop.Steps) _world?.Stopped?.Invoke(step);
        return true;
    }

    /// <summary>The answer of the last use item with skill (79) a run applied (<see cref="AreaScriptWorld.ScriptUseItemWithSkill"/>), for the tests and the log.</summary>
    public string? LastSkillUse { get; private set; }

    /// <summary>ARC-SCRIPT-3565: destroys a planned trap object (<see cref="TalkStateRefusal"/>), for the dialog host's talk run.</summary>
    internal bool DestroyTrapObjectOfRun(ScrObjectRef trap) => DestroyScenery(trap);

    /// <summary>ARC-SCRIPT-3565: starts one planned use item with skill request (<see cref="SkillUseRefusal"/>) through the AI host and keeps its answer.</summary>
    internal string StartSkillUse(ScrSkillUse use) => LastSkillUse = _world!.ScriptUseItemWithSkill!(use.Source.Code, use.Item?.Code, use.Target.Code, use.Skill, use.Modifier);

    // ARC-SCRIPT-3562: the shared applier's creation step over this host's shown map (the use run's and a talk run's), then the sector and generator toggles.
    internal bool ApplyCreationsAndWorldChanges(ScrEffects effects) => ApplyCreations(effects) && ScrEffectApplier.ApplyWorldChanges(_session, effects, _shownMap);

    private bool ApplyCreations(ScrEffects effects) => ApplyCreations(effects.Creations);

    private bool ApplyCreations(IReadOnlyList<ScrCreateRequest> creations)
    {
        if (creations.Count > 0 && _world is not null)
            ScrEffectApplier.AttachCreationData(_session, _world);
        var creationHost = _world is null ? null : new ScrCreationHost(_shownMap, _world, Place, OwnerOf, _created.Add);
        return ScrEffectApplier.ApplyCreations(_session, creations, creationHost);
    }

    // ARC-SCRIPT-3959 (ledger TZ64): what the object destroy (0x43CCA0) ends of a destroyed placed NPC: every goal run it owns (0x423FF0; the session's destroy ended them already, the map change of an NPC with no cell
    // did not) and, through the hosts, its spell runs (0x459740) and the overlays under its cast id, as for a created critter.
    private void NpcDestroyed(ScrObjectRef npc)
    {
        _session.EndGoalsOfDestroyed(npc.Code);
        _world?.ObjectDestroyed?.Invoke(npc);
    }
}
