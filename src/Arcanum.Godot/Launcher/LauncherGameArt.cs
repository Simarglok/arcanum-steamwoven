using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>Reads interface art of the chosen game folder for the launcher's samples, before any game runs. (ARC-UI-6538, ARC-UI-6532)</summary>
internal static class LauncherGameArt
{
    /// <summary>The arts of the folder of <paramref name="module"/>; empty when it does not open. Safe on a worker.</summary>
    public static IReadOnlyDictionary<int, AreaInterfaceArtLoad> Read(string module, int[] numbers, AreaInterfaceArtLimits? limits = null)
    {
        var found = AreaContentRoot.Discover(module);
        if (found.Status != AreaContentRootStatus.Ready || ContentStack.OpenShared(found.Plan!) is not { Status: ContentStackStatus.Ready } opened) return new Dictionary<int, AreaInterfaceArtLoad>();
        using var stack = opened.Stack!;
        return AreaInterfaceArt.Load(stack, numbers, limits);
    }
}
