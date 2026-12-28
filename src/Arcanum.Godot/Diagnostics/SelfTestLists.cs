using System.Collections.Generic;

namespace Arcanum.TerrainViewer;

/// <summary>The lists the client keeps for the smoke stages.</summary>
internal static class SelfTestLists
{
    /// <summary>Appends <paramref name="value"/>, keeping the newest 256 so normal play never grows the list without bound.</summary>
    internal static void Record<T>(List<T> list, T value)
    {
        if (list.Count >= 256) list.RemoveAt(0);
        list.Add(value);
    }
}
