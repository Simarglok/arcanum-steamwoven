using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Ai;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaFloaters.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaFloaterLayer? FloatersForSelfTest => _floaters;

    /// <summary>
    /// ARC-UI-5728 (ledger TB34): a real kill of the NPC drops its lines queued at 5 line heights or lower and no one else's; the killing hit's own queued lines go too; an NPC switched off loses its lines at the next frame.
    /// The NPC is raised and switched on again. The caller holds the floaters' clock. <paramref name="capture"/> (null: none) saves the old look beside the new one.
    /// </summary>
    private async Task FloatersEndSmokeAsync(GameSessionOwner session, string entity, SessionCritterCombat combat, SessionAttackResult critical, AreaCombatTexts texts, Action<bool, string> require, Func<string, Task>? capture)
    {
        var layer = FloaterLayer();
        var h = layer.LineHeight;
        int[] Offsets(string owner) => [.. layer.Field.Lines(owner).Select(l => l.Offset)];
        void Queue(string owner, int lines) { for (var i = 0; i < lines; i++) layer.Field.Add(owner, $"{i + 7} " + texts.Text(CombatFloaters.HitPointsLine), FloaterColor.White); }
        void Rise(int steps) { for (var i = 0; i < steps; i++) layer.Field.Advance(600_000 + i * FloaterRules.StepMs, FloaterRules.DefaultSpeed); layer.Redraw(); }
        void Lines() => FloatCritterAttack(critical, HeroFloater, entity);
        var hud = _hud!.Visible;
        var level = _gameSettings.Floats;
        try
        {
            _gameSettings = _gameSettings with { Floats = FloaterRules.Numbers };
            if (capture is not null) _hud.Visible = false;
            layer.Field.Clear();
            Queue(entity, 3); Queue(HeroFloater, 2);
            require(Offsets(entity).SequenceEqual([4 * h, 5 * h, 6 * h]), "three lines queued from 4h: " + string.Join(",", Offsets(entity)));
            var killed = session.Kill(session.Version, combat.Target);
            require(killed.Outcome?.Events.HasFlag(LifeEvents.Died) == true, $"the NPC was killed ({killed.Disposition} {killed.Failure} {killed.Outcome?.Events})");
            require(Offsets(entity).SequenceEqual([4 * h]) && Offsets(HeroFloater).Length == 2, "the kill kept the line at 4h, dropped those at 5h and lower and left the hero's: " + string.Join(",", Offsets(entity)));
            TickFloaters();
            require(Offsets(entity).Length == 1, "a dead NPC is not gone: its line stays");
            var raised = session.Heal(session.Version, combat.Target, new LifeHeal { HitPoints = 1_000_000, Resurrect = true });
            require(raised.Outcome?.Events.HasFlag(LifeEvents.Resurrected) == true, $"the NPC was raised again ({raised.Disposition} {raised.Failure} {raised.Outcome?.Events})");

            // Two script hits still wait for the frame's drain when the kill comes: their lines are made before it, so the second goes.
            layer.Field.Clear();
            var caster = SpellCasterNow();
            require(caster is not null, "the cast host exists for the pending steps");
            caster!.TakeDamageSteps();
            for (var i = 0; i < 2; i++) require(caster.ApplyScriptDamage(entity, 1, 0, unresistable: true).Applied, "a script hit before the kill");
            require(Offsets(entity).Length == 0, "the hits wait for the drain");
            require(session.Kill(session.Version, combat.Target).Outcome?.Events.HasFlag(LifeEvents.Died) == true, "the NPC was killed after two pending hits");
            require(Offsets(entity).SequenceEqual([4 * h]), "the pending hits floated before the kill, which dropped the second: " + string.Join(",", Offsets(entity)));
            TickCasterDamage();
            require(Offsets(entity).Length == 1, "the drain adds none of them again");
            require(session.Heal(session.Version, combat.Target, new LifeHeal { HitPoints = 1_000_000, Resurrect = true }).Outcome?.Events.HasFlag(LifeEvents.Resurrected) == true, "the NPC was raised a second time");

            layer.Field.Clear(); Lines();
            var all = layer.Field.Lines(entity).ToArray();
            require(all.Length > 1, "the critical hit makes more than one line");
            if (capture is not null) { Rise(20); await capture("kill-before"); }
            layer.Field.Clear();
            FloatCritterAttack(critical with { Life = critical.Life! with { Events = critical.Life.Events | LifeEvents.Died } }, HeroFloater, entity);
            var kept = layer.Field.Lines(entity).ToArray();
            require(kept.Length == 1 && kept[0] == all[0], "the killing hit's own queued lines go too: " + string.Join("|", kept.Select(l => l.Text)));
            if (capture is not null) { Rise(20); await capture("kill-after"); }

            layer.Field.Clear();
            Queue(entity, 2); Queue(HeroFloater, 1);
            var place = FloaterPlace(entity);
            require(!FloaterOwnerGone(entity) && place is not null, "the NPC stands");
            require(session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Object, AreaUseScriptHost.OffObjectFlagBit, true, dataHas: false).Disposition == GameSessionDisposition.Changed, "the off flag written for the floaters");
            TickFloaters();
            require(Offsets(entity).Length == 0 && Offsets(HeroFloater).Length == 1, "the NPC switched off lost its lines and the hero kept its own");
            if (capture is not null)
            {
                // The old look: the lines rise on over the empty place (an owner no lookup finds keeps the place its line was made at).
                const string left = "oid:left-behind";
                layer.Field.Clear(); _floaterCells[left] = place!.Value; Queue(left, 2); Rise(16);
                SyncAreaCombatBodies();
                await capture("gone-before");
                layer.Field.Clear(); layer.Redraw(); _floaterCells.Remove(left);
                await capture("gone-after");
            }
            require(session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Object, AreaUseScriptHost.OffObjectFlagBit, false, dataHas: false).Disposition == GameSessionDisposition.Changed, "the off flag cleared after the floaters");
            SyncAreaCombatBodies();
            await FloatersOwnStepSmokeAsync(session, entity, combat, texts, require, capture);
            GD.Print($"ARC-UI-5728 native-smoke floaters end PASS npc={entity} hitLines={all.Length} kept='{kept[0].Text}'");
        }
        finally { layer.Field.Clear(); layer.Redraw(); _hud.Visible = hud; _gameSettings = _gameSettings with { Floats = level }; }
    }

    /// <summary>
    /// A poison tick floats its number once in red over the hero, a script's kill the hit points it took in white over the NPC, and a vetoed kill nothing. Both are healed again. (ledger R5915-1; ARC-UI-5915.)
    /// </summary>
    private async Task FloatersOwnStepSmokeAsync(GameSessionOwner session, string entity, SessionCritterCombat combat, AreaCombatTexts texts, Action<bool, string> require, Func<string, Task>? capture)
    {
        var layer = FloaterLayer();
        var caster = SpellCasterNow();
        require(caster is not null, "the cast host exists for the poison tick");
        (string, FloaterColor)[] Shown(string owner) => [.. layer.Field.Lines(owner).Select(l => (l.Text, l.Color))];
        string Number(int amount) => amount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + texts.Text(CombatFloaters.HitPointsLine);
        void Raise()
        {
            require(session.Heal(session.Version, combat.Target, new LifeHeal { HitPoints = 1_000_000, Resurrect = true }).Disposition == GameSessionDisposition.Changed, "the NPC was raised");
            SyncAreaCombatBodies();
        }
        var victim = new ScrObjectRef(CurrentAreaMap, entity);
        var asks = session.TakingDamageScript;
        layer.Field.Clear(); layer.Redraw();
        caster!.TakeDamageSteps();
        if (capture is not null) await capture("own-step-before");
        try
        {
            session.TakingDamageScript = _ => false;
            KillByScript(victim);
            TickCasterDamage();
            require(Shown(entity).Length == 0, "a vetoed kill floats nothing: " + string.Join("|", Shown(entity)));
        }
        finally { session.TakingDamageScript = asks; }
        Raise();

        require(session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 600).Disposition == GameSessionDisposition.Changed, "the hero is poisoned");
        require(session.JumpClocks(session.QueryClockSnapshot().Token, SessionEventKinds.PoisonDamageDelayMs).Disposition == Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, "the game clock moved to the tick");
        var ticks = caster.ProcessEvents().Life.Where(f => f.Event.Kind == SessionEventKinds.HeroPoisonDamage).ToArray();
        require(ticks.Length == 1 && ticks[0].Life.Outcome is { StepDamage: > 0 }, $"one poison tick hurt the hero ({ticks.Length})");
        TickCasterDamage();
        var poison = Number(ticks[0].Life.Outcome!.HitPointDamage);
        require(Shown(HeroFloater).SequenceEqual([(poison, FloaterColor.Red)]), $"the tick's number '{poison}' once in red over the hero: " + string.Join("|", Shown(HeroFloater)));

        layer.Field.Remove(entity);
        var kill = Number(session.QueryLife(combat.Target).View!.Status.HitPoints);
        require(KillByScript(victim), "the script killed the NPC");
        TickCasterDamage();
        require(Shown(entity).SequenceEqual([(kill, FloaterColor.White)]), $"the kill's number '{kill}' once in white over the NPC: " + string.Join("|", Shown(entity)));
        if (capture is not null)
        {
            for (var i = 0; i < 8; i++) layer.Field.Advance(900_000 + i * FloaterRules.StepMs, FloaterRules.DefaultSpeed);
            layer.Redraw();
            await capture("own-step-after");
        }
        layer.Field.Clear(); layer.Redraw();
        require(session.SetPoisonLevel(session.Version, SessionLifeTarget.Hero, 0).Disposition == GameSessionDisposition.Changed, "the hero's poison is gone");
        session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { HitPoints = 1_000_000 });
        Raise();
        GD.Print($"ARC-UI-5915 native-smoke floaters own steps PASS poison='{poison}' kill='{kill}'");
    }
}
