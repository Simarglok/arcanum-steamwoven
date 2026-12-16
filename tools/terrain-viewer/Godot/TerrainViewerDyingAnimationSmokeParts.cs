using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerDyingAnimation.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-RENDER-040 smoke: the NPC the stage just killed plays its dying animation (its frames on the world clock, its last
    /// frame kept) and leaves no pool of blood before its dying goal ends; the world clock is stepped until it has.</summary>
    private void RequireDyingAnimation(Arcanum.Session.GameSessionOwner session, int runtimeMap, string npc, Arcanum.Data.Area.AreaObjectKey key)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-040 dying smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DYING_SMOKE_FAILED");
        }
        Require(_lyingShows.TryGetValue((runtimeMap, npc), out var show) && show.StartMs is not null && show.EndsAtMs is not null,
            "the death started its dying animation: " + show);
        // A death of an NPC the attacks had already knocked out (the staff's stun can do that before the killing blow) is not played (0x45D730):
        // it keeps its fall and its dying goal ends at once (FallKept), so there are no dying frames to see; the rule is what is checked then
        // (the goal ended, no pool before it, and the fall's last frame is kept once the fall has played, below).
        var fallKept = show!.FallKept;
        // ARC-DEV-296 (B38, SN26): a death whose animation plays barks once, where the animation starts; a death in the fall (FallKept) is silent.
        Require(_dyingBarked.ContainsKey((runtimeMap, npc)) == !show.FallKept, $"the dying bark follows the animation's start (barked {_dyingBarked.ContainsKey((runtimeMap, npc))}, fall kept {show.FallKept})");
        var frames = new SortedSet<int>();
        var poolBeforeEnd = false;
        var steps = 0;
        for (; steps < 400 && (DyingPending(runtimeMap, npc, WorldMilliseconds()) || (fallKept && show.Playing(WorldMilliseconds()))); steps++)
        {
            frames.Add(_fallenBodies[key].Frame.Frame);
            _areaSmokeTime++;
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            if (DyingPending(runtimeMap, npc, WorldMilliseconds()))
            {
                SyncAreaInventory();
                poolBeforeEnd |= session.QueryBloodPools(new Arcanum.Session.SessionMapId(runtimeMap)).Any(p => p.Critter == npc);
            }
        }
        SyncAreaInventory();
        frames.Add(_fallenBodies[key].Frame.Frame);
        show = _lyingShows[(runtimeMap, npc)];
        GD.Print($"ARC-RENDER-040 smoke dying npc={npc} animation={show.Load.Pose!.Animation} frames={show.Frames} delay={show.DelayMs} drawn={string.Join(",", frames)} steps={steps}");
        Require(!DyingPending(runtimeMap, npc, WorldMilliseconds()), $"the dying goal ended within {steps} world frames");
        Require(!poolBeforeEnd, "no pool of blood before the dying animation has played");
        if (fallKept) GD.Print($"ARC-RENDER-040 smoke dying npc={npc} fall-kept (the target lay knocked out when it was killed)");
        // The killing attack's own last frames already moved the clock on: the frames drawn here are the rest of the animation.
        Require(fallKept || show.Frames <= 4 || frames.Count > 1, $"the dying animation's frames were drawn: {string.Join(",", frames)}");
        Require(frames.Max == show.Frames - 1 && _fallenBodies[key].Frame.Frame == show.Frames - 1, "the last frame is kept");
    }
}
