using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-018: a spell's missile in the AREA view (goals 28 and 78, ledger SM rows). When the casting goal reaches its release frame
// and the spell's projectile eye candy (6·spell + 1) has art, the hero's cast launches a missile instead of releasing (0x429C40): the
// secondary cast eye candy plays on the hero, and the missile flies the combat projectile's line from the hero's tile to the target's
// (its art faced in the screen direction, one frame per step) in ticks of 35 ms, testing nothing on the way. When a leg's steps run
// out it waits one pace of its art; then on its destination with its target there (or a tile target) it arrives: the target re-check
// and the BEGIN (SessionSpellCaster.ArriveMissile); a target that moved is followed on a new leg; a refused line, another map or
// another session loses it (LoseMissile, MG44: its run is freed unpaid). The casting goal ends on its own eye candy meanwhile.
// ARC-WORLD-105: an NPC's casting goal (the AI host) launches at the same node; its missile leaves the NPC's live tile and flies,
// arrives and is lost the same way.
public partial class TerrainViewerApp
{
    // ARC-DEV-139 (MIG13 S8): a missile is a created object of the session that owns its run (goal 28, 78 per leg), stepped by the frame step through the router. Its lifecycle (the host per session, the launch, the
    // restore, the ends) is the shared AreaSpellMissiles (ARC-DEV-4766); here are the viewer's side of it and the drawing. The seams below are the smoke's: each missile's end (the run, how it ended, the legs it flew and the steps it took).
    private AreaSpellMissiles? _missiles;
    private protected Dictionary<AreaObjectKey, AreaDrawCommand> _spellMissileBodies = [];
    private protected readonly List<(int Run, string End, int Legs, long Steps)> _spellMissileEndsForSelfTest = [];
    // Smoke seam: the missile arts drawn (the faced art ids at frame 0).
    private protected readonly HashSet<uint> _spellMissilesDrawnForSelfTest = [];

    private AreaSpellMissiles SpellMissiles => _missiles ??= new(new ViewerSpellMissileLive(this));

    /// <summary>The missiles in flight now (the shown session's host, in the order they left); none without one.</summary>
    private protected IReadOnlyList<SpellMissile> _spellMissiles => SpellMissiles.Missiles;

    private AreaMissileHost? StepMissileHost() => SpellMissiles.StepHost();

