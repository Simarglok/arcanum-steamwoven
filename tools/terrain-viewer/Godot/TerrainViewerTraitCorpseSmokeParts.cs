using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// Last part of the stage "trait-body" (ARC-RENDER-6353): the lying NPC <paramref name="entity"/> has the art of the body it has now. Polymorph (spell 49) makes it a monster and a kill ends the spell, so it lies in
    /// its own art; a game with that corpse is loaded over one in which the monster stands; a game in which the monster lies knocked out is loaded over one in which the NPC stands in its own body; and a monster body that
    /// comes to the corpse and goes again leaves the times of its show. Each is checked at once and after more frames. It loads saves, so the stage's session is gone after it.
    /// ARC_AREA_TRAIT_CAPTURE=PREFIX saves the window as PREFIX-corpse-own.png and PREFIX-corpse-monster.png.
    /// </summary>
    private async Task TraitCorpseAsync(string entity, Func<int, Task> settle, Func<string, Task> shot, Action<bool, string> require)
    {
        var map = CurrentAreaMap;
        var folder = System.IO.Path.GetDirectoryName(SaveLibrary.AutoSlot.Path)!;
        GameSessionSaveSlot Slot(string name) => new(System.IO.Path.Combine(folder, $"arc-render-6353-{name}.json"));
        GameSessionSaveSlot before = Slot("before"), dead = Slot("dead"), knocked = Slot("knocked");
        var area = _readyArea!;
        var key = _combatHost!.RowKey(map, entity)!.Value;
        var target = _combatHost.Build(_areaSession!, map, entity).Combat!.Target;
        var faults = new List<string>();
        AreaVisualRecord Drawn() => TryBodyVisual(NpcT0Body(key)!.Visual, out var visual) ? visual : throw new InvalidOperationException("AREA_TRAIT_BODY_SMOKE_FAILED");
        try
        {
            require(!_areaSession!.QueryNpcDead(entity) && _areaSession.QueryTraitArt(entity) is null, "the NPC lives in its own body before the corpse part");
            require(before.Write(_areaSession.Capture()).Saved, "the game with the living NPC is saved");
            var own = Drawn();

            var monster = await Polymorph();
            require(_areaSession.Kill(_areaSession.Version, target).Outcome is not null, "the monster is killed");
            // frames: each iteration steps the synthetic world clock the fall plays on
            for (var i = 0; i < 200 && !(_lyingShows.TryGetValue((map, entity), out var fall) && !DyingPending(map, entity, WorldMilliseconds()) && !fall.Playing(WorldMilliseconds())); i++) await settle(1);
            require(_areaSession.QueryTraitArt(entity) is null, "the death ended Polymorph");
            Lies(own, "killed as a monster", last: true);
            require(dead.Write(_areaSession.Capture()).Saved, "the game with the corpse is saved");

            require(LoadGame(before, "Smoke load "), "the game with the living NPC loads: " + _quickSaveStatus);
            await settle(4);
            await Polymorph();
            require(LoadGame(dead, "Smoke load "), "the game with the corpse loads over the monster: " + _quickSaveStatus);
            await Loaded(own, "corpse-own", "a corpse loaded over the monster");

            // The monster body comes to the corpse and goes: the pose changes, the show's times stay. The corpse lies beheaded, a pose the monster's art may lack: the own body has it again.
            _deathAnimations[(map, entity)] = AreaFallenPoses.Decapitation; _fallenStamp = null;
            await settle(3);
            Lies(own, "beheaded");
            var show = _lyingShows[(map, entity)];
            foreach (var art in new SessionTraitArt?[] { new(20, 0), null })
            {
                require(_areaSession.WriteTraitArt(_areaSession.Version, entity, art).Disposition == GameSessionDisposition.Changed, "the corpse's body is written");
                await settle(3);
                Lies(art is null ? own : monster, art is null ? "the monster body left the corpse" : "the monster body came to the corpse");
                var now = _lyingShows[(map, entity)];
                require((now.StartMs, now.EndsAtMs, now.DelayMs, now.DeathMs) == (show.StartMs, show.EndsAtMs, show.DelayMs, show.DeathMs), "the show keeps its times");
            }

            require(LoadGame(before, "Smoke load "), "the game with the living NPC loads again: " + _quickSaveStatus);
            await settle(4);
            await Polymorph();
            require(_areaSession.ApplyDamage(_areaSession.Version, target, new LifeDamage { Fatigue = 1000 }).Disposition != GameSessionDisposition.Rejected && _areaSession.QueryLife(target).View?.Status.IsUnconscious == true,
                "the monster is knocked out");
            await settle(4);
            require(_areaSession.QueryTraitArt(entity) is not null, "the knocked-out NPC is still a monster");
            Lies(monster, "knocked out as a monster");
            require(knocked.Write(_areaSession.Capture()).Saved, "the game with the knocked-out monster is saved");
            require(LoadGame(before, "Smoke load "), "the game with the living NPC loads a third time: " + _quickSaveStatus);
            await settle(4);
            require(Drawn().RawArt == own.RawArt, "the NPC stands in its own body");
            require(LoadGame(knocked, "Smoke load "), "the game with the knocked-out monster loads: " + _quickSaveStatus);
            await Loaded(monster, "corpse-monster", "a knocked-out monster loaded over the NPC's own body");
            // Every fault is said together, and the pictures of a failing run are all there.
            require(faults.Count == 0, string.Join("; ", faults));
            GD.Print($"ARC-RENDER-6353 trait-corpse PASS entity={entity} own=0x{own.RawArt:X8} monster=0x{monster.RawArt:X8}");
        }
        finally
        {
            LoadGame(before, "Smoke load ");
            foreach (var slot in new[] { before, dead, knocked }) System.IO.File.Delete(slot.Path);
        }

        async Task<AreaVisualRecord> Polymorph()
        {
            for (long until = 0; SpellCasterNow() is null && SmokeWaiting(ref until);) await settle(1);
            require(SpellCasterNow()?.CastByScript(null, 49, entity, free: true, unresistable: true).Outcome == SpellCastAttemptOutcome.Started, "Polymorph starts on the NPC");
            // frames: each iteration steps the synthetic world clock the spell begins on
            for (var i = 0; i < 120 && _areaSession!.QueryTraitArt(entity) is null; i++) await settle(1);
            await settle(4);
            require(_areaSession!.QueryTraitArt(entity) is not null && Drawn().RawArt >> 28 == 12, "the NPC is drawn as a monster");
            return Drawn();
        }

        // The load has published the map once.
        async Task Loaded(AreaVisualRecord body, string name, string when)
        {
            Lies(body, when + ", at once");
            await shot(name);
            await settle(6);
            Lies(body, when + ", after more frames");
        }

        void Lies(AreaVisualRecord body, string when, bool last = false)
        {
            if (!_lyingShows.TryGetValue((map, entity), out var show) || !_fallenBodies.TryGetValue(key, out var lying)) { faults.Add(when + ": the NPC does not lie"); return; }
            var load = ReadFallenPose(area, body, show.Wanted, show.Load.Facing);
            GD.Print($"ARC-RENDER-6353 trait-corpse {when}: art=0x{body.RawArt:X8} wanted={show.Wanted} shows={show.Load.Pose?.Animation}/{show.Frames} own-pose={load.Pose?.Animation}/{load.Frames.Count} frame={lying.Frame.Frame}");
            if (load.Pose is null || show.Load.Pose?.Key != load.Pose.Key) faults.Add(when + ": it does not lie in the art of its body");
            var frames = last ? load.Frames.TakeLast(1) : load.Frames;
            if (!frames.Any(f => f.Key == lying.Frame)) faults.Add(when + (last ? ": it is not drawn on the last frame of its body" : ": it is drawn with a frame of another body"));
        }
    }
}
