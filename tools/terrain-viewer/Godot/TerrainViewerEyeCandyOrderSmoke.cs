using Arcanum.Data.Magic;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Part of the stage "walked-offset" (only when named; ledger R6433-1 to R6433-4): an NPC with an effect stands before and behind another one, and the canvas draws its underlay under every body of the view, its background right
    // before it and its foreground over every body, under both rule modes. ARC_EYE_CANDY_ORDER_CAPTURE (an absolute directory) keeps a PNG of each; they stay local (derived from the player's art).
    private async Task RunEyeCandyOrderSmokeAsync()
    {
        const string Name = "ARC-RENDER-6433 native-smoke eye-candy-order ";
        if (_areaSession is not { } session || session.QueryHero() is null || _canvas is null || _readyArea is not { } area) { GD.Print(Name + "NONE (needs --hero and an area session)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-6433 eye-candy-order smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_EYE_CANDY_ORDER_SMOKE_FAILED");
        }
        var capture = OS.GetEnvironment("ARC_EYE_CANDY_ORDER_CAPTURE");
        var hudWas = _hud is not null && _hud.Visible; var rules = session.Rules.Mode;
        AreaAiHost? host = null; AreaAiNpc[] pair = []; AreaAiMover?[] before = [];
        _aiForSmoke = true;
        try
        {
            for (long until = 0; ((host = AreaAiHostNow()) is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(host is not null && SpellCasterNow() is not null, "the AI host and the cast host are built (spell data " + _spellData?.Status + ")");
            var hero = HeroWorldCell()!.Value;
            pair = [.. host!.Scene.Npcs.Where(n => NpcT0Body(n.Row.Key) is { ArtClass: 2 or 12 or 13, Additive: false, Multiply: false } && !session.QueryNpcDead(n.Entity) && !IsAreaCompanion(n.Row.Key))
                .OrderBy(n => Math.Max(Math.Abs(n.Origin.X - hero.X), Math.Abs(n.Origin.Y - hero.Y))).Take(2)];
            Require(pair.Length == 2, "two living NPCs with a body");
            before = [.. pair.Select(n => host.Movers.Of(n.Entity))];
            var (owner, other) = (pair[0], pair[1]);
            // Entry 38 of the spell list (spell 6, a destination) is an underlay; the first entry with both overlays shows the other two parts.
            var both = Enumerable.Range(0, _spellData!.EyeCandy!.Entries.Count).First(i => _spellData.EyeCandy.Entries[i] is { Art: not null } e && AreaCastEyeCandy.Parts(e.Flags) is { Foreground: true, Background: true });
            var seen = new List<string>();
            await WithAreaSmokeCameraHeld(async () =>
            {
                if (capture.Length > 0 && _hud is not null) _hud.Visible = false;
                foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
                    foreach (var (entry, name) in new[] { (38, "underlay"), (both, "overlay") })
                        foreach (var ahead in new[] { -1, 1 })
                        {
                            Require(session.SelectRules(mode) != Arcanum.Session.GameSessionDisposition.Rejected, $"{mode} selected");
                            var at = new CellCoord(hero.X + 3, hero.Y);
                            Stand(owner, at); Stand(other, new CellCoord(at.X, at.Y + ahead));
                            PublishWorldSelection();
                            var tile = TerrainGeometry.Project(checked((int)(at.X - area.Plan.Chart.OriginX)), checked((int)(at.Y - area.Plan.Chart.OriginY)));
                            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y), WorldViewport, 3);
                            Require(EyeCandyHostNow()?.Play(owner.Entity, entry, 0, -1) == true, $"the {name} plays");
                            AreaDrawCommand[] parts = []; IReadOnlyList<AreaDrawCommand> drawn = [];
                            // frames: the overlay run begins at the next step of the stage's own clock; some pictures begin with an empty frame
                            for (var i = 0; i < 12; i++)
                            {
                                TechSmokeFrame(); Stand(owner, at); Stand(other, new CellCoord(at.X, at.Y + ahead));
                                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                                if (_eyeCandyBodies.Count == 0) { if (parts.Length > 0) break; continue; }
                                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                                drawn = _canvas.AreaVisibleCommands; parts = [.. drawn.Where(c => c.PartOwner == owner.Row.Key)];
                                if (parts.Length > 0) Check($"{mode} {name} {(ahead > 0 ? "behind" : "before")} the other");
                                if (capture.Length > 0) GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, $"order-{mode}-{name}-{(ahead > 0 ? "other-ahead" : "other-behind")}-{i:00}.png"));
                            }
                            Require(parts.Length > 0, $"the {name} is drawn");
                            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the next picture");

                            void Check(string what)
                            {
                                var order = drawn.ToList(); int At(AreaDrawCommand c) => order.IndexOf(c);
                                var bodies = order.Where(c => c.Identity is not null && c.Place == AreaPartPlace.Body).ToArray();
                                Require(new[] { owner, other }.All(n => bodies.Any(b => b.Identity == n.Row.Key)), what + ": both bodies are in the view");
                                foreach (var part in parts)
                                {
                                    var right = part.Place switch
                                    {
                                        AreaPartPlace.UnderAll => At(part) < At(bodies[0]),
                                        AreaPartPlace.BeforeOwner => order[At(part) + 1].Identity == owner.Row.Key,
                                        AreaPartPlace.OverAll => At(part) > At(bodies[^1]),
                                        _ => false,
                                    };
                                    Require(right, $"{what}: the part {part.Place} is number {At(part)} of {order.Count}, the owner {order.FindIndex(c => c.Identity == owner.Row.Key)}, the other {order.FindIndex(c => c.Identity == other.Row.Key)}");
                                    seen.Add(part.Place.ToString());
                                }
                            }
                        }
                foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original }) await SeveralOnOne(mode);
                return true;
            });
            Require(seen.Distinct().Count() == 3, "all three parts were seen: " + string.Join(", ", seen.Distinct()));
            GD.Print("ARC-RENDER-6433 native-smoke eye-candy-order PASS " + $"{_readyMapName} proto={owner.Row.PrototypeNumber},{other.Row.PrototypeNumber} entries=38,{both} looks={seen.Count}");
        }
        finally
        {
            session.SelectRules(rules);
            for (var i = 0; i < before.Length; i++)
                if (before[i] is { } was) host!.Movers.Restore(pair[i].Entity, pair[i].Row.Key, was.Origin, was.Cell, was.Facing, was.MapOffset, was.Rest == was.MapOffset); else host!.Movers.Remove(pair[i].Entity);
            if (_hud is not null) _hud.Visible = hudWas;
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the smoke stage ended");
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            _canvas.SetAreaMovingBodies(AreaMovingCommands());
        }
        // Ledger R6439-1 to R6439-3: a lasting effect, a second one, then a third in the place the first left; the part in place 0 is drawn last of its owner's foregrounds and backgrounds.
        async Task SeveralOnOne(RuleMode mode)
        {
            Require(session.SelectRules(mode) != Arcanum.Session.GameSessionDisposition.Rejected, $"{mode} selected");
            var spells = _spellData!.EyeCandy!.Entries;
            var lasting = Lasting(translucent: true);
            var play = EyeCandyHostNow()!; var owner = pair[0]; var at = new CellCoord(HeroNow().X + 3, HeroNow().Y);
            // the blood of a hit (the first entry of the anim list) on a body with a lasting light, then on one with a lasting cover
            foreach (var picture in capture.Length > 0 ? new[] { lasting, Lasting(translucent: false) } : [])
            {
                Require(play.Play(owner.Entity, picture, 0, 9004), "the lasting effect plays");
                for (var i = 0; i < 16; i++)
                {
                    if (i == 6) Require(play.Play(owner.Entity, EyeCandyEntryRef.Make(EyeCandyList.Anim, 0)!.Value, 0, 9005), "the blood plays");
                    TechSmokeFrame(); Stand(owner, at);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(capture, $"several-{mode}-{picture}-{i:00}.png"));
                }
                _eyeCandyHost?.LoseAll(); ClearEyeCandy("the next picture");
            }
            foreach (var tag in new[] { 9001, 9002, 9003 })
            {
                if (tag == 9003) Require(play.Remove(owner.Entity, lasting, 9001, anyTag: false) == 1, "the first effect ends");
                Require(play.Play(owner.Entity, lasting, 0, tag), $"effect {tag} plays");
                AreaDrawCommand[] fore = [], back = [];
                var wanted = tag switch { 9001 => "9001", 9002 => "9002 9001", _ => "9002 9003" };
                // frames: the effect begins at the next step of the stage's own clock, which each pass moves on
                for (var i = 0; i < 12; i++)
                {
                    TechSmokeFrame(); Stand(owner, at);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    fore = Parts(AreaPartPlace.OverAll); back = Parts(AreaPartPlace.BeforeOwner);
                    if (Tags(fore) == wanted && Tags(back) == wanted) break;
                }
                Require(Tags(fore) == wanted && Tags(back) == wanted, $"{mode}: the foregrounds of one owner are drawn as {Tags(fore)}, its backgrounds as {Tags(back)}, wanted {wanted}");
            }
            _eyeCandyHost?.LoseAll(); ClearEyeCandy("the next picture");
            GD.Print($"ARC-RENDER-6433 native-smoke eye-candy-order several-on-one {mode} entry={lasting} ok");

            int Lasting(bool translucent) => Enumerable.Range(0, spells.Count).First(i => spells[i] is { Art: { } art } e && (e.Flags & SpellEyeCandyFlags.Forever) != 0 && EyeCandyArt.Translucent(art) == translucent
                && AreaCastEyeCandy.Parts(e.Flags) is { Foreground: true, Background: true });
            CellCoord HeroNow() => HeroWorldCell()!.Value;
            AreaDrawCommand[] Parts(AreaPartPlace place) => [.. _canvas!.AreaVisibleCommands.Where(c => c.PartOwner == owner.Row.Key && c.Place == place)];
            string Tags(AreaDrawCommand[] parts) => string.Join(' ', parts.Select(c => play.Shown().FirstOrDefault(s => c.Identity!.Value.ObjectIdSha256.StartsWith($"r{s.Handle.Slot}.{s.Handle.RunId}:", StringComparison.Ordinal))?.Eye.Tag.ToString() ?? "ended"));
        }
        void Stand(AreaAiNpc npc, CellCoord cell) => host!.Movers.Restore(npc.Entity, npc.Row.Key, npc.Origin, cell, NeighborDirection.XPlus);
    }
}
