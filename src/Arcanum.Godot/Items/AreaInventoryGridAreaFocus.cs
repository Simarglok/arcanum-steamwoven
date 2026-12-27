using Arcanum.Input;
using Arcanum.Presentation.Focus;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The inventory, loot, steal and contents windows under the pad: their places come from the mouse's hit regions (<see cref="InventoryFocus"/>), and a press is the mouse's own press and release there.</summary>
public partial class AreaInventoryGridArea : IFocusSurface
{
    private (InventoryFocusState State, FocusMap Map)? _focusPlaces;
    private Vector2 _focusPoint;

    object? IFocusSurface.FocusScene => _view?.Holder;

    Transform2D IFocusSurface.FocusToScreen => GetGlobalTransformWithCanvas().ScaledLocal(new(_scale, _scale));

    private InventoryFocusState? FocusState()
    {
        if (_view is not { } view || Look is not { } look || _barter is not null || _service is not null) return null;
        (int, int)? Size(int art) => look.Art.TryGetValue(art, out var texture) ? (texture.GetWidth(), texture.GetHeight()) : null;
        return new(view, LookMode)
        {
            Held = Held, Scroll = _lootScroll, ScrollMax = ScrollMax(view), HeroDoll = HeroDoll, PartnerDoll = BodyDoll,
            Arrange = Size(AreaInventoryArtLayout.ArrangeArt),
            TakeAll = LootLook && AreaLootArtLayout.TakeAllShown(Mode) ? Size(AreaLootArtLayout.TakeAllArt) : null,
            Toggles = Size(AreaLootArtLayout.DollButtonArt) is { } doll && Size(AreaLootArtLayout.BagButtonArt) is { } bag ? (doll, bag) : null,
            HeroToggles = HeroTogglesShown, PartnerToggles = TogglesShown,
        };
    }

    public FocusMap FocusPlaces()
    {
        if (FocusState() is not { } state) return FocusMap.Empty;
        if (_focusPlaces is not { } kept || kept.State != state) _focusPlaces = kept = (state, InventoryFocus.Map(state));
        return kept.Map;
    }

    void IFocusSurface.FocusOn(FocusTarget target)
    {
        if (FocusState() is { } state && InventoryFocus.ScrollFor(state, target) is var scroll && scroll != _lootScroll)
        {
            _lootScroll = scroll;
            target = FocusPlaces().Find(target.Id) ?? target;
        }
        _focusPoint = new((float)target.Point.X, (float)target.Point.Y);
        PointerMoved(_focusPoint * _scale);
    }

    void IFocusSurface.FocusLeft() { }

    string? IFocusSurface.FocusBeyond(FocusTarget from, FocusDirection direction)
    {
        if (FocusState() is not { } state || InventoryFocus.Beyond(state, FocusPlaces(), from, direction) is not { } beyond) return null;
        _lootScroll = beyond.Scroll;
        QueueRedraw();
        return beyond.Id;
    }

    // An item is lifted by the press and put down by the release of the next one; a button gets both at once.
    void IFocusSurface.FocusPress(FocusTarget target)
    {
        var at = new Vector2((float)target.Point.X, (float)target.Point.Y);
        if (Held is not null) { ReleaseAt(at); return; }
        PressAt(at);
        if (Held is null) ReleaseAt(at); else _press.Drop();
    }

    void IFocusSurface.FocusSecondary(FocusTarget target) => RightReleaseAt(new((float)target.Point.X, (float)target.Point.Y));

    // An item in hand goes back as by a release outside the window's places.
    bool IFocusSurface.FocusBack()
    {
        if (Held is null) return false;
        ReleaseAt(-Vector2.One);
        PointerMoved(_focusPoint * _scale);
        return true;
    }
}
