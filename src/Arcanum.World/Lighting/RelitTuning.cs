using System.Globalization;
using Arcanum.Data.Lighting;

namespace Arcanum.World;

/// <summary>ARC-RENDER-2208: what a drawn item is for the relit look; <see cref="None"/> is not relit (masks, hover rings, highlight). The numbers are the shader's <c>relight_kind</c>.</summary>
public enum RelitSurfaceKind { None = 0, Ground = 1, Wall = 2, Scenery = 3, Item = 4, Critter = 5, Roof = 6 }

/// <summary>ARC-RENDER-2208: the looks compared on the sheets (A, B, C), one for each group (<see cref="RelitTuning.For"/>).</summary>
public enum RelitLook { OriginalLike = 0, Softer = 1, Brighter = 2 }

/// <summary>
/// ARC-RENDER-2208: how one surface kind takes the relit light. The term of a light is <c>falloff x (Light x flat + Relief x (lit - flat))</c>, where <c>flat</c> is what a flat surface would get from the
/// light and <c>lit</c> what the pixel with its normal gets: <see cref="Light"/> is brightness added to what the original light already gives, <see cref="Relief"/> only turns the surface's shape towards and away from the light.
/// </summary>
/// <param name="Bend">How strongly the picture's luminance steps bend the normal.</param>
/// <param name="Bevel">How strongly the outline of a sprite bends it outward.</param>
/// <param name="Reach">How many texels away the steps are read: 1 sees every grain, more is calmer (at most <see cref="MaxReach"/>, the ground a padded chunk holds round its square).</param>
public readonly record struct RelitSurface(float Light, float Relief, float Bend, float Bevel, int Reach)
{
    public const int MaxReach = AreaTerrainChunks.Apron;

    /// <summary>Whether the surface takes nothing from the lights.</summary>
    public bool Dark => Light == 0 && Relief == 0;
}

/// <summary>
/// ARC-RENDER-2208 (FR-LIGHT-013): every number of the relit look, by surface kind and by the kind of the light's source. Not a player setting: the environment changes it for tuning by eye
/// (<see cref="FromEnvironment"/>). A presentation record: no rule reads it.
/// </summary>
public sealed record RelitTuning
{
    public required RelitSurface Ground { get; init; }
    public required RelitSurface Wall { get; init; }
    public required RelitSurface Scenery { get; init; }
    public required RelitSurface Item { get; init; }
    public required RelitSurface Critter { get; init; }
    public required RelitSurface Roof { get; init; }
    /// <summary>
    /// The most times brighter than the original light leaves it a pixel may get; 0 is no bound. A pixel the original leaves black (the back of a wall in a dark room) stays black, and a bright one does not turn white.
    /// </summary>
    public float Cap { get; init; }
    /// <summary>The least share of the original's brightness the side turned away from a light keeps.</summary>
    public float Floor { get; init; }
    /// <summary>The factor of a glow the original light does not hold (the wisps, <see cref="AreaWispGlows"/>): the relit term is all of its light, so it takes neither the surface's numbers nor the cap.</summary>
    public float Glow { get; init; } = 1f;
    /// <summary>The factors on a light's colour by its source (<see cref="LightSourceKinds"/>).</summary>
    public float Fire { get; init; } = 1f;
    public float Lamp { get; init; } = 1f;
    public float Magic { get; init; } = 1f;
    public float Room { get; init; } = 1f;

    /// <summary>The numbers of the experiment (ARC-RES-1978, ARC-RES-2007) for a strength of 1: one strength for everything, no smoothing, roofs not relit. The look before ARC-RENDER-2208 was this at 1.6.</summary>
    public static RelitTuning Experiment { get; } = new()
    {
        Ground = new(1f, 1f, .15f, 0f, 1), Wall = new(1f, 1f, .5f, .6f, 1), Scenery = new(1f, 1f, .5f, .6f, 1), Item = new(1f, 1f, .5f, .6f, 1), Critter = new(1f, 1f, .5f, .6f, 1),
        Roof = default(RelitSurface) with { Reach = 1 },
    };

    /// <summary>
    /// The look of the game: the original light says where it is bright, so little is added to it, and the relief shows from which side it comes. The luminance is read two texels away, so the grain of a large floor stays calm.
    /// A critter gets a little more added light than the ground: its shape turns more of it away from the lamps than flat ground does, and it would stand darker than the original shows it. Roofs keep the outdoor light alone, as in the original (ledger RF2): the lamps stand under them.
    /// </summary>
    public static RelitTuning Shipped { get; } = For(RelitLook.OriginalLike, RelitLook.OriginalLike, RelitLook.OriginalLike);

