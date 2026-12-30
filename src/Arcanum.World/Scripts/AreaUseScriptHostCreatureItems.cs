// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// A creature and the item it was made from (ledger TI5, exe 0x447220 case 0x28). Back: the talk script's transform names an item prototype; the original creates the item on the creature's own tile and puts it into a holder only when the
/// old object was an item somebody held, so it lies there whatever the hero carries, and he picks it up as any item. Both ways the new object has the old one's share of hit points.
/// </summary>
public sealed partial class AreaUseScriptHost
{
    // The item a transform of a creature makes, or null when the script names no item prototype the session can create. A creature of our own table gives its own item back, not the one of the creature whose script it has.
    private AreaPrototypeItem? ItemOfCreature(ScrObjectStateRequest request)
    {
        if (_world is null || request.Value is < 0 or > int.MaxValue - AreaPrototypeItems.PrototypeOffset || _world.Critter(request.Value)) return null;
        var named = request.Value + AreaPrototypeItems.PrototypeOffset;
        var item = _session.QueryCreatedObject(request.Object.Code) is { } creature ? _world.TakenBack(creature.Prototype, named) : named;
        return _world.Item(item - AreaPrototypeItems.PrototypeOffset);
    }

    // Lays the item on the tile with the share of hit points; null: refused, nothing is left of it.
    private string? LayItemOfCreature(AreaPrototypeItem item, CellCoord cell, int hitPointPercent)
    {
        if (_session.CreateGroundItem(_session.Version, item.Kind, new SessionMapId(_shownMap), cell, OwnTileDropMap.Instance, DropOwner.PcSide).Item is not { } laid) return null;
        if (item.Condition is not { } condition || TransformDamage(hitPointPercent, ItemDurabilityRules.MaximumHitPoints(condition), 100, 0).HitPoints is not (> 0 and var damage)) return laid;
        if (_session.DamageItem(_session.Version, laid, condition, damage).Disposition != GameSessionDisposition.Rejected) return laid;
        _session.DestroyLyingItem(_session.Version, laid);
        return null;
    }

    /// <summary>The hit points of a lying item in percent of its maximum (ledger TI5), as the creature a script makes of it takes them (<see cref="CarryItemShare"/>); 100 for an item with no known hit points.</summary>
    internal int ItemShare(SessionPlacedItem placed)
    {
        var loaded = Row(new((placed.Origin ?? placed.Map).RuntimeMap, placed.Entity)) is { } row && Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields is { } fields ? SessionItemConditions.FromCombatFields(fields) : null;
        if ((loaded ?? _world?.Item(placed.Kind.Prototype - AreaPrototypeItems.PrototypeOffset)?.Condition) is not { } baseline
            || _session.QueryItemCondition(placed.Entity, baseline) is not { } now || ItemDurabilityRules.MaximumHitPoints(now) is not (> 0 and var maximum)) return 100;
        return (int)Math.Clamp(ItemDurabilityRules.HitPoints(now) * 100L / maximum, 0, 100);
    }

    /// <summary>Gives the critter made of an item the item's share of hit points, at full fatigue (TI5); false when the host could not.</summary>
    internal bool CarryItemShare(string critter, int percent) => percent >= 100 || _world?.CarryVitals?.Invoke(critter, percent, 100) == true;
}
