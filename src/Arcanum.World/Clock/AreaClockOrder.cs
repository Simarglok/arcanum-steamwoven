namespace Arcanum.World;

/// <summary>What one frame of the shown map's clock does (ARC-DEV-4424), for <see cref="AreaClockOrder"/>.</summary>
public interface IAreaClockLive
{
    /// <summary>The lit map's ambient driver, compared by identity, or null for a scene without one.</summary>
    object? Ambient { get; }
    bool MenuPaused { get; }
    /// <summary>A rest is under way and holds the hourly light (SWB11).</summary>
    bool RestDark { get; }

    void TickRest(long hostMs);
    void HandleEncounters(long hostMs);
    void TickUnlit(long hostMs);
    void DropUnlit();
    /// <summary>Ticks the ambient driver; true when the hour changed.</summary>
    bool TickAmbient(long hostMs);
    void LogEvents();
    void PushLight();
    void BindPalette();
}

/// <summary>ARC-DEV-4424: the order of a frame's clock work: the rest's real-time steps before the game's (TL27), then the events and the encounter notices, then the light.</summary>
public static class AreaClockOrder
{
    public static void Tick(IAreaClockLive live, long hostMs)
    {
        live.TickRest(hostMs);
        live.HandleEncounters(hostMs);
        if (live.Ambient is not { } driver) { live.TickUnlit(hostMs); live.HandleEncounters(hostMs); return; }
        live.DropUnlit();
        var paused = live.MenuPaused;
        var hourChanged = live.TickAmbient(hostMs);
        live.LogEvents();
        live.HandleEncounters(hostMs);
        // A roll that ended a journey started a landing, which dropped the shown map's driver: the rest of the tick belongs to the old world.
        if (!ReferenceEquals(live.Ambient, driver)) return;
        // SWB11: the hourly light apply is off while the rest runs; the stop applies the current hour at once.
        if (hourChanged && !live.RestDark) live.PushLight();
        if (hourChanged || paused != live.MenuPaused) live.BindPalette();
    }
}
