using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SKILLS-010: the pick-pocket skill in map mode (contract docs/world/pick-pocket-runtime.md). The palette's "Pick pocket" arms the
// skill (since ARC-UI-1113 the skill bar's Pick Pocket button arms it too); the next left press on an NPC runs the start's rules at once, at sight distance
// (PP1): a stoned target or the hero itself is refused, a "no pickpocket" or mechanical critter floats skill_ui.mes line 525, a dead one
// is looted (ARC-SKILLS-6728: at once under Original, after a walk in Steamwoven), and a living one the hero sees opens the inventory window in steal mode. There each Steal button and each
// Plant button is one attempt through the session (4 action points in the hero's subturn); a noticed failure runs the victim's
// catching-thief script, and unless it or the victim's leadership stops it, the attack event of the hero on the victim, which closes
// a window opened meanwhile. As the original, the press opens the window at sight distance, and each drag or button press closes it and walks to range 1 (ARC-DEV-186, GT144).
public partial class TerrainViewerApp
{
    // ARC-DEV-110 (MIG16 S3): the armed skill is interface mode 2 (skill target) on the viewer's stack, read as PickPocketArmed.
    // The NPC whose pocket the window shows in steal mode, and the press waiting for its walk.
    private protected string? _pickPocketVictim;

    /// <summary>The last attempt: its result and consequences, the thing and the way it went. For the pad, which tells it, and the smoke.</summary>
    private protected (SessionPickPocketResult Result, AreaPickPocketCaught? Caught, string Item, bool Plant)? _lastPickPocket;
    private protected AreaPickPocketStart? _lastPickPocketStart;

    /// <summary>The palette's Pick pocket: the next left press on an NPC picks its pocket.</summary>
    private protected void ArmPickPocket()
    {
        if (_areaSession?.QueryHero() is null || !InventoryActive) { _inventoryStatus = "pick pocket: no hero or no area inventory"; RefreshAreaStatus(); return; }
        if (AreaAiHostNow() is null) { _inventoryStatus = "pick pocket: not ready (the map's AI host is off)"; RefreshAreaStatus(); return; }
        CancelArmedLockpicks("pick pocket armed");
        CancelDisarm("pick pocket armed");
        CancelSpellTargeting("pick pocket armed");
        CancelPendingOrder("pick pocket armed");
        if (!OpenTargetMode(InterfaceMode.SkillTarget)) { _inventoryStatus = "pick pocket: not ready (a window is open)"; RefreshAreaStatus(); return; }
        _inventoryStatus = "pick pocket: press an NPC";
        GD.Print("ARC-SKILLS-010 pick-pocket armed");
        RefreshAreaStatus();
    }

    /// <summary>ARC-UI-1113: the skill bar's Pick pocket button (the hotkey bar's entry and the skill pane's button, 0x579FA0 → 0x57A0A0 with
    /// button 1): the same arming as the palette's, whose outcome is the status text it left.</summary>
    private string ArmPickPocketFromBar()
    {
        ArmPickPocket();
        return PickPocketArmed ? "pick pocket: press an NPC" : _inventoryStatus ?? "pick pocket: not ready";
    }

    // ARC-DEV-184 (MIG13 S12d): a Steal or Plant is the skill goal 33 → 86 of the table; the attempt it asks for waits here for the frame's next safe point.
    private (string Npc, string Item, bool Plant)? _pickPocketPending;
    private protected bool _pickPocketTrying; // a Steal or Plant press whose attempt has not been made yet

    private string PickPocketTargetOf(string npc) => "pp:" + npc;

    /// <summary>The row of the victim a "pp:" target names (the steal window's holder; ARC-WORLD-5730: a companion carried here too), or null.</summary>
    internal AreaObjectRecord? PickPocketRowOf(string target) => target.StartsWith("pp:", StringComparison.Ordinal) ? PickPocketVictimRow(target[3..]) : null;

    private AreaObjectRecord? PickPocketVictimRow(string npc) => KnownObjects()?.Critter(npc);

