using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// #6340: part of the stage ai-follower, while the hero sneaks: its concealed follower steps the stealth walk of the weapon it shows (0x465020), empty-handed out of combat mode and with a given weapon in it, not of its map art.
    /// ARC_AREA_SNEAK_CAPTURE=PREFIX saves the body of one step each time from the map art's stealth walk and from the shown one: PREFIX-bare-before.png, -bare-after.png, -armed-before.png and -armed-after.png (a local, ignored path).
    /// </summary>
    /// <param name="step">One frame of the stage's own clock.</param>
    /// <returns>What was drawn, for the stage's PASS line.</returns>
    private async Task<string> ObserveSneakingFollowerArtAsync(GameSessionOwner session, AreaMapRuntime map, AreaCompanionTemplate template, AreaAiHost host, Action step, Action<bool, string> require)
    {
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_SNEAK_CAPTURE");
        var follower = template.Entity;
        var results = new List<string>();
        AreaDrawCommand? Drawn() => AreaCompanionCommands()?.FirstOrDefault(c => c.Identity == template.Key);
        // The picture of the drawn group and frame in one ART, unlit.
        void Shot(string name, AreaBodyArt art, AreaFrameKey drawn)
        {
            if (capture is not { Length: > 0 }) return;
            var frame = art.Pose(drawn.Group, drawn.Frame % art.FramesPerGroup).Frame;
            using var image = Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba);
            require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the capture saved: " + name);
        }
        void Walk(string label)
        {
            var at = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            // The first free cell ten tiles away: the follower walks after the hero for more than six frames.
            CellCoord? goal = null;
            foreach (var (dx, dy) in new[] { (10, 0), (-10, 0), (0, 10), (0, -10), (10, 10), (-10, -10) })
            {
                try { goal = AreaSmokeStandable(map, new(at.X + dx, at.Y + dy), 2); break; }
                catch (InvalidOperationException) { }
            }
            require(goal is not null, label + ": a free cell ten tiles from the hero");
            HeroRequests.Apply(new WalkRequest(goal!.Value, Ctrl: false));
            var frames = 0;
            for (var f = 0; f < 800 && frames < 6; f++)
            {
                step();
                if (_areaCompanions!.Companions.Single(c => c.Entity == follower) is not { AiSneaking: true } sneaking || sneaking.Grid.State.Phase == MovementPhase.Settled) continue;
                if (Drawn() is not { } body || !template.Visuals.TryGetValue(body.Visual, out var visual)) continue;
                var (weapon, shield) = host.ShownWeapon(follower);
                var load = ArmedArt(_readyArea!, visual, follower, AreaBodyMoveArt.Sneak, weapon, shield);
                if (load.Art is not { } art) { results.Add($"{label}=NONE"); return; }
                require(body.Frame.Entry == art.Pose(0, 0).Key.Entry, $"{label}: the stealth walk is drawn from {art.Name}, the ART of the shown {weapon}/{shield}, not {body.Frame}");
                if (++frames == 5)
                {
                    var own = AreaBodyMoveArt.Load(visual, _readyArea!.ArtSources.GetValueOrDefault(visual.Entry.Source)).For(ActorDiagnosticAction.Sneak)!;
                    Shot(label + "-before", own, body.Frame); Shot(label + "-after", art, body.Frame);
                    results.Add($"{label}={weapon}/{shield}:{art.Name.Split('/', '\\')[^1]}(map art {own.Name.Split('/', '\\')[^1]})");
                }
            }
            require(frames >= 6, $"{label}: the follower stepped the stealth walk: {frames} frames, {_areaCompanions!.Status()}");
        }
        Walk("bare");
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        string? item = null;
        try
        {
            foreach (var number in Enumerable.Range(6049, 200))
            {
                if (_barterData?.Data?.Prototype(number) is not { Object.Type: (int)SessionItemType.Weapon, Item.UseArtFragment: { } use } fields || WeaponArtRules.WeaponPart(true, use) != 3) continue; // a sword
                item = session.AddItemToNpc(session.Version, follower, new SessionItemKind(SessionItemType.Weapon, number, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item;
                if (item is null) continue;
                host.EnterCombatMode(follower); host.ReWield(follower, allSlots: true);
                if (host.ShownWeapon(follower).Weapon > 1) break;
                session.RemoveItemFromNpc(session.Version, follower, item); item = null;
            }
            if (item is null) results.Add("armed=NONE");
            else
            {
                var keep = step;
                step = () => { if (!session.QueryCombatMode(SessionCombatant.Critter(follower))) host.EnterCombatMode(follower); keep(); };
                Walk("armed");
            }
        }
        finally
        {
            if (item is not null) session.RemoveItemFromNpc(session.Version, follower, item);
            host.LeaveCombatMode(follower);
        }
        return string.Join(" ", results);
    }
}
