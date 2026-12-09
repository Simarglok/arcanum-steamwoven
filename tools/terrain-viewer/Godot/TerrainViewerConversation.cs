using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Dialog;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-005: the original left click on a dialog NPC talks in crash-site-area mode. It arrives through the
// guarded ground-click path (WorldRouteClick: focus, modal, gate, lifecycle, pending transfer). Since ARC-DEV-169 the
// click orders the hero's goal 21 (ag_talk): within less than 5 cells the dialog opens at once; farther away the goal
// walks the hero next to the NPC (goal 8) and the talk starts on arrival. The panel is modal: the actor gate stays closed, replies are
// chosen by mouse (as in the source) or controller menu, and keyboard keys are not redirected to dialog actions
// (the WORLD keyboard route reserves them). Speakers come from the exterior map; in the cave only a companion that
// stands there (ARC-WORLD-017) can be talked to, and on the exterior a companion away in the cave cannot.
// ARC-WORLD-032: in map mode (--area-map) the speakers are the dialog NPCs of the map's own snapshot, talking through
// the same host with the game's script content and the session the map carries, so their consequences go with it to
// the next map; since ARC-WORLD-037 the party commands of a speaker with follow facts go through the session party.
// ARC-WORLD-043: each conversation opens the speaker's reaction conversation slot and every close ends it, so ME reads
// "met before" and an insult's change lands in the talk.
// ARC-WORLD-048: a companion visiting the shown map from another map talks over its home map's dialog state, so the talk is the same
// wherever it stands. ARC-DEV-081 (MIG5): through the one host, which lists such a companion as one more speaker
// (AreaConversationHost.AdmitVisitor); there is no second host and no routing between hosts.
public partial class TerrainViewerApp
{
    private AreaConversationHost? _conversationHost;
    private AreaConversationPanel? _conversationPanel;
    private string? _conversationNotice;
    // ARC-DEV-169: the dialog goal 21's last node asked for, opened at the frame's next safe point (ProcessTalkAfterRoute).
    private AreaSpeaker? _talkOpenPending;
    // ARC-WORLD-016: the session party port of the open conversation, for a refused JO/UW's reason.
    private Arcanum.Session.SessionDialogPartyPort? _conversationParty;
    private bool ConversationOpen => WindowOpen(InterfaceMode.Dialog);

    private void BindAreaConversations(TerrainViewerArguments arguments, AreaLoadResult area)
    {
        EndConversation();
        // The old host may borrow content that is released below; it is never used again.
        _conversationHost = null;
        _conversationNotice = null; _talkOpenPending = null; _conversationEndPending = null;
        // ARC-SCRIPT-006: dialog consequences live in the area session, which outlives map changes.
        // ARC-WORLD-016: Virgil's JO/WA/UW go through the session party with his measured follow inputs.
        // ARC-SCRIPT-011: scripts and dialogs come from the game's content stack, found from the module archive.
        if (_areaSession is { } session)
        {
            var content = ConversationContent(arguments.ModulePath, area.Snapshot.Inputs.SingleOrDefault(input => input.Key.Role == AreaSourceRole.Module)?.Sha256);
            // ARC-WORLD-037: in map mode every speaker with follow facts from the map's data joins through the session party.
            _conversationHost = new AreaConversationHost(area.Snapshot, content.Content, session, inventory: _inventoryHost,
                party: arguments.AreaMapName is null || _companionData?.Data is not null, contentDetail: $"{content.Status}: {content.Detail}",
                companions: arguments.AreaMapName is null ? null : MapCompanionFacts, npcAdvancement: AreaNpcAdvancement, npcSheet: AreaFollowerSheet);
            // ARC-SCRIPT-050: a talk's guard conditions, random draws, float lines and get area are answered by the shown map's use host.
            // Only while that snapshot is shown: the Crash Site's cave swaps the shown area without rebinding the talks, and a use host built
            // for a snapshot not shown would replace the shown one's traps.
            var snapshot = area.Snapshot;
            // ARC-DEV-179: a new gold pile of a speaker paid by $$ takes the stored name of the gold prototype once the barter data has loaded.
            // ARC-SCRIPT-2787: @npcname@ is the speaker's shown name, @pcname@ the hero's player name (the host reads it from the session).
            _conversationHost.NpcName = AreaDialogNames.NpcNameSource(() => _hoverNames?.Catalog);
            _conversationHost.GoldKindSource = () => { AdoptBarterData(); return _barterData?.Data?.GoldKind(); };
            // ARC-DEV-190: a co action is the hero's attack event on the speaker, run by the shown map's AI host (none without AI: the action stays unadmitted).
            _conversationHost.HeroAttackAvailable = () => AreaAiHostNow() is not null;
            // ARC-SCRIPT-1358: an l: reply ends the talk and opens the world map; only in map mode, where the bar's Map button has one.
            _conversationHost.WorldMapAvailable = () => WorldMapActive;
            // ARC-SCRIPT-1533, ARC-SCRIPT-1601: a d: or x: reply measures from where the speaker stands now (a companion's live cell, else the cell the shown map's AI host has the NPC on, else its T0 cell).
            _conversationHost.SpeakerCell = SpeakerCell; // ARC-WORLD-2238: the same rule measures the talk reach and the hover
            _conversationHost.HeroAttack = entity => AreaAiHostNow() is { } ai && ai.OrderAttack(new Arcanum.Session.CompanionOrderAttack(Arcanum.Session.SessionCombatant.Hero, Arcanum.Session.SessionCombatant.Critter(entity), Arcanum.Simulation.Ai.Loudness.Normal, Arcanum.Simulation.Ai.AttackEventFlags.None));
            // ARC-SCRIPT-1135: an so action that newly sets the spread-out flag starts goal 69 on the shown map's AI host (CF4).
            _conversationHost.SpreadOutStart = entity => AreaAiHostNow() is { } spreadAi && spreadAi.StartSpreadOut(entity);
            // ARC-DEV-227: an nk action is a script's kill of the speaker (a death with no killer through the session's life domain) on the shown map.
            _conversationHost.KillNpc = entity => KillByScript(new Arcanum.Scripting.Scr.ScrObjectRef(CurrentAreaMap, entity));
            // ARC-UI-1739: the newspaper vendor's p: reply gives a new newspaper into the hero's pack through the shown map's use host (the item data of the prototype) and the inventory's insert check.
            _conversationHost.GiveHeroItem = prototype => ReferenceEquals(_readyArea?.Snapshot, snapshot) && _inventoryHost is { } stock ? UseScriptHost(snapshot)?.GiveHeroPrototypeItem(prototype, stock.InsertCheck) : null;
            // ARC-DEV-193: the reply step's hostile check is asked of the same AI host (alive and kill-on-sight toward the hero).
            _conversationHost.NpcHostile = entity => AreaAiHostNow() is { } hostileAi && hostileAi.HostileToHero(entity);
            // ARC-SCRIPT-1732: the h: reply's healer menu reads the speaker's facts and starts its service and spells on the shown map's AI host; the spell names are the loaded spell data's.
            _conversationHost.HealerHost = AreaAiHostNow;
            _conversationHost.SpellName = spell => { AdoptSpellData(); return Arcanum.World.AreaSpellsPage.SpellName(_spellData?.Data, spell); };
            // ARC-SCRIPT-1165 (E5-c): a dialog script's add blessing and add curse take their effect from the module's tables, as a use script's do.
            _conversationHost.Scripts.BlessingEffects = BlessingEffectOf;
            WorldAssembly.LinkTalkScripts(_conversationHost, () => ReferenceEquals(_readyArea?.Snapshot, snapshot) ? UseScriptHost(snapshot) : null);
            // ARC-WORLD-2038 (TT20): the hero's teleport a dialog script or a deferred call asks for is the same request a door's script makes, queued as the map transfer the viewer takes at its next safe point (the original's ping).
            _conversationHost.Scripts.HeroTeleportRefusal = teleport => ReferenceEquals(_readyArea?.Snapshot, snapshot) && _mapTransfers is { } transfers ? transfers.ScriptTeleportRefusal(teleport) : "no map transfers for this map";
            _conversationHost.Scripts.RequestHeroTeleport = teleport =>
            {
                if (!ReferenceEquals(_readyArea?.Snapshot, snapshot) || _mapTransfers is not { } transfers) return;
                var queued = transfers.QueueScriptTeleport(teleport);
                GD.Print($"ARC-WORLD-2038 script-teleport hero outcome={queued.Outcome} to={queued.Site?.DestinationCatalogue} arrival={queued.Site?.Arrival} reason={queued.Reason}");
            };
        }
        else _conversationHost = null;
        if (_conversationPanel is null)
        {
            _conversationPanel = new AreaConversationPanel { NumberedSource = () => DialogRepliesNumbered, OriginalRowsSource = () => !DialogDiagnostics, ClickBandsDriftSource = () => DialogReplyRowsDrift, ChromeHiddenSource = () => !DialogDiagnostics }; AddChild(_conversationPanel);
            _conversationPanel.NpcLineShown += (text, persistent) => { FaceHeroFromSpeaker(); ShowDialogLineBubble(text, persistent); };
            _conversationPanel.ReplyPicking += () => { FaceHeroTowardSpeaker(); RemoveDialogLineBubble(); };
            _conversationPanel.Picked += () => { if (_audio is not null) ExecuteVoice(DialogVoicePlayer.Picked()); };
            // Only the player's close resumes the dialog script; teardown, reset and map changes just close.
            _conversationPanel.CloseRequested += () => EndConversation(resume: true);
        }
    }