    /// <summary>The cell of a skill goal's target: a pick pocket's victim ("pp:") or a lock pick's door, window (the portal's session entity) or container (a loot target string, ARC-UI-1127).</summary>
    private CellCoord? SkillTargetCell(string target)
    {
        if (PickPocketRowOf(target) is { } row) { var (x, y) = LiveWorldCell(row); return new(checked((int)x), checked((int)y)); }
        if (ContainerOfSkillTarget(target) is { } container) { var (cx, cy) = LiveWorldCell(container.Row); return new(checked((int)cx), checked((int)cy)); }
        return _areaDoors?.PortalOf(target) is { } portal ? new(checked((int)portal.Cell.X), checked((int)portal.Cell.Y)) : null;
    }

    /// <summary>The skill goal's turn toward the victim (0x42C0F0): the hero faces it at once, drawn while it stands on its cell (as the cast's turn).</summary>
    internal bool HeroFaceSkill(string target)
    {
        if (_worldActor.Session is not AreaGridSession grid || HeroWorldCell() is not { } at || SkillTargetCell(target) is not { } there) return false;
        if (there != at)
        {
            _worldActor.TurnToward(grid.Chart.ToChart(new(there.X, there.Y)));
            PublishWorldSelection();
        }
        return true;
    }

    /// <summary>Goal 86's attempt node asked for the attempt: it is made at the next safe point.</summary>
    internal void HeroPickPocketAsked(string target, string item, bool plant)
    {
        if (target.StartsWith("pp:", StringComparison.Ordinal)) _pickPocketPending = (target[3..], item, plant);
    }

    private protected void CancelPickPocket(string why) // the skill run on the table goes too, and an attempt not yet made
    {
        try { _heroRunsHost.Last?.EndSkill("ROUTE_STOPPED_BY_SKILL_END"); }
        catch (ObjectDisposedException) { /* a replaced session */ }
        _pickPocketPending = null; _pickPocketTrying = false;
        ClosePickPocketCursor(why);
    }

    /// <summary>Only the armed skill's cursor goes: a theft already under way walks on (0x57A1A0 ends no goal).</summary>
    private void ClosePickPocketCursor(string why)
    {
        if (!PickPocketArmed) return;
        CloseTargetMode(InterfaceMode.SkillTarget);
        _inventoryStatus = "pick pocket cancelled: " + why;
    }

    /// <summary>The armed press: an NPC of the map's seed or a companion standing here (ARC-WORLD-5730) starts at once, at any distance (the walk is each attempt's); anything else cancels the skill.</summary>
    private void PickPocketPress(Vector2 screen) => PickPocketOn(AreaObjectAtScreen(screen));

    /// <summary>The armed press on an object found: the screen's pick above, or ARC-UI-1736 (FP6) a follower's portrait (the skill target mode's valid-target test and handler 0x57A1F0).</summary>
    private void PickPocketOn(AreaObjectKey? found)
    {
        if (PickPocketArmed) CloseTargetMode(InterfaceMode.SkillTarget); // SA51: pick pocket leaves it before it opens the window
        if (InventoryOpen || ActorCell() is null || found is not { } key || KnownObjects()?.CritterOf(key) is not { } npc)
        {
            _inventoryStatus = "pick pocket cancelled: not an NPC"; RefreshAreaStatus(); return;
        }
        CancelTalkApproach("a pick-pocket press replaced it"); CancelAreaUseApproach("a pick-pocket press replaced it"); CancelInventoryApproach(null);
        StartPickPocket(npc);
    }

    /// <summary>The frame's safe point of the pick pocket: the attempt goal 86 asked for is made, or the window says the run ended without it.</summary>
    private protected void ProcessPickPocketPending()
    {
        if (_pickPocketPending is { } asked)
        {
            _pickPocketPending = null; _pickPocketTrying = false;
            // ARC-DEV-323 (SL13): the attempt is goal 86's node 4, which makes it whatever the interface shows (0x42A2A0, GT204): the window the press was made in may be closed
            // (F7, Escape, the I key close it and end no goal, 0x573440), or the run may be a restored one that never had a window. Only a window open on the victim shows the outcome.
            if (_worldLifecycleSession is null && !_worldResetPending && !_worldReloadPending)
                PerformPickPocket(asked.Plant ? PickPocketDirection.Plant : PickPocketDirection.Steal, asked.Item, withoutWindow: asked.Npc == _pickPocketVictim ? null : asked.Npc);
        }
        else if (_pickPocketTrying && HeroRunsHost() is { SkillRun: null })
        {
            // The skill run ended without asking for the attempt (the victim is gone, the hero could not turn, a cancel): the status line says so.
            _pickPocketTrying = false;
            RenderPickPocket("pick pocket: the attempt did not happen");
        }
    }

