using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The shadows under the critters: over the terrain, the underlays and the flat bodies, under every upright one (the object draw 0x43B390, ledger R6237-5).
public partial class TerrainCanvas
{
    private readonly AreaObjectShadows _areaShadowsOf = new();
    private AreaShadowSettings? _areaShadowSettings;
    private IReadOnlyList<AreaShadowDraw> _areaShadowDraws = [];

    /// <summary>How the critters' shadows are drawn from the next submission; null draws none.</summary>
    internal AreaShadowSettings? AreaShadows
    {
        get => _areaShadowSettings;
        set
        {
            if (_areaShadowSettings == value) return;
            _areaShadowSettings = value;
            RequestAreaView();
        }
    }

    /// <summary>The shadows the last submission drew, in draw order.</summary>
    internal IReadOnlyList<AreaShadowDraw> AreaVisibleShadows => Current(ref _areaShadowDraws);

    // The shadows of this submission's upright critters; their pictures join the frames of the shown map.
    private IReadOnlyList<AreaShadowDraw> AreaShadowsNow(IReadOnlyList<AreaDrawCommand> upright, Rect2 world)
    {
        if (_areaShadowSettings is not { } settings || HideCritters || _areaAmbient is not { } ambient || (_areaCarriedNow ?? ambient.Local?.Lighting) is not { } lighting
            || _areaFrames is not AreaFrameOverlay frames) return [];
        var view = new TerrainRect((int)Math.Floor(world.Position.X), (int)Math.Floor(world.Position.Y), (int)Math.Ceiling(world.Size.X) + 1, (int)Math.Ceiling(world.Size.Y) + 1);
        var near = world.GrowIndividual(AreaObjectShadows.ReachAside, AreaObjectShadows.ReachUp, AreaObjectShadows.ReachAside, AreaObjectShadows.ReachUp);
        IEnumerable<AreaDrawCommand> Standing()
        {
            foreach (var command in upright)
            {
                if (command.Identity is not { } key || (key == ActorSentinel ? !_showActor || _heroLiesFlat : !_showStatics || AreaHiddenOf(command))) continue;
                if (!near.Intersects(new(command.Destination.X, command.Destination.Y, command.Destination.Width, command.Destination.Height))) continue;
                var style = BodyStyleOf(command);
                if (style is { Drawn: false }) continue;
                yield return style?.Wades is { } wades ? AreaBodyStyleRules.Sink(command, wades) : command;
            }
        }
        var draws = _areaShadowsOf.Of(settings, Standing(), command => BodyStyleOf(command) is { Shrunk: true }, lighting, ambient.Pair, view, command => BodyStyleOf(command) is { WalksOverWater: true });
        foreach (var draw in draws) if (!frames.ContainsKey(draw.Command.Frame)) frames.Add(draw.Command.Frame, new(draw.Frame.Visual.Width, draw.Frame.Visual.Height, draw.Frame.Rgba));
        return draws;
    }

    /// <summary>Another map or another game follows: no critter keeps a shadow from before.</summary>
    internal void ForgetShadows() => _areaShadowsOf.Clear();
}
