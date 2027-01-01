using Arcanum.Session;

namespace Arcanum.World;

/// <summary>ARC-DEV-4448: what the aftermath of a fired roll needs from the windows: which of them are open, the closers, and the restock of a made critter's goods. Kept narrow; the viewer and the quest kit implement it.</summary>
public interface IEncounterAftermathLive
{
    bool WorldMapOpen { get; }
    /// <summary>The open world map is on a journey (the party travels with it open), or the journey has arrived and its landing is still to come (<see cref="AreaWorldMap.PartyOnTheWay"/>).</summary>
    bool OnTheWay { get; }
    bool RestWindowOpen { get; }
    /// <summary>RK16 (0x442260): a made critter's goods are generated from the frame as a script-made critter's are.</summary>
    void QueueCreatedInventory(string entity);
    /// <summary>The journey ends in a landing where the marker stands (0x560F40), without the area snap in either rule mode: <see cref="AreaWorldMap.StopForEncounter"/>.</summary>
    void LandJourneyAtMarker();
    /// <summary>The open world map closes.</summary>
    void CloseWorldMap();
    /// <summary>0x57B450: the open rest window closes.</summary>
    void CloseRestWindow();
}

/// <summary>
/// ARC-WORLD-1159 / ARC-DEV-4448: what the original's hook does with a fired Random Encounters roll (0x5595B0), after the session rolled and made the creatures: the made critters' goods are queued, an open world
/// map closes (a journey ends in a landing where the marker stands, 0x560F40) and its opener is refused for 4,000 real milliseconds (0x560720, message 602), else an open rest window closes (0x57B450). The
/// viewer's frame pass and the quest kit call <see cref="Handle"/>; the count of fired rolls and the last notice are here.
/// </summary>
public sealed class AreaEncounterAftermath
{
    /// <summary>The real time the world map stays refused after an encounter (0x560720, the UI action 13 delay).</summary>
    public const long WorldMapLockMs = 4000;

    /// <summary>The rolls that fired.</summary>
    public int Fired { get; private set; }
    /// <summary>The last notice of any outcome; null before one.</summary>
    public SessionEncounterNotice? Last { get; private set; }
    /// <summary>The host time until which the world map's opener is refused; 0 for none.</summary>
    public long LockedUntilMs { get; private set; }

    /// <summary>Whether the world map's opener is refused at this host time.</summary>
    public bool Locked(long hostMs) => LockedUntilMs > hostMs;

    /// <summary>Acts on the notices of a pass; <paramref name="noted"/> sees each one first (the viewer's log line).</summary>
    public void Handle(IEnumerable<SessionEncounterNotice> notices, long hostMs, IEncounterAftermathLive live, Action<SessionEncounterNotice>? noted = null)
    {
        foreach (var notice in notices)
        {
            noted?.Invoke(notice);
            Last = notice;
            if (notice.Outcome != SessionEncounterOutcome.Fired) continue;
            Fired++;
            foreach (var made in notice.Made) live.QueueCreatedInventory(made.Entity);
            if (live.WorldMapOpen)
            {
                LockedUntilMs = hostMs + WorldMapLockMs;
                if (live.OnTheWay) live.LandJourneyAtMarker();
                else live.CloseWorldMap();
            }
            else if (live.RestWindowOpen) live.CloseRestWindow();
        }
    }
}
