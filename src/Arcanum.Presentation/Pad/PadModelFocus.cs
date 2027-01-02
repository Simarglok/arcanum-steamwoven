namespace Arcanum.Presentation.Pad;

/// <summary>
/// The focus of a page whose window keeps its own, such as the game menu: the mouse, the keys and the pad move the same one. The window's goes to the layer, and a finger, which moves the layer's, takes the window's along.
/// </summary>
/// <param name="layer">The id of the layer.</param>
/// <param name="model">The element the window's focus is on; null while it is on none.</param>
/// <param name="choose">Puts the window's focus on an element; false when that is none of its rows now.</param>
internal sealed class PadModelFocus(Func<IPadLayers> layers, string layer, Func<string?> model, Func<string, bool> choose)
{
    // What the layer was asked for last, and whether it has shown that since: until then its focus is an old one, not a finger's.
    private string? _asked;
    private bool _shown;

    /// <summary>Before and after each step of the page.</summary>
    public void Sync()
    {
        var (now, held) = (model(), layers().Held(layer));
        if (now is null) { if (held is not null && choose(held)) (_asked, _shown) = (held, true); return; }
        if (now == _asked && held == now) { _shown = true; return; }
        if (now == _asked && _shown && held is not null && choose(held)) { _asked = held; return; }
        (_asked, _shown) = (now, false);
        layers().SetFocus(layer, now);
    }
}
