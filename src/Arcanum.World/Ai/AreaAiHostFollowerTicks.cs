// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Residency;

namespace Arcanum.World;

// A follower's heartbeat after its sector was out of the cache. A tick there that catches nobody up (one unconscious, paralysed or waiting) sets no next one, and only the sector's fold starts the chain again
// (0x4AD200, 0x441FC0, ledger RL8, RL16, RL17, CX9). The session's fold does not reach every follower: it lists by the recorded cell, which is not written while one walks, and the group's own catch-up brings one
// that came round to the hero, whose sector is loaded already.
public sealed partial class AreaAiHost
{
    // The followers last seen in a sector that is not loaded, with the game time they were first seen there.
    private readonly Dictionary<string, long> _followersOutOfCache = new(StringComparer.Ordinal);

    // Once a frame: a follower that stood in a sector that was not loaded and stands in a loaded one now gets the fold's immediate tick, unless it kept or got one. The event queue is read at that change only.
    private void RestartFollowerTicks()
    {
        foreach (var gone in _followersOutOfCache.Keys.Where(e => !_followers.ContainsKey(e)).ToArray()) _followersOutOfCache.Remove(gone);
        foreach (var entity in _followers.Keys)
        {
            if (!SectorLoaded(entity)) { _followersOutOfCache.TryAdd(entity, _session.QueryClockSnapshot().GameTimestampMs); continue; }
            if (!_followersOutOfCache.TryGetValue(entity, out var since)) continue;
            if (_session.QueryAiTick(entity) is null && Life(entity) is not null)
            {
                var now = _session.QueryClockSnapshot().GameTimestampMs;
                var marked = _session.Rules.Lifecycle.FoldOnDayChange ? SectorCacheRules.FoldDue(since, now) : SectorCacheRules.FoldDueAfter(since, now);
                var asked = _session.ScheduleAiTick(_session.Version, new SessionAiTickRequest { Entity = entity, Start = marked ? SessionAiTickStart.WakeUp : SessionAiTickStart.Immediate });
                // Refused (a full queue): the next frame asks again.
                if (asked.Disposition == GameSessionDisposition.Rejected) continue;
            }
            _followersOutOfCache.Remove(entity);
        }
    }
}
