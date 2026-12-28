using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// Part of the stage ai-follower: the hero conceals itself, and it, its following companion and an NPC that follows the companion are drawn from the crouch ART (animation 5) of the weapon and shield each shows,
    /// empty-handed first and in combat mode after it; with the concealment over they stand again.
    /// ARC_AREA_CROUCH_CAPTURE=PREFIX saves the view of each step: PREFIX-bare-before.png (standing), -bare-after.png, -armed-before.png and -armed-after.png (a local, ignored path).
    /// </summary>
    /// <param name="npcs">The NPCs that may follow the companion, the nearest first; one the AI has not moved and whose body has a crouch ART is taken.</param>
    /// <param name="step">One frame of the stage's own clock.</param>
    /// <returns>What was drawn, for the stage's PASS line.</returns>
    private async Task<string> ObserveCrouchAsync(GameSessionOwner session, AreaCompanionTemplate template, AreaAiHost host, IReadOnlyList<AreaObjectRecord> npcs, Action step, Action<bool, string> require)
    {
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_CROUCH_CAPTURE");
        var follower = template.Entity;
        AreaDrawCommand? Companion() => AreaCompanionCommands()?.FirstOrDefault(c => c.Identity == template.Key);
        string EntityOf(AreaObjectRecord row) => host.Scene.Npcs.First(n => n.Row.Key == row.Key).Entity;
        var led = npcs.FirstOrDefault(row => host.Scene.Npcs.Any(n => n.Row.Key == row.Key) && host.Movers.Of(EntityOf(row)) is null && !host.InCombatMode(EntityOf(row)) && NpcT0Body(row.Key) is { } body
            && TryBodyVisual(body.Visual, out var own) && ArmedArt(_readyArea!, own, EntityOf(row), AreaBodyMoveArt.Concealed, 0, 0).Art is not null);
        require(led is not null, "an NPC the AI has not moved whose body has a crouch ART: " + string.Join("; ", npcs.Take(12).Select(row => $"{row.PrototypeNumber} scene={host.Scene.Npcs.Any(n => n.Row.Key == row.Key)} t0={NpcT0Body(row.Key) is not null}")) + $" of {npcs.Count}");
        var npc = EntityOf(led!);
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            _canvas?.SetAreaMovingBodies(AreaMovingCommands());
            _camera!.ResetWorld(new(WorldAnchor.X, WorldAnchor.Y - 60), WorldViewport, 2);
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        bool Steps(string entity) => host.Movers.Of(entity)?.Stepping(host.NowMs) == true
            || _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } walker && walker.Grid.State.Phase != Arcanum.Simulation.Movement.MovementPhase.Settled;
        // The hero and its companion end their steps. Nothing else here runs a frame of the clock: an enemy that comes up would start the fight the stage looks at next.
        void Stand()
        {
            for (var (i, still) = (0, 0); i < 600 && still < 5; i++) { step(); still = Steps(follower) || _worldActor.Session!.State.Phase != Arcanum.Simulation.Movement.MovementPhase.Settled ? 0 : still + 1; }
        }
        void Prowl() { PaletteProwlToggle(); ProcessHeroKnockdown(); }
        uint HeroSelector() => _readyActorPlan!.Current.TextureKey.Selector;
        string Name(string entity, AreaDrawCommand? body, AreaVisualRecord visual, string label, bool crouches)
        {
            var (weapon, shield) = host.ShownWeapon(entity);
            var load = ArmedArt(_readyArea!, visual, entity, AreaBodyMoveArt.Concealed, weapon, shield);
            require(load.Art is not null && body is not null, $"{label}: a body with a crouch ART: {load.Detail}");
            var shown = body!.Frame.Entry == load.Art!.Pose(0, 0).Key.Entry;
            require(shown == crouches, $"{label}: drawn {(crouches ? "from" : "not from")} {load.Art.Name}, the crouch of {weapon}/{shield}: group {body.Frame.Group} frame {body.Frame.Frame}, shown animation {host.ShownAnimation(entity)}, concealed {session.IsConcealed(SessionCombatant.Critter(entity))}, moved {host.Movers.Of(entity) is not null}, stepping {Steps(entity)}, runs {string.Join(",", session.QueryGoals().RunsOf(entity).Select(r => r.Bottom.Goal))}");
            return $"{label}={weapon}/{shield}:{load.Art.Name.Split('/', '\\')[^1]}";
        }
        string Check(string label, bool crouches)
        {
            PublishWorldSelection();
            var crouch = _worldActor.Profile.Crouch;
            require(crouch is not null, $"{label}: the hero's body {WantedHeroBody().Label} has a crouch ART");
            require(HeroSelector() == crouch!.Selector == crouches, $"{label}: the hero is drawn {(crouches ? "from" : "not from")} its crouch ART {crouch.Selector:x}: {HeroSelector():x} {_worldActor.State.Action}");
            var companion = Companion();
            require(companion is not null && template.Visuals.ContainsKey(companion.Visual), label + ": the companion is drawn in a body of its template");
            var drawn = new List<string> { $"hero={crouch.Selector:x}", Name(follower, companion, template.Visuals[companion!.Visual], label + " companion", crouches) };
            return string.Join(" ", drawn);
        }
        // The Crash Site's NPCs that have a crouch ART are killed by their heartbeat scripts as the AI goes on, so this one is looked at as the concealment writes it, before a frame of the clock.
        string CheckNpc()
        {
            AreaDrawCommand? Drawn() => AreaMovingCommands()?.FirstOrDefault(c => c.Identity == led!.Key);
            require(Drawn() is null, "npc: unmoved and standing it is the map plan's own drawing");
            PaletteProwlToggle();
            require(session.IsConcealed(SessionCombatant.Critter(npc)), "the companion's own follower is concealed with the hero");
            var body = Drawn();
            require(body is not null, "npc: the client draws its crouch");
            require(TryBodyVisual(body!.Visual, out var visual), "npc: its body's visual");
            var drawn = Name(npc, body, visual, "npc", crouches: true);
            PaletteProwlToggle();
            require(Drawn() is null, "npc: it stands again");
            return drawn;
        }
        var results = new List<string>();
        var joined = false; var combat = HeroInCombatMode;
        try
        {
            joined = session.ForceJoinLeader(session.Version, npc, follower).Disposition == GameSessionDisposition.Changed;
            require(joined, "the NPC follows the companion");
            results.Add(CheckNpc());
            require(session.LeaveParty(session.Version, npc, new PartyLeave(Force: true)).Disposition == GameSessionDisposition.Changed, "the NPC leaves the companion"); joined = false;
            Stand();
            if (capture is { Length: > 0 })
            {
                // Out from behind the tree the stage starts at.
                var at = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
                HeroRequests.Apply(new WalkRequest(at with { X = at.X + 5, Y = at.Y }, Ctrl: false));
                Stand();
                // An enemy may have come up meanwhile: the first pictures are of empty hands.
                host.LeaveCombatMode(follower);
                if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
                ProcessHeroKnockdown(); SyncHeroBody();
            }
            Check("standing", crouches: false); await Shot("bare-before");
            Prowl();
            require(session.IsConcealed(SessionCombatant.Critter(follower)), "the companion is concealed with the hero");
            results.Add(Check("bare", crouches: true)); await Shot("bare-after");
            Prowl();
            Check("standing again", crouches: false);

            require(session.SetCombatMode(session.Version, SessionCombatant.Hero, true, SessionCombatModeContext.RealTime).Disposition != GameSessionDisposition.Rejected, "the hero enters combat mode");
            require(host.EnterCombatMode(follower) is { InCombatMode: true }, "the standing companion enters combat mode");
            host.ReWield(follower, allSlots: true);
            SyncHeroBody();
            Check("armed, standing", crouches: false); await Shot("armed-before");
            Prowl();
            require(host.InCombatMode(follower) && HeroInCombatMode, "both stay in combat mode under the crouch");
            results.Add(Check("armed", crouches: true)); await Shot("armed-after");
            return string.Join(" ", results);
        }
        finally
        {
            if (session.IsConcealed(SessionCombatant.Hero)) PaletteProwlToggle();
            host.LeaveCombatMode(follower);
            if (!combat && HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            if (joined) session.LeaveParty(session.Version, npc, new PartyLeave(Force: true));
            ProcessHeroKnockdown(); SyncHeroBody();
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
        }
    }
}
