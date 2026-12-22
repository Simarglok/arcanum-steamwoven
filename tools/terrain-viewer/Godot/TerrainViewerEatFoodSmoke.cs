using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    internal const string EatFoodCode = "ARC-DEV-1591";

    // ARC-DEV-1591 (FR-ITEM-009; ledger VT6, VT7) native observation (stage "eat-food", only when named, with --hero, on the main map): the hero eats installed food that carries the use script 30282
    // through the inventory window's right click, the viewer's own wiring of the hero's use (UseHeroItem, AreaItemUse.Gate, the use script host, the session's life step):
    //  1. Prototype 10094 (counter 2 = 0: hit points only) with the hero hurt in hit points and fatigue and poisoned: the hit points rise, the poison level stays, the food leaves the list.
    //  2. Prototype 10158 (counter 2 = 3: all three) with the hero hurt the same way: hit points and fatigue rise, the poison level falls, the food leaves the list.
    // The hero is whole again at the end (the food is the stage's own state: it is gone).
    private async Task RunAreaEatFoodSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{EatFoodCode} eat-food smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_EAT_FOOD_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _inventoryHost is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"{EatFoodCode} native-smoke eat-food NONE map={_readyMapName} (needs --hero and an area session with its inventory)"); return; }
        var data = await TechSmokeDataAsync();
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        var scaled = false;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (InventoryOpen) EndInventory();
            AreaSmokePlace(map, grid.State.CommittedCell);
            scaled = true; _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            (int Hp, int Fatigue, long Poison) Vitals()
            {
                var life = session.QueryHeroLife()!;
                return (life.Status.HitPoints, life.Status.Fatigue, life.Record.State.PoisonLevel);
            }
            void Restore()
            {
                session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Poison = 1000 });
                session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 0);
            }
            (int Hp, int Fatigue, long Poison, int HpAfter, int FatigueAfter, long PoisonAfter) Eat(int prototype)
            {
                // The schematic data holds the technology's items only: the food's kind is built from its prototype (type 9).
                Require(CombatPrototype(prototype) is { Object.Type: 9 }, $"prototype {prototype} reads as a food");
                var food = TechSmokeGive(data, prototype, new SessionItemKind(SessionItemType.Food, prototype, CombatPrototype(prototype)!.Object.Name, CombatPrototype(prototype)!.Object.Description));
                Require(TechSmokeHeld(session).Contains(food), $"prototype {prototype} is in the hero's list");
                Restore();
                var status = session.QueryHeroLife()!.Status;
                var hurt = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = Math.Max(1, status.MaxHitPoints / 2), Fatigue = Math.Max(1, status.MaxFatigue / 2) });
                Require(hurt.Disposition == GameSessionDisposition.Changed, $"the hero was hurt: {hurt.Disposition} {hurt.Failure}");
                Require(session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 60).Disposition == GameSessionDisposition.Changed, "the hero was poisoned");
                var before = Vitals();
                Require(before.Hp < status.MaxHitPoints && before.Fatigue < status.MaxFatigue && before.Poison > 0, $"the hero is hurt, tired and poisoned before the meal: {before}");
                OpenInventory();
                Require(InventoryOpen, "the inventory window opens for the use");
                UseHeroItem(food, AreaItemUseSource.RightClick, shift: false);
                var used = LastItemUseForSelfTest;
                Require(used is { Gate: AreaItemUseGate.Use, Step: not null } && used.Value.Item == food, $"prototype {prototype} is used: {used?.Gate} {used?.Step} {used?.Message}");
                for (var frame = 0; frame < 10; frame++) { _areaSmokeTime++; SpellSmokeTick(); SmokeTickHeroRuns(); AreaSmokeFrame(); }
                if (InventoryOpen) EndInventory();
                Require(!TechSmokeHeld(session).Contains(food), $"the food of prototype {prototype} is gone from the hero's list (the script destroys it): {used?.Message}");
                var after = Vitals();
                GD.Print($"{EatFoodCode} eat-food prototype={prototype} hit-points={before.Hp}->{after.Hp} fatigue={before.Fatigue}->{after.Fatigue} poison={before.Poison}->{after.Poison} step={used!.Value.Step} message={used.Value.Message}");
                return (before.Hp, before.Fatigue, before.Poison, after.Hp, after.Fatigue, after.Poison);
            }
            // 1. Hit points only (counter 2 = 0).
            var hp = Eat(10094);
            Require(hp.HpAfter > hp.Hp, $"prototype 10094 raised the hit points ({hp.Hp} -> {hp.HpAfter})");
            Require(hp.PoisonAfter == hp.Poison, $"prototype 10094 left the poison level alone ({hp.Poison} -> {hp.PoisonAfter})");
            // 2. All three (counter 2 = 3).
            var all = Eat(10158);
            Require(all.HpAfter > all.Hp, $"prototype 10158 raised the hit points ({all.Hp} -> {all.HpAfter})");
            Require(all.FatigueAfter > all.Fatigue, $"prototype 10158 raised the fatigue ({all.Fatigue} -> {all.FatigueAfter})");
            Require(all.PoisonAfter < all.Poison, $"prototype 10158 lowered the poison level ({all.Poison} -> {all.PoisonAfter})");
            GD.Print("ARC-DEV-1591 native-smoke eat-food PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, HitPointsOnly = new { hp.Hp, hp.HpAfter, hp.Poison, hp.PoisonAfter }, All = new { all.Hp, all.HpAfter, all.Fatigue, all.FatigueAfter, all.Poison, all.PoisonAfter } }));
        }
        finally
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Poison = 1000 });
            session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 0);
            if (InventoryOpen) EndInventory();
            if (scaled) _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
    }
}
