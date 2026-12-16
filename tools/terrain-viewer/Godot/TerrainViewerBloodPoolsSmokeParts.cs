using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Godot;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerBloodPools.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-RENDER-041 smoke: the NPC the stage just killed leaves its pool of blood (unless the rules refuse it, which the
    /// log names) at its cell, drawn flat and not picked; the pool plays its frames, then shows its last frame; the save holds it.</summary>
    private async Task RequireBloodPoolAsync(GameSessionOwner session, int runtimeMap, string npc)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-041 blood-pool smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_BLOOD_POOL_SMOKE_FAILED");
        }
        SyncAreaInventory();
        var pool = session.QueryBloodPools(new SessionMapId(runtimeMap)).FirstOrDefault(p => p.Critter == npc);
        var facts = NpcPoolPlace(_inventoryHost!.Maps.First(m => m.RuntimeMap == runtimeMap), npc);
        Require(facts is not null, "the dead NPC's place and flags read");
        // ARC-COMBAT-1928: the session lays the flags it wrote over the map data's, so the expected refusal does too.
        var written = session.QueryObjectFlags(npc);
        var expected = facts!.Value.Facts with
        {
            CritterFlags = unchecked((uint)written.Critter(unchecked((int)facts.Value.Facts.CritterFlags))),
            CritterFlags2 = unchecked((uint)written.Critter2(unchecked((int)facts.Value.Facts.CritterFlags2))),
            SpellFlags = unchecked((uint)written.Spell(unchecked((int)facts.Value.Facts.SpellFlags))),
        };
        var refusal = BloodPoolRules.Leaves(expected);
        GD.Print($"ARC-RENDER-041 smoke blood-pool npc={npc} refusal={refusal} pool={pool?.Entity} cell={pool?.Cell.X},{pool?.Cell.Y}");
        if (refusal != BloodPoolRefusal.None) { Require(pool is null, "a refused death leaves no pool"); return; }
        Require(pool is not null && pool.Cell == facts.Value.Cell && pool.DeathTimeMs == session.QueryLifeRecord(npc)!.Value.DeathTimeMs, "the death left its pool at the body's cell");
        var key = PlacedKey(runtimeMap, pool!.Entity);
        Require(_groundBodies.TryGetValue(key, out var drawn) && drawn.Phase == 3 && !_groundOnly.ContainsKey(key), "the pool is drawn flat and not picked");
        // ARC-DEV-163: the view saw the pool left and started its frames. A target that lay knocked out when it was killed has no dying animation to wait for, so its pool is left at the next sync and the stage's loops after the kill
        // may have played it to its last frame already: the start is asked of the record of what the view saw, not of the pools that still play.
        Require(_bloodPoolTiming is { Frames: > 1 } && _bloodPoolSeen.Contains(pool.Entity), "the pool plays its frames: " + _bloodPoolTiming);
        var last = ExtraArt()!.Load(WithSceneryFrame(_bloodPoolArt!.Value, _bloodPoolTiming!.Value.Frames - 1)).Frame!.Key;
        // Wait by the world clock, not by frames (a background window's frames may come far faster than the art's rate): the pool plays on
        // it (ARC-DEV-125). A smoke that drives the clock by a literal test time moves it 50 ms a frame; otherwise it follows the host.
        var deadline = WorldMilliseconds() + 3000;
        var waited = 0;
        while (_bloodPoolStarts.ContainsKey(pool.Entity) && WorldMilliseconds() < deadline)
        {
            waited++;
            if (_worldTestTime is { } driven) _worldTestTime = new SimulationTime(driven.Value + ExactScalar.Create(1, 20));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); SyncAreaInventory();
        }
        Require(!_bloodPoolStarts.ContainsKey(pool.Entity) && _groundBodies[key].Frame == last, $"the pool keeps its last frame after {waited} frames");
        Require(GameSessionSnapshotCodec.Encode(session.Capture()).Contains($"{{\"entity\":\"{pool.Entity}\",\"critter\":\"{npc}\"", StringComparison.Ordinal), "the save holds the pool");
        // A repeated sync leaves no second pool.
        _bloodPoolDeathStamp = null; SyncAreaInventory();
        Require(session.QueryBloodPools(new SessionMapId(runtimeMap)).Count(p => p.Critter == npc) == 1, "one pool per death");
    }
}