    /// <summary>The numbers of a look for each group: the ground; walls, scenery, lying items and roofs (<paramref name="objects"/>); critters with the light sources (<paramref name="people"/>).</summary>
    public static RelitTuning For(RelitLook ground, RelitLook objects, RelitLook people)
    {
        var noRoof = default(RelitSurface) with { Reach = 1 };
        var (wall, scenery, roof) = objects switch
        {
            RelitLook.OriginalLike => (new RelitSurface(.3f, 2.2f, .8f, .3f, 2), new RelitSurface(.3f, 2.2f, .8f, .4f, 2), noRoof),
            RelitLook.Softer => (new RelitSurface(.2f, 1.4f, .8f, .3f, 2), new RelitSurface(.2f, 1.4f, .8f, .4f, 2), noRoof),
            RelitLook.Brighter => (new RelitSurface(.7f, 2.6f, .8f, .3f, 2), new RelitSurface(.7f, 2.6f, .8f, .4f, 2), new RelitSurface(.4f, 2f, .5f, 0f, 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(objects)),
        };
        var lit = new RelitTuning
        {
            Ground = ground switch
            {
                RelitLook.OriginalLike => new(.3f, 5f, .3f, 0f, 2),
                RelitLook.Softer => new(.2f, 3f, .3f, 0f, 2),
                RelitLook.Brighter => new(.7f, 5f, .3f, 0f, 2),
                _ => throw new ArgumentOutOfRangeException(nameof(ground)),
            },
            Wall = wall, Scenery = scenery, Item = scenery, Roof = roof, Critter = default, Cap = 1.8f, Floor = .8f,
        };
        return people switch
        {
            RelitLook.OriginalLike => lit with { Critter = new(.5f, 1.8f, .6f, .6f, 2), Fire = 1.2f, Lamp = 1f, Magic = 1.2f, Room = .8f, Glow = 1.6f },
            RelitLook.Softer => lit with { Critter = new(0f, 1.4f, .6f, .6f, 2), Fire = 1f, Lamp = 1f, Magic = 1f, Room = 1f, Glow = 1f },
            RelitLook.Brighter => lit with { Critter = new(.8f, 3f, .6f, .6f, 2), Fire = 1.6f, Lamp = 1.3f, Magic = 1.6f, Room = .8f, Glow = 2.2f },
            _ => throw new ArgumentOutOfRangeException(nameof(people)),
        };
    }

    public RelitSurface Of(RelitSurfaceKind kind) => kind switch
    {
        RelitSurfaceKind.Ground => Ground, RelitSurfaceKind.Wall => Wall, RelitSurfaceKind.Scenery => Scenery, RelitSurfaceKind.Item => Item,
        RelitSurfaceKind.Critter => Critter, RelitSurfaceKind.Roof => Roof, _ => default(RelitSurface) with { Reach = 1 },
    };

    public float Of(LightSourceKind source) => source switch
    {
        LightSourceKind.Fire => Fire, LightSourceKind.Lamp => Lamp, LightSourceKind.Magic => Magic, _ => Room,
    };

    /// <summary>What a drawn command is: ground (no object), a wall or a door or window (art classes 1 and 3), a lying item (6), a critter (2, 12, 13), else scenery.</summary>
    public static RelitSurfaceKind KindOf(bool ground, int artClass) => ground ? RelitSurfaceKind.Ground : artClass switch
    {
        1 or 3 => RelitSurfaceKind.Wall, 6 => RelitSurfaceKind.Item, 2 or 12 or 13 => RelitSurfaceKind.Critter, _ => RelitSurfaceKind.Scenery,
    };

    /// <summary>
    /// <paramref name="tuning"/> with what the environment gives: <c>ARC_RELIGHT_GROUND</c>, <c>_WALL</c>, <c>_SCENERY</c>, <c>_ITEM</c>, <c>_CRITTER</c>, <c>_ROOF</c> = <c>light,relief,bend,bevel,reach</c>, and
    /// <c>ARC_RELIGHT_FIRE</c>, <c>_LAMP</c>, <c>_MAGIC</c>, <c>_ROOM</c>, <c>_GLOW</c>, <c>_CAP</c>, <c>_FLOOR</c> = a number. A value that is not whole or out of range is left out.
    /// </summary>
    public static RelitTuning FromEnvironment(RelitTuning tuning, Func<string, string?> read)
    {
        ArgumentNullException.ThrowIfNull(tuning); ArgumentNullException.ThrowIfNull(read);
        RelitSurface Surface(string name, RelitSurface fallback) => TryParse(read("ARC_RELIGHT_" + name), out var value) ? value : fallback;
        float Factor(string name, float fallback) => TryNumber(read("ARC_RELIGHT_" + name), out var value) ? value : fallback;
        return new()
        {
            Ground = Surface("GROUND", tuning.Ground), Wall = Surface("WALL", tuning.Wall), Scenery = Surface("SCENERY", tuning.Scenery), Item = Surface("ITEM", tuning.Item),
            Critter = Surface("CRITTER", tuning.Critter), Roof = Surface("ROOF", tuning.Roof),
            Fire = Factor("FIRE", tuning.Fire), Lamp = Factor("LAMP", tuning.Lamp), Magic = Factor("MAGIC", tuning.Magic), Room = Factor("ROOM", tuning.Room), Glow = Factor("GLOW", tuning.Glow), Cap = Factor("CAP", tuning.Cap), Floor = Math.Min(Factor("FLOOR", tuning.Floor), 1f),
        };
    }

    /// <summary>Reads <c>light,relief,bend,bevel,reach</c>: four numbers of 0 to <see cref="Largest"/> and a whole reach of 1 to <see cref="RelitSurface.MaxReach"/>.</summary>
    public static bool TryParse(string? text, out RelitSurface surface)
    {
        surface = default;
        var parts = (text ?? "").Split(',');
        if (parts.Length != 5 || !TryNumber(parts[0], out var light) || !TryNumber(parts[1], out var relief) || !TryNumber(parts[2], out var bend) || !TryNumber(parts[3], out var bevel)
            || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var reach) || reach is < 1 or > RelitSurface.MaxReach) return false;
        surface = new(light, relief, bend, bevel, reach);
        return true;
    }

    public const float Largest = 8f;
    private static bool TryNumber(string? text, out float value) =>
        float.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value is >= 0 and <= Largest;
}