    /// <summary>The start's rules (PP1) on an NPC the hero sees: the steal window, a body's loot, or a refusal.</summary>
    private protected void StartPickPocket(string npc)
    {
        _lastPickPocketStart = null;
        if (_areaSession is not { } session || AreaAiHostNow() is not { } ai || _combatHost is not { } combat) { _inventoryStatus = "pick pocket: not ready"; RefreshAreaStatus(); return; }
        var start = AreaPickPocket.Start(session, ai, combat.Fields(npc), npc);
        _lastPickPocketStart = start;
        var name = _inventoryHost!.Name(_areaSession!, npc, _hoverNames?.Catalog, WindowRecognition);
        GD.Print($"ARC-SKILLS-010 pick-pocket start entity={npc} open={start.Open?.ToString() ?? "none"} {start.Detail}");
        switch (start.Open)
        {
            case PickPocketOpen.Steal:
                StopWorldRoute("ROUTE_REPLACED_BY_PICK_POCKET");
                _pickPocketVictim = npc;
                _containerLootSession = null;
                OpenInventory(npc);
                if (!InventoryOpen) _pickPocketVictim = null;
                return;
            case PickPocketOpen.Loot when PickPocketVictimRow(npc) is { } dead && _inventoryHost.Target(session, CurrentAreaMap, dead.Key) is { Kind: AreaInventoryTargetKind.DeadNpc } body:
                // ARC-SCRIPT-4205: the skill bar runs the body's use script first (0x57A558); any other answer than run default ends here.
                if (!PickPocketCursorGoesOn(body)) return;
                if (session.Rules.Items.PickPocketCursorOpensBodyFromAfar)
                {
                    if (AreaPickPocket.BodyLetsOpen(session, ai, npc)) OpenBody(body, () => { HeroFaceSkill(PickPocketTargetOf(npc)); return AreaPickPocket.Sees(ai, npc); });
                    if (InventoryOpen) StopWorldRoute("ROUTE_REPLACED_BY_PICK_POCKET");
                    return;
                }
                // The click's use goal 81 walks to reach 1 and opens the loot window; a body with the spoken-with-dead flag is talked to (ARC-DEV-304).
                _inventoryStatus = AreaPickPocket.LootStatus(name, HeroRequests.Apply(new ObjectClickRequest(InventoryTargetOf(body.Row.Key), Alt: false)));
                RefreshAreaStatus();
                return;
            case PickPocketOpen.NotAllowed:
                _inventoryStatus = $"{name}: {SkillLine(PickPocketRules.NotAllowedLine)}";
                // The original floats this one alone, in white and over the thief, and leaves the message window as it is (0x57A320).
                FloatText(HeroFloater, SkillLine(PickPocketRules.NotAllowedLine), FloaterColor.White);
                break;
            case PickPocketOpen.NotSeen: _inventoryStatus = $"{name}: not seen, nothing happens"; break;
            case PickPocketOpen.Refused: _inventoryStatus = $"{name}: refused"; break;
            default: _inventoryStatus = $"{name}: pick pocket not ready ({start.Detail})"; break;
        }
        RefreshAreaStatus();
    }

    /// <summary>ARC-SCRIPT-4205 (ledger BU4): the use script of a dead target under the pick-pocket cursor; false when it stops the loot. The loot window's open runs the script again (0x5724E5).</summary>
    private bool PickPocketCursorGoesOn(AreaInventoryTarget body)
    {
        if (!AreaContainerLoot.HasUseScript(body.Row)) return true;
        var ran = PickPocketCursorUseScript(body.Row);
        NoteLootUseScript("pick-pocket cursor", ran);
        if (AreaContainerLoot.UseScriptRefusal(ran) is not { } refused) return true;
        GD.Print($"ARC-SCRIPT-4205 pick-pocket cursor stopped entity={body.Entity} outcome={refused.Outcome} {refused.Detail}");
        ShowLootRefusal(body.Entity, refused);
        return false;
    }