    // ARC-SCRIPT-011: the module's script content, opened once per module archive (path and the area's module digest) and
    // kept for reloads and the cave; a content that saw a file change is opened again at the next publication.
    private (string Module, string? ModuleSha256, AreaScriptContentLoad Load)? _conversationContent;

    private AreaScriptContentLoad ConversationContent(string module, string? moduleSha256)
    {
        if (_conversationContent is { } cached && cached.Module == module && cached.ModuleSha256 == moduleSha256 && cached.Load.Content?.Changed != true)
            return cached.Load;
        ReleaseConversationContent();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var load = AreaContentRoot.OpenScripts(module);
        GD.Print($"ARC-SCRIPT-011 script content status={load.Status} detail={load.Detail} ms={System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0}");
        _conversationContent = (module, moduleSha256, load);
        return load;
    }

    /// <summary>Disposes the script content; the caller has dropped the conversation host that borrowed it.</summary>
    private void ReleaseConversationContent()
    {
        _conversationContent?.Load.Content?.Dispose();
        _conversationContent = null;
    }

    private void UnbindAreaConversations()
    {
        EndConversation();
        UnbindAreaCompanions();
        _conversationHost = null; _conversationNotice = null; _talkOpenPending = null; _conversationEndPending = null; _voiceStart = null; _storyStatus = null;
    }

    private bool TalkMapActive => _conversationHost is not null && (!InCave || _areaCompanions is { Companions.Count: > 0 });

    private (long X, long Y)? ActorCell()
    {
        if (_worldActor.Session is not AreaGridSession session) return null;
        var world = session.Chart.ToWorld(session.State.CommittedCell);
        return (world.X, world.Y);
    }

    /// <summary>The dialog NPC that is the frontmost pickable object under the screen point, if any (ARC-UI-005 pick:
    /// an NPC behind another opaque, not click-through sprite is not clicked through it).</summary>
    private AreaSpeaker? SpeakerAtScreen(Vector2 screen) =>
        !TalkMapActive || AreaObjectAtScreen(screen) is not { } identity ? null : PresentSpeaker(identity);

    /// <summary>The speaker of the object <paramref name="identity"/> standing in the shown map's world: one of the map's own dialog NPCs, or
    /// (ARC-DEV-081, MIG5) a companion carried here from another map, listed by the one host as it is asked for; null for anything else.</summary>
    private AreaSpeaker? PresentSpeaker(AreaObjectKey identity)
    {
        AdmitCompanionSpeakers();
        return _conversationHost!.Speakers.FirstOrDefault(candidate => candidate.Row.Key == identity && SpeakerPresent(candidate));
    }

    /// <summary>Lists every companion standing here as a speaker of the host (idempotent; a companion of the map's own is already listed).</summary>
    private void AdmitCompanionSpeakers()
    {
        foreach (var companion in _areaCompanions?.Companions ?? []) AdmitCompanion(companion.Template);
    }

    /// <summary>ARC-DEV-081: admits one companion to the host (<see cref="AreaConversationHost.AdmitVisitor"/>); a companion whose
    /// stored dialog state the session cannot read (a damaged save) is refused, named once on the status line and in the log.</summary>
    private AreaSpeaker? AdmitCompanion(AreaCompanionTemplate template)
    {
        if (_conversationHost is not { } host) return null;
        var before = host.Speakers.Count;
        var speaker = host.AdmitVisitor(template, out var refusal);
        if (refusal is not null)
        {
            _conversationNotice = $"companion script {template.Speaker.ScriptId} not talkable: its home-map dialog state is unreadable ({refusal})";
            GD.Print($"ARC-DEV-081 companion refused script={template.Speaker.ScriptId} home={template.Home.RuntimeMap}: {refusal}");
        }
        else if (host.Speakers.Count > before)
            GD.Print($"ARC-DEV-081 companion admitted script={template.Speaker.ScriptId} home={template.Home.RuntimeMap} shown={host.Map.RuntimeMap} index={speaker!.Index} inventory={host.InventoryWired}");
        return speaker;
    }

