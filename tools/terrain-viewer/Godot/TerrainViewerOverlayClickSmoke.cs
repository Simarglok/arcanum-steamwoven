using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int OverlayClickTag = 6690, LoopOfEntangle = 309, StrengthOfEarth = 15;

    // ARC-COMBAT-6690, within the turn-based stage on the hero's subturn: an effect that loops on the hero (an overlay run) is no action of the hero, so the mouse's press on a foe, on a thing to open or use
    // and on an item on the ground still starts its goal; the item is picked up and paid. Once with the loop a foe's Entangle leaves, once with what the hero's own Strength of Earth leaves.
    // The rules of the start are headless (HeroOverlayRunClickTests); here the viewer's own press goes the whole way.
    private void OverlayClickSmoke(GameSessionOwner session, Action<bool, string> require, Action frame, Action nextTurn)
    {
        if (EyeCandyHostNow() is not { } effects || EyeCandyTable is not { } table || SpellCasterNow() is not { } caster || SpellRecordsNow() is not { } records)
        { GD.Print("ARC-COMBAT-6690 native-smoke overlay-click SKIP (no spell data)"); return; }
        nextTurn();
        require(effects.Play(SessionSpellCaster.Hero, LoopOfEntangle, 0, OverlayClickTag), $"ARC-COMBAT-6690: the loop {LoopOfEntangle} plays on the hero");
        PressUnder("entangle");
        foreach (var run in Overlays().Where(r => r.Top.EyeCandy?.Tag == OverlayClickTag)) session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel);

        require(LearnSmokeSpell(session, records, r => r.Data.Number == StrengthOfEarth, require) is not null, "ARC-COMBAT-6690: the hero knows Strength of Earth");
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        nextTurn();
        var casts = _spellCasts;
        ActivateSpell(StrengthOfEarth, null, alt: false, shift: true);
        require(_spellCasts == casts + 1, "ARC-COMBAT-6690: the hero cast Strength of Earth: " + _spellNotice);
        CancelSpellTargeting(null);
        for (var i = 0; i < 400 && (_spellGoal is not null || Main() is not null); i++) frame();
        nextTurn();
        PressUnder("strength-of-earth");
        // The spell ends as by a click on its slot of the maintain bar and takes its effect along: neither stays for the later stages.
        for (var slot = 0; slot < MaintainBarRules.Slots; slot++)
            if (MaintainBarRules.Hovered(session.QueryMaintainBar(), slot) is not null) caster.StopMaintainedSpell(slot);
        for (var i = 0; i < 200 && Overlays().Length > 0; i++) frame();
        require(Overlays().Length == 0, "ARC-COMBAT-6690: the ended spell took its effect along: " + string.Join(',', Overlays().Select(r => r.Top.EyeCandy?.Entry)));
        GD.Print($"ARC-COMBAT-6690 native-smoke overlay-click PASS map={CurrentAreaMap}");

        GoalRun? Main() => session.QueryGoals().MainRunOf(AreaHeroRunsHost.Hero);
        GoalRun[] Overlays() => [.. session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Where(r => Arcanum.Simulation.Ai.AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal))];

        void PressUnder(string effect)
        {
            var held = Overlays();
            require(held.Length > 0, $"ARC-COMBAT-6690 {effect}: the effect plays on the hero");
            // A coin lies on the hero's own tile: its pickup is played to the end, with no walk to pay.
            require(HeroLocationKnown(), "ARC-COMBAT-6690: the hero's tile is known");
            var coin = session.DropHeroGold(session.Version, 1, GoldPileKind());
            require(coin is { Disposition: GameSessionDisposition.Changed, Item: not null }, $"ARC-COMBAT-6690: a coin was dropped ({coin.Failure}, gold {session.QueryGold()})");
            SyncAreaInventory(); SyncAreaGroundBodies();
            var keys = _readyArea!.Snapshot.Objects.Select(o => o.Key).Concat(_groundBodies.Keys).Concat(_groundOnly.Keys).Distinct().ToArray();
            foreach (var (name, goals) in new (string, GoalType[])[] { ("attack", [GoalType.Attack]), ("open", [GoalType.UseContainer, GoalType.UseObject]), ("pickup", [GoalType.PickupItem]) })
            {
                var targets = keys.Where(k => _objectPress.WouldDo(k, default) is { Refusal: ObjectPressRefusal.None } would && name == would.Goal switch
                {
                    HeroClickGoal.Attack => "attack", HeroClickGoal.UseContainer or HeroClickGoal.UseObject => "open", HeroClickGoal.Pickup => "pickup", _ => "",
                });
                if (name == "pickup") targets = targets.Where(k => PressedInventoryTarget(k)?.Entity == coin.Item);
                if (targets.Select(k => (Arcanum.Data.Area.AreaObjectKey?)k).FirstOrDefault() is not { } target)
                {
                    // A wilderness sector may hold nobody and nothing; the coin always lies there.
                    require(name != "pickup", $"ARC-COMBAT-6690: the coin {coin.Item} can be pressed (piles {string.Join(',', session.QueryJunkPiles().Select(p => $"{p.Entity}@{p.Cell}"))}, hero {HeroWorldCell()})");
                    GD.Print($"ARC-COMBAT-6690 overlay-click {effect} {name} SKIP map={CurrentAreaMap} (nothing of the kind on this map)");
                    continue;
                }
                require(Main() is null, $"ARC-COMBAT-6690 {effect} {name}: the hero does nothing of their own: {Main()?.Bottom.Goal}");
                var points = session.QueryCombatRound()!.ActionPoints;
                var pressed = _objectPress.PressByKey(target, default);
                var started = Main()?.Bottom.Goal;
                GD.Print($"ARC-COMBAT-6690 overlay-click {effect} {name} effects={string.Join(',', held.Select(r => $"{r.Bottom.Goal}:{r.Top.EyeCandy?.Entry}"))} pressed={pressed} goal={started} points={points}");
                require(pressed == ObjectPressOutcome.Taken && started is { } goal && goals.Contains(goal), $"ARC-COMBAT-6690 {effect}: the press to {name} started its goal ({pressed}, {started})");
                if (name == "pickup")
                {
                    // The goal's last node asks for the pickup, which the viewer applies in its next frame.
                    for (var i = 0; i < 200 && session.QueryPlacedItems().Any(p => p.Entity == coin.Item); i++) frame();
                    require(session.QueryPlacedItems().All(p => p.Entity != coin.Item), $"ARC-COMBAT-6690 {effect}: the coin was picked up: {_inventoryStatus}");
                    require(points - session.QueryCombatRound()!.ActionPoints == TurnBasedRules.PickUpCost, $"ARC-COMBAT-6690 {effect}: the pickup was paid: {points} -> {session.QueryCombatRound()!.ActionPoints}");
                }
                else
                {
                    HeroRequests.Apply(new StopRequest(null)); // the right release ends the order, not the effect
                    CancelAreaAttack(null);
                }
                require(Main() is null, $"ARC-COMBAT-6690 {effect} {name}: the order is over: {Main()?.Bottom.Goal}");
                require(held.All(r => session.QueryGoals().TryGet(r.Handle, out var run) && !run.Done), $"ARC-COMBAT-6690 {effect} {name}: the effect plays on");
            }
        }
    }
}
