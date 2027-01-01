using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>One shadow of an object: the direction (0 to 31) and distance (0 to 6) that pick its picture, the grey its picture is multiplied by, and how much of the light of the place it keeps off, of 255 (Steamwoven).</summary>
public readonly record struct AreaShadow(int Rotation, int Distance, int Grey, int Share = byte.MaxValue);

/// <summary>A light as a shadow is cast by it: where its anchor is on the chart's screen, the sum of its colour, and whose it is.</summary>
public readonly record struct AreaShadowLight(long X, long Y, int Brightness, AreaObjectKey? Owner);

/// <summary>What the original's shadow builder 0x4D9B20 makes for one critter (ledger R6237-1 to R6237-6). Pure.</summary>
public static class AreaShadowRules
{
    /// <summary>
    /// The grey of a shadow by day. The original looks its grey up in a table of 256 and by day, outdoors, reads past the end (302 to 306): what it finds there is not known, so this value stands in for it in both rule modes. The one place to
    /// change how dark a shadow is at noon.
    /// </summary>
    public const int GreyPastTable = 255;

    /// <summary>The part of the ground's brightness, of 255, a shadow takes in its middle in Steamwoven (ledger R7036-1): 85 %, the same at every hour, so that dark ground keeps its drawing. The one place to change how dark its shadows are.</summary>
    public const int PartTaken = 217;

    /// <summary>The direction of the round shadow no light casts, the map value a light's direction and distance are counted from, and the most lights that cast one.</summary>
    public const int RoundRotation = 2, MapBase = 32, MostLights = 4;

    /// <summary>Four tenths of a brightness (the sum of a colour's three channels), a fraction dropped.</summary>
    public static int Grey(int brightness) => (int)(brightness * (double)0.4f);

    /// <summary>The grey as the table gives it.</summary>
    public static int Shown(int grey, int pastTable = GreyPastTable) => grey > byte.MaxValue ? pastTable : grey;

    /// <summary>The sum of a colour's channels.</summary>
    public static int Brightness(AmbientColor color) => color.R + color.G + color.B;