    /// <summary>The host that lists a speaker: the shown map's; null for a speaker it does not list (a speaker's index means something
    /// only in the host that holds it). The self-test's synthetic map has no dialog NPC, so its stand-in speaker
    /// (<see cref="_selfTestStandInSpeaker"/>) talks through the shown host.</summary>
    private AreaConversationHost? HostOf(AreaSpeaker speaker) =>
        _conversationHost is { } host && (host.Speakers.Contains(speaker) || (SelfTestBootstrap && ReferenceEquals(speaker, _selfTestStandInSpeaker))) ? host : null;

    // The viewer self-test's stand-in speaker (a map row; the synthetic core has no dialog NPC), routed to the shown host.
    private AreaSpeaker? _selfTestStandInSpeaker;

    /// <summary>ARC-DEV-081: before a deferred call runs, lists its attachee when that is a companion standing here, so the host takes
    /// it as one of its own objects (<see cref="AreaScriptHost.Local"/>).</summary>
    private void AdmitCallAttachee(Arcanum.Session.SessionScriptCall call)
    {
        if (call.Attachee is { } attachee && _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == attachee.Entity) is { } companion)
            AdmitCompanion(companion.Template);
    }

    /// <summary>The nearest speaker in reach: the shown map's present speakers and the companions standing here.</summary>
    private AreaSpeaker? NearestTalkable(long x, long y)
    {
        AdmitCompanionSpeakers();
        return _conversationHost!.Nearest(x, y, SpeakerCell, SpeakerPresent);
    }

    /// <summary>
    /// A guarded left press (see <c>WorldRouteClick</c>): true when it hit a dialog NPC and the click rules (GS26) made it a talk. ARC-DEV-169 (MIG13 S11a): the click is an <see cref="ObjectClickRequest"/>; the hero's talk is goal 21 of the
    /// goal table (<see cref="AreaHeroRunsHost.Talk"/>): its steps test the range, walk the hero next to the NPC (goal 8) and ask for the dialog in the last node (<see cref="ViewerHeroPorts.OpenDialog"/>). There is no walk-to-talk intent any more.
    /// </summary>
    private bool TryAreaTalk(Vector2 screen, bool shift = false) => SpeakerAtScreen(screen) is { } speaker && TryAreaTalk(speaker, shift);

    /// <summary>The talk click on one speaker (ARC-DEV-280: a press on the object, or the release on a follower's portrait, 0x54ED30 either way).</summary>
    private bool TryAreaTalk(AreaSpeaker speaker, bool shift = false)
    {
        if (ConversationOpen || ActorCell() is null) return false;
        if (HeroRunsHost() is null)
        {
            // No session, so no table (the synthetic fixtures): nothing runs the goal, so a speaker within reach talks at once and a farther one is not approached.
            if (ActorCell() is not { } here) return false;
            if (AreaConversationHost.Distance(speaker, here.X, here.Y, SpeakerCell) <= _conversationHost!.Profile.Reach) { StopWorldRoute("ROUTE_REPLACED_BY_TALK"); BeginConversation(speaker); }
            else _conversationNotice = "no goal table here: the talk goal cannot walk to the NPC";
            return true;
        }
        CancelAreaUseApproach("a talk click replaced it"); CancelInventoryApproach("a talk click replaced it");
        _talkOpenPending = null; // a dialog the last talk asked for and that has not opened yet is dropped by a new order
        var request = HeroRequests.Apply(new ObjectClickRequest(TalkTargetOf(speaker), Shift: shift));
        if (request.Click != Arcanum.Simulation.Goals.HeroClickGoal.Talk) return false;
        _conversationNotice = request.Outcome == HeroRequestOutcome.Done ? $"talking: goal 21 started at script {speaker.ScriptId}" : "the talk was refused";
        GD.Print($"ARC-DEV-169 talk-click outcome={request.Outcome} goal={request.Click} script={speaker.ScriptId}");
        RefreshReadyStatus();
        return true;
    }

    /// <summary>The target string a talk goal holds for <paramref name="speaker"/>: its session entity (a creature of the shown map, or a companion carried here), else the speaker's index in the host.</summary>
    private string TalkTargetOf(AreaSpeaker speaker) =>
        (_combatHost is not null && _areaSession is not null ? AreaTargetOf(speaker.Row.Key)?.Entity : null) ?? "speaker:" + speaker.Index;

    /// <summary>The speaker a talk goal's target string names, or null when it is not one the host lists.</summary>
    private AreaSpeaker? SpeakerOfTarget(string target) =>
        _conversationHost?.Speakers.FirstOrDefault(speaker => TalkTargetOf(speaker) == target);

    /// <summary>
    /// The old walk-to-talk cancel: the talk goal ends (its walk stops with it) and a dialog still asked for is dropped. The click that replaces the talk with another action interrupts the run
    /// through the table already; the sites that call this for a quick load, a downed hero, the stick, a reset or a round's start are the ones the table's own sweeps do not reach.
    /// </summary>
    private void CancelTalkApproach(string why)
    {
        var ended = ShownHeroRunsHost?.EndTalk(why) == true; // (a host that still belongs to a replaced session has given its runs up already)
        if (_talkOpenPending is null && !ended) return;
        _talkOpenPending = null; _conversationNotice = "walk to talk cancelled: " + why;
    }

    /// <summary>The hero's talk goal reached its last node (0x42AF00): the dialog is asked for, and opens at the frame's next safe point under the click guards (focus, modal windows, reset/reload).</summary>
    private void RequestTalkDialog(string target)
    {
        if (SpeakerOfTarget(target) is { } speaker) _talkOpenPending = speaker;
        else _conversationNotice = "talk target is no longer a speaker here";
    }

    // ARC-DEV-177: the NPC whose conversation the AI gate ended (its partner turned to combat or fled): the dialog closes at the frame's next safe point.
    private string? _conversationEndPending;

    /// <summary>
    /// ARC-DEV-177 (MIG13 S11e, GT138): the dialog-end callback of the AI gate (0x5678D0): the dialog with that NPC ends as any exit does (the reaction conversation closes, the NPC remembers the PC). In the original a dialog under a window (the barter) is suspended and the callback does nothing; here the barter closes the dialog
    /// first (the merchant stays held through the open barter), so nothing is open to end. The partner is named until this runs, so the gate may call once more next frame (idempotent). No goal or turn follows.
    /// </summary>
    private void ProcessConversationEnd()
    {
        if (_conversationEndPending is not { } npc) return;
        _conversationEndPending = null;
        if (!ConversationOpen || _conversationSpeaker is not { } speaker || AreaConversationState.EntityId(speaker.Row) != npc) return;
        GD.Print($"ARC-DEV-177 the gate ended the conversation with {npc}");
        _conversationNotice = "the conversation ended: the NPC turned to combat or fled";
        EndConversation();
    }

    /// <summary>The talk that goal 21 asked for opens now; dropped under the click guards.</summary>
    private void ProcessTalkAfterRoute()
    {
        ProcessConversationEnd();
        if (_talkOpenPending is not { } speaker) return;
        _talkOpenPending = null;
        if (_worldLifecycleSession is not null || _worldResetPending || _worldReloadPending) _conversationNotice = "walk to talk cancelled: reset/reload";
        // ARC-UI-1125: an open window does not drop the dialog (the opener replaces it, 0x567460 with 0x553320); the panels outside the stack and a dialog still do.
        else if (!_worldFocused || ProgrammaticOpenBlocked || ConversationOpen || WorldUiFocus || !TalkMapActive || !SpeakerPresent(speaker, includeDead: true)) _conversationNotice = "walk to talk dropped: input quarantined/modal";
        else { BeginConversation(speaker, replaceWindows: true); return; }
        RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-UI-2030, ARC-SCRIPT-4156 (0x567460, the dialog-start callback that only a script's dialog action reaches, SU11): true when the start is refused. In order: the hero dead or unconscious, the NPC that cannot speak
    /// to the hero (<see cref="DialogCannotSpeak"/>), a second dialog (mode 3), then the combat-mode leave (ARC-COMBAT-004: a dialog leaves combat mode first and does not start while the hero is under attack). Every refusal
    /// is silent: nothing is opened, floated or said and the open window stays. A talk request asks none of this before the NPC's dialog script.
    /// </summary>
    private bool DialogStartRefused(AreaSpeaker speaker)
    {
        if (WindowRefusedForHero(InterfaceMode.Dialog))
        {
            _conversationNotice = "no dialog: the hero is dead or unconscious";
            GD.Print($"ARC-UI-2030 dialog start refused: hero down script={speaker.ScriptId}");
            return true;
        }
        if (DialogCannotSpeak(speaker)) return true;
        if (ConversationOpen)
        {
            GD.Print($"ARC-SCRIPT-4156 dialog start refused: a conversation is open script={speaker.ScriptId}");
            return true;
        }
        return !LeaveCombatModeForDialog();
    }

    /// <summary>
    /// The can-speak test at flag 0 (0x4AD800, <see cref="DialogStartCanSpeak"/>: the NPC's can-speak head, its combat focus or flight, a run that refuses the level-2 interrupt), asked by the dialog start and by the generic
    /// greeting (0x4132A0): true, with a notice, when the NPC cannot speak. The interrupt of the NPC's runs happens inside it.
    /// </summary>
    private bool DialogCannotSpeak(AreaSpeaker speaker)
    {
        var answer = DialogStartCanSpeak(speaker);
        if (answer == Arcanum.Simulation.Reaction.CanSpeakRules.Free) return false;
        _conversationNotice = $"no dialog: the NPC cannot speak (answer {answer})";
        GD.Print($"ARC-UI-2030 dialog start refused: can-speak answer={answer} script={speaker.ScriptId}");
        return true;
    }

    /// <summary>
    /// ARC-AI-1320 (GT122, 0x57CC70 for a body without spell flag 0x2000000): the talk goal reached its last node with the dead NPC: its dialog script (point 9) runs with the hero as the triggerer and its effects apply (0x441980 has no death test).
    /// A dialog action ends at the start callback 0x567460, which refuses silently (no window, no reaction conversation); a script that runs default makes the generic greeting, which for a body is the empty line: the old bubble of
    /// the body is replaced by nothing, no sound plays and the body is neither turned nor interrupted. The hero is not turned either.
    /// </summary>
    private void BeginDeadTalk(AreaSpeaker speaker)
    {
        _conversationNotice = null;
        if (HostOf(speaker) is not { } host) { _conversationNotice = $"dialog NPC script {speaker.ScriptId} has no host here"; RefreshReadyStatus(); return; }
        AreaConversationStart start;
        try { start = host.Begin(speaker, deadTarget: true); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
        {
            start = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
        }
        if (start.Status == AreaConversationStartStatus.GenericGreeting && _floaters is { } layer && layer.Bubbles.Remove(AreaConversationState.EntityId(speaker.Row))) layer.Redraw();
        _deadTalkStarts++; _deadTalkStatus = start.Status;
        GD.Print($"ARC-AI-1320 dead target talk status={start.Status} detail={start.Detail} script={speaker.ScriptId}");
        RefreshReadyStatus();
    }

    /// <summary>ARC-AI-1320: how many talk goals ended at a dead NPC's script (the smoke counts it).</summary>
    private int _deadTalkStarts;
    private AreaConversationStartStatus? _deadTalkStatus;

    /// <param name="replaceWindows">ARC-UI-1125: a talk the hero's goal 21 asked for (not a click, which the game view's guard keeps out of every window):
    /// an open window other than a dialog leaves first, as the original's dialog opener pops the top mode and pushes mode 3 (0x553320), after the
    /// combat tests (0x567460 returns before it pops).</param>
    private void BeginConversation(AreaSpeaker speaker, bool replaceWindows = false)
    {
        if (_conversationHost is null || _conversationPanel is null) return;
        if (!replaceWindows && !WindowCanOpen(InterfaceMode.Dialog)) return;
        // ARC-AI-1320 (GT122): the talk goal's call (0x57CC70) runs the speaker's script point 9 before the dialog start's refusals, and a dead NPC without the spoken-with flag opens no window.
        if (replaceWindows && SpeakerDead(speaker) && !SpeakerSpokenWith(speaker)) { BeginDeadTalk(speaker); return; }
        // The viewer holds one conversation: with one open the second start only asks the refusals (the NPC's interrupt stays) and runs no script; the talk goal's dialog is dropped before this (ProcessTalkAfterRoute).
        if (replaceWindows && ConversationOpen) { DialogStartRefused(speaker); RefreshReadyStatus(); return; }
        QuarantineWorld();
        _conversationNotice = null;
        AreaConversationStart start;
        if (HostOf(speaker) is not { } host) { _conversationNotice = $"dialog NPC script {speaker.ScriptId} has no host here"; RefreshReadyStatus(); return; }
        // ARC-SCRIPT-4156 (SU15, SU21; 0x57CC70): point 9 runs first with no test. The refusals, the NPC's interrupt and the combat-mode leave are the dialog action's start (0x567460, asked after the run's effects,
        // ARC-SCRIPT-1598); a run-default talk asks only can-speak, for the greeting; a skip default without a dialog action asks nothing.
        try { start = host.Begin(speaker, startRefused: DialogStartRefused, greetingRefused: DialogCannotSpeak); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
        {
            start = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
        }
        PresentTalkStart(host, speaker, start, replaceWindows);
    }

    /// <summary>What a talk request shows after its dialog script ran: nothing (a refused start, a script that skipped default), the generic greeting, or the dialog window.</summary>
    private void PresentTalkStart(AreaConversationHost host, AreaSpeaker speaker, AreaConversationStart start, bool replaceWindows)
    {
        if (start.Status == AreaConversationStartStatus.DialogStartRefused) { RefreshReadyStatus(); return; }
        // ARC-SCRIPT-4143 (SU15, 0x57CC70): a dialog point that answered skip default without a dialog action ends the talk request: no window opens and an open one stays; what the run did (a floating line) is all the player sees.
        if (AreaTalkPresentation.Of(start) == AreaTalkShows.Nothing)
        {
            GD.Print($"ARC-SCRIPT-005 conversation status={start.Status} detail={start.Detail} phase=");
            // The run's effects may have changed the party, as at any dialog end.
            FinishConversation(null, resume: false);
            _voiceStart = start; // smokes read the status; the voice acts only while a conversation is open
            return;
        }
        // ARC-DEV-324 (B24, GT219): a talk whose dialog point ran default shows the generic greeting as a floating line over the NPC (the host queued it on
        // AreaScriptHost.TakeFloats) and opens no window (0x57CC70 calls 0x5681C0 for the text and 0x568540 for the floater).
        if (AreaTalkPresentation.Of(start) == AreaTalkShows.Greeting)
        {
            _voiceStart = start; // smokes read the status; the voice acts only while a conversation is open
            // ARC-SCRIPT-4156: a refused can-speak is an empty line: it replaces the NPC's bubble.
            if (start.EmptyLine && _floaters is { } shown && shown.Bubbles.Remove(AreaConversationState.EntityId(speaker.Row))) shown.Redraw();
            // ARC-UI-2029 (TB26): the greeting is a speech display with the hero as listener (0x5681C0): the NPC turns to it when idle.
            if (start.GreetingLine is not null || start.EmptyLine) AreaAiHostNow()?.FaceListener(AreaConversationState.EntityId(speaker.Row), Arcanum.Simulation.Ai.AiSchedulerRules.Pc);
            GD.Print($"ARC-DEV-324 generic greeting speaker={speaker.ScriptId} line={start.GreetingLine ?? "none"} detail={start.Detail}");
            RefreshReadyStatus();
            return;
        }
        if (EndsAtStart(speaker, start, scripted: false)) { RefreshReadyStatus(); return; }
        if (replaceWindows && !ClearWindowsForProgrammaticOpen(InterfaceMode.Dialog, "talk goal dialog")) return;
        OpenConversation(speaker, start);
        GD.Print($"ARC-SCRIPT-005 conversation status={start.Status} detail={start.Detail} phase={start.Conversation?.Phase}");
        // ARC-WORLD-058: the greeting texts (read at the host's first conversation) and where the first NPC line came from.
        if (host.GreetingTexts is { } texts)
            GD.Print($"ARC-WORLD-058 greeting texts status={texts.Status} detail={texts.Detail} line={start.Conversation?.NpcLine?.Origin?.Kind.ToString() ?? "record"}");
        RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-SCRIPT-046: opens the conversation a tile script (or a script it called) asked for with its dialog action, the PC with
    /// <paramref name="speaker"/>, as a talk opens (combat mode left first; none while the hero is under attack or a window is modal).
    /// The run's effects are applied already; the DLG starts at the action's node without a dialog script run. A native smoke holds it
    /// unless its stage observes scripted conversations (ARC-WORLD-118).
    /// </summary>
    private void BeginScriptedConversation(AreaSpeaker speaker, Arcanum.Scripting.Scr.ScrDialogStart dialog)
    {
        // ARC-WORLD-118: in a native smoke a conversation a script opens on its own (a companion's or the PC's step onto a script tile,
        // a sector run) would quarantine the world and stop the smoke's own walk, so only a stage that observes it lets it open; the
        // script's run stands, the conversation is logged as held.
        if (_nativeSmoke && !_smokeTakesScriptedConversations)
        {
            GD.Print($"ARC-WORLD-118 scripted conversation held by the smoke script={dialog.Script} node={dialog.Node} speaker={speaker.ScriptId}");
            return;
        }
        // ARC-UI-1125: an open window does not stop it (the opener replaces it); a panel outside the stack still does (the original knows none of them, so this guard is the viewer's own).
        if (_conversationHost is null || _conversationPanel is null || ProgrammaticOpenBlocked)
        {
            GD.Print($"ARC-SCRIPT-046 scripted conversation not opened script={dialog.Script} node={dialog.Node}: a panel is open");
            return;
        }
        if (HostOf(speaker) is not { } host) { _conversationNotice = $"dialog NPC script {speaker.ScriptId} has no host here"; RefreshReadyStatus(); return; }
        if (DialogStartRefused(speaker)) { RefreshReadyStatus(); return; }
        QuarantineWorld();
        _conversationNotice = null; _talkOpenPending = null; _conversationEndPending = null;
        AreaConversationStart start;
        try { start = host.BeginScripted(speaker, dialog); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
        {
            start = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
        }
        if (EndsAtStart(speaker, start, scripted: dialog.Point != Arcanum.Scripting.Scr.ScrPoint.Dialog)) { RefreshReadyStatus(); return; }
        if (!ClearWindowsForProgrammaticOpen(InterfaceMode.Dialog, "scripted dialog")) return;
        OpenConversation(speaker, start);
        // ARC-SCRIPT-047: tells the smoke stages a start at another point than the dialog point (every start resumes the speaker's dialog slot on "return to script", ARC-SCRIPT-2961).
        _conversationScripted = dialog.Point != Arcanum.Scripting.Scr.ScrPoint.Dialog;
        GD.Print($"ARC-SCRIPT-046 scripted conversation status={start.Status} detail={start.Detail} phase={start.Conversation?.Phase}");
        RefreshReadyStatus();
    }

    /// <summary>ARC-SCRIPT-046: as above for the conversation a tile or sector run asked for: the speaker is the dialog NPC of the shown
    /// map whose entity the action's attachee names (the host refused any other); none here is a notice.</summary>
    private void BeginScriptedConversation(Arcanum.Scripting.Scr.ScrDialogStart dialog)
    {
        AdmitCompanionSpeakers();
        if (_conversationHost?.Speakers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == dialog.Npc?.Code) is { } speaker) { BeginScriptedConversation(speaker, dialog); return; }
        _conversationNotice = $"script {dialog.Script} asked for a conversation with {dialog.Npc?.Code ?? "no NPC"}, which is no dialog NPC here";
        GD.Print("ARC-SCRIPT-046 scripted conversation not opened: " + _conversationNotice);
        RefreshReadyStatus();
    }

    // ARC-SCRIPT-046: the open conversation was started by a script's dialog action at another point than the dialog point (ARC-SCRIPT-2961: its "return to script" end resumes the speaker's dialog slot all the same; the flag
    // tells the smoke stages which kind of start they saw).
    private bool _conversationScripted;

    // ARC-WORLD-118: set by a native smoke stage that observes scripted conversations (the wreck and opening stages); the others hold them.
    private bool _smokeTakesScriptedConversations;

    /// <summary>
    /// ARC-UI-2028 (ledger DF1, DF2): the NPC's last line is spoken as the dialog ends: its voice plays on (the voice of the node before stops first), and a dialog that ended at its start also floats the line as a bubble
    /// (<paramref name="bubble"/>; a reply's answer line is floated by the panel, ARC-UI-2027, before the window closes). The dialog's own bubble owner is the speaker (<see cref="_conversationSpeaker"/>).
    /// </summary>
    private void SpeakFinalLine(DialogConversation conversation, bool bubble)
    {
        // ARC-UI-2049 (ledger TB26): the speech display of a last line that ends the dialog at its start turns an idle living speaker to the hero before it makes the bubble (a reply's last line is shown by the panel's line hook, which turns it).
        if (bubble && conversation.NpcLine is not null) FaceHeroFromSpeaker();
        if (conversation.NpcLine is not { Text.Length: > 0 } line) return;
        if (bubble) ShowDialogLineBubble(line.Text, persistent: false);
        if (_audio is not null && _voiceStart is { } start && ReferenceEquals(start.Conversation, conversation))
            foreach (var command in _dialogVoice.Update(conversation, conversation.Turn, start.VoiceIdentity(conversation.NpcLine))) ExecuteVoice(command);
    }

    /// <summary>
    /// ARC-UI-2028: a dialog that starts on the NPC's last line (a refusal to talk, a script's start at a final node) opens no window (ledger DF2): the line is
    /// said and the dialog is over at once, its consequences applied as any end applies them. True when it did; the caller opens nothing then.
    /// </summary>
    private int _finalLineStartsForSelfTest;

    private bool EndsAtStart(AreaSpeaker speaker, AreaConversationStart start, bool scripted)
    {
        if (start.Conversation is not { } conversation || !AreaConversationText.EndsWithNpcLine(conversation)) return false;
        _finalLineStartsForSelfTest++;
        _conversationScripted = scripted;
        _conversationParty = start.Party;
        _conversationSpeaker = speaker;
        _voiceStart = start;
        SpeakFinalLine(conversation, bubble: true);
        GD.Print($"ARC-UI-2028 dialog ended at its start end={conversation.End?.Kind} turns={conversation.Turn} effects={conversation.Effects.Count}");
        FinishConversation(conversation, resume: true);
        return true;
    }

    private void OpenConversation(AreaSpeaker speaker, AreaConversationStart start)
    {
        if (!WindowCanOpen(InterfaceMode.Dialog)) return;
        _conversationScripted = false;
        _conversationParty = start.Party;
        _conversationSpeaker = speaker;
        _voiceStart = start;
        var title = $"Dialog NPC (script {speaker.ScriptId}, prototype {speaker.Row.PrototypeNumber})";
        var barsOn = InterfaceBarsOn;
        // ARC-UI-2029 (TB26): the dialog start's tail (0x567460) stops the hero's runs and turns it to the NPC before the first line; the concealment of both ended already in the session's reaction start (before the turn, where the original unconceals after it: a concealed hero turns at goal 53's speed here, the original's level-5 unconceal snaps it, TB26 F2).
        if (start.Status == AreaConversationStartStatus.Started) FaceHeroTowardSpeaker(interrupt: true);
        var shown = ShowConversationPanel(title, start.Conversation, start.Status == AreaConversationStartStatus.Started ? null : $"[{start.Status}: {start.Detail}]");
        // ARC-UI-1120 (HK25): the dialog start (0x567460, the single-player branch) describes the speaker for the hero (0x57CD60, 0x553BE0, 0x43C270) as the
        // world's hover does: the speaker's examine script runs, and its window follows unless the script answered skip default.
        // Only with the interface on (0x5578C0 answers 0).
        if (shown && barsOn && start.Status == AreaConversationStartStatus.Started) DescribeDialogSpeaker(speaker);
    }

    /// <summary>
    /// ARC-UI-2029 (ledger TB26): the hero turns to the dialog's speaker: at the dialog start after the level-3 interrupt of its runs (<paramref name="interrupt"/>), and when its chosen reply is shown (the speech
    /// display's turn of a living, idle speaker toward its listener). The turn is the rotate starter's (<see cref="FaceRequest"/>): refused for a hero that cannot act, one with a main run, or one that is not the current
    /// participant of a round; nothing happens when it already faces the speaker.
    /// </summary>
    private void FaceHeroTowardSpeaker(bool interrupt = false)
    {
        if (_conversationSpeaker is not { } speaker || !SpeakerPresent(speaker) || ShownHeroRunsHost is not { } runs) return;
        if (interrupt) runs.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.OrdinaryActions, "DIALOG_START");
        var (x, y) = SpeakerCell?.Invoke(speaker) ?? (speaker.WorldX, speaker.WorldY);
        if (_worldActor.Session is not AreaGridSession grid) return;
        var result = HeroRequests.Apply(FaceRequest.TowardWorld(grid.Chart, x, y));
        _heroFaceSpeakerForSelfTest = result;
        GD.Print($"ARC-UI-2029 hero faces the dialog speaker outcome={result.Outcome} rotation={result.Rotation?.ToString() ?? "-"} interrupt={interrupt}");
    }

    /// <summary>ARC-UI-2029 (ledger TB26): the NPC's dialog line is a speech display with the hero as listener: a living NPC that runs no animation of its own turns to the hero.</summary>
    private void FaceHeroFromSpeaker()
    {
        if (DialogBubbleOwner() is not { } owner) return;
        // The ask is counted before the host is read: a smoke run keeps the AI host off unless its stage asks for it, and the ask is what the talk smoke checks.
        _speakerFaceCallsForSelfTest++;
        if (AreaAiHostNow() is not { } ai) return;
        var turned = ai.FaceListener(owner, Arcanum.Simulation.Ai.AiSchedulerRules.Pc);
        GD.Print($"ARC-UI-2029 dialog speaker faces the hero turned={turned}");
    }

    // ARC-UI-4173: the answer of the last turn of the hero toward the dialog's speaker; read by the talk smoke.
    private HeroRequestResult? _heroFaceSpeakerForSelfTest;

    // ARC-UI-2049: how many times the dialog's speech display asked its speaker to face the hero (every NPC line of a dialog, the last line included); read by the talk smoke.
    private int _speakerFaceCallsForSelfTest;

    /// <summary>ARC-UI-1120 (HK25): the examine of the dialog's speaker at the dialog start, once; the speaker's window is described again even when
    /// the pointer already held it (the original draws it afresh), and a speaker the shown map's hover index does not list (a companion carried
    /// here) only runs its script.</summary>
    private void DescribeDialogSpeaker(AreaSpeaker speaker)
    {
        _dialogExaminesForSelfTest++;
        var key = speaker.Row.Key;
        // ARC-UI-1281: a dialog started from the follower's portrait describes him afresh (HK25): the portrait hover's kept answer is dropped.
        _portraitHoverKey = null; _portraitAllows = null;
        // The speaker's window is drawn when the bars show (the viewer hides them while the dialog is open: PROJECT); the script runs either way.
        if (_gameBarPanel is { Visible: true } && _hoverIndex is { } index && index.Contains(key)) { _hoverWindowKey = null; SyncHoverWindow(key); }
        else ExamineAllows(speaker.Row);
    }

    private int _dialogExaminesForSelfTest;

    /// <summary>ARC-DEV-109: shows the conversation panel through the stack (mode 3); the smoke that holds a conversation open uses it too.</summary>
    private bool ShowConversationPanel(string title, DialogConversation? conversation, string? note) =>
        OpenWindowMode(InterfaceMode.Dialog, () =>
        {
            // ARC-UI-071 (B29): the panel's texts in the original's font art (null without a game folder: the viewer's font).
            _conversationPanel!.SetFonts(TextFonts());
            _conversationPanel.NumberedReplies = DialogRepliesNumbered;
            _conversationPanel.OriginalReplyRows = !DialogDiagnostics;
            _conversationPanel.ClickBandsDrift = DialogReplyRowsDrift;
            _conversationPanel.DiagnosticChromeHidden = !DialogDiagnostics;
            _conversationPanel.Open(title, conversation, note);
        }, () => _conversationPanel!.CloseView());

    // ARC-SCRIPT-009: the speaker of the open conversation, whose dialog script resumes when the DLG returns to it.
    private AreaSpeaker? _conversationSpeaker;

    private void EndConversation() => EndConversation(resume: false);

    private void EndConversation(bool resume)
    {
        if (_conversationPanel is null || !ConversationOpen) return;
        var conversation = _conversationPanel.Conversation;
        GD.Print($"ARC-SCRIPT-005 conversation closed phase={conversation?.Phase} end={conversation?.End?.Kind} turns={conversation?.Turn} effects={conversation?.Effects.Count}");
        CloseWindowMode(InterfaceMode.Dialog);
        // ARC-UI-2028: an end with the NPC's last line speaks its voice in the close itself (the panel floated the line, ledger DF1).
        if (conversation is not null && AreaConversationText.EndsWithNpcLine(conversation)) SpeakFinalLine(conversation, bubble: false);
        FinishConversation(conversation, resume);
    }

    /// <summary>The end of a conversation after its window is gone (or never opened): the reaction closes, the speaker's consequences are applied, a follow-up window or script opens.</summary>
    private void FinishConversation(DialogConversation? conversation, bool resume)
    {
        // ARC-WORLD-043: every exit closes the NPC's reaction conversation (the original's dialog end), before a resumed
        // script may start the next one; the NPC now remembers the PC.
        if (_conversationHost is { } talk && !talk.EndReaction() && talk.ReactionFailure != Arcanum.Session.GameSessionFailure.None)
            _conversationNotice = $"the session refused to end the NPC's reaction conversation ({talk.ReactionFailure})";
        // ARC-UI-045 (ARC-UI-043 voice): the voice plays on after a close, but the conversation must not outlive it: its ports reach the area
        // host and its snapshot, which a reload or map change would otherwise keep alive.
        _voiceStart = null; _dialogVoice.Release();
        // ARC-WORLD-016: a refused follow names its reason (the generated refusal line text is not loaded).
        if (_conversationParty?.LastRefusal is { } refused) _conversationNotice = $"follow refused: {refused}";
        _conversationParty = null;
        if (_areaSession is { } party) _areaCompanions?.Refresh(party);
        // ARC-WORLD-037: in map mode a speaker that joined (or left) becomes (or stops being) a moving companion.
        if (_readyMapName is not null && _areaSession is not null && _conversationHost is { PartyWired: true }) { RecordAreaCompanions("dialog"); BindAreaCompanions(); }
        // ARC-SCRIPT-009: a "return to script" end resumes the speaker's dialog script through the dispatcher; a new
        // dialog action opens the next conversation, anything else is a notice.
        var speaker = _conversationSpeaker; _conversationSpeaker = null;
        // ARC-UI-2027 (0x5678D0 → 0x4D6160 −1): the NPC's line bubble stops being persistent.
        ExpireDialogLineBubble(speaker);
        var talkHost = _conversationHost;
        _conversationScripted = false;
        // ARC-TECHNOLOGY-006: SU ended the talk; the window opens with the NPC as crafter and the talk does not resume (NC2).
        if (conversation?.End is { Kind: DialogEndKind.SchematicWindow } && talkHost?.TakeSchematicCrafter() is { } crafter && _areaSession is not null)
            QueueDialogSchematics(crafter);
        // ARC-UI-050: b: ended the talk; the barter window opens with the speaker as merchant and the talk does not resume (BT7).
        if (conversation?.End is { Kind: DialogEndKind.BarterWindow } && talkHost?.TakeBarterMerchant() is { } merchant && _areaSession is not null)
            QueueDialogBarter(talkHost, merchant);
        // ARC-SCRIPT-1358: l: ended the talk; the world map opens as for the bar's Map button and the talk does not resume (ledger VA5).
        if (conversation?.End is { Kind: DialogEndKind.WorldMapWindow } && talkHost?.TakeWorldMapRequest() == true && _areaSession is not null)
            QueueDialogWorldMap();
        // ARC-UI-088: c-e ended the talk; the NPC's character sheet opens and the talk does not resume (WN2).
        if (conversation?.End is { Kind: DialogEndKind.NpcSheetWindow } && talkHost?.TakeNpcSheetSpeaker() is { } sheetSpeaker && _areaSession is not null)
            QueueDialogNpcSheet(talkHost, sheetSpeaker);
        // ARC-UI-1731: ii or ri ended the talk; the item identify or repair window opens and the talk does not resume (WN1, WN2).
        if (conversation?.End is { Kind: DialogEndKind.ItemIdentifyWindow or DialogEndKind.ItemRepairWindow } && talkHost?.TakeItemServiceRequest() is { } serviceRequest && _areaSession is not null)
            QueueDialogItemService(talkHost, serviceRequest);
        // ARC-SCRIPT-2961 (ledger TG10, 0x567E30 → 0x568480): the resume is the speaker's dialog point (9) whichever script or point started the talk; a use, tile or call-script start resumes it too.
        if (resume && conversation?.End is { Kind: DialogEndKind.ReturnToScript, ScriptLine: { } line } && speaker is not null && talkHost is not null)
        {
            AreaConversationStart resumed;
            // ARC-SCRIPT-2760: the resumed script may name a carried companion as the next speaker; admission is on demand (as BeginScriptedConversation's).
            AdmitCompanionSpeakers();
            try { resumed = talkHost.Resume(speaker, line, startRefused: DialogStartRefused); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DatException)
            {
                resumed = new(AreaConversationStartStatus.EntryError, null, speaker, exception.GetType().Name);
            }
            GD.Print($"ARC-SCRIPT-009 script resumed line={line.Value} status={resumed.Status} detail={resumed.Detail}");
            // ARC-UI-2028: a resumed script that lands on the NPC's last line ends at its start as well (no window).
            // ARC-SCRIPT-2760: the resumed script may have called another NPC's dialog point (the dialog action's attachee), and the conversation opens with that NPC; its own "return to script" end resumes its slot.
            if (resumed.Status == AreaConversationStartStatus.Started)
            {
                var next = resumed.Speaker ?? speaker;
                if (!EndsAtStart(next, resumed, scripted: false)) OpenConversation(next, resumed);
                RefreshReadyStatus();
                return;
            }
            _conversationNotice = $"script continued: {resumed.Status}: {resumed.Detail}";
        }
        QuarantineWorld(); RefreshReadyStatus();
    }

    /// <summary>While the panel is open it owns every key: none is redirected to a dialog or original action.</summary>
    /// <summary>
    /// The open dialog owns every key event. ARC-UI-2019: under the Steamwoven setting a plain digit key 1-5 (row or keypad) chooses the reply
    /// with that number; the original's dialog reads no key (F0), so Original and every other key do nothing.
    /// </summary>
    private bool HandleConversationKey(InputEventKey key)
    {
        if (!key.Pressed || key.Echo || key.CtrlPressed || key.AltPressed || key.ShiftPressed || key.MetaPressed || _conversationPanel is null) return true;
        // The live setting, not the one at open: a rule-mode switch over the open dialog (Esc, Options) changes the digits at once.
        _conversationPanel.NumberedReplies = DialogRepliesNumbered;
        var code = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        var digit = code switch
        {
            >= Key.Key1 and <= Key.Key5 => (int)(code - Key.Key0),
            >= Key.Kp1 and <= Key.Kp5 => (int)(code - Key.Kp0),
            _ => 0,
        };
        if (digit != 0) _conversationPanel.ChooseByDigit(digit);
        // ARC-UI-2068 (DB2): the A key is a prefilter ahead of the dialog's hook (0x57DC60 → 0x54FCF0 on the latest recent action).
        else if (code == Key.A && !PaletteOpen && HotkeysActive && _areaSession is { } session && session.QueryHotkeys().Recent[0] is { IsEmpty: false } latest) ActivateHotkey(latest, "A");
        return true;
    }

    /// <summary>ARC-UI-2019: replies are numbered, and a digit chooses one, except under the Original interface setting (no session: Steamwoven).</summary>
    /// <summary>ARC-UI-2025: the Original interface setting hits the band's rows with the original's click bands, y / 20 (no session: Steamwoven hits the drawn row).</summary>
    private bool DialogReplyRowsDrift => _areaSession?.Rules.Interface.DialogReplyRowsDrift == true;

    /// <summary>
    /// ARC-UI-2268 (answers #2073): the dialog window is the original's reply band in both settings, with no header, outcome, effects ledger, hint, Leave or cancel leave;
    /// the diagnostic panel (plain stack, chrome) draws only when the process is started with ARC_DIALOG_DIAGNOSTICS=1.
    /// </summary>
    private static readonly bool DialogDiagnostics = System.Environment.GetEnvironmentVariable("ARC_DIALOG_DIAGNOSTICS") == "1";

    private bool DialogRepliesNumbered => _areaSession?.Rules.Interface.DialogRepliesUnnumbered != true;

    private void HandleConversationPulse(IntentFrame intent)
    {
        if (intent.Cancel) _conversationPanel!.Cancel();
        else if (intent.MenuPressedDirection != 0) _conversationPanel!.Navigate(intent.MenuPressedDirection);
        else if (intent.Confirm) _conversationPanel!.Confirm();
    }

    private string ConversationStatus()
    {
        if (_conversationHost is null) return string.Empty;
        if (ConversationOpen) return DialogRepliesNumbered ? " | conversation open: click a reply or press its number" : " | conversation open: click a reply";
        return ConversationPrompt() + StoryStatus();
    }

    private string ConversationPrompt()
    {
        if (_conversationNotice is { } notice) return $" | {notice}";
        if (TalkMapActive) AdmitCompanionSpeakers();
        if (!TalkMapActive || _conversationHost!.Speakers.Count == 0)
            return " | talk: no dialog NPC on this map";
        return ActorCell() is { } cell && NearestTalkable(cell.X, cell.Y) is { } speaker
            ? $" | dialog NPC script {speaker.ScriptId} in reach: left-click it to talk"
            : $" | talk: left-click a dialog NPC ({_conversationHost!.Speakers.Count(SpeakerPresent)} on this map; walks next to it first)";
    }

    // ARC-SCRIPT-006: what the dialogs left in the session (survives the cave trip). The status line is rebuilt
    // every frame, so the text is cached per session revision (every story or NPC change moves it).
    private (AreaConversationHost Host, long Revision, int Speakers, string Text)? _storyStatus;

    private string StoryStatus()
    {
        var host = _conversationHost!;
        var revision = _areaSession!.Version.Revision;
        if (_storyStatus is { } cached && ReferenceEquals(cached.Host, host) && cached.Revision == revision && cached.Speakers == host.Speakers.Count) return cached.Text;
        var story = host.State.Story;
        var followers = Enumerable.Range(0, host.Speakers.Count).Count(host.State.Follows);
        var text = $" | session story: quests {story.Quests.Count}, rumors {story.Rumors.Count}, followers {followers}";
        _storyStatus = (host, revision, host.Speakers.Count, text);
        return text;
    }
}
