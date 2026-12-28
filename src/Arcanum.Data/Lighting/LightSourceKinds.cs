namespace Arcanum.Data.Lighting;

/// <summary>ARC-RENDER-2208: what gives a light, as far as the game's data tell. For the look of the relit light only; no rule reads it.</summary>
public enum LightSourceKind
{
    /// <summary>A light of the map's sector: it belongs to no object, so the data do not tell what gives it. Also an object light of an object that is no known source.</summary>
    Room = 0,
    /// <summary>An open flame: a torch, a fire, a candle; also the light a critter wears.</summary>
    Fire = 1,
    /// <summary>A lantern, a street lamp, an electric light.</summary>
    Lamp = 2,
    /// <summary>The live light of a spell, a wisp, a creature that glows by itself.</summary>
    Magic = 3,
}

/// <summary>
/// ARC-RENDER-2208: the source kind of a light from the installed data. An object light belongs to an object, and the object's description number (field 22, so the
/// language does not matter) names it. In the module's <c>mes/gamedesc.mes</c> (numbers from 30000): 31011 Torch, 31008 Fire, 30018 Candlestick, 31009 Candle, 31010 Lantern, 31007 Light; in <c>mes/description.mes</c>:
/// 15070 Electric Light, 4026 and 4039 Light. The names are those of the Arcanum module; another module may give the numbers from 30000 other names, and its lights then have another factor in the look, nothing more. A critter's saved light has one of the four
/// colours of a worn light (<see cref="CarriedLightRules.Color"/>, ledger LT12) or is the creature's own glow. Counted on the 80 interiors and four main-map windows (Crash Site, Shrouded Hills, Tarant,
/// Ashbury): of the object lights of scenery all but 17 (a stove, a crystal ball, a pedestal) have a description of the list; the sector lights, about half of the lit ones, have no object.
/// </summary>
public static class LightSourceKinds
{
    /// <summary>The object field with the description number.</summary>
    internal const int DescriptionSlot = 22;

    /// <summary>The kind an object's description number names, <see cref="LightSourceKind.Room"/> for any other number and for none.</summary>
    public static LightSourceKind OfDescription(long? description) => description switch
    {
        31011 or 31008 or 30018 or 31009 => LightSourceKind.Fire,
        31010 or 15070 or 31007 or 4026 or 4039 => LightSourceKind.Lamp,
        _ => LightSourceKind.Room,
    };

    /// <summary>The kind of a critter's saved primary light: a worn light when it has the colour of one, else the creature's own glow.</summary>
    public static LightSourceKind OfCritter(AmbientColor color)
    {
        for (var size = CarriedLightSize.Small; size <= CarriedLightSize.ExtraLarge; size++)
            if (CarriedLightRules.Color(size) == color) return LightSourceKind.Fire;
        return LightSourceKind.Magic;
    }
}
