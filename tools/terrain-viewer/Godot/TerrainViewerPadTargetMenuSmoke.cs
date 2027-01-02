using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>What the stage "pad-target" lends to the stage of the menu: its simulated pad, its search for a target and its pictures.</summary>
    /// <param name="Near">The first of a kind that the hero can stand beside and the pad names there.</param>
    private sealed record PadStageKit(AreaMapRuntime Map, Func<string, Func<AreaObjectRecord, bool>, Task<AreaObjectRecord>> Near, Func<AreaObjectKey, Task<bool>> Choose, Func<InputEvent, Task> Send, Func<int, Task> Frames,
        Func<JoyButton, Task> Press, Func<string, Task> Picture, Action Settle, Action<bool, string> Require);

    /// <summary>
    /// The native stage "pad-target-menu" (only when named, on the same window as "pad-target"): the menu of a target with a simulated pad. A held shows its progress, opens the menu and does not talk; a person, a chest with lockpicks and a known trap, a
    /// thing on the ground and a round each have the entries of the game with its chances and points, and each order reaches the function the mouse calls. ARC_PAD_TARGET_CAPTURE, _SIZE and _HD work as there.
    /// </summary>
    private async Task PadTargetMenuAsync(PadStageKit kit, Func<AreaObjectRecord, bool> talks)
    {
        var (session, world, combat, require) = (_areaSession!, _pad._world, _combatHost!, kit.Require);
        var done = new List<string>();
        bool Open() => _pad.Layers.Top is PadTargetMenuPage;
        PadTargetEntry? At(PadTargetOrder order) => world.Entries.FirstOrDefault(entry => entry.Order == order);
        string All() => string.Join(" | ", world.Entries.Select(entry => $"{(entry.Grey ? "-" : "")}{entry.Text}: {entry.Detail}"));
        async Task Hold(JoyButton button, bool down) => await kit.Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });
        async Task Menu(string what, params PadTargetOrder[] wanted)
        {
            // frames: the 0.45 s of the hold on the stage's own clock
            if (!Open()) { await Hold(JoyButton.A, true); await kit.Frames(30); await Hold(JoyButton.A, false); await kit.Frames(4); }
            require(Open(), $"{what}: A held opens the menu: {_pad.Layers.Top.GetType().Name}, target {world.Target?.Name}, {world.Word}");
            require(world.Entries.Select(entry => entry.Order).SequenceEqual(wanted), $"{what}: the entries are {string.Join(", ", wanted)}: {All()}");
            var (elements, body) = (_pad.Layers.Top.Elements(), world.Target!.Body);
            require(world.Entries.All(entry => entry.Grey ? elements.Any(element => element.Id == "cannot" && element.Text.Contains($"{entry.Text}: {entry.Detail}", StringComparison.Ordinal)) : elements.Any(element => element.Id == PadTargetMenuPage.IdOf(entry.Order))), $"{what}: every entry is drawn");
            var box = elements.First(element => element.Kind == PadElementKind.Panel).Box;
            require(box.X >= body.Right || box.Right <= body.X || box.Y >= body.Bottom || box.Bottom <= body.Y, $"{what}: the menu {box} does not cover its target {body}");
        }
        // The focus goes to the entry by the D-pad, as a player's does.
        async Task Order(PadTargetOrder order)
        {
            var id = PadTargetMenuPage.IdOf(order);
            // frames: one press of the D-pad for each entry at most
            for (var i = 0; i < 12 && _pad.Layers.Focus != id; i++) await kit.Press(JoyButton.DpadDown);
            require(_pad.Layers.Focus == id, $"the D-pad goes to {order}: {_pad.Layers.Focus}");
            await kit.Press(JoyButton.A);
        }
        void EndRuns() { HeroRunsHost()?.EndSkill("the stage goes on"); kit.Settle(); }
        // The hero stands there, or beside it, and the picture follows him; false where nobody can stand.
        bool PlaceBy(AreaObjectRecord row, int dx, int dy)
        {
            var there = LiveWorldCell(row);
            try { AreaSmokePlace(kit.Map, AreaSmokeStandable(kit.Map, kit.Map.Chart.ToChart(new(checked((int)there.X + dx), checked((int)there.Y + dy))), 1)); } catch (InvalidOperationException) { return false; }
            ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            return true;
        }

        // The pocket and the followers' skills are answers of the map's AI host.
        _aiForSmoke = true;
        for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await kit.Frames(1);
        require(AreaAiHostNow() is not null, "the AI host is up");

        // A held: progress, then the menu, and never the talk that A alone begins.
        var talker = await kit.Near("talker", talks);
        await Hold(JoyButton.A, true);
        double Progress() => _pad.Layers.Prompts(world.Family).First(prompt => prompt.Id == PadWorldPage.Act).Held;
        require(Progress() is > 0 and < 1 && !Open(), $"A held shows how far it is: {Progress()}");
        await kit.Picture("menu-held");
        await kit.Frames(30);
        require(Open() && _pad.Layers.Focus == PadTargetMenuPage.IdOf(PadTargetOrder.Act), $"A held opens the menu on what A does: {_pad.Layers.Top.GetType().Name}, {_pad.Layers.Focus}");
        await Hold(JoyButton.A, false); await kit.Frames(4);
        require(Open() && ShownHeroRunsHost?.TalkRun is null && !ConversationOpen, "and neither the hold nor its release talks");
        PadTargetOrder[] person = [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickPocket, PadTargetOrder.Attack, PadTargetOrder.FromHere];
        await Menu("talker", person);
        require(At(PadTargetOrder.Act) is { Text: "Talk", Grey: false } && world.Entries.All(entry => !entry.Detail.Contains('%', StringComparison.Ordinal)), $"the pocket tells no chance: {All()}");
        if (((IViewerPadTargetMenuPort)this).PocketStart(talker.Key) is { Open: Arcanum.Simulation.Skills.PickPocketOpen.NotSeen } unseen)
            require(At(PadTargetOrder.PickPocket)!.Detail == PadTargetWords.Unseen(unseen.Sight) && unseen.Sight != Arcanum.Simulation.Ai.AwarenessReason.Facing, $"the pocket tells why he is not seen: {unseen.Detail}, {All()}");
        await kit.Picture("menu-talker");
        done.Add("held");

        // Look closely: the hover window's own lines, and back.
        await Order(PadTargetOrder.Look);
        var lines = _pad.Layers.Top.Elements().Where(element => element.Id.StartsWith("line ", StringComparison.Ordinal)).Select(element => (element.Text, element.Detail)).ToArray();
        require(lines.Length > 0 && lines.SequenceEqual(world.Target!.Lines), $"the text is the hover window's: {string.Join(" | ", lines)}");
        await kit.Picture("menu-look");
        await kit.Press(JoyButton.B);
        require(Open() && _pad.Layers.Focus == PadTargetMenuPage.IdOf(PadTargetOrder.Look), $"B leads back to the entry: {_pad.Layers.Focus}");
        await kit.Press(JoyButton.B);
        require(!Open() && world.Target?.Key == talker.Key, "and then into the world, the target kept");
        done.Add("look");

        // The attack on somebody who is no foe is asked, and let be it changes nothing.
        await Menu("talker again", person);
        await Order(PadTargetOrder.Attack);
        require(_pad.Layers.Top is PadQuestionPage && _attack is null && !HeroInCombatMode, "the attack is asked first");
        await kit.Picture("menu-question");
        await kit.Press(JoyButton.B); await kit.Frames(2);
        require(Open() && _attack is null && !HeroInCombatMode, "let be: the menu is back, no weapon is ready");
        await Order(PadTargetOrder.Attack);
        // frames: presses of the D-pad between two answers
        for (var i = 0; i < 3 && _pad.Layers.Focus != PadQuestionPage.First; i++) await kit.Press(JoyButton.DpadLeft);
        await kit.Press(JoyButton.A);
        require(HeroInCombatMode && _pad.Layers.Top is PadWorldPage, $"the answer attacks with the weapon ready: {_combatModeNotice}, {_pad.Layers.Top.GetType().Name}");
        CancelAreaAttack(null); if (HeroInCombatMode) ToggleCombatMode(); EndRuns(); await kit.Frames(2);
        done.Add("attack");

        // The pocket opens the game's steal window on this one.
        talker = await kit.Near("talker", row => row.Key == talker.Key);
        // The game asks whether the hero sees him: he turns to him first, from a place where nothing stands between them.
        var (sees, places) = (false, new List<string>());
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
        {
            var there = LiveWorldCell(talker);
            if (!PlaceBy(talker, dx, dy)) continue;
            _ = HeroRequests.Apply(FaceRequest.TowardWorld(kit.Map.Chart, there.X, there.Y));
            for (var i = 0; i < 20; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); }
            var start = ((IViewerPadTargetMenuPort)this).PocketStart(talker.Key);
            places.Add($"{ActorCell()} to {there} facing {_worldActor.State.Facing}: {start?.Open} {start?.Detail}");
            if (start?.Open == Arcanum.Simulation.Skills.PickPocketOpen.Steal && await kit.Choose(talker.Key)) { sees = true; break; }
        }
        require(sees, "the hero sees him from somewhere: " + string.Join("; ", places));
        await Menu("pocket", person);
        require(At(PadTargetOrder.PickPocket) is { Grey: false }, "his pocket can be picked: " + All());
        await Order(PadTargetOrder.PickPocket);
        require(InventoryOpen && _pickPocketVictim is { } victim && KnownObjects()!.CritterOf(talker.Key) == victim, $"the steal window opened on him: {_inventoryStatus}");
        await kit.Frames(2);
        require(_pad.Layers.Top is PadPocketPage && _pad.Canvas is { Visible: true }, $"and has the page of a pocket: {_pad.Layers.Top.GetType().Name}");
        EndRuns(); await kit.Frames(4);
        done.Add("pocket");

        // From afar "without walking up" is grey and A on it does nothing; beside him it talks and he takes no step.
        var (far, tried) = (false, new List<string>());
        foreach (var (dx, dy) in from steps in new[] { 6, 8, 5, 4 } from way in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) } select (way.Item1 * steps, way.Item2 * steps))
        {
            if (!PlaceBy(talker, dx, dy) || !await kit.Choose(talker.Key)) { tried.Add($"{dx},{dy} not named"); continue; }
            await Menu("afar", person);
            if (At(PadTargetOrder.FromHere) is { Grey: true, Detail: "out of reach" }) { far = true; break; }
            tried.Add($"{dx},{dy} in reach");
            await kit.Press(JoyButton.B);
        }
        require(far, "somewhere the pad names him and he is out of reach: " + string.Join("; ", tried));
        await kit.Picture("menu-far");
        var stood = ActorCell();
        await Order(PadTargetOrder.FromHere);
        require(Open() && ShownHeroRunsHost?.TalkRun is null, "the grey entry does nothing");
        await kit.Press(JoyButton.B);
        talker = await kit.Near("talker", row => row.Key == talker.Key);
        stood = ActorCell();
        await Menu("beside", person);
        require(At(PadTargetOrder.FromHere) is { Grey: false }, "beside him he is in reach: " + All());
        await Order(PadTargetOrder.FromHere);
        AreaSmokeFramesUntilConversation(200);
        require(ConversationOpen && ActorCell() == stood, $"he talks from where he stands: {stood} to {ActorCell()}, {_conversationNotice}");
        EndRuns(); await kit.Frames(4);
        done.Add("from here");

        await PadMenuOfChestAsync(kit, Menu, Order, At, All, EndRuns); done.Add("lock and trap");
        await PadMenuOnGroundAsync(kit, Menu, Order, At, All); done.Add("pull");

        // In a round: the entries stay, with the points of the game.
        talker = await kit.Near("talker", row => row.Key == talker.Key);
        var turns = _turnBasedSetting; _turnBasedSetting = true;
        try
        {
            ToggleCombatMode();
            var host = 29_500_000L;
            bool Heros() => session.QueryCombatRound() is { Actor.IsHero: true } && _worldGate.IsOpen;
            // frames: the turns before the hero's own, each step on the stage's own clock
            for (var i = 0; i < 120 && !Heros(); i++)
            {
                if (session.QueryRealStep(SessionRealStep.TurnBasedStep) is not null) TickAreaClock(host += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(++_areaSmokeTime));
            }
            require(Heros(), $"the hero's turn: {session.QueryCombatRound()?.Actor}");
            require(await kit.Choose(talker.Key), "the talker is the target in the round"); await kit.Frames(8);
            await Menu("round", PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickPocket, PadTargetOrder.FromHere);
            // The pad's order runs up to him, whatever gait the hover window counts with: the points are those of the plan of the turn.
            var cost = _pad.Turn.Choice.Drawn is { Order: PadTurnOrder.Act } plan ? plan.WayCost + plan.BlowCost : (int?)null;
            require(cost is > 0 && At(PadTargetOrder.Act) is { Text: "Attack" } act && act.Detail.StartsWith($"{cost} point", StringComparison.Ordinal), $"the attack tells the {cost} points of the game: {All()}");
            require(At(PadTargetOrder.PickPocket)!.Detail.Contains("point", StringComparison.Ordinal) || At(PadTargetOrder.PickPocket)!.Grey, "the pocket tells its points or why not: " + All());
            await kit.Picture("menu-round");
            await kit.Press(JoyButton.B);

            // The lock some cells away: the menu tells the way and the try together, and that is what is paid.
            async Task Step(int count)
            {
                // frames: each is a step of the stage's own clock
                for (var i = 0; i < count; i++)
                {
                    TickAreaClock(host += 50);
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(++_areaSmokeTime));
                    await kit.Frames(1);
                }
            }
            PadTurnPlan? way = null;
            foreach (var box in _readyArea!.Snapshot.Objects.Where(row => row.Type == 2 && ((IViewerPadTargetMenuPort)this).LockOf(row.Key) is not null).Take(8))
                foreach (var (dx, dy) in new[] { (3, 0), (-3, 0), (0, 3), (0, -3), (2, 2), (-2, -2) })
                {
                    if (way is not null || !PlaceBy(box, dx, dy)) continue;
                    await Step(8);
                    if (world.Things.FirstOrDefault(near => near.Key == box.Key) is not { Name: not null } thing || ActorCell() is not { } at) continue;
                    world.Choose(thing, at);
                    await Step(8);
                    if (world.Meant is { } meant && meant.Thing.Key == box.Key && _pad.Turn.MenuOf(meant.Thing, asSeen: false).Lock is { Order: PadTurnOrder.Act, WayCost: > 0, Left: > 0 } priced) way = priced;
                }
            require(way is not null, "a lock some cells away that the points pay for");
            await Menu("lock in the round", PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickLock, PadTargetOrder.Attack, PadTargetOrder.FromHere);
            var (points, starts, takes) = (session.QueryCombatRound()!.ActionPoints, session.QueryCombatSubturnStarts(), way!.WayCost + way.BlowCost);
            require(way.BlowCost == 4 && At(PadTargetOrder.PickLock) is { Grey: false } pick && pick.Detail.EndsWith($"{takes} points", StringComparison.Ordinal), $"the lock tells its {way.WayCost} and 4 points: {All()}");
            await Order(PadTargetOrder.PickLock);
            // frames: the walk and the try go by the stage's own clock
            for (var i = 0; i < 300 && (session.QueryCombatRound()?.ActionPoints != points - takes || !HeroCombat.HeroIdle); i++) await Step(1);
            GD.Print($"pad-target-menu lock in the round: {way.WayCost}+{way.BlowCost} of {points}, left {session.QueryCombatRound()?.ActionPoints}, {_portalNotice}");
            require(session.QueryCombatRound() is { Actor.IsHero: true } round && round.ActionPoints == points - takes && HeroCombat.HeroIdle && session.QueryCombatSubturnStarts() == starts,
                $"the lock took {takes} of {points} points: left {session.QueryCombatRound()?.ActionPoints}, {_portalNotice}");
        }
        finally { if (HeroInCombatMode) ToggleCombatMode(); session.EndCombatRound(session.Version); _turnBasedSetting = turns; }
        done.Add("round");
        GD.Print("native-smoke pad-target-menu PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Done = done }));
    }

    // A container: the lock only with lockpicks, the trap only when the hero knows it; both with the chance of the one who acts, and a better follower acts unless the hero keeps the job.
    private async Task PadMenuOfChestAsync(PadStageKit kit, Func<string, PadTargetOrder[], Task> menu, Func<PadTargetOrder, Task> order, Func<PadTargetOrder, PadTargetEntry?> at, Func<string> all, Action endRuns)
    {
        var (session, area, require, settings) = (_areaSession!, _readyArea!, kit.Require, _gameSettings);
        var port = (IViewerPadTargetMenuPort)this;
        var chest = await kit.Near("chest", row => row.Type == 2 && port.LockOf(row.Key) is not null && port.KnownTrapOf(row.Key) is null);
        require(_followerSkills.HeroLockpicks is null, "the hero has no lockpicks yet");
        PadTargetOrder[] plain = [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.Attack, PadTargetOrder.FromHere];
        await menu("chest", plain);
        await kit.Press(JoyButton.B);

        _ = TechSmokeGive(await TechSmokeDataAsync(), 15101); SyncAreaInventory(); await kit.Frames(4);
        var name = port.LockOf(chest.Key)!;
        await menu("chest with lockpicks", [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickLock, PadTargetOrder.Attack, PadTargetOrder.FromHere]);
        var chance = PadChance.Text(_followerSkills.LockChance(name, null));
        require(chance.Length > 0 && at(PadTargetOrder.PickLock)!.Detail == chance, $"the lock tells the hero's chance {chance}: {all()}");
        await kit.Press(JoyButton.B);

        // The trap: made as the stage "disarm" makes one, and spotted.
        var entity = AreaUseScriptHost.EntityId(chest);
        require(session.ApplyChanges(session.Version, null, [new MapChangeEdit(new(CurrentAreaMap), MapChangeKey.ForEntity(entity, AreaUseScriptHost.SlotProperty(ScrPoint.Use, "script")), 30001)]).Disposition == GameSessionDisposition.Changed, "the trap script is written");
        var (host, traps) = (UseScriptHost(area.Snapshot)!, AreaTrapsNow()!);
        require(host.TrapState(chest) is { Trapped: true }, "the chest is trapped");
        await menu("chest with a hidden trap", [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickLock, PadTargetOrder.Attack, PadTargetOrder.FromHere]);
        await kit.Press(JoyButton.B);
        require(session.MarkTrapSpotted(session.Version, AreaUseScriptHost.Trapped(chest), host.TrapBaseline(chest)!.Value, TrapObserver.Player).Disposition == GameSessionDisposition.Changed && traps.KnownTrap(chest), "the hero knows the trap");

        var before = _smokeLedNpc;
        JoinLedMapNpcForSmoke(session, area, kit.Map, string.Empty, ((AreaGridSession)_worldActor.Session!).State.CommittedCell, portraits: false);
        require(_smokeLedNpc is { } joined && joined != before, "somebody of the map follows the hero");
        var follower = _smokeLedNpc!;
        try
        {
            for (long until = 0; AreaAiHostNow()?.FollowerSkillUsers().Any(user => user.Loaded.Entity == follower) != true && SmokeWaiting(ref until);) await kit.Frames(1);
            _gameSettings = settings with { FollowerSkills = true };
            (_followerSkills.LeftCtrlForSelfTest, _followerSkills.RightCtrlForSelfTest) = (false, false);
            _followerSkills.ScoreForSelfTest = user => user is null ? 10 : 90;
            chest = await kit.Near("chest", row => row.Key == chest.Key);
            PadTargetOrder[] both = [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickLock, PadTargetOrder.PickLockMyself, PadTargetOrder.Disarm, PadTargetOrder.DisarmMyself, PadTargetOrder.Attack, PadTargetOrder.FromHere];
            await menu("chest with a follower", both);
            var user = _followerSkills.LockUser(name, myself: false)!;
            string[] his = [_followerSkills.NameOf(user), PadChance.Text(_followerSkills.LockChance(name, user))], trap = [_followerSkills.NameOf(user), PadChance.Text(_followerSkills.TrapChance(chest, user))];
            require(user.Loaded.Entity == follower && at(PadTargetOrder.PickLock)!.Detail == string.Join(", ", his.Where(text => text.Length > 0)) && at(PadTargetOrder.Disarm)!.Detail == string.Join(", ", trap.Where(text => text.Length > 0)),
                $"the better follower stands there with his own chances {string.Join("/", his)}, {string.Join("/", trap)}: {all()}");
            require(at(PadTargetOrder.PickLockMyself)!.Detail == PadChance.Text(_followerSkills.LockChance(name, null)) && at(PadTargetOrder.DisarmMyself)!.Detail == PadChance.Text(_followerSkills.TrapChance(chest, null)), "and the hero with his: " + all());
            await kit.Picture("menu-chest");

            _followerSkills.LastHandOver = null;
            await order(PadTargetOrder.PickLock);
            require(_followerSkills.LastHandOver == follower && ShownHeroRunsHost?.SkillRun is null, $"the follower picks: {_followerSkills.LastHandOver}, {_portalNotice}");
            endRuns(); await kit.Frames(4);

            chest = await kit.Near("chest", row => row.Key == chest.Key);
            _followerSkills.LastHandOver = null; _lastDisarm = null;
            require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed && session.ArmHeroFate(session.Version, FateKind.DisarmTraps).Disposition == GameSessionDisposition.Changed, "the fate of the disarm");
            await menu("chest, the hero himself", both);
            require(at(PadTargetOrder.DisarmMyself)!.Detail == "sure, takes the fate point", "the armed fate is told: " + all());
            var told = WatchSkillLine();
            await order(PadTargetOrder.DisarmMyself);
            // The HUD tells it, so nothing floats over him, where the plate of the target would cover it.
            RequireSkillLine(told, Arcanum.Simulation.Skills.SkillResultLines.TrapSuccess, "disarm with the pad", require, floats: false);
            require(_pad.Hud.Values.Count(element => element.Text == SkillText(Arcanum.Simulation.Skills.SkillResultLines.TrapSuccess)) == 1, "the HUD of the pad tells it once");
            await SaveSkillLineViewAsync("pad", require);
            require(_followerSkills.LastHandOver is null && _lastDisarm is { Rejected: false, Roll.Check: { Success: true, Critical: true } } && host.TrapState(chest) is { Removed: true }, $"the hero disarmed it himself: {_lastDisarm?.Describe()}, {_areaUseStatus}");
            endRuns(); await kit.Frames(4);

            require(await kit.Choose(chest.Key), "the chest is the target");
            await menu("chest without the trap", [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.PickLock, PadTargetOrder.PickLockMyself, PadTargetOrder.Attack, PadTargetOrder.FromHere]);
            await order(PadTargetOrder.PickLockMyself);
            require(_followerSkills.LastHandOver is null && ShownHeroRunsHost?.SkillRun is not null, $"the hero picks himself: {_portalNotice}");
            endRuns(); await kit.Frames(2);
        }
        finally
        {
            (_followerSkills.ScoreForSelfTest, _followerSkills.LeftCtrlForSelfTest, _followerSkills.RightCtrlForSelfTest, _gameSettings) = (null, null, null, settings);
            session.LeaveParty(session.Version, follower, new PartyLeave(Force: true));
            _smokeLedNpc = before;
        }
    }

    // A thing on the ground is drawn one step nearer, and at the hero's feet there is nothing to draw.
    private async Task PadMenuOnGroundAsync(PadStageKit kit, Func<string, PadTargetOrder[], Task> menu, Func<PadTargetOrder, Task> order, Func<PadTargetOrder, PadTargetEntry?> at, Func<string> all)
    {
        var (session, inventory, require) = (_areaSession!, _inventoryHost!, kit.Require);
        var thing = TechSmokeGive(await TechSmokeDataAsync(), 15100);
        var feet = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        require(inventory.GridMoveItem(session, thing, _areaKitGridMove) is { } facts
            && session.DropHeroItem(session.Version, thing, facts, inventory.ItemScripts(session), ItemTriggersNow()) is { Disposition: GameSessionDisposition.Changed, DeclinedBy: null }, "the hero drops a thing");
        SyncAreaInventory(); PublishWorldSelection();
        var lying = _groundOnly.SingleOrDefault(pair => pair.Value.Entity == thing).Key;
        (long X, long Y) Cell() => _groundOnly.Where(pair => pair.Value.Entity == thing).Select(pair => LiveWorldCell(pair.Value.Row)).Single();
        long Away() => ActorCell() is { } hero ? Math.Max(Math.Abs(hero.X - Cell().X), Math.Abs(hero.Y - Cell().Y)) : -1;
        // The hero steps to a cell beside the thing.
        for (var x = -1; x <= 1 && Away() != 1; x++)
            for (var y = -1; y <= 1 && Away() != 1; y++)
            {
                if ((x, y) == (0, 0)) continue;
                try { AreaSmokePlace(kit.Map, new CellCoord(feet.X + x, feet.Y + y)); } catch (InvalidOperationException) { }
            }
        require(Away() == 1, $"the hero stands one step from the thing: {Away()}");
        ResetAreaRoofs(); PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
        require(await kit.Choose(lying), "the thing on the ground is the target");
        PadTargetOrder[] entries = [PadTargetOrder.Act, PadTargetOrder.Look, PadTargetOrder.Pull, PadTargetOrder.FromHere];
        await menu("thing on the ground", entries);
        require(at(PadTargetOrder.Pull) is { Grey: false }, "one step away it can be drawn: " + all());
        await kit.Picture("menu-ground");
        var stood = ActorCell();
        await order(PadTargetOrder.Pull);
        SyncAreaInventory(); PublishWorldSelection(); await kit.Frames(4);
        require(Away() == 0 && ActorCell() == stood, $"it lies at his feet and he took no step: {Away()}, {_inventoryStatus}");
        lying = _groundOnly.Single(pair => pair.Value.Entity == thing).Key;
        require(await kit.Choose(lying), "it is still the target");
        await menu("thing at his feet", entries);
        require(at(PadTargetOrder.Pull) is { Grey: true }, "there is nothing more to draw: " + all());
        await kit.Press(JoyButton.B);
    }
}
