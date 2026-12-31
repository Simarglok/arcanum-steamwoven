using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The native stage "press-key" (only when named, with a hero, on a window that has every kind of target): the hero acts on objects by their keys alone, with no point of the screen, as a gamepad will: a talker, a door, a
    /// chest, a thing on the ground, a body, an exit and a foe. Before each press the stage asks what it would do, and the goal the press then starts must be the one that was named.
    /// The stage "press-ladder" is the ladder alone, on a map that has one.
    /// </summary>
    private async Task RunAreaPressKeySmokeAsync(bool ladderAlone = false)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("press-key smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_PRESS_KEY_SMOKE_FAILED");
        }
        for (long until = 0; _areaSession?.QueryHero() is not null && !TalkMapActive && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid || _mapTransfers is not { } transfers
            || _areaPortals is not { } portals || _inventoryHost is not { } inventory || _combatHost is not { } combat || !TalkMapActive)
        { GD.Print($"native-smoke press-key NONE map={_readyMapName} (needs a hero and a whole map with its hosts)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var turnBased = _turnBasedSetting; var ai = _aiForSmoke;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _turnBasedSetting = false;
        var done = new List<string>();
        try
        {
            SelectSimulatedPadForSelfTest();
            for (long until = 0; _hoverNames is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptHoverNames(); }
            if (InventoryOpen) EndInventory();
            if (!ladderAlone)
            {
                AreaSmokePlace(map, AreaSmokeStandable(map, grid.State.CommittedCell, 3)); // opens the world to presses
                GD.Print($"ARC-COMBAT-6835 native-smoke wall-picture {await WallPictureAsync(Require)}"); // needs the town's walls: one with a thing behind it
            }
            var rows = area.Snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o is { WorldX: not null, WorldY: not null } && ((IObjectPressPort)this).Stands(o.Key)).ToArray();

            // The hero stands up to three cells from the object, so the press has a walk to start.
            bool StandNear(AreaObjectRecord row)
            {
                try { AreaSmokePlace(map, AreaSmokeStandable(map, SmokeChartCellOf(row), 3)); }
                catch (InvalidOperationException) { return false; }
                return ((IObjectPressPort)this).Stands(row.Key);
            }
            void Settle()
            {
                CancelTalkApproach("the stage goes on"); CancelInventoryApproach("the stage goes on"); CancelAreaAttack(null);
                if (ConversationOpen) EndConversation();
                if (InventoryOpen) EndInventory();
            }
            GoalType? Started() => ShownHeroRunsHost is { } runs ? (runs.TalkRun ?? runs.UseRun ?? runs.PickupRun ?? runs.AttackRun)?.Bottom.Goal : null;
            void Press(string what, AreaObjectKey key, ObjectPressKeys keys, ObjectPressBranch branch, HeroClickGoal goal, GoalType run, bool entersCombat = false)
            {
                var revision = session.Version.Revision;
                var would = _objectPress.WouldDo(key, keys);
                Require(session.Version.Revision == revision && Started() is null, $"{what}: asking changes nothing");
                Require(would == new ObjectPressAnswer(branch, goal, EntersCombatMode: entersCombat), $"{what}: the press would be {branch} {goal}, asked {would}");
                var outcome = _objectPress.PressByKey(key, keys);
                Require(outcome == ObjectPressOutcome.Taken && Started() == run, $"{what}: outcome={outcome} goal={Started()} wanted={run} ({_conversationNotice}; {_areaUseStatus}; {_portalNotice}; {_inventoryStatus}; {_attackNotice})");
                done.Add(what);
            }
            // The first of a kind the hero can walk up to, those whose name holds one of the words before the others.
            string Named(AreaObjectRecord row) => HoverIndex()!.Name(row.Key) ?? "";
            AreaObjectRecord Find(string what, Func<AreaObjectRecord, bool> fits, params string[] words)
            {
                var all = rows.Where(fits).OrderBy(o => words.Any(word => Named(o).Contains(word, StringComparison.OrdinalIgnoreCase)) ? 0 : 1).ToArray();
                if (words.Length > 0) GD.Print($"press-key names {what}: {string.Join(", ", all.Select(Named).Distinct().Take(24))}");
                var found = all.FirstOrDefault(StandNear);
                Require(found is not null, $"{what}: one of the window's {all.Length} can be walked up to");
                GD.Print($"press-key target {what} of {all.Length} key={found!.Key.SourceIndex} proto={found.PrototypeNumber} name={Named(found)} at={found.WorldX},{found.WorldY}");
                return found;
            }

            bool Exit(AreaObjectRecord o) => transfers.Site(o.Key) is { } site && transfers.Refusal(site) is null && !portals.TryGet(o.Key, out _);
            if (ladderAlone)
            {
                var ladder = Find("ladder", Exit, "ladder");
                Require(Named(ladder).Contains("ladder", StringComparison.OrdinalIgnoreCase), "the window has a ladder");
                Press("ladder", ladder.Key, default, ObjectPressBranch.Use, HeroClickGoal.UseObject, GoalType.UseObject);
                GD.Print("native-smoke press-ladder PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Name = Named(ladder) }));
                return;
            }

            // A talker: the conversation opens with him.
            var talker = Find("talker", o => o.Type == AreaHoverIndex.NpcType && _combatHost.Target(session, o.Key) is { Dead: false } && PresentSpeaker(o.Key) is { } speaker && !_conversationHost!.Greeters.Holds(speaker));
            Press("talker", talker.Key, default, ObjectPressBranch.Talk, HeroClickGoal.Talk, GoalType.Talk);
            AreaSmokeFramesUntilConversation(400);
            Require(ConversationOpen && _conversationSpeaker?.Row.Key == talker.Key, "talker: his conversation opened: " + _conversationNotice);
            Require(_objectPress.PressByKey(talker.Key, default) == ObjectPressOutcome.Held, "the open conversation holds the world's presses");
            Settle();

            // A door.
            var door = Find("door", o => portals.TryGet(o.Key, out _), "door");
            Press("door", door.Key, default, ObjectPressBranch.Door, HeroClickGoal.UseObject, GoalType.UseObject);
            Settle();

            // A chest that the hero may open.
            var chest = Find("chest", o => o.Type == ContainerType && !portals.TryGet(o.Key, out _) && !IsAreaTrigger(o.Key) && AreaInventoryTargetOf(o.Key) is { Kind: AreaInventoryTargetKind.Container }, "chest");
            Press("chest", chest.Key, default, ObjectPressBranch.Inventory, HeroClickGoal.UseContainer, GoalType.UseContainer);
            Settle();

            // An exit object: the walk starts, the change of place is not waited for.
            var exit = Find("exit", Exit);
            Press("exit", exit.Key, default, ObjectPressBranch.Use, HeroClickGoal.UseObject, GoalType.UseObject);
            Settle();

            // A thing on the ground: the hero drops one, walks off and picks it up by its key.
            var data = await TechSmokeDataAsync();
            var thing = TechSmokeGive(data, 15100);
            var facts = inventory.GridMoveItem(session, thing, _areaKitGridMove);
            Require(facts is not null, "the dropped thing has grid facts");
            Require(StandNear(chest), "the hero stands where he drops the thing");
            Require(session.DropHeroItem(session.Version, thing, facts!, inventory.ItemScripts(session), ItemTriggersNow()) is { Disposition: GameSessionDisposition.Changed, DeclinedBy: null }, "the hero drops the thing");
            SyncAreaInventory();
            var lying = _groundOnly.SingleOrDefault(pair => pair.Value.Entity == thing).Key;
            Require(lying != default, "the thing lies on the ground under a key of its own");
            _ = StandNear(door);
            Press("thing on the ground", lying, default, ObjectPressBranch.Inventory, HeroClickGoal.Pickup, GoalType.PickupItem);
            for (var i = 0; i < 400 && session.QueryPlacedItems().Any(placed => placed.Entity == thing); i++) AreaSmokeFrame();
            Require(session.QueryPlacedItems().All(placed => placed.Entity != thing), "the hero took the thing: " + _inventoryStatus);
            SyncAreaInventory();
            Require(HoverIndex()!.Contains(lying) && _objectPress.WouldDo(lying, default) == default && _objectPress.PressByKey(lying, default) == ObjectPressOutcome.NotTaken, "the key of a thing that was taken takes no press");
            Settle();

            // A foe: he attacks the hero, who is out of combat mode; the press enters it and attacks.
            // The AI host runs from here on alone: with it every frame of the talker's walk above steps the whole town.
            _aiForSmoke = true;
            var host = AreaAiHostNow();
            Require(host is not null, "the AI host runs");
            bool Fights(AreaObjectRecord o) => o.Type == AreaHoverIndex.NpcType && o.Key != talker.Key && _combatHost.Target(session, o.Key) is { Dead: false, Follower: false, Build.Combat: not null } && session.QueryAiTick(_combatHost.Target(session, o.Key)!.Entity) is not null;
            var foe = Find("foe", Fights);
            var foeTarget = combat.Target(session, foe.Key)!;
            if (HeroInCombatMode) ToggleCombatMode();
            void Hide(bool on) => Require(session.WriteObjectFlag(session.Version, foeTarget.Entity, SessionObjectFlagField.Object, Arcanum.Simulation.Magic.SpellTargetObject.DontDraw, on, dataHas: false).Failure == GameSessionFailure.None, "the foe's drawing flag is written");
            Hide(true);
            Require(_objectPress.WouldDo(foe.Key, default) == default && _objectPress.PressByKey(foe.Key, default) == ObjectPressOutcome.NotTaken, "a creature hidden at run time takes no press");
            Hide(false);
            host!.PerformAttack(foeTarget.Entity, AiSchedulerRules.Pc);
            Press("foe", foe.Key, default, ObjectPressBranch.Attack, HeroClickGoal.Attack, GoalType.Attack, entersCombat: true);
            Require(HeroInCombatMode && _attack?.Entity == foeTarget.Entity, "foe: the hero is in combat mode and attacks him");
            Settle();

            // His body: out of combat mode it is searched; in it only with Alt.
            host.InterruptAnimations(foeTarget.Entity);
            Require(session.Kill(session.Version, foeTarget.Build.Combat!.Target).Outcome is not null, "the foe is killed");
            PublishWorldSelection();
            Require(HeroInCombatMode, "the hero is still in combat mode");
            Require(_objectPress.WouldDo(foe.Key, default) == new ObjectPressAnswer(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.CorpseWithoutAlt), "a corpse in combat mode is refused without Alt: " + _objectPress.WouldDo(foe.Key, default));
            Press("body with Alt in combat mode", foe.Key, new(Alt: true), ObjectPressBranch.Inventory, HeroClickGoal.UseContainer, GoalType.UseContainer);
            Settle();
            ToggleCombatMode();
            Require(!HeroInCombatMode, "the hero left combat mode");
            Press("body", foe.Key, default, ObjectPressBranch.Inventory, HeroClickGoal.UseContainer, GoalType.UseContainer);
            Settle();
            GD.Print("native-smoke press-key PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Pressed = done }));
        }
        finally
        {
            CancelAreaAttack(null);
            if (HeroInCombatMode) ToggleCombatMode();
            if (ConversationOpen) EndConversation();
            if (InventoryOpen) EndInventory();
            _turnBasedSetting = turnBased; _aiForSmoke = ai; RetireAiHost(); _aiHostStamp = null;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }
}
