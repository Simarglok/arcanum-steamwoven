using Arcanum.Data.Audio;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-RENDER-5383 (part of stage "walked-offset", only when named; ledger HL3): an NPC the AI walks over a border of two ground kinds sounds the ground it leaves before the half-step
    // and the ground it enters after it, on the tile under its body. ARC-UI-5670: the same walk is silent while the NPC is monstrous
    // now: an NPC whose data says so (the crematorium's zombies) has its bits cleared by the session for the sounding walk and back for the silent one; another gets the undead bit for the silent one.
    private async Task RunWalkedNpcFootstepSmokeAsync(TerrainLoadResult? mapMode)
    {
        const string Name = "ARC-RENDER-5383 native-smoke walked-footstep ";
        const int UndeadFlag = 0x4;
        const int StepMs = 3200; // two walk cycles or more, so frames 3 and 8 come in both halves
        if (_areaSession?.QueryHero() is null || _canvas is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession)
        { GD.Print(Name + "NONE (needs --hero and an area session)"); return; }
        if (_audio is null || AreaSoundCatalog() is null || CueContent().Tiles is null) { GD.Print(Name + "NONE (no audio backend or sound content)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var observed = _observeStealthDraws;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        AreaSmokePlace(mapMode is { Area: { } loaded, AreaStepSnapshot: { } steps } ? new AreaMapRuntime(loaded.Snapshot, steps, loaded.Plan.Chart) : _areaTransitions!.Current,
            ((AreaGridSession)_worldActor.Session!).State.CommittedCell);
        // A placement restarts the smoke clock in tenths of a second; the frames here are twentieths.
        _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
        void RestoreClock()
        {
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
        _aiForSmoke = true;
        AreaAiHost? built = null;
        for (long until = 0; _areaSession?.QueryHero() is not null && (built = AreaAiHostNow()) is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (built is not { } host || !ReferenceEquals(host.Session, _areaSession)) { _aiForSmoke = false; RestoreClock(); GD.Print(Name + "NONE (no AI host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-5383 walked-footstep smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_WALKED_FOOTSTEP_SMOKE_FAILED");
        }
        // The footstep a critter with these fields makes on a cell, as the sound rule chooses it.
        SoundCue? CueOn(ObjectSoundFields fields, CellCoord cell) =>
            SoundCueRules.Critter(CritterSoundAction.Footsteps, SessionSoundCues.Critter(fields, TileSoundAt(cell.X, cell.Y)), SoundLocalPc.Present);
        (AreaAiNpc Npc, ObjectSoundFields Fields, CellCoord From, CellCoord To)? Find()
        {
            foreach (var npc in host.Scene.Npcs.Where(n => NpcT0Body(n.Row.Key) is not null))
            {
                if (ObjectSoundReader.Read(npc.Row).Fields is not { } fields) continue;
                var border = area.Snapshot.Terrain.Select(t => (From: new CellCoord((int)t.WorldX, (int)t.WorldY), To: new CellCoord((int)t.WorldX + 1, (int)t.WorldY)))
                    .Where(b => CueOn(fields, b.From) is { } a && CueOn(fields, b.To) is { } c && a.Id != c.Id)
                    .OrderBy(b => Math.Abs((long)b.From.X - npc.Origin.X) + Math.Abs((long)b.From.Y - npc.Origin.Y)).Take(1).ToArray();
                if (border.Length > 0) return (npc, fields, border[0].From, border[0].To);
            }
            return null;
        }
        AreaAiMover? before = null; AreaAiNpc? npc = null; var monstrous = false;
        var stored = 0; // the monstrous bits of the NPC's own data
        void SetMonstrous(bool on)
        {
            if (on == monstrous) return;
            Require(_areaSession!.WriteObjectFlag(_areaSession.Version, npc!.Entity, SessionObjectFlagField.Critter, stored != 0 ? stored : UndeadFlag, on, dataHas: stored != 0).Disposition == GameSessionDisposition.Changed, "the monstrous bits are written: " + on);
            monstrous = on;
            Require(SoundCueRules.IsMonstrous(AreaCritterFlags.Of(_areaSession, npc.Row)) == on, "the critter flags now read monstrous=" + on);
        }
        // The session's place of the NPC, which the host's own step records with the mover's.
        void Place(CellCoord cell, NeighborDirection facing)
        {
            var placed = _areaSession!.RecordNpcPlace(_areaSession.Version, new SessionMapId(host.Scene.RuntimeMap), npc!.Entity, cell, facing);
            Require(placed.Failure == GameSessionFailure.None, "the NPC's place is recorded: " + placed.Failure);
        }
        try
        {
            if (Find() is not { } found) { GD.Print(Name + $"NONE map={_readyMapName} (no border of two ground kinds, or no NPC with footsteps)"); return; }
            npc = found.Npc; before = host.Movers.Of(npc.Entity);
            stored = unchecked((int)(AreaCritterFlags.Of(null, npc.Row) & SoundCueRules.MonstrousCritterFlags));
            monstrous = SoundCueRules.IsMonstrous(AreaCritterFlags.Of(_areaSession, npc.Row));
            Require(monstrous == (stored != 0), "the session wrote no monstrous bit before the stage");
            SetMonstrous(false);
            var (fields, from, to) = (found.Fields, found.From, found.To);
            int first = 0, second = 0;
            await WithAreaSmokeCameraHeld(async () =>
            {
                var tile = TerrainGeometry.Project(checked((int)(from.X - area.Plan.Chart.OriginX)), checked((int)(from.Y - area.Plan.Chart.OriginY)));
                _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
                // The first frames bring the world clock to the stage's own time.
                for (var i = 0; i < 5; i++) { TechSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, from, NeighborDirection.XPlus);
                host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, to, host.NowMs, StepMs);
                Place(to, NeighborDirection.XPlus);
                _npcFootstepsOf.Remove(npc.Row.Key); _npcFootstepAt.Remove(npc.Row.Key); _observeStealthDraws = true;
                var heard = 0;
                for (long until = 0; host.Movers.Of(npc.Entity) is { From: not null } mover && mover.Cell == to && mover.Stepping(host.NowMs) && SmokeWaiting(ref until);)
                {
                    var was = mover.Progress(host.NowMs);
                    TechSmokeFrame();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var now = host.Movers.Of(npc.Entity)?.Progress(host.NowMs) ?? 1;
                    var count = _npcFootstepsOf.GetValueOrDefault(npc.Row.Key);
                    if (count == heard) continue;
                    heard = count;
                    // A frame that crosses the border may have sounded on either side.
                    if (was < 0.5 && now >= 0.5) continue;
                    var expected = now < 0.5 ? from : to;
                    var (cell, id) = _npcFootstepAt[npc.Row.Key];
                    var cue = CueOn(fields, expected)!;
                    Require(cell == expected && id >= cue.Id && id < cue.Id + 4, $"at {now:0.00} of the step from {from} to {to} the footstep {id} sounded on {cell}, not one of {cue.Id}+0..3 on {expected}");
                    if (now < 0.5) first++; else second++;
                }
                SetMonstrous(true);
                Place(from, NeighborDirection.XPlus);
                host.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, from, NeighborDirection.XPlus);
                host.Movers.Step(npc.Entity, npc.Row.Key, npc.Origin, to, host.NowMs, StepMs);
                Place(to, NeighborDirection.XPlus);
                var silent = _npcFootstepsOf.GetValueOrDefault(npc.Row.Key); var gait = 0; (ActorDiagnosticAction, int)? shown = null;
                for (long until = 0; host.Movers.Of(npc.Entity) is { From: not null } mover && mover.Cell == to && mover.Stepping(host.NowMs) && SmokeWaiting(ref until);)
                {
                    TechSmokeFrame();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (_gaitFrames.TryGetValue(npc.Row.Key, out var now) && shown != now) { shown = now; if (SoundCueRules.FootstepFrame(now.Frame)) gait++; }
                }
                Require(gait >= 2 && _npcFootstepsOf.GetValueOrDefault(npc.Row.Key) == silent, $"no footstep sounded while the NPC was monstrous ({_npcFootstepsOf.GetValueOrDefault(npc.Row.Key) - silent} at {gait} drawn frames 3 and 8)");
                return true;
            });
            Require(first > 0 && second > 0, $"footsteps sounded in both halves of the step ({first} and {second}; {_cueNotice}; mover {host.Movers.Of(npc.Entity)}, clock {host.NowMs})");
            GD.Print("ARC-RENDER-5383 native-smoke walked-footstep PASS " + $"{_readyMapName} proto={npc.Row.PrototypeNumber} border={from}->{to} sounds={CueOn(fields, from)!.Id}->{CueOn(fields, to)!.Id} footsteps={first}+{second} monstrous=0 stored=0x{stored:X}");
        }
        finally
        {
            _observeStealthDraws = observed; _npcFootstepAt.Clear();
            if (npc is not null)
            {
                SetMonstrous(stored != 0);
                if (before is { } was) host.Movers.Restore(npc.Entity, npc.Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset);
                else host.Movers.Remove(npc.Entity);
                Place(before?.Cell ?? npc.Origin, before?.Facing ?? NeighborDirection.XPlus);
            }
            HeroRunsHost()?.LoseAll("SMOKE_WALKED_FOOTSTEP_END"); RestoreClock();
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
    }
}
