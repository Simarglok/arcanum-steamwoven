using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The cast eye candy of an NPC and then of the hero is drawn on the caster's body in every frame of its casting goal's play and in none after it, and its light stands with it. Then the casting animation on a body (<see cref="KerghanCastClipAsync"/>).
    // Who has it and when it starts and ends is the headless QuestScenarioNpcCastEyeCandyRealDataTests'; here is the draw. ARC_NPC_CAST_CAPTURE (an absolute directory) keeps three PNGs of each play; they stay local
    // (derived from the player's art); ARC_NPC_CAST_NIGHT=1 plays it at one in the night, where the light is seen.
    private async Task RunNpcCastEyeCandySmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-MAGIC-5760 native-smoke npc-cast ";
        for (long until = 0; _areaSession?.QueryHero() is not null && (ExtraArt() is null || !InventoryActive) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession?.QueryHero() is null || _canvas is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession || !InventoryActive)
        { GD.Print(Name + "NONE (needs --hero, an area session and the inventory)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        AreaSmokePlace(mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current,
            ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
        _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
        _aiForSmoke = true;
        void RestoreClock()
        {
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-MAGIC-5760 npc-cast smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_NPC_CAST_EYE_CANDY_SMOKE_FAILED");
        }
        var capture = OS.GetEnvironment("ARC_NPC_CAST_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible;
        var ambientWas = _areaAmbient?.Enabled;
        try
        {
            for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null && SpellCasterNow() is not null, "the AI host and the cast host are built (spell data " + _spellData?.Status + ")");
            var host = AreaAiHostNow()!;
            if (_areaAmbient is { } ambient && OS.GetEnvironment("ARC_NPC_CAST_NIGHT") == "1")
            {
                ambient.Enabled = true;
                for (var hours = 0; hours < 24 && ambient.Selection.Hour != 1; hours++) { ambient.AdvanceHours(1, AmbientSector()); LogAreaEvents(ambient); }
                PushAreaAmbient();
            }
            var hero = HeroWorldCell()!.Value;
            GoalRun? Playing(string caster) => _areaSession!.QueryGoals().RunsOf(caster).FirstOrDefault(r => !r.Done && r.Top is { Goal: GoalType.AttemptSpell, Node: > 1 });
            // The nearest living NPC on which a script's free cast at itself (the hero may stand far off) starts a casting goal: Harm, else the first spell it can cast.
            var spells = Enumerable.Range(0, SpellBookRules.Spells).OrderBy(s => s == 55 ? 0 : 1).ToArray();
            var cast = -1; var answer = "";
            var alive = _areaSession!.QueryMapInventory(new(host.Scene.RuntimeMap))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead).Select(h => h.Entity).ToHashSet(StringComparer.Ordinal);
            var casters = host.Scene.Npcs.Where(n => NpcT0Body(n.Row.Key) is not null && alive.Contains(n.Entity)).OrderBy(n => Math.Max(Math.Abs(n.Origin.X - hero.X), Math.Abs(n.Origin.Y - hero.Y))).ToArray();
            AreaAiNpc? npc = null;
            int frames = 0, drawn = 0, lit = 0, off = 0;
            (int Frames, int Drawn, int Lit) own = default;
            async Task<(int Frames, int Drawn, int Lit, int Off)> WatchAsync(string caster, string name, Func<AreaDrawCommand?> bodyNow)
            {
                int played = 0, parted = 0, glowed = 0, strayed = 0, shots = 0;
                // frames: the play is counted frame by frame on the synthetic world clock
                for (; Playing(caster) is { } run && played < 400; played++)
                {
                    var label = $"r{run.Handle.Slot}.{run.Handle.RunId}:";
                    var parts = _eyeCandyBodies.Where(b => b.Key.ObjectIdSha256.StartsWith(label, StringComparison.Ordinal)).Select(b => b.Value).ToArray();
                    if (capture.Length > 0 && played is 2 or 4 or 6)
                    {
                        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        image.SavePng(System.IO.Path.Combine(capture, $"{name}-cast-{++shots}.png"));
                    }
                    if (parts.Length > 0) parted++;
                    if (ShownEyeCandyHost?.Lights().Any(l => l.Owner == caster && l.Handle == run.Handle) == true) glowed++;
                    if (bodyNow() is { } body && parts.Any(p => (p.MapX, p.MapY) != (body.MapX, body.MapY))) strayed++;
                    TechSmokeFrame();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                return (played, parted, glowed, strayed);
            }
            await WithAreaSmokeCameraHeld(async () =>
            {
                if (capture.Length > 0 && _hud is not null) _hud.Visible = false;
                for (var i = 0; i < 5; i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                foreach (var (candidate, spell) in casters.SelectMany(c => spells.Select(s => (c, s))))
                {
                    answer = host.ScriptCast(candidate.Entity, candidate.Entity, spell, free: true, unresistable: true) + " " + host.TraceOf(candidate.Entity)?.Cast;
                    // frames: each iteration steps the synthetic world clock
                    for (var i = 0; i < 40 && Playing(candidate.Entity) is null && _areaSession!.QueryGoals().RunsOf(candidate.Entity).Any(r => r.Top.SpellRun is not null); i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                    if (Playing(candidate.Entity) is null) continue;
                    npc = candidate; cast = spell;
                    break;
                }
                Require(npc is not null, $"one of {casters.Length} NPCs casts: {answer}");
                var cell = host.Tile(npc!.Entity) ?? npc.Origin;
                var tile = TerrainGeometry.Project(checked((int)(cell.X - area.Plan.Chart.OriginX)), checked((int)(cell.Y - area.Plan.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y - 10d), WorldViewport, 2);
                (frames, drawn, lit, off) = await WatchAsync(npc.Entity, "npc", () => AiMoverCommands().FirstOrDefault(c => c.Identity == npc.Row.Key) ?? NpcT0Body(npc.Row.Key));
                // The hero, the NPC's play over: the same spell on itself, by a script's free cast.
                HeroRunsHost()?.LoseAll("SMOKE_HERO_CAST_EYE_CANDY");
                var asked = CastByScriptAsHero(SessionSpellCaster.Hero, cast, free: true, unresistable: true);
                // frames: each iteration steps the synthetic world clock
                for (var i = 0; i < 40 && Playing(SessionSpellCaster.Hero) is null; i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                Require(Playing(SessionSpellCaster.Hero) is not null, "the hero casts: " + asked);
                var stood = TerrainGeometry.Project(checked((int)(hero.X - area.Plan.Chart.OriginX)), checked((int)(hero.Y - area.Plan.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(stood.X + 40d, stood.Y - 10d), WorldViewport, 2);
                (own.Frames, own.Drawn, own.Lit, _) = await WatchAsync(SessionSpellCaster.Hero, "hero", () => null);
                return true;
            });
            // The first frame of the play may be taken before the draw saw it.
            Require(frames > 5 && drawn >= frames - 1, $"the cast eye candy is drawn while the goal plays: {drawn} of {frames} frames");
            Require(lit >= frames - 1, $"and keeps its light: {lit} of {frames} frames");
            Require(off == 0, $"on the tile of the body: {off} frames off it");
            Require(ShownEyeCandyHost?.Shown().Any(s => s.Owner == npc!.Entity && s.Goal == GoalType.AttemptSpell) != true, "and it is gone with the goal");
            Require(own.Frames > 5 && own.Drawn >= own.Frames - 1 && own.Lit >= own.Frames - 1, $"the hero's is drawn and lit while its goal plays: {own}");
            Require(ShownEyeCandyHost?.Shown().Any(s => s.Owner == SessionSpellCaster.Hero && s.Goal == GoalType.AttemptSpell) != true, "and it is gone with the goal");
            var clip = await WithAreaSmokeCameraHeld(() => KerghanCastClipAsync(host, npc!.Entity, TechSmokeFrame, Require));
            GD.Print($"ARC-MAGIC-5760 native-smoke npc-cast PASS {_readyMapName} proto={npc!.Row.PrototypeNumber} spell={cast} frames={frames} drawn={drawn} lit={lit} hero={own} {clip}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            if (_areaAmbient is { } driver && ambientWas is { } enabled && driver.Enabled != enabled) { driver.Enabled = enabled; PushAreaAmbient(); }
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the smoke stage ended");
            HeroRunsHost()?.LoseAll("SMOKE_NPC_CAST_EYE_CANDY_END"); RestoreClock();
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
