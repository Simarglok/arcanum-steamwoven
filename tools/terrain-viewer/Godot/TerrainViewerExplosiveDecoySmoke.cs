using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Part of the stage "created-critter": the Explosive Decoy in the client. It is drawn and hosted as any created critter under its own prototype; killed among others it goes off in the frames that follow, the grenade is on no
    // ground afterwards, and its body lies there as the spent one. The throw, the draw, the chain and the save are QuestScenarioExplosiveDecoyRealDataTests'. ARC_AREA_DECOY_CAPTURE=PREFIX saves PREFIX-item|decoy|blast|spent.png.
    private async Task ExplosiveDecoyGoesOffAsync(GameSessionOwner session, CellCoord hero, int watcher, Func<Task> settle, Action<bool, string> require)
    {
        const int Grenade = 15152;
        var map = new SessionMapId(CurrentAreaMap);
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_DECOY_CAPTURE") is { Length: > 0 } prefix ? prefix : null;
        var at = new CellCoord(hero.X + 4, hero.Y);
        var item = session.CreateGroundItem(session.Version, PrototypeItems()!.Item(OwnPrototypes.ExplosiveDecoyItem)!.Kind, map, at, AreaDropMapNow()!, DropOwner.PcSide).Item;
        require(item is not null, "the item lies on the ground");
        await settle();
        await Capture("item");
        require(session.DestroyLyingItem(session.Version, item!).Disposition == GameSessionDisposition.Changed, "the item is gone");
        SessionCreatedObject Make(int prototype, int dx, int dy) => session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, map, new(at.X + dx, at.Y + dy)).Object!;
        var decoy = Make(OwnPrototypes.ExplosiveDecoy, 0, 0);
        var around = new[] { Make(watcher, 2, -1), Make(watcher, -1, 2), Make(watcher, -1, -1) };
        try
        {
            await settle();
            var npc = AreaAiHostNow()!.Scene.Npcs.FirstOrDefault(n => n.Entity == decoy.Entity);
            require(npc is not null && _groundBodies.ContainsKey(npc.Row.Key), "the decoy is hosted and drawn");
            await Capture("decoy");
            var life = AreaTargetOf(npc!.Row.Key)!.Build.Combat!.Target;
            var log = SpellCasterNow()!.Log.Count;
            require(session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = 10_000 }, new SessionDamageParties(SessionSpellCaster.Hero, SessionSpellCaster.Hero)).Outcome?.Events.HasFlag(LifeEvents.Died) == true, "the decoy dies");
            // Nothing is fired here: the client's own event pass, which a stage's clock drives, sets the charge off.
            for (var frame = 0; frame < 12; frame++) await Frame();
            await Capture("blast");
            for (long until = 0; (_fallenBodies.ContainsKey(npc.Row.Key) is false || session.QuerySpellRuns().Runs.Any()) && SmokeWaiting(ref until);) await Frame();
            require(_fallenBodies.ContainsKey(npc.Row.Key) && !session.QuerySpellRuns().Runs.Any(), "the blast is over and the decoy lies there");
            if (capture is not null) for (var frame = 0; frame < 300; frame++) await Frame();
            await settle();
            var hurt = SpellCasterNow()!.Log.Skip(log).Where(e => e.Kind == SpellCastEventKind.Damaged && e.Object is not null).Select(e => e.Object!).Distinct().ToArray();
            require(around.Any(near => hurt.Contains(near.Entity)) && !hurt.Contains(SessionSpellCaster.Hero), $"the blast hurts those around it, not the hero: {string.Join(",", hurt)}");
            require(session.QueryCreatedObject(decoy.Entity)?.Prototype == OwnPrototypes.ExplosiveDecoySpent, "the charge is spent");
            require(session.QueryPlacedItems().All(placed => placed.Kind.Prototype != Grenade), "no grenade is left on the ground");
            await Capture("spent");
            GD.Print($"explosive-decoy PASS entity={decoy.Entity} hurt={hurt.Length}");
        }
        finally
        {
            foreach (var made in around.Append(decoy)) if (session.QueryCreatedObject(made.Entity) is not null) session.DestroyCreatedObject(session.Version, made.Entity);
            await settle();
        }

        async Task Frame()
        {
            SpellSmokeTick();
            // The blast's eye candy plays and calls its spell back here: a stage before this one can leave the world's test time set, and then the frame itself does neither (ARC-DEV-394) and the spell's run never ends.
            ProcessAreaEyeCandy();
            ProcessEyeCandyCallbacks();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        async Task Capture(string name)
        {
            if (capture is null) return;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 2);
            var hud = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hud;
            require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the capture was saved: " + name);
        }
    }
}
