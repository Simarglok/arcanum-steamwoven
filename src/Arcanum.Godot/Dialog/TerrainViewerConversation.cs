using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Dialog;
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
    private protected AreaConversationHost? _conversationHost;
    private protected AreaConversationPanel? _conversationPanel;
    private protected string? _conversationNotice;
    // ARC-DEV-169: the dialog goal 21's last node asked for, opened at the frame's next safe point (ProcessTalkAfterRoute).
    private protected AreaSpeaker? _talkOpenPending;
    private protected bool ConversationOpen => WindowOpen(InterfaceMode.Dialog);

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
            // ARC-DEV-193, ARC-AI-5477: the hostile check of a talk's start and of the reply step is asked of the same AI host (alive and kill-on-sight toward the hero).
            _conversationHost.NpcHostile = entity => AreaAiHostNow() is { } hostileAi && hostileAi.HostileToHero(entity);
            // ARC-SCRIPT-1732: the h: reply's healer menu reads the speaker's facts and starts its service and spells on the shown map's AI host; the spell names are the loaded spell data's.
            _conversationHost.HealerHost = AreaAiHostNow;
            _conversationHost.SpellName = spell => { AdoptSpellData(); return Arcanum.World.AreaSpellsPage.SpellName(_spellData?.Data, spell); };
            // ARC-SCRIPT-1165 (E5-c): a dialog script's add blessing and add curse take their effect from the module's tables, as a use script's do.
            _conversationHost.Scripts.BlessingEffects = BlessingEffectOf;
            WorldAssembly.LinkTalkScripts(_conversationHost, () => ReferenceEquals(_readyArea?.Snapshot, snapshot) ? UseScriptHost(snapshot) : null);
            // ARC-WORLD-2038 (TT20): the hero's teleport a dialog script or a deferred call asks for is the same request a door's script makes, queued as the map transfer the viewer takes at its next safe point (the original's ping).
            _conversationHost.Scripts.HeroTeleportRefusal = teleport => AreaMapChange.HeroTeleportRefusal(ReferenceEquals(_readyArea?.Snapshot, snapshot) ? _mapTransfers : null, teleport);
            _conversationHost.Scripts.RequestHeroTeleport = teleport =>
            {
                if (!ReferenceEquals(_readyArea?.Snapshot, snapshot) || AreaMapChange.RequestHeroTeleport(_mapTransfers, teleport) is not { } queued) return;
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
    private protected (string Module, string? ModuleSha256, AreaScriptContentLoad Load)? _conversationContent;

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

    private protected bool TalkMapActive => _conversationHost is not null && (!InCave || _areaCompanions is { Companions.Count: > 0 });

    private protected (long X, long Y)? ActorCell()
    {
        if (_worldActor.Session is not AreaGridSession session) return null;
        var world = session.Chart.ToWorld(session.State.CommittedCell);
        return (world.X, world.Y);
    }

    /// <summary>The dialog NPC that is the frontmost pickable object under the screen point, if any (ARC-UI-005 pick:
    /// an NPC behind another opaque, not click-through sprite is not clicked through it).</summary>
    private AreaSpeaker? SpeakerAtScreen(Vector2 screen) =>
        !TalkMapActive || AreaObjectAtScreen(screen) is not { } identity ? null : PresentSpeaker(identity);

    /// <summary>The speaker of the object <paramref name="identity"/> standing in the shown map's world: one of the map's own dialog NPCs, a
    /// critter the session created there that holds a dialog script (ARC-SCRIPT-4626), (ARC-DEV-081, MIG5) a companion carried here from
    /// another map, listed by the one host as it is asked for, or (ARC-SCRIPT-6390) an NPC without a dialog script, which answers with the generic greeting; null for anything else.</summary>
    private protected AreaSpeaker? PresentSpeaker(AreaObjectKey identity)
    {
        AdmitCompanionSpeakers();
        var host = _conversationHost!;
        return host.Speakers.FirstOrDefault(candidate => candidate.Row.Key == identity && SpeakerPresent(candidate))
            ?? (GreeterOf(host, identity) is { } greeter && SpeakerPresent(greeter) ? greeter : null);
    }

    /// <summary>The NPC without a dialog script <paramref name="identity"/> names: one of the shown map's rows, or a critter the session created there.</summary>
    private AreaSpeaker? GreeterOf(AreaConversationHost host, AreaObjectKey identity)
    {
        if (host.Greeters.Of(identity) is { } own) return own;
        // The pointer asks for every object under it, so only a created one goes on.
        if (identity.SourceSha256 != Arcanum.Data.Objects.CreatedObjectRows.Source || _areaSession is not { } session || _createdPrototypeRead is not { } read || host.Map.RuntimeMap != CurrentAreaMap) return null;
        return CreatedCrittersOf(session, read).Row(host.Map, "oid:" + identity.ObjectIdSha256) is { } created ? host.Greeters.Of(created) : null;
    }

    /// <summary>Lists every companion standing here as a speaker of the host (idempotent; a companion of the map's own is already listed).</summary>
    private protected void AdmitCompanionSpeakers()
    {
        // ARC-SCRIPT-4626: first, so a created critter in the party keeps its dialog script (its companion template has none).
        AdmitCreatedSpeakers();
        foreach (var companion in _areaCompanions?.Companions ?? []) AdmitCompanion(companion.Template);
    }

    /// <summary>ARC-SCRIPT-4626: lists the critters the session created on the shown map that hold a dialog script as speakers of the host
    /// (<see cref="AreaConversationHost.AdmitCreated"/>; idempotent). Hover and prompts ask it often, so it looks again only when the host, the
    /// session or its revision changed.</summary>
    private (ObjectMark Host, ObjectMark Session, long Revision) _createdSpeakersSeen;

    private void AdmitCreatedSpeakers()
    {
        if (_conversationHost is not { } host || _areaSession is not { } session || _createdPrototypeRead is not { } read || host.Map.RuntimeMap != CurrentAreaMap) return;
        var seen = (ObjectMark.Of(host), ObjectMark.Of(session), session.Version.Revision);
        if (seen == _createdSpeakersSeen) return;
        _createdSpeakersSeen = seen;
        foreach (var npc in CreatedCrittersOf(session, read).Npcs(host.Map))
        {
            var before = host.Speakers.Count;
            var speaker = host.AdmitCreated(npc.Row, out var refusal);
            if (refusal is not null) GD.Print($"ARC-SCRIPT-4626 created speaker refused entity={npc.Entity}: {refusal}");
            else if (host.Speakers.Count > before)
                GD.Print($"ARC-SCRIPT-4626 created speaker admitted entity={npc.Entity} script={speaker!.ScriptId} index={speaker.Index}");
        }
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
        _conversationHost is { } host && (host.Speakers.Contains(speaker) || host.Greeters.Holds(speaker) || (SelfTestBootstrap && ReferenceEquals(speaker, _selfTestStandInSpeaker))) ? host : null;

    // The viewer self-test's stand-in speaker (a map row; the synthetic core has no dialog NPC), routed to the shown host.
    private protected AreaSpeaker? _selfTestStandInSpeaker;

    /// <summary>ARC-DEV-081: before a deferred call runs, lists its attachee when that is a companion standing here, so the host takes
    /// it as one of its own objects (<see cref="AreaScriptHost.Local"/>).</summary>
    private void AdmitCallAttachee(Arcanum.Session.SessionScriptCall call)
    {
        AdmitCreatedSpeakers();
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
    private protected bool TryAreaTalk(AreaSpeaker speaker, bool shift = false)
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
    private protected string TalkTargetOf(AreaSpeaker speaker) =>
        _conversationHost?.Greeters.Holds(speaker) == true ? AreaConversationState.EntityId(speaker.Row) :
        (_combatHost is not null && _areaSession is not null ? AreaTargetOf(speaker.Row.Key)?.Entity : null) ?? "speaker:" + speaker.Index;

    /// <summary>The speaker a talk goal's target string names, or null when it is not one the host lists.</summary>
    private AreaSpeaker? SpeakerOfTarget(string target)
    {
        if (_conversationHost is not { } host) return null;
        var listed = host.Speakers.FirstOrDefault(speaker => TalkTargetOf(speaker) == target);
        return AreaGreeters.Talker(listed, () => host.Greeters.Named(target) ?? (listed is null ? null : GreeterOf(host, listed.Row.Key)), SpeakerPresent);
    }

    /// <summary>
    /// The old walk-to-talk cancel: the talk goal ends (its walk stops with it) and a dialog still asked for is dropped. The click that replaces the talk with another action interrupts the run
    /// through the table already; the sites that call this for a quick load, a downed hero, the stick, a reset or a round's start are the ones the table's own sweeps do not reach.
    /// </summary>
    private protected void CancelTalkApproach(string why)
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
    private protected string? _conversationEndPending;
    private void DropAskedTalks() { _talkOpenPending = null; _conversationEndPending = null; }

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

    /// <summary>ARC-SCRIPT-4327: the dialog flow of the game (Arcanum.World), over this viewer's windows, voice, bubbles and live reads (<see cref="ViewerDialogLive"/>); the quest kit shares it.</summary>
    private AreaDialogFlow? _dialogFlow;
    private protected AreaDialogFlow DialogFlow => _dialogFlow ??= new AreaDialogFlow(new ViewerDialogLive(this));

    // The flow's state as the viewer and its smokes read it (the names they used before the flow moved to Arcanum.World).
    private protected AreaSpeaker? _conversationSpeaker { get => DialogFlow.Speaker; set => DialogFlow.Speaker = value; }
    private protected AreaConversationStart? _voiceStart { get => DialogFlow.VoiceStart; set => DialogFlow.VoiceStart = value; }
    private Arcanum.Session.SessionDialogPartyPort? _conversationParty { get => DialogFlow.Party; set => DialogFlow.Party = value; }
    private Arcanum.Scripting.Scr.ScrDialogStart? _heartbeatDialog { get => DialogFlow.HeartbeatDialog; set => DialogFlow.HeartbeatDialog = value; }

    private protected void BeginConversation(AreaSpeaker speaker, bool replaceWindows = false) => DialogFlow.BeginConversation(speaker, replaceWindows);

    private void BeginScriptedConversation(Arcanum.Scripting.Scr.ScrDialogStart dialog) => DialogFlow.BeginScriptedConversation(dialog);

    // ARC-WORLD-118: set by a native smoke stage that observes scripted conversations (the wreck and opening stages); the others hold them.
    private protected bool _smokeTakesScriptedConversations;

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
        VoiceFinalLine(conversation);
    }

    /// <summary>The window of a conversation that starts (the flow has set its state): the hero turns to the speaker, the panel opens, the speaker is described.</summary>
    private void OpenConversationWindow(AreaSpeaker speaker, AreaConversationStart start)
    {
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
    private protected HeroRequestResult? _heroFaceSpeakerForSelfTest;

    // ARC-UI-2049: how many times the dialog's speech display asked its speaker to face the hero (every NPC line of a dialog, the last line included); read by the talk smoke.
    private protected int _speakerFaceCallsForSelfTest;

    /// <summary>ARC-UI-1120 (HK25): the examine of the dialog's speaker at the dialog start, once; the speaker's window is described again even when
    /// the pointer already held it (the original draws it afresh), and a speaker the shown map's hover index does not list (a companion carried
    /// here) only runs its script.</summary>
    private void DescribeDialogSpeaker(AreaSpeaker speaker)
    {
        _dialogExaminesForSelfTest++;
        var key = speaker.Row.Key;
        // ARC-UI-1281: a dialog started from the follower's portrait describes him afresh (HK25): the portrait hover's kept answer is dropped.
        _portraitHoverKey = null; _portraitAllows = null; _maintainMark.Clear();
        // The speaker's window is drawn when the bars show (the viewer hides them while the dialog is open: PROJECT); the script runs either way.
        if (_gameBarPanel is { Visible: true } && _hoverIndex is { } index && index.Contains(key)) { _hoverWindowKey = null; SyncHoverWindow(key); }
        else ExamineAllows(speaker.Row);
    }

    private protected int _dialogExaminesForSelfTest;

    /// <summary>ARC-DEV-109: shows the conversation panel through the stack (mode 3); the smoke that holds a conversation open uses it too.</summary>
    private protected bool ShowConversationPanel(string title, DialogConversation? conversation, string? note) =>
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

    private protected void EndConversation() => EndConversation(resume: false);

    private void EndConversation(bool resume)
    {
        if (_conversationPanel is null || !ConversationOpen) return;
        var conversation = _conversationPanel.Conversation;
        GD.Print($"ARC-SCRIPT-005 conversation closed phase={conversation?.Phase} end={conversation?.End?.Kind} turns={conversation?.Turn} effects={conversation?.Effects.Count}");
        // The window closes, the NPC's last line speaks, the finish follows (the flow; the close itself is ViewerDialogLive.CloseWindow).
        DialogFlow.EndConversation(conversation, resume);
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
    private protected static readonly bool DialogDiagnostics = System.Environment.GetEnvironmentVariable("ARC_DIALOG_DIAGNOSTICS") == "1";

    private protected bool DialogRepliesNumbered => _areaSession?.Rules.Interface.DialogRepliesUnnumbered != true;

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
