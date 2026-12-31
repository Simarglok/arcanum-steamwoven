using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaHoverRing.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (int Under, int Over) HoverRingArtsForSelfTest => _ringArts;

    // With HD on both rings are drawn by rule at the anchor of the original's frames, without the hero's combat mode and in it; with HD off they are the original's frames again (ARC-UI-6872).
    private async Task<string> HoverRingHdStageAsync(AreaObjectKey key, string? capture, Action<bool, string> require)
    {
        var canvas = _canvas!; var (settings, profile, combat) = (_gameSettings, canvas.VisualProfile, HeroInCombatMode);
        async Task Hover()
        {
            HoverAtForSelfTest(null); await HdSmokeFrames(2);
            var box = AreaDrawItem.RasterTransform(GetViewport()) * canvas.AreaBodyRect(key)!.Value;
            for (var y = box.Position.Y + 1; y < box.End.Y; y += 3)
            for (var x = box.Position.X + 1; x < box.End.X; x += 3)
                if (AreaObjectAtScreen(new(x, y)) == key) { HoverAtForSelfTest(new(x, y)); await HdSmokeFrames(2); if (HoverKeyForSelfTest == key) return; }
            require(false, "ring HD: the NPC is hovered");
        }
        try
        {
            RequestVisualProfile(VisualProfile.Hd, "hover ring"); await SettleVisualAsync(); await HdSmokeFrames(10);
            foreach (var fight in new[] { false, true })
            {
                if (HeroInCombatMode != fight) ToggleCombatMode();
                await Hover();
                for (long until = 0; canvas.AreaRingsByRuleForSelfTest().Count != 2 && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var (rings, ring) = (canvas.AreaRingsByRuleForSelfTest(), canvas.AreaRing); var (under, over) = canvas.AreaRingDrawnForSelfTest();
                require(rings.Count == 2 && ring is { Under: not null, Over: not null } && under is not null && over is not null, $"ring HD: both rings are drawn by rule in combat={fight}: {rings.Count}");
                require(rings[0].Command == AreaHoverRingDrawn.Command(under!, ring!.Under!) && rings[1].Command == AreaHoverRingDrawn.Command(over!, ring.Over!), $"ring HD: at the place of the original's frames in combat={fight}");
                require(HoverRingArtsForSelfTest == AreaHoverRingRules.Arts(AreaHoverRingRules.NpcType, fight), $"ring HD: the arts of combat={fight}");
                var colour = Color.Color8(ring.Colour.R, ring.Colour.G, ring.Colour.B);
                require(rings.All(one => one.Tint == colour), $"ring HD: both have the ring's colour in combat={fight}");
                // The picture is the one of the frame of the moment, of the right ring, and it steps.
                var seen = new HashSet<int>();
                for (long until = 0; seen.Count < 3 && SmokeWaiting(ref until);)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var now = canvas.AreaRingsByRuleForSelfTest(); var frames = canvas.AreaRing;
                    require(now.Count == 2 && now[0].Picture == frames?.Under?.Drawn && now[1].Picture == frames?.Over?.Drawn, $"ring HD: the pictures are those of the frames in combat={fight}");
                    require(now[0].Picture >= AreaHoverRingDrawn.PlainFrames == fight, $"ring HD: picture {now[0].Picture} is of the other ring in combat={fight}");
                    seen.Add(now[0].Picture);
                }
                require(seen.Count == 3, $"ring HD: the ring steps through its pictures in combat={fight}: {seen.Count} seen");
                if (string.IsNullOrWhiteSpace(capture)) continue;
                using var shot = GetViewport().GetTexture().GetImage();
                require(shot.SavePng($"{capture}-critter-ring-hd{(fight ? "-attack" : "")}.png") == Error.Ok, "ring HD capture saved");
            }
            if (HeroInCombatMode != combat) ToggleCombatMode();
            RequestVisualProfile(VisualProfile.Legacy, "hover ring"); await SettleVisualAsync(); await HdSmokeFrames(10);
            await Hover();
            require(canvas.AreaRingsByRuleForSelfTest().Count == 0 && canvas.AreaRingDrawnForSelfTest() is (not null, not null), "ring HD: HD off draws the original's frames");
            return "both-by-rule:off=original";
        }
        finally
        {
            HoverAtForSelfTest(null);
            if (HeroInCombatMode != combat) ToggleCombatMode();
            RequestVisualProfile(profile, "hover ring"); await SettleVisualAsync();
            _gameSettings = settings; SyncInterfaceHd(); await HdSmokeFrames(5);
        }
    }
}