    private AreaScriptedUse PickPocketCursorUseScript(AreaObjectRecord row) =>
        _readyArea is { } area && UseScriptHost(area.Snapshot) is { } host
            ? Awarded(host, host.RunPickPocketCursorUse(row, _areaSession!.Rules.Scripts, _ => "a looted body's use script does not teleport here"))
            : new(AreaScriptedUseOutcome.ContentUnavailable, null, [], null, "no use-script host");

    private string SkillLine(int number) => (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).SkillLine(number);

    /// <summary>A Steal or Plant press in the steal window: one attempt through the session. A started one closes the window before the walk and the roll (0x575100, 0x575180 → 0x574F9F → 0x573440, GT144), which ends no goal; one that cannot start leaves it open.</summary>
    private void PickPocketAttempt(PickPocketDirection direction, string item, bool rightRelease = false)
    {
        if (!InventoryOpen || _pickPocketVictim is not { } npc || _inventoryPanel!.Holder != npc || _areaSession is not { } session) return;
        var kind = item == SessionHeroGrid.GoldEntity ? GoldPileKind() : InventoryItemKind(session, item);
        if (AreaPickPocket.RefusedBeforeLift(session, _inventoryHost!, npc, direction, item, kind, rightRelease) is { } refused)
        { _sound.MoveAnswered(item, refused); RenderPickPocket(AreaPickPocket.RefusedText(refused, direction, _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog))); return; }
        if (HeroRunsHost() is null) { EndInventory(); PerformPickPocket(direction, item, npc); return; }
        // ARC-DEV-184/186: the press is the skill goal 33: it walks within reach 1 (goal 8) in the open map and turns; the attempt is made when goal 86's node asks for it.
        if (PickPocketRowOf(PickPocketTargetOf(npc)) is null) { RenderPickPocket("pick pocket: the victim is gone"); return; }
        var started = HeroRequests.Apply(new PickPocketRequest(npc, item, direction == PickPocketDirection.Plant, _followerSkills.EitherCtrlHeld()));
        if (started.Outcome != HeroRequestOutcome.Done) { RenderPickPocket("pick pocket: the skill did not start"); return; }
        _pickPocketTrying = true;
        EndInventory();
        RenderPickPocket("pick pocket: trying");
    }

    /// <summary>The attempt itself, once goal 86 asked for it (or at once without a table): one try through the session.</summary>
    /// <param name="withoutWindow">ARC-DEV-321, ARC-DEV-323: the victim of an attempt made without the steal window of its own (a restored run's, or a run whose window was closed).</param>
    private void PerformPickPocket(PickPocketDirection direction, string item, string? withoutWindow = null)
    {
        var npc = withoutWindow ?? (InventoryOpen && _pickPocketVictim == _inventoryPanel!.Holder ? _pickPocketVictim : null);
        if (npc is null) return;
        if (_areaSession is not { } session) return;
        if (AreaAiHostNow() is not { } ai || AreaPickPocket.Victim(ai, npc) is not { } victim || PickPocketVictimRow(npc) is not { } row)
        { RenderPickPocket("pick pocket: not ready (no AI host)"); return; }
        var view = InventoryView(npc);
        var line = (direction == PickPocketDirection.Steal ? view.Loot : view.Pc).FirstOrDefault(l => l.Entity == item);
        var stack = item == SessionHeroGrid.GoldEntity ? GoldPileKind() : line?.StackKind is { Type: SessionItemType.Ammo } kind ? kind : default;
        ResumeLoadedRound();
        var world = session.QueryCombatRound() is not null ? AreaCombatWorldNow() : null;
        // Asked before the move: a stack that moves whole into another is gone after it.
        var itemName = item == SessionHeroGrid.GoldEntity ? "gold" : _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog);
        var result = AreaPickPocket.Attempt(session, _inventoryHost!, victim, direction, item, stack, world, ItemTriggersNow());
        // ARC-COMBAT-020: the charge's round events (a refused charge's next subturn) go to the round log.
        if (result.Charge is { } charge) LogRound(charge.Events);
        AreaPickPocketCaught? caught = null;
        string message;
        if (AreaPickPocket.ResultLine(result) is not { } outcome) message = $"pick pocket refused: {result.Failure}";
        else
        {
            message = $"{SkillLine(outcome)} ({(direction == PickPocketDirection.Steal ? "steal" : "plant")} {itemName}" +
                (result.Moved > 1 ? $" ×{result.Moved}" : "") + ")";
            if (result.Alignment is { } alignment) message += $"; alignment {alignment}";
            // ARC-WORLD-1283: an item the remove check refused (the no-drop flag) shows the PC's message (item.mes 111; the thief is the source of a plant and the recipient of a steal).
            if (result.Move is { PcMessage: not null } refused) message += $"; {AreaInventoryHost.Refusal(refused.Failure, refused.Verdict)}";
            if (result.Noticed)
            {
                caught = AreaPickPocket.Caught(session, row, npc, CatchingThiefScript, victimNpc => ai.HeroAttacked(victimNpc));
                message += $"; caught: {caught.Detail}";
            }
            TellPickPocket(outcome, item, direction == PickPocketDirection.Plant);
        }
        _lastPickPocket = (result, caught, item, direction == PickPocketDirection.Plant);
        _heroSkillClip.AttemptMade(session, HeroRunsHost()?.SkillRun, result.Succeeded);
        GD.Print($"ARC-SKILLS-010 pick-pocket attempt direction={direction} item={item} disposition={result.Disposition} failure={result.Failure} " +
            $"success={result.Check?.Success} critical={result.Check?.Critical} moved={result.Moved} noticed={result.Noticed} die={result.PerceptionRoll?.ToString() ?? "-"} " +
            $"fate={result.FateUsed} caught={caught?.Detail ?? "-"}");
        SyncAreaInventory();
        // A caught thief's window closes (a viewer choice: the original's window after a noticed failure was not read).
        // ARC-DEV-321: an attempt without a window of its own touches no other victim's window, nor another inventory: the status line carries its message.
        var ownWindow = InventoryOpen && _pickPocketVictim == npc;
        if (result.Noticed) { _inventoryStatus = message; if (ownWindow) EndInventory(); RefreshAreaStatus(); return; }
        if (withoutWindow is not null && !ownWindow) { _inventoryStatus = message; RefreshReadyStatus(); return; }
        RenderPickPocket(message);
    }

    /// <summary>The result line in the message window and over the hero (<see cref="AreaPickPocket.ResultLine"/>), after what the move itself had to say. An attempt the pad ordered is told by the pad's own notice, in full and
    /// alone, so the line then only goes into the message window behind the pad's screen.</summary>
    private void TellPickPocket(int line, string item, bool plant)
    {
        FlushLevelUps(TimeSpan.Zero);
        var padTells = _pad.TellsPocket(item, plant);
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, SkillLine(line)), "pick pocket", toldByPad: padTells);
        if (!padTells) FloatText(HeroFloater, SkillLine(line), line == PickPocketRules.SuccessLine ? FloaterColor.White : FloaterColor.Red);
    }

    /// <summary>The line of a repair, a lock or a trap (<see cref="AreaSkillLines"/>) in the message window and over the one who acted, after all the work did; null tells nothing. With the pad in hand its HUD alone tells it, as the plate
    /// of the target would cover a line over the head. <paramref name="padTells"/>: a notice of the pad tells it, in full and alone.</summary>
    private void TellSkill(int? told, string actor = HeroFloater, bool padTells = false)
    {
        if (told is not { } line) return;
        FlushLevelUps(TimeSpan.Zero);
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, SkillLine(line)), "skill", toldByPad: padTells);
        if (!padTells && !_pad.Plays) FloatText(actor, SkillLine(line), SkillResultLines.Good(line) ? FloaterColor.White : FloaterColor.Red);
    }

    void IHeroItemsPort.TellRepair(SessionRepairResult result) => TellSkill(AreaSkillLines.Repair(result), padTells: _pad.TellsRepair);

    private void RenderPickPocket(string message)
    {
        _inventoryStatus = message;
        if (InventoryOpen && _pickPocketVictim is { } npc) _inventoryPanel!.Render(InventoryView(npc), message);
        RefreshReadyStatus();
    }

    /// <summary>The victim's catching-thief script (point 11) through the shown map's use-script host, the PC as the triggerer.</summary>
    private AreaScriptedUse CatchingThiefScript(AreaObjectRecord row) =>
        _readyArea is { } area && UseScriptHost(area.Snapshot) is { } host
            ? Awarded(host, host.RunCatchingThief(row, _areaSession!.Rules.Scripts))
            : new(AreaScriptedUseOutcome.ContentUnavailable, null, [], null, "no use-script host");
}
