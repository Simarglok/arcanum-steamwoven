using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (stage "raised-body", only when named, with --hero, on a map whose data holds bodies that can be raised: the Black Mountain Clan mines), the AI host on: the hero raises such a body by the Resurrect spell.
    // It stands at once on the cell it lay on (0x4B58C0 writes the standing art) and holds that cell for a mover in combat mode, also after a quick save and load; a faint and a new death play its fall, and it lies after another load. A body
    // nobody raised is drawn as before all the while. ARC_RAISED_BODY_CAPTURE (a path prefix) saves the view before the raise, after it and after the new death; the pictures stay local.
    private async Task RunAreaRaisedBodySmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-6909 raised-body smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_RAISED_BODY_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _worldActor.Session is not AreaGridSession start)
        { GD.Print("ARC-COMBAT-6909 native-smoke raised-body NONE (needs --hero and an area session)"); return; }
        var capture = System.Environment.GetEnvironmentVariable("ARC_RAISED_BODY_CAPTURE");
        var (simulatedFocus, focused, testTime, aiBefore, library) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _aiForSmoke, _saveLibraryForSelfTest);
        var saves = ViewerAutomatedStorage.TempFolder("arc-combat-6909-");
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        try
        {
            _aiForSmoke = true;
            var map = new AreaMapRuntime(_readyArea!.Snapshot, start.Snapshot, start.Chart);
            AreaSmokePlace(map, start.State.CommittedCell);
            Require(AreaAiHostNow() is not null, "the AI host runs");
            // The bodies, and the first one with open ground beside it.
            var bodies = AreaAiHostNow()!.Scene.Npcs.Where(n => AreaNpcWornArt.DeadInData(n.Row) && session.QueryNpcDead(n.Entity) && NpcT0Body(n.Row.Key) is not null).OrderBy(n => n.Entity, StringComparer.Ordinal).ToArray();
            CellCoord? stand = null; AreaAiNpc? found = null;
            foreach (var one in bodies)
            {
                var lies = start.Chart.ToChart(new Arcanum.Data.Traversal.AreaStepCell(one.Origin.X, one.Origin.Y));
                var ground = SmokeReachable(new AreaGridSession(map.Steps, SimulationTime.At(0), chart: map.Chart, start: lies)).Order;
                stand = ground.Where(c => Math.Max(Math.Abs(c.X - lies.X), Math.Abs(c.Y - lies.Y)) is 2 or 3).Select(c => (CellCoord?)c).FirstOrDefault();
                if (stand is not null && ground.Count > 50) { found = one; break; }
            }
            if (found is null || bodies.Length < 2) { GD.Print($"ARC-COMBAT-6909 native-smoke raised-body NONE map={_readyMapName} bodies={bodies.Length}"); return; }
            var (entity, key, cell) = (found.Entity, found.Row.Key, found.Origin);
            var other = bodies.First(n => n.Entity != entity);
            var untouched = Command(other.Row.Key);
            // The living ones near it would fight the hero and cut the cast: they are switched off, as a script does.
            const int Off = 0x2;
            foreach (var foe in AreaAiHostNow()!.Scene.Npcs.Where(n => !session.QueryNpcDead(n.Entity) && Math.Max(Math.Abs(n.Origin.X - cell.X), Math.Abs(n.Origin.Y - cell.Y)) <= 40).ToArray())
                session.WriteObjectFlag(session.Version, foe.Entity, SessionObjectFlagField.Object, Off, true, false);
            AreaSmokePlace(map, stand!.Value);
            Frames(3);
            Require(Lies(key) && !Holds(), "the body lies as the map has it and holds no cell");
            // The blood the map's data has under the two bodies (0x4B5E90 takes the raised one's).
            var (blood, otherBlood) = (Blood(cell), Blood(other.Origin));
            Require(blood is not null && otherBlood is not null && !BloodGone(blood) && !BloodGone(otherBlood), "each body lies on a pool of the map");
            await Show("lying");

            // The first tick of the cast smoke's clock jumps ahead; it is taken before the cast. Then only the clock and the callbacks of the eye candy step (one of them heals), so that its own AI does not lead it away.
            for (var i = 0; i < 4; i++) SpellSmokeTick();
            HeroRunsHost()?.LoseAll("SMOKE_RAISED_BODY");
            var cast = CastByScriptAsHero(entity, 64, free: true, unresistable: true);
            for (var i = 0; i < 400 && session.QueryNpcDead(entity); i++) { SpellSmokeTick(); SmokeTickHeroRuns(); ProcessEyeCandyCallbacks(); }
            Require(!session.QueryNpcDead(entity), $"the hero raised it: {cast}");
            Require(AreaAiHostNow()!.Movers.Of(entity) is null, "it has not moved");
            SyncAreaCombatBodies();
            await Show("raised");
            Stands("at the raise");
            _saveLibraryForSelfTest = new(saves);
            Load();
            Stands("after a load");

            var target = _combatHost!.Build(session, entity).Combat!.Target;
            Require(session.ApplyDamage(session.Version, target, new LifeDamage { Fatigue = 1000 }).Disposition == GameSessionDisposition.Changed, "it faints");
            Frames(0);
            Require(session.QueryLife(target).View?.Status.IsUnconscious == true && _fallenBodies.ContainsKey(key) && Shown() is { StartMs: not null, Wanted: AreaFallenPoses.FallDown }, $"the faint plays its fall: {Shown()}");
            Require(session.Heal(session.Version, target, new LifeHeal { Full = true, Fatigue = 1000 }).Disposition == GameSessionDisposition.Changed, "it wakes");
            for (var i = 0; i < 100 && _fallenBodies.ContainsKey(key); i++) Frames(1);
            Stands("awake again");

            Require(session.Kill(session.Version, target).Disposition == GameSessionDisposition.Changed, "it was killed again");
            Frames(0);
            Require(_fallenBodies.ContainsKey(key) && Shown() is { Dead: true, StartMs: not null, Frames: > 1 }, $"the new death plays its fall: {Shown()}");
            Frames(60);
            Require(Lies(key) && !Holds() && Shown()!.Playing(WorldMilliseconds()) == false, "it lies dead and holds no cell");
            await Show("dead");
            Load();
            Require(_fallenBodies.ContainsKey(key) && Lies(key) && !Holds(), "it lies dead after a load");
            Require(Command(other.Row.Key) == untouched, "a body nobody raised is drawn as before");
            GD.Print($"ARC-COMBAT-6909 native-smoke raised-body PASS entity={entity} map={CurrentAreaMap} cell={cell.X},{cell.Y} bodies={bodies.Length}");

            void Frames(int count)
            {
                for (var i = 0; i < count; i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); }
                SyncAreaCombatBodies();
                _canvas!.SetAreaMovingBodies(AreaMovingCommands());
            }
            void Load()
            {
                QuickSave(); QuickLoad();
                Require(_areaSession is { } loaded && !ReferenceEquals(loaded, session), "the quick load gave a new session: " + _quickSaveStatus);
                session = _areaSession!;
                Frames(2);
            }
            ViewerFallenBodies.LyingShow? Shown() => _lyingShows.GetValueOrDefault((CurrentAreaMap, entity));
            AreaDrawCommand Command(Arcanum.Data.Area.AreaObjectKey of)
            {
                var moving = (AreaMovingCommands() ?? []).Where(c => c.Identity == of).ToArray();
                Require(moving.Length <= 1, $"{of.SourceIndex} is drawn once: {moving.Length}");
                return moving.Length == 1 ? moving[0] : NpcT0Body(of)!;
            }
            Arcanum.Data.Area.AreaObjectKey? Blood(CellCoord at) => _readyArea!.Snapshot.Objects.FirstOrDefault(o => o.Type == 3 && o.WorldX == at.X && o.WorldY == at.Y
                && o.EffectiveFields.Any(f => f.Slot == 0 && f.Number is { } art && AreaUseScriptHost.IsPoolArt(unchecked((uint)art))))?.Key;
            bool BloodGone(Arcanum.Data.Area.AreaObjectKey? pool) => pool is { } of && ObjectTargets()!.Gone(session).Contains(of);
            bool Lies(Arcanum.Data.Area.AreaObjectKey of) => _fallenBodies.ContainsKey(of) || TryBodyVisual(Command(of).Visual, out var visual) && WeaponArtRules.AnimationOf(visual.RawArt) == AreaFallenPoses.FallDown;
            // The cells a mover that does not pass living critters (combat mode) finds held.
            bool Holds() => PcOverlay.Pc()?.Occupied.Contains(((AreaGridSession)_worldActor.Session!).Chart.ToChart(new(cell.X, cell.Y))) == true;
            void Stands(string when)
            {
                var command = Command(key);
                Require(!_fallenBodies.ContainsKey(key) && !Lies(key) && command.Phase == 4 && (command.MapX, command.MapY) == (cell.X, cell.Y), $"{when}: it is drawn standing, upright, on {cell}: phase {command.Phase} on {command.MapX},{command.MapY}");
                AreaAiHostNow();
                Require(Holds(), $"{when}: it holds its cell in combat mode");
                Require(BloodGone(blood) && !BloodGone(otherBlood), $"{when}: the blood under it is gone, the other body's is not");
            }
            async Task Show(string name)
            {
                if (capture is not { Length: > 0 }) return;
                var hudWas = _hud?.Visible ?? false;
                if (_hud is not null) _hud.Visible = false;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                for (var i = 0; i < 6; i++) { _canvas!.SetAreaMovingBodies(AreaMovingCommands()); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
                using var image = GetViewport().GetTexture().GetImage();
                if (_hud is not null) _hud.Visible = hudWas;
                Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
            }
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = aiBefore; RetireAiHost(); _aiHostStamp = null; _saveLibraryForSelfTest = library;
            try { System.IO.Directory.Delete(saves, recursive: true); } catch (System.IO.IOException) { }
        }
    }
}