    /// <summary>
    /// The shadows of an object at (<paramref name="x"/>, <paramref name="y"/>) in the order they are drawn: the round one, then those the lights cast, the nearer first. The round one is left out when the nearest light stands at distance 0 or 1. A light
    /// casts one when it is brighter than the <paramref name="ambient"/> of the object's tile and in reach of the shadow map; its grey is less the farther it stands. The original takes the first four of its light lists; here the four nearest
    /// do, the brighter of two equally far ones first, so that no shadow jumps when another light comes near.
    /// </summary>
    /// <param name="ambient">The brightness of the light of the object's tile, outdoors or indoors.</param>
    /// <param name="lights">The lights near; null when lights cast no shadows (the rule switch <c>LightsCastNoShadows</c>).</param>
    /// <param name="self">The object, whose own lights cast none.</param>
    [OriginalFunction(0x4D9B20, OriginalFunctionScope.Partial)]
    public static void Of(ObjectShadowArt art, long x, long y, int ambient, IReadOnlyList<AreaShadowLight>? lights, AreaObjectKey self, List<AreaShadow> shadows)
    {
        ArgumentNullException.ThrowIfNull(art); ArgumentNullException.ThrowIfNull(shadows);
        shadows.Clear();
        for (var i = 0; lights is not null && i < lights.Count; i++)
        {
            var light = lights[i];
            if (light.Brightness <= ambient || light.Owner == self) continue;
            var value = art.MapAt(light.X - x, light.Y - y);
            if (value == 0) continue;
            var step = value - MapBase;
            var distance = Math.Clamp(step % ObjectShadowArt.Distances, 0, ObjectShadowArt.Distances - 1);
            var grey = Grey(light.Brightness - ambient);
            shadows.Add(new((step / ObjectShadowArt.Distances + ObjectShadowArt.Rotations / 2) & (ObjectShadowArt.Rotations - 1), distance, grey - grey / ObjectShadowArt.Distances * distance,
                byte.MaxValue * (light.Brightness - ambient) / light.Brightness * (ObjectShadowArt.Distances - distance) / ObjectShadowArt.Distances));
        }
        shadows.Sort(static (a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Grey != b.Grey ? b.Grey.CompareTo(a.Grey) : a.Rotation.CompareTo(b.Rotation));
        if (shadows.Count > MostLights) shadows.RemoveRange(MostLights, shadows.Count - MostLights);
        if (shadows.Count == 0 || shadows[0].Distance > 1) shadows.Insert(0, new(RoundRotation, 0, Grey(ambient)));
    }
}

/// <summary>What the data and the session say of a critter for its shadow: its shadow ART number, its scale in percent, whether its data makes it small, whether it is concealed.</summary>
public readonly record struct AreaShadowSubject(int ArtNumber, int Scale, bool Shrunk, bool Concealed);

/// <summary>How the shadows are drawn now; an equal one changes nothing.</summary>
/// <param name="Subject">What is known of the critter drawn under a key; null for an object that casts no shadow.</param>
/// <param name="LightsCast">Lights cast shadows too (Steamwoven).</param>
/// <param name="ConcealedKeeps">A critter that hides after it was seen keeps the shadow it had (Original).</param>
/// <param name="FixedAmount">A shadow takes a fixed amount off the ground, down to black (Original); else a part of what the ground shows (Steamwoven).</param>
public sealed record AreaShadowSettings(ObjectShadowArt Art, Func<AreaObjectKey, AreaShadowSubject?> Subject, bool LightsCast, bool ConcealedKeeps, int GreyPastTable = AreaShadowRules.GreyPastTable, bool FixedAmount = true);

/// <summary>One shadow to draw: its command and its strength, the grey its picture is multiplied by before it is taken off the ground, or (<see cref="AreaDrawCommand.Multiply"/>) the part of the ground it takes, of 255.</summary>
public readonly record struct AreaShadowDraw(AreaDrawCommand Command, int Grey, ObjectShadowFrame Frame);

/// <summary>
/// The shadows of the critters of a view, made anew at each submission from where the bodies stand (ledger R6237-4, R6237-6): they stand at the body's anchor and go with its steps, know nothing of its pose, its facing or its clothes, and take its scale. A
/// shadow that did not change keeps its command, so the canvas sends nothing again for it.
/// </summary>
public sealed class AreaObjectShadows
{
    /// <summary>How far a shadow may reach from the critter's feet to the side and up or down (the installed pictures 130 and 63 pixels), so how far outside the view a critter is still looked at.</summary>
    public const int ReachAside = 160, ReachUp = 80;

    /// <summary>Of the bodies near a view, those that meet it and the critters beside it: of what stands outside only a critter's shadow may show.</summary>
    /// <param name="near">Indices into <paramref name="order"/>, ascending.</param>
    public static IReadOnlyList<int> Beside(AreaUprightOrder order, IReadOnlyList<int> near, double left, double top, double right, double bottom)
    {
        ArgumentNullException.ThrowIfNull(order); ArgumentNullException.ThrowIfNull(near);
        var kept = new List<int>(near.Count);
        for (var i = 0; i < near.Count; i++)
        {
            var at = order.BodyDestinations[near[i]];
            if (order.IsCritter(near[i]) || at.X < right && at.Y < bottom && (long)at.X + at.Width > left && (long)at.Y + at.Height > top) kept.Add(near[i]);
        }
        return kept;
    }

    // The shadows a critter was last drawn with, by the critter: their commands are used again, and a concealed one may keep them.
    private readonly Dictionary<AreaObjectKey, List<(AreaShadow Shadow, AreaDrawCommand Command)>> _last = [];
    private readonly List<AreaShadowLight> _lights = [];
    private readonly List<AreaShadow> _shadows = [];

    /// <summary>Forgets every critter: another map is shown. Not at the move of a map's window, over which a hidden critter keeps its shadow.</summary>
    public void Clear() => _last.Clear();

