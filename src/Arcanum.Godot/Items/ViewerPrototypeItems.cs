using Arcanum.Data.Content;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The item prototypes of the module the area was read from, from its content stack: what scripts create, what the hero makes and what a kit item is a copy of.</summary>
internal sealed class ViewerPrototypeItems : IDisposable
{
    private AreaPrototypeItems? _items;
    private string? _module;

    /// <summary>The item prototypes of <paramref name="module"/>, opened on first use; null when its content stack does not open (said once).</summary>
    internal AreaPrototypeItems? Of(string? module)
    {
        if (module is null) return null;
        if (_module == module) return _items;
        _items?.Dispose(); _items = null; _module = module;
        var found = AreaContentRoot.Discover(module);
        if (found.Status == AreaContentRootStatus.Ready && ContentStack.OpenShared(found.Plan!) is { Status: ContentStackStatus.Ready, Stack: { } stack }) _items = new(stack);
        GD.Print($"ARC-WORLD-081 prototype-items {(_items is null ? "unavailable " + found.Status : "ready")}");
        return _items;
    }

    public void Dispose() { _items?.Dispose(); _items = null; }
}
