// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    private int? _runRemovalFrom;

    private AreaScriptedUse Finish(ScrRunResult run, Func<ScrTeleport, string?>? teleportRefusal, Func<ScrWriteback, bool> write, ScrObjectRef? attachee = null, bool takesSlides = false, bool takesDialog = true, ImmediateScope? immediate = null)
    {
        // ARC-SCRIPT-4357 (IAT11, review): the remove-item lines of a destroy applied at its line join the run's own, so the bracket of FinishRun starts where the dispatch did.
        var removalFrom = immediate?.RemovalFrom;
        _runRemovalFrom = removalFrom;
        // The request that failed at its line belongs to this run's scope: a run nested in this one (a dying or destroy script an at-line request raised) has a scope of its own.
        var atLineFailed = immediate?.Failed;
        // ARC-SCRIPT-3915: a run nested in another's apply (a destroy point, a kill's dying script) is no part of the outer run's transform.
        var outer = _transforming;
        _transforming = null;
        // ARC-SCRIPT-4382: the item in use and its user belong to the item-use run (or a run of that item) itself; a run nested in its apply (a dying or destroy script of a neighbour the line killed) has none, so the item's destruction
        // does not skip its own slot write and its own item removals do not reach the outer user.
        var (outerItem, outerUser, outerUsed) = (_itemUse, _itemUser, _usedItem);
        if (outerItem is { } inUse && attachee != inUse) (_itemUse, _itemUser, _usedItem) = (null, null, null);
        // ARC-SCRIPT-4217: the refused request and the apply's reason are this run's; a nested run leaves the outer one's.
        var (outerRefused, outerWhy) = (RefusedRequest, _applyRefused);
        (RefusedRequest, _applyRefused) = (null, null);
        AreaScriptedUse finished;
        try
        {
            if (atLineFailed is { } failedAtLine)
            {
                // ARC-SCRIPT-4377: the reason the applier gave at the line is the refusal's; the reset above is for the run's own finish, not for a failure of its lines.
                _applyRefused = immediate!.FailedWhy;
                // The request applied in part at its line: the rest of the run is left unapplied, as a refused run's.
                RefusedRequest = failedAtLine;
                finished = new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: {(failedAtLine is ScrObjectStateRequest failedState ? $"{failedState.Change} of {failedState.Object.Code}" : failedAtLine is ScrCreateRequest failedCreation ? $"create object {failedCreation.Prototype} near {failedCreation.Near.Code}" : failedAtLine is ScrWriteback failedSlot ? $"the slot of point {failedSlot.Point} of {failedSlot.Attachee?.Code ?? "no object"}" : failedAtLine is ScrEffects ? "a flag, variable, story or quest write" : failedAtLine is ScrCallRequest failedCall ? $"the deferred call of script {failedCall.Script}" : failedAtLine is ScrWorldRequest failedToggle ? $"the toggle {failedToggle.Change} ({failedToggle.A},{failedToggle.B})" : "a request")} failed at its line");
            }
            else
            // A thrown item's own transform is its host's (AreaThrownItemScripts); a run of another object raised inside the thrown run makes its own.
            finished = (_thrown is not { } flying || attachee != flying.Item) && run.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth)
                && run.Effects.ObjectStates.Any(request => request.Change == ScrObjectStateChange.Transform)
                    ? FinishTransforming(run, teleportRefusal, write, attachee, takesSlides, takesDialog)
                    : FinishRun(run, teleportRefusal, write, attachee, takesSlides, takesDialog);
        }
        finally { _transforming = outer; _runRemovalFrom = null; (_itemUse, _itemUser, _usedItem) = immediate?.OuterItem ?? (outerItem, outerUser, outerUsed); }
        // A run that ended before its bracket (refused early) leaves no at-line line behind in the long-lived list.
        if (removalFrom is { } mark && _removalMessages.Count > mark) _removalMessages.RemoveRange(mark, _removalMessages.Count - mark);
        // ARC-SCRIPT-4359 (review): a run refused after some of its effects applied at their line keeps them (IAD4), so its own slot (its once-guard local flags and counters) is stored too, or the next run would apply them again.
        if (immediate?.Applied == true && (finished.Outcome is AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.TeleportRefused or AreaScriptedUseOutcome.Refused || run.StoppedSlot is not null)
            // ARC-SCRIPT-4377: a run a call ended (an unreadable callee, the call bound) collects no effects, but what applied at its lines stands, so the slot it had reached is stored too (IAD4)
            && (run.Effects.Writeback ?? run.StoppedSlot) is { } ownSlot
            // a tile or sector run's writeback names no attachee (its placed slot); an attachee destroyed or removed by the run keeps none
            && !(_itemUse is { } usedGone && ownSlot.Attachee == usedGone && _session.IsItemDestroyed(usedGone.Code)) // ARC-SCRIPT-4372 (review F2, ARC-SCRIPT-1481): the item in use that the run destroyed keeps no slot
            && (ownSlot.Attachee is not { } ownerOfSlot || !AlreadyDestroyed(ownerOfSlot) && !(SessionCreatedObject.KindOf(ownerOfSlot.Code) == SessionCreatedKind.Critter && _session.QueryCreatedObject(ownerOfSlot.Code) is null)))
            write(ownSlot);
        var refusal = new AreaScriptRefusal(_applyRefused, run.Effects.OriginOf(RefusedRequest));
        (RefusedRequest, _applyRefused) = (outerRefused, outerWhy);
        // ARC-SCRIPT-3555: a host rejection of a finished run's effects goes to the run-time record with the reason this host knows 
        if (finished.Outcome is AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.TeleportRefused or AreaScriptedUseOutcome.ContentUnavailable
            || finished.Outcome == AreaScriptedUseOutcome.Refused)
            AreaScriptRefusal.Note(run.Script ?? 0, run.Point, finished.Detail, refusal);
        return immediate?.Applied == true ? finished with { AppliedAtLine = true } : finished;
    }

    private AreaScriptedUse FinishRun(ScrRunResult run, Func<ScrTeleport, string?>? teleportRefusal, Func<ScrWriteback, bool> write, ScrObjectRef? attachee, bool takesSlides, bool takesDialog)
    {
        var takenRemovalFrom = _runRemovalFrom;
        _runRemovalFrom = null;
        // ARC-SCRIPT-018: a call that ended the dispatch (an unreadable callee, the call bound) applied nothing: not a run.
        if (run.Stop is ScrStop.UnreadableScript or ScrStop.CallDepth)
            return new(AreaScriptedUseOutcome.Refused, null, [], run, $"script {run.Script}: {run.Stop}");
        if (_content!.Changed) return new(AreaScriptedUseOutcome.ContentUnavailable, null, [], run, $"script {run.Script}: a script file changed since it was first read");
        var effects = run.Effects;
        // ARC-WORLD-1837 (TT20): a teleport of an NPC of the shown map to a cell of the shown map is only a request the script records (0x447220 case 0x2C → 0x4D3380), which the AI host's relocation carries out at the next ping.
        // The original's slot holds one request whoever makes it, so a run that asks for the hero's and another object's teleport is not told apart here (not modelled), nor is a teleport to another map or of an object that is no NPC of the shown map.
        var npcTeleports = new List<ScrTeleport>();
        if (effects.Teleports.Any(t => !IsPc(t.Object)))
        {
            if (effects.Teleports.FirstOrDefault(t => IsPc(t.Object)) is { } mixed && (RefusedRequest = mixed) is not null)
                return new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: a run that teleports {mixed.Object.Code} and another object is not modelled");
            foreach (var other in effects.Teleports)
            {
                if (NpcTeleportRefusedBecause(other) is { } npcWhy) { RefusedRequest = other; return new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: {npcWhy}"); }
                npcTeleports.Add(other);
            }
        }
        // A teleport the caller cannot take (a map the mode cannot open, an arrival not admitted) leaves the use undone.
        else if (effects.Teleports.FirstOrDefault() is { } asked && teleportRefusal?.Invoke(asked) is { } refusal && (RefusedRequest = asked) is not null)
            return new(AreaScriptedUseOutcome.TeleportRefused, asked, [], run, refusal);
        var lines = new List<string>();
        var printedLines = new List<AreaPrintedLine>();
        foreach (var line in effects.Lines)
        {
            if (_content.Dialog(line.Script, _session.Rules.Data) is not { Status: ScriptContentStatus.Read, Document: { } document }) continue;
            // ARC-SCRIPT-2787, ARC-SCRIPT-2811 (0x44B390 → 0x416B00): @pcname@ is the line context's first object, the triggerer, and @npcname@ the attachee of the running script.
            var printed = ScrPrintedLine.Read(document, line.Line, false, LineNames(line.Triggerer, line.Attachee ?? attachee));
            if (printed.Status != ScrPrintedLineStatus.Shown) continue;
            lines.Add(printed.Text);
            printedLines.Add(new(line.Kind, printed.Text));
        }
        // ARC-DEV-298 (FL2, FL4): each float line's text, read before anything applies; a DLG that is missing or unreadable floats nothing (the original's load fails), a line
        // the NPC-line step would do more for (generated text, an action field other than a reaction change, FL9) leaves the run unapplied.
        var floats = new List<AreaScriptFloat>();
        var floatActions = new List<DialogConversation>();
        foreach (var line in effects.Floats)
        {
            if (_content.Dialog(line.Script, _session.Rules.Data) is not { Status: ScriptContentStatus.Read, Document: { } document }) continue;
            var printed = ScrPrintedLine.Read(document, line.Line, false, AreaDialogNames.For(_session, AreaConversationProfile.Diagnostic.Names, AreaDialogNames.NpcName(NpcName, Row(line.Speaker) ?? (attachee is { } at2 ? Row(at2) : null))));
            if (printed.Status != ScrPrintedLineStatus.Shown && ScrPrintedLine.HasActionField(document, line.Line) && PrepareFloatReaction(line, document) is { } prepared)
            {
                floatActions.Add(prepared.Conversation);
                printed = new(ScrPrintedLineStatus.Shown, prepared.Text, printed.Detail);
            }
            if (printed.Status != ScrPrintedLineStatus.Shown && (RefusedRequest = line) is not null) return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: float line {line.Line} of script {line.Script} is not a plain line this host runs");
            floats.Add(new(line.Speaker, printed.Text, line.Pc, AreaScriptFloat.VoiceOf(document, line.Script, line.Line), line.Script, line.Line));
        }
        // ARC-SCRIPT-1764 (NP10): the float newspaper headline requests, read before anything applies.
        floats.AddRange(AreaScriptNewspaper.Floats(_session, effects, _newspaperTexts.Get));
        // ARC-WORLD-081: a create object the viewer cannot apply (no world, a prototype that is no item, an object without a place on the shown
        // map) leaves the whole run unapplied.
        if (Creatable(effects) is { } refusedCreation)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: create object {refusedCreation}");
        // ARC-WORLD-114: likewise a toggle state or kill the viewer cannot apply.
        if (ObjectStateRefusal(effects.WorldChanges, effects.ObjectStates, out var plans) is { } refusedState)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedState}");
        // ARC-SCRIPT-3717: likewise an add effect or remove effect this host cannot apply.
        if (EffectChangeRefusal(effects.EffectChanges) is { } refusedEffect)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedEffect}");
        // ARC-SCRIPT-2752 (ledger SX3): likewise a use item with skill the AI host cannot start.
        if (SkillUseRefusal(effects.SkillUses) is { } refusedSkill)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedSkill}");
        // ARC-SCRIPT-3892 (TZ42): queue slide (131), which the event set admits and no installed script reaches at its points, is applied only by a slide run (its caller takes the queue); any other run is left unapplied whole.
        if (!takesSlides && effects.Slides.Any(request => request.Kind != ScrSlideKind.EndGame)
            && (RefusedRequest = effects.Slides.First(request => request.Kind != ScrSlideKind.EndGame)) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: queue slide is not modelled by this host");
        // ARC-SCRIPT-3565: likewise a trap object the viewer cannot destroy.
        if (TrapDestroyRefusal(effects) is { } refusedTrap)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: {refusedTrap}");
        // ARC-SCRIPT-3914 (TZ47): an entry point whose caller opens no conversation (examine, unlock, catching thief, item use, trap script, bed) leaves such a run unapplied; no installed script asks for one there.
        if (!takesDialog && effects.Dialog is { } unopened && (RefusedRequest = unopened) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: a conversation of script {unopened.Script} is not opened at this point");
        // ARC-SCRIPT-046: a conversation goes to an NPC of the shown map; such a run applies nothing and counts as refused, so a tile's unconditional teleport still fires as before (ARC-WORLD-031).
        // ARC-WORLD-2358 (ledger TT20): the hero's teleport of the same run is allowed (the dialog opens inside the run and ends it, the ping takes the request at the next frame), a teleport of an NPC together with the conversation
        // is not (the speaker may be the one that moves): that pair stays refused.
        if (effects.Dialog is { } dialog && (dialog.Npc is not { } speaker || !StandsHere(speaker) || npcTeleports.Count > 0)
            && (RefusedRequest = dialog) is not null)
            return new(AreaScriptedUseOutcome.Refused, null, lines, run, $"script {run.Script}: a conversation of script {dialog.Script} with "
                + (dialog.Npc?.Code ?? "no NPC") + (npcTeleports.Count > 0 ? " and a teleport of an NPC" : "") + " is not modelled");
        // ARC-SCRIPT-052: a conversation with an NPC destroyed (before or by this run) is not modelled (the view no longer has him).
        if (effects.Dialog is { Npc: { } talker } && (AlreadyDestroyed(talker)
            || effects.ObjectStates.Any(r => r.Change == ScrObjectStateChange.Destroy && r.Object == talker))
            && (RefusedRequest = effects.Dialog) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: a conversation with the destroyed {talker.Code} is not modelled");
        // A slot a callee's dialog stored, or (ARC-SCRIPT-047) a call-ex run changed, is kept as the object's map changes of that point, which
        // need its loaded element; a point the host does not keep, or an object without the element (the original writes its sparse
        // attachment array; the host makes an NPC's element at any kept point, CreatesElement), leaves the run unapplied, checked before anything applies.
        if (effects.SlotWrites.FirstOrDefault(SlotUnkept) is { } unkept && (RefusedRequest = unkept) is not null)
            return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: the point {unkept.Point} slot of {unkept.Attachee?.Code ?? "no object"} a callee or a change script wrote is not kept (no loaded element)");
        // ARC-SCRIPT-2881: the lines the used-up item's remove-item script (28) printed with the deletion follow the run's own, also when a later action of the run was refused (the deletion and its 28 are committed by then).
        var removalFrom = Math.Min(_removalMessages.Count, takenRemovalFrom ?? int.MaxValue);
        var applied = Apply(effects, plans, write);
        var removalLines = _removalMessages.GetRange(removalFrom, _removalMessages.Count - removalFrom);
        _removalMessages.RemoveRange(removalFrom, removalLines.Count);
        foreach (var message in removalLines) { lines.Add(message.Text); printedLines.Add(new(message.Kind, message.Text)); }
        if (!applied) return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script} {run.Stop}: the session refused its effects") { Printed = [.. removalLines.Select(m => new AreaPrintedLine(m.Kind, m.Text))] };
        // ARC-SCRIPT-3208 (FL6): the float lines' action strings run after the run's other effects, as in a talk run.
        foreach (var action in floatActions)
            if (!action.RunNpcLine()) return new(AreaScriptedUseOutcome.EffectsRejected, null, lines, run, $"script {run.Script}: a float line's action string did not run");
        _floats.AddRange(floats);
        // ARC-SCRIPT-3646 (0x44C7A0): an eye candy on the thrown item is on the object lying on the shown map, whatever map its row came from.
        _eyeCandies.AddRange(AreaScriptEyeCandy.Of(effects).Select(candy => _thrown is { } flying && candy.Object == flying.Item ? candy with { Object = new(_shownMap, candy.Object.Code) } : candy));
        // ARC-WORLD-1837: the requests are recorded after the run applied, in action order (the script goes on; the object moves at the next ping).
        foreach (var requested in npcTeleports) RequestNpcTeleport(requested);
        var teleport = npcTeleports.Count > 0 ? null : effects.Teleports.FirstOrDefault();
        if (effects.Dialog is { } talk)
            return teleport is null
                ? new(AreaScriptedUseOutcome.NoTeleport, null, lines, run, $"script {run.Script} {run.Stop} at SCR line {run.StopLine}: conversation of script {talk.Script} node {talk.Node}")
                    { Dialog = talk, Printed = printedLines }
                // ARC-WORLD-2358: the hero's teleport written before the dialog action, with the conversation the run opened (the caller queues the transfer for the next frame and opens the conversation).
                : new(AreaScriptedUseOutcome.Teleport, teleport, lines, run, $"script {run.Script}: teleport to {teleport.CatalogueMap} ({teleport.X},{teleport.Y}) and conversation of script {talk.Script} node {talk.Node}")
                    { Dialog = talk, Printed = printedLines };
        return teleport is null
            ? new(AreaScriptedUseOutcome.NoTeleport, null, lines, run, $"script {run.Script} {run.Stop} at SCR line {run.StopLine}: " + (npcTeleports.Count > 0 ? $"{npcTeleports.Count} teleport request(s) of NPCs" : "no teleport"))
                { Printed = printedLines, NpcTeleports = npcTeleports }
            : new(AreaScriptedUseOutcome.Teleport, teleport, lines, run, $"script {run.Script}: teleport to {teleport.CatalogueMap} ({teleport.X},{teleport.Y})") { Printed = printedLines };
    }

    // ARC-SCRIPT-2880: the lines the remove-item scripts of the destroys the run being applied makes printed join the used-up item's (ARC-SCRIPT-2881) in one list, which the run's result takes.
    private void NoteRemovalLines(IReadOnlyList<SessionScriptMessage> lines) => _removalMessages.AddRange(lines);

    private GameSessionMutationResult NotedRemoval(GameSessionMutationResult result) { NoteRemovalLines(result.Messages); return result; }

    private InventoryMutationResult NotedRemoval(InventoryMutationResult result) { NoteRemovalLines(result.Messages); return result; }
}