    /// <summary>The shadows of <paramref name="bodies"/> (upright critters, in the order they are drawn, as they are drawn) that meet <paramref name="view"/>.</summary>
    /// <param name="shrunkNow">Whether a spell made the body small, on top of its data.</param>
    /// <param name="overWater">Whether it walks on the water it stands on: its shadow is not lower, but as weak as in water.</param>
    public IReadOnlyList<AreaShadowDraw> Of(AreaShadowSettings settings, IEnumerable<AreaDrawCommand> bodies, Func<AreaDrawCommand, bool> shrunkNow, AreaLocalLighting lighting, AmbientPair pair, TerrainRect view, Func<AreaDrawCommand, bool>? overWater = null)
    {
        ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(bodies); ArgumentNullException.ThrowIfNull(shrunkNow); ArgumentNullException.ThrowIfNull(lighting);
        var draws = new List<AreaShadowDraw>();
        var lit = false;
        foreach (var body in bodies)
        {
            if (body.Identity is not { } key || body.Hot is not { } hot || settings.Subject(key) is not { } subject || !settings.Art.Has(subject.ArtNumber) || !lighting.HasTile(body.MapX, body.MapY)) continue;
            long x = body.Destination.X + hot.X, y = body.Destination.Y + hot.Y;
            _last.TryGetValue(key, out var last);
            _shadows.Clear();
            if (!subject.Concealed)
            {
                if (settings.LightsCast && !lit) { lighting.ShadowLights(pair, view, ReachAside + ObjectShadowArt.MapWidth / 2 + 1, _lights); lit = true; }
                // The lights stand at their anchors; the drop of a critter in water is none of its own place.
                AreaShadowRules.Of(settings.Art, x, body.Sunk ? y - AreaOverlayPartRules.WadingShift : y, AreaShadowRules.Brightness(AreaLocalLighting.Ambient(lighting.TileChannel(body.MapX, body.MapY), pair)),
                    settings.LightsCast ? _lights : null, key, _shadows);
            }
            else if (settings.ConcealedKeeps && last is not null) foreach (var (shadow, _) in last) _shadows.Add(shadow);
            if (_shadows.Count == 0) { _last.Remove(key); continue; }
            var next = new List<(AreaShadow, AreaDrawCommand)>(_shadows.Count);
            var shrunk = subject.Shrunk || shrunkNow(body);
            for (var i = 0; i < _shadows.Count; i++)
            {
                var shadow = _shadows[i];
                var frame = settings.Art.Frame(subject.ArtNumber, shadow.Rotation, shadow.Distance);
                var place = Place(frame.Visual, x, y, subject.Scale, shrunk);
                var kept = last is not null && i < last.Count && last[i].Command is var old && old.Visual == frame.Visual.Key && old.Destination == place && old.Multiply == !settings.FixedAmount && (old.MapX, old.MapY) == (body.MapX, body.MapY) ? old : null;
                var command = kept ?? new AreaDrawCommand(frame.Visual.Key, AreaFrameKey.From(frame.Visual), null, new(0, 0, frame.Visual.Width, frame.Visual.Height), place, false, false, 3, body.MapX, body.MapY, 0, 0, 255, false)
                { ArtClass = 9, Subtract = true, Multiply = !settings.FixedAmount, Unlit = true, PartOwner = key, PartSlot = i };
                next.Add((shadow, command));
                var strength = settings.FixedAmount ? shadow.Grey : shadow.Share * AreaShadowRules.PartTaken / byte.MaxValue;
                if (Meets(place, view)) draws.Add(new(command, Drawn(strength, settings.GreyPastTable, body.Sunk || overWater?.Invoke(body) == true), frame));
            }
            _last[key] = next;
        }
        return draws;
    }

    /// <summary>The grey as drawn: out of the table, and for a critter that stands in water, one that walks on it too, times the alpha of the rows in it (0x43B390).</summary>
    public static int Drawn(int grey, int pastTable, bool inWater) => AreaShadowRules.Shown(grey, pastTable) is var shown && inWater ? shown * AreaScenePlan.WadingAlpha / byte.MaxValue : shown;

    /// <summary>The rectangle of a picture about the anchor (<see cref="AreaBodyStyleRules.Sized"/>): the scale, rounded, then the half of a small object, for the size and the hotspot alike. A shadow is never mirrored.</summary>
    public static TerrainRect Place(AreaVisualRecord picture, long x, long y, int scale, bool shrunk)
    {
        ArgumentNullException.ThrowIfNull(picture);
        int Sized(int value) => AreaBodyStyleRules.Sized(value, scale, shrunk);
        return new(checked((int)(x - Sized(picture.HotX))), checked((int)(y - Sized(picture.HotY))), Math.Max(1, Sized(picture.Width)), Math.Max(1, Sized(picture.Height)));
    }

    private static bool Meets(TerrainRect a, TerrainRect b) => a.X < (long)b.X + b.Width && b.X < (long)a.X + a.Width && a.Y < (long)b.Y + b.Height && b.Y < (long)a.Y + a.Height;
}
