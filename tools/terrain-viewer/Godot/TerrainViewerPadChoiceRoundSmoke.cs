using Arcanum.Presentation.Hud;
using Arcanum.Data.Area;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "pad-choice" in a turn-based round, in both rule modes: lockpicks at a chest some cells away tell the points of the way and of the try, and they are what the round takes; with too few the plate says so before A,
    /// and A still begins the pick. A trap device on the ground, the disarming, a spell and a theft tell theirs.
    /// </summary>
    /// <param name="chest">A chest with a lock and a trap the party knows of.</param>
    /// <param name="spell">A spell that asks for a target.</param>
    private async Task PadChoiceInRoundAsync(GameSessionOwner session, AreaMapRuntime map, AreaObjectRecord chest, AreaObjectRecord victim, int spell, string picks, Func<int, Task> frames, Func<JoyButton, Task> press,
        Func<float, float, Task> push, Func<AreaObjectKey, Task<bool>> choose, Func<string, Task> picture, Action look, Action settle, Func<string> state)
    {
        var (choice, turn, rules, hero) = (_pad._choice, _pad.Turn, session.Rules, session.QueryHeroLife()!.Record.State);
        SessionCombatRound? Round() => session.QueryCombatRound();
        // The panel of the turn stands under a choice with its whole row, and what is meant takes its points there.
        void Lamps(int points, int takes, string when)
        {
            string Now() => string.Concat(_pad.Hud.Elements.Where(element => element.Kind == PadElementKind.Gauge && element.Role?.StartsWith("lamp", StringComparison.Ordinal) == true).Select(element => element.Role == "lamp.cost" ? 'O' : element.Role == "lamp.short" ? 'R' : element.Part > 0 ? 'G' : '.'));
            var wanted = string.Concat(ActionPointRules.Lamps(points, takes).Select(lamp => lamp switch { ActionPointLamp.Left => 'G', ActionPointLamp.Cost => 'O', ActionPointLamp.Shortfall => 'R', _ => '.' }));
            PadChoiceRequire(Now() == wanted, $"{when}: the lamps under the choice: {Now()}, not {wanted}");
        }
        string Told(string text) => string.Join(" + ", (choice.View?.Target?.Lines ?? []).Where(line => line.Text == text).Select(line => line.Detail));
        bool Warns(string why) => choice.View?.Target?.Lines.Any(line => line.Text.Length == 0 && line.Detail == why) == true;
        async Task<bool> Until(Func<bool> what)
        {
            // frames: the area clock steps with each frame of the stage, and what never comes must end it
            for (var i = 0; i < 900 && !what(); i++) { TickAreaClock(_talkSmokeHostMs += 50); AreaSmokeFrame(); if (i % 10 == 0) await frames(1); }
            return what();
        }
        void Strong() => session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        // A turn of his own with all his points.
        async Task Fresh(string what)
        {
            settle();
            Strong();
            if (Round() is null && !HeroInCombatMode) ToggleCombatMode();
            else if (Round() is { Actor.IsHero: true }) HeroCombat.EndSubturn();
            PadChoiceRequire(await Until(() => Round() is { Actor.IsHero: true } && HeroCombat.HeroIdle && _worldGate.IsOpen), $"{what}: his turn: {HeroHolds()}, {Round()}, {state()}");
            Strong();
        }
        void Spend(int left, int? fatigue)
        {
            session.ConsumeActionPoints(session.Version, SessionCombatant.Hero, Round()!.ActionPoints - left, CombatWorldOrNull()!);
            if (fatigue is { } to) session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = session.QueryHeroLife()!.Status.Fatigue - to });
        }
        async Task Lock(string what)
        {
            ArmLockpick(picks);
            await frames(4);
            PadChoiceRequire(_pad.Layers.Top is PadChoicePage && await choose(chest.Key), $"{what}: the chest is meant: {state()}");
            await frames(12);
        }
        // Before the rules change: under the Original ones no way so long is found. The hero stands beside the chest.
        var (beside, nearVictim) = (map.Chart.ToChart(new(session.QueryActor().Cell.X, session.QueryActor().Cell.Y)), AreaSmokeStandable(map, SmokeChartCellOf(victim), 3));
        _turnBasedSetting = true;
        try
        {
            foreach (var by in new[] { RuleMode.Original, RuleMode.Steamwoven })
            {
                PadChoiceRequire(session.SelectRules(by) != GameSessionDisposition.Rejected, $"the rules {by}");
                await Fresh($"{by}");
                PadTurnPlan? way = null;
                var at = SmokeChartCellOf(chest);
                // From beside the chest he reaches the cells of its room.
                AreaSmokePlace(map, beside); look();
                await Fresh($"{by}: beside the chest");
                var far = (((IViewerPadTurnPort)this).PlanTurn(() => []).Reach()?.Running.Keys ?? []).Where(cell => Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y)) >= 3)
                    .OrderBy(cell => Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y))).ThenBy(cell => (cell.X, cell.Y)).Take(16).ToArray();
                foreach (var cell in far)
                {
                    AreaSmokePlace(map, cell); look();
                    await Until(() => Round() is null || Round() is { Actor.IsHero: true } && HeroCombat.HeroIdle && _worldGate.IsOpen);
                    if (Round() is not { Actor.IsHero: true }) await Fresh($"{by}: beside the chest");
                    ArmLockpick(picks);
                    await frames(4);
                    if (choice.ThingsForSelfTest.Any(thing => thing.Key == chest.Key)) way = turn.Told((plan, objects) => choice.AsksForSelfTest.Plan(choice.OpenForSelfTest!, plan, objects, chest.Key, (chest.WorldX!.Value, chest.WorldY!.Value)));
                    GD.Print($"pad-choice round {by}: from {cell.X - at.X},{cell.Y - at.Y} the chest is in the list {choice.ThingsForSelfTest.Any(thing => thing.Key == chest.Key)}, armed {_lockpickArmed is not null}, {HeroHolds()}, {way}");
                    settle();
                    if (way is { Order: PadTurnOrder.Act, WayCost: >= 2, ExertsAt: null }) break;
                    way = null;
                }
                PadChoiceRequire(way is not null, $"{by}: one of {far.Length} cells some steps from the chest: {state()}");
                var (takes, stands) = (way!.WayCost + way.BlowCost, session.QueryActor().Cell);

                // Enough points: what is told is what the round takes.
                await Fresh($"{by} enough");
                var points = Round()!.ActionPoints;
                await Lock($"{by} enough");
                PadChoiceRequire(way.BlowCost == TurnBasedRules.UseSkillCost && Told("Takes") == $"{takes} of {points} points" && choice.View!.Target!.Lines.All(line => line.Text.Length > 0), $"{by}: the way and the try are told together, {way}: {state()}");
                Lamps(points, takes, "enough");
                await picture($"round-{by}-enough".ToLowerInvariant());
                await press(JoyButton.A);
                PadChoiceRequire(await Until(() => HeroRunsHost()?.SkillRun is null && HeroCombat.HeroIdle) && Round() is { Actor.IsHero: true } after && after.ActionPoints == points - takes, $"{by}: he picked it for {takes} of {points}: {Round()}, {state()}");
                GD.Print($"pad-choice round {by}: the lock takes {way.WayCost}+{way.BlowCost} of {points}");

                // Too few, and no strength in their place: it is said before A, and A does what the game allows.
                void Back() { AreaSmokePlace(map, map.Chart.ToChart(new(stands.X, stands.Y))); look(); }
                Back();
                await Fresh($"{by} few");
                Spend(takes - 1, 1);
                await Lock($"{by} few");
                PadChoiceRequire(Told("Takes") == $"{takes} points, you have {takes - 1}" && Warns(PadTurnWords.TooFar), $"{by}: too few points are told: {state()}");
                PadChoiceRequire(choice.View!.Word == new PadTargetWord("Pick the lock", true), $"{by}: it only warns: {state()}");
                await picture($"round-{by}-few".ToLowerInvariant());
                await press(JoyButton.A);
                PadChoiceRequire(_lockpickArmed is null && HeroRunsHost()?.SkillRun is not null, $"{by}: A begins it all the same: {state()}");
                PadChoiceRequire(await Until(() => HeroRunsHost()?.SkillRun is null), $"{by}: it ends: {state()}");

                // With strength left the missing points take fatigue.
                Back();
                await Fresh($"{by} fatigue");
                Spend(takes - 1, null);
                await Lock($"{by} fatigue");
                PadChoiceRequire(Told("Too few points").StartsWith("takes ", StringComparison.Ordinal) && !Warns(PadTurnWords.TooFar), $"{by}: the fatigue is told: {state()}");
                await picture($"round-{by}-fatigue".ToLowerInvariant());

                // The disarming, from where he stands.
                await Fresh($"{by} trap");
                points = Round()!.ActionPoints;
                ActivateHotkey(HotkeyEntry.ForSkill(SkillBarButton.DisarmTraps), "smoke");
                await frames(4);
                PadChoiceRequire(await choose(chest.Key), $"{by}: the trapped chest: {state()}");
                await frames(12);
                PadChoiceRequire(Told("Takes") == $"{TurnBasedRules.UseSkillCost} of {points} points", $"{by}: the disarming: {state()}");
                await picture($"round-{by}-trap".ToLowerInvariant());

                // A thing used on the ground: the walk alone, for what the round takes.
                await Fresh($"{by} device");
                points = Round()!.ActionPoints;
                var device = TechSmokeGive(await TechSmokeDataAsync(), 15100);
                OpenInventory(); UseHeroItem(device, AreaItemUseSource.UseIcon, shift: false);
                // The world takes a press some frames after a window closed.
                PadChoiceRequire(await Until(() => _worldGate.IsOpen), $"{by}: the world is open again: {state()}");
                await frames(4);
                PadChoiceRequire(choice.OpenForSelfTest?.For == PadChoiceFor.Item, $"{by}: the device asks for its target: {state()}");
                // frames: each round is one push of the stick, a cell further
                for (var i = 0; i < 8 && Told("Takes").Length == 0; i++) { await push(0, 1); await frames(12); }
                var walk = Told("Takes");
                PadChoiceRequire(walk.EndsWith($" of {points} points", StringComparison.Ordinal), $"{by}: the way to the place is told, '{walk}': {state()}");
                await picture($"round-{by}-device".ToLowerInvariant());
                await press(JoyButton.A);
                PadChoiceRequire(await Until(() => HeroRunsHost()?.ItemUseRun is null && HeroCombat.HeroIdle) && walk == $"{points - Round()!.ActionPoints} of {points} points", $"{by}: he laid it for what was told, '{walk}': {Round()}, {state()}");

                // A spell, from where he stands.
                Back();
                AreaSmokePlace(map, nearVictim); look();
                await Fresh($"{by} spell");
                points = Round()!.ActionPoints;
                ActivateSpell(spell, null, alt: false, shift: false);
                await frames(4);
                PadChoiceRequire(choice.OpenForSelfTest?.For == PadChoiceFor.Spell && !choice.AimForSelfTest.None, $"{by}: the spell asks for its target: {state()}");
                await frames(12);
                PadChoiceRequire(Told("Takes") == $"{TurnBasedRules.CastSpellCost} of {points} points", $"{by}: the spell: {state()}");
                Lamps(points, TurnBasedRules.CastSpellCost, "spell");
                await picture($"round-{by}-spell".ToLowerInvariant());

                // A theft, the way to the pocket included.
                await Fresh($"{by} pocket");
                ArmPickPocket();
                await frames(4);
                if (await choose(victim.Key))
                {
                    await frames(12);
                    PadChoiceRequire(Told("Takes").Length > 0, $"{by}: the theft: {state()}");
                    await picture($"round-{by}-pocket".ToLowerInvariant());
                }
                else PadChoiceRequire(choice.ThingsForSelfTest.All(thing => thing.Key != victim.Key), $"{by}: whom he does not see is no target: {state()}");
                settle();
                GD.Print($"pad-choice round {by}: the device '{walk}', a turn has {points} points");
            }

            // The same pocket on a body: under Original it opens from where he stands for nothing, in Steamwoven the way and the search are told.
            var corpse = "oid:" + victim.Key.ObjectIdSha256;
            session.ApplyDamage(session.Version, _combatHost!.Build(session, map.RuntimeMap, corpse).Combat!.Target, new LifeDamage { HitPoints = 10_000, PlainDeath = true });
            PadChoiceRequire(session.QueryNpcKilled(corpse) && await Until(() => AreaAiHostNow() is { } ai && !ai.DyingRunning(corpse)), $"the body lies: {state()}");
            foreach (var by in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                session.SelectRules(by);
                AreaSmokePlace(map, nearVictim); look();
                await Fresh($"{by} body");
                var points = Round()!.ActionPoints;
                ArmPickPocket();
                await frames(4);
                PadChoiceRequire(await choose(victim.Key), $"{by}: the body is a target: {state()}");
                await frames(12);
                PadChoiceRequire(Told("Takes").Length > 0 == (by == RuleMode.Steamwoven), $"{by}: the points for a body, '{Told("Takes")}': {state()}");
                await picture($"round-{by}-body".ToLowerInvariant());
                if (by == RuleMode.Steamwoven) continue;
                await press(JoyButton.A);
                PadChoiceRequire(InventoryOpen && _inventoryPanel!.Holder == corpse && Round()!.ActionPoints == points, $"{by}: A opens the body for no points: {Round()}, {state()}");
                EndInventory();
            }
        }
        finally
        {
            settle();
            if (Round() is not null) session.EndCombatRound(session.Version);
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            _turnBasedSetting = false;
            session.SelectRules(rules);
            RestoreHeroForSmoke(session, hero);
            await frames(4);
        }
    }
}