    private sealed class ViewerSpellMissileLive(TerrainViewerApp app) : IAreaSpellMissileLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public int Map => app.CurrentAreaMap;
        public Func<CellCoord, bool>? Lines(SpellMissile missile) =>
            app._areaSession is null || !ReferenceEquals(missile.Caster.Owner, app._areaSession) || missile.Map != app.CurrentAreaMap || !app.SpellMapActive || app.AreaLineOfFireNow() is not { } lines ? null : lines.Contains;
        public CellCoord? CellOf(GameSessionOwner session, string id) => app.EyeCandyCell(session, id);
        public SessionSpellCaster? Caster() => app.SpellCasterNow();
        public bool CasterPending => app._spellDataTask is not null || app._readyArea is null;
        public SpellEyeCandyEntry ProjectileEntry(int spell) => app.EyeCandyTable!.Entry(spell, SpellEyeCandyTable.Projectile);
        public int? FramesPerSecond(uint art) => app.ExtraArt()?.Load(art).Frame?.FramesPerSecond;
        public void PlayLaunchEyeCandy(string casterObject, int spell, int run) => app.PlayEyeCandy(casterObject, SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.SecondaryCast), run);
        public void Log(string line) => GD.Print(line);
        public void Changed() => app.SyncSpellMissileBodies();

        public void Finished(MissileFinished end)
        {
            var missile = end.Missile;
            app._spellMissileEndsForSelfTest.Add((missile.Run, end.Why, missile.Legs, missile.Steps));
            if (app._spellMissileEndsForSelfTest.Count > 16) app._spellMissileEndsForSelfTest.RemoveAt(0);
            GD.Print($"ARC-MAGIC-018 missile-end run={missile.Run} spell={missile.Spell} why={end.Why} at={missile.Flight.Tile.X},{missile.Flight.Tile.Y}"
                + $" legs={missile.Legs} steps={missile.Steps} {end.Detail}");
            app.SyncSpellMissileBodies();
        }

        // The shown host's new entries, or, for a host replaced on the same map and session (a door changed its stamp), that host's own entries since the mark.
        public void FlushLog(SpellMissile missile, int mark, string? lead)
        {
            if (!ReferenceEquals(missile.Caster.Owner, app._areaSession)) return;
            if (ReferenceEquals(missile.Caster, app._spellCaster)) app.FlushSpellLog(lead);
            else app.PostSpellLog(lead, missile.Caster.Log.Skip(mark));
        }

        public void NpcSpellTook() => app.AiSpellTook();
        public void HeroSpellArrived() => app.RefreshAreaStatus();
    }

    /// <summary>The spell's missile art (the projectile entry's, 0x458B70), or null when it has none: the cast then releases.</summary>
    private protected uint? SpellMissileArt(int spell) => EyeCandyTable?.Entry(spell, SpellEyeCandyTable.Projectile) is { Art: { } art } ? art : null;

    private bool LaunchSpellMissile(SessionSpellCaster caster, HeroCastGoal goal, uint art, long now) =>
        SpellMissiles.LaunchHero(caster, HeroWorldCell(), goal.Run, goal.Spell, goal.TargetObject, goal.TargetTile, art);

    /// <summary>ARC-WORLD-105: an NPC's launch, which the AI host's casting goal made (ARC-DEV-4420).</summary>
    private void LaunchNpcSpellMissile(AreaAiNotice notice, long now) => SpellMissiles.LaunchNpc(notice, SpellMissileArt);

    // The smoke's direct launch.
    private protected void FlySpellMissile(SessionSpellCaster caster, string casterObject, CellCoord start, int run, int spell, string? targetObject,
        SpellLocation targetTile, uint art, long now) => SpellMissiles.Fly(caster, casterObject, start, run, spell, targetObject, targetTile, art);

    /// <summary>Per frame: the missiles' runs step in the frame step (the router hands them to the host); the draw follows a tick.</summary>
    private void ProcessSpellMissiles()
    {
        if (SpellMissiles.Process()) SyncSpellMissileBodies();
    }

    // The end nodes of a missile's run the session ended by itself (an interrupt, a map's close).
    private void MissileRunEnded(GoalRunEnd end) => SpellMissiles.EndNodes(end);

    /// <summary>Every missile is lost (a map change, a quick load, a replaced session).</summary>
    private protected void ClearSpellMissiles(string why)
    {
        _missiles?.LoseAll(why);
        _spellMissileBodies = [];
    }

    /// <summary>The missiles' draw commands: the faced art at its step's frame on the tile it is on, moved by its pixel offset from that
    /// tile's centre (the combat projectile's draw); additive when translucent, unlit (the projectile object is OF_DONTLIGHT), at the
    /// art id's draw scale.</summary>
    private void SyncSpellMissileBodies()
    {
        var bodies = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        if (_readyArea is { } area && _spellMissiles.Count > 0 && ExtraArt() is { } extra)
        {
            var frames = (AreaFrameOverlay)AreaFrames();
            foreach (var missile in _spellMissiles)
            {
                var aid = EyeCandyArt.WithFrame(missile.Art, (int)(missile.Steps % Math.Max(1, missile.Frames)));
                var load = extra.Load(aid);
                if (load.Frame is not { } frame)
                {
                    if (_groundReported.Add($"spell-missile:{aid}")) GD.Print($"ARC-MAGIC-018 missile-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
                    continue;
                }
                missile.Frames = Math.Clamp(frame.FramesPerGroup, 1, 127);
                frames.Add(frame.Key, frame.Frame);
                _extraVisuals[frame.Visual.Key] = frame.Visual;
                var key = new AreaObjectKey("spell-missile", area.Snapshot.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0,
                    missile.Run.ToString(System.Globalization.CultureInfo.InvariantCulture), 0);
                var tile = missile.Flight.Tile;
                var command = AreaScenePlan.Place(area.Plan.Chart, key, frame.Visual, tile.X, tile.Y, flat: false);
                var start = LineOfFireRules.Screen(missile.Flight.Start);
                var here = LineOfFireRules.Screen(tile);
                var dx = checked((int)(start.X + missile.Flight.X - here.X));
                var dy = checked((int)(start.Y + missile.Flight.Y - here.Y));
                var percent = EyeCandyArt.DrawScales[EyeCandyArt.Scale(aid)];
                var at = command.Destination;
                var anchorX = at.X + frame.Visual.HotX + dx; var anchorY = at.Y + frame.Visual.HotY + dy;
                var destination = new Arcanum.Data.Terrain.TerrainRect(anchorX - frame.Visual.HotX * percent / 100, anchorY - frame.Visual.HotY * percent / 100,
                    Math.Max(1, frame.Visual.Width * percent / 100), Math.Max(1, frame.Visual.Height * percent / 100));
                var translucent = EyeCandyArt.Translucent(aid);
                bodies[key] = command with { Destination = destination, Additive = translucent, Unlit = true };
                _spellMissilesDrawnForSelfTest.Add(missile.Art);
            }
        }
        if (bodies.Count == 0 && _spellMissileBodies.Count == 0) return;
        _spellMissileBodies = bodies;
        _canvas?.SetAreaMovingBodies(AreaMovingCommands());
    }

    /// <summary>ARC-MAGIC-018: the casting goal's facing turn (0x42C850): the hero turns at once toward its target object, drawn while
    /// it stands on its cell.</summary>
    private void TurnHeroForCast(SpellFacing? facing)
    {
        if (facing is not { Kind: SpellFacingKind.Turned } turned || _worldActor.Session is not AreaGridSession grid) return;
        var octant = DiagnosticGridActor.Octant((NeighborDirection)turned.Rotation);
        _worldActor.TurnedFacing = (octant, grid.State.Facing);
        GD.Print($"ARC-MAGIC-018 caster-turn rotation={turned.Rotation} octant={octant}");
        PublishWorldSelection();
    }
}
