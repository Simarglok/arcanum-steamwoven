using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The part of the stage "pickpocket" on a body (ledger R6718-5): under the Original rules the cursor opens it from some tiles away without a step, and opens nothing where the hero does not see it; in Steamwoven the hero walks up to it first.
    /// </summary>
    private async Task RunBodyFromAfarSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _inventoryHost?.Map(CurrentAreaMap) is not { } inventory)
        { GD.Print("native-smoke body-from-afar NONE (no hero, combat values or inventory)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("body-from-afar smoke FAIL: " + why);
            throw new InvalidOperationException("BODY_FROM_AFAR_SMOKE_FAILED");
        }
        // The world's clock steps with the frame: the fall of a body and the hero's goals go by it.
        void Step() { TickAreaClock(_talkSmokeHostMs += 50); AreaSmokeFrame(); }
        if (InventoryOpen) EndInventory();
        var map = AreaRuntimes()[CurrentAreaMap];
        var (rules, focus, focused, ai0) = (session.Rules, _worldFocusSimulationForSelfTest, _worldFocused, _aiForSmoke);
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _aiForSmoke = true;
        try
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            Require(AreaAiHostNow() is not null, "the AI host is up");
            var ai = AreaAiHostNow()!;
            (AreaObjectRecord Row, string Entity, CellCoord Seen, CellCoord Unseen)? found = null;
            foreach (var holder in session.QueryMapInventory(new SessionMapId(map.RuntimeMap))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && h.Items.Count > 0 && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
                .OrderBy(h => h.Entity, StringComparer.Ordinal))
            {
                if (!inventory.TryGetRow(holder.Entity, out var row) || row.Scope != AreaScope.Core || row.WorldX is null || AreaRemovedObjects().Contains(row.Key) || AreaContainerLoot.HasUseScript(row)
                    || combat.Fields(map.RuntimeMap, holder.Entity) is not { Critter: { } critter } || PickPocketRules.NotAllowed(critter.Flags, critter.Flags2)) continue;
                var at = SmokeChartCellOf(row);
                CellCoord? seen = null, unseen = null;
                foreach (var apart in new[] { 3, 4, 2, 12, 14, 16 })
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
                    {
                        var near = new CellCoord(at.X + dx * apart, at.Y + dy * apart);
                        if ((apart < 10 ? seen : unseen) is not null || !map.Chart.Contains(near)) continue;
                        CellCoord cell;
                        try { cell = AreaSmokeStandable(map, near, 1); } catch (InvalidOperationException) { continue; }
                        if (Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y)) is var far && (apart < 10 ? far < 2 : far <= 10)) continue;
                        AreaSmokePlace(map, cell);
                        var sees = AreaPickPocket.Sees(ai, holder.Entity);
                        if (apart < 10 && sees) seen = cell;
                        else if (apart > 10 && !sees) unseen = cell;
                    }
                if (seen is not { } one || unseen is not { } other) continue;
                if (!session.QueryNpcKilled(holder.Entity) && combat.Build(session, map.RuntimeMap, holder.Entity).Combat is { } values)
                    session.ApplyDamage(session.Version, values.Target, new LifeDamage { HitPoints = LifeRules.MaxHitPoints(values.Facts, 0) + 1000, PlainDeath = true });
                // Somebody whom nothing hurts lies nowhere.
                if (session.QueryNpcKilled(holder.Entity)) { found = (row, holder.Entity, one, other); break; }
            }
            Require(found is not null, "somebody of the map with things, a cell he is seen from and one he is not");
            var (body, entity, from, away) = found!.Value;
            for (var i = 0; i < 900 && ai.RunOf(entity) is not null; i++) Step();
            Require(session.QueryNpcKilled(entity) && ai.RunOf(entity) is null, $"the body lies: killed {session.QueryNpcKilled(entity)}, falling {ai.RunOf(entity)?.Bottom.Goal}");

            void Press(CellCoord cell)
            {
                AreaSmokePlace(map, cell);
                ArmPickPocket();
                Require(PickPocketArmed, "the skill is armed: " + _inventoryStatus);
                ((IViewerPadTargetMenuPort)this).PickPocket(body.Key);
            }
            CellCoord Hero() => map.Chart.ToChart(new(session.QueryActor().Cell.X, session.QueryActor().Cell.Y));

            session.SelectRules(RuleMode.Original);
            Press(from);
            Require(InventoryOpen && _inventoryPanel!.Holder == entity && !_inventoryPanel.ViewForSelfTest!.Steal && Hero() == from && HeroRunsHost()?.UseRun is null, $"Original: the window opens on the spot: {_inventoryStatus}, {Hero()} of {from}");
            for (var i = 0; i < 40; i++) Step();
            Require(InventoryOpen && Hero() == from, "Original: the window stays open though the body is far");
            EndInventory();
            Press(away);
            for (var i = 0; i < 40; i++) Step();
            Require(!InventoryOpen && Hero() == away && _lastContainerOpen?.Outcome == AreaContainerOpenOutcome.UnseenBody, $"Original: out of sight nothing opens and nobody walks: {_inventoryStatus}, {_lastContainerOpen?.Outcome}");

            session.SelectRules(RuleMode.Steamwoven);
            Press(from);
            Require(!InventoryOpen && HeroRunsHost()?.UseRun is not null, $"Steamwoven: the hero walks first: {_inventoryStatus}");
            // frames: each pass steps the world's clock by 50 ms, and a walk that never ends must end the check
            for (var i = 0; i < 600 && !InventoryOpen; i++) { Step(); if (i % 20 == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            Require(InventoryOpen && _inventoryPanel!.Holder == entity && Hero() != from, $"Steamwoven: beside the body the window opens: {_inventoryStatus}");
            EndInventory();
            GD.Print($"native-smoke body-from-afar PASS from={from} unseen={away}");
        }
        finally
        {
            if (InventoryOpen) EndInventory();
            session.SelectRules(rules);
            (_worldFocusSimulationForSelfTest, _worldFocused, _aiForSmoke) = (focus, focused, ai0);
        }
    }
}
