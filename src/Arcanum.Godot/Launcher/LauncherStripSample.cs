using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The live sample of the bottom strip on the launcher: the health column, the first experience lamps and the fatigue column, drawn off the screen by the views and the light of the game itself over the
/// kit's strip and cut out of that picture. Every few seconds the levels change, so every setting shows within one round: full columns, columns that run out, and a gain of experience that lights a new lamp. Without the kit's strip or the game's art the sample is hidden. (ARC-UI-6538)
/// </summary>
public partial class LauncherStripSample : HBoxContainer
{
    /// <summary>The screen the strip is laid out for; the sample shows its pixels one for one.</summary>
    private static readonly Vector2I Screen = new(1440, 1080);
    /// <summary>The parts shown, in units of the strip: each column from its cap to its base, and the first lamps down to the line under them.</summary>
    private static readonly Rect2[] Parts = [new(0, 2, 62, 131), new(212, 21, 84, 30), new(738, 2, 62, 131)];
    private const double TurnSeconds = 2.9;
    /// <summary>The round, 11.6 seconds: calm, a gain that lights the second lamp, running out, nearly empty.</summary>
    private static readonly (double Health, double Fatigue, int Progress)[] Turns = [(1, .95, 160), (.9, .85, 210), (.3, .35, 210), (.1, .12, 210)];

    internal readonly SubViewport _picture = new() { Size = Screen, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible, HandleInputLocally = false, GuiDisableInput = true };
    private readonly SteamwovenKitView _strip = new() { Name = "Strip" };
    private readonly Control _units = new() { Name = "Units", MouseFilter = MouseFilterEnum.Ignore, TextureFilter = TextureFilterEnum.Linear };
    internal readonly AreaVialGauge _health = new() { Name = "Health" }, _fatigue = new() { Name = "Fatigue" };
    private readonly AreaExperienceStripView _lamps;
    private readonly AreaStripGlow _glow;
    // The pack's pictures of the columns are made for the sample's size.
    private readonly AreaDeviceScale _healthScale, _fatigueScale;
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    internal string? _module;
    private double _age;
    internal int _turn;

    public LauncherStripSample()
    {
        Name = "StripSample";
        Visible = false;
        AddThemeConstantOverride("separation", 6);
        _glow = new AreaStripGlow(_strip);
        _lamps = new() { Glow = _glow };
        (_healthScale, _fatigueScale) = (new(_health), new(_fatigue));
        AddChild(_picture);
        foreach (var node in new Node[] { _strip, _units }) _picture.AddChild(node);
        foreach (var node in new Node[] { _health, _fatigue, _lamps }) _units.AddChild(node);
        _health.Moved += Light; _fatigue.Moved += Light;
    }

    public override void _EnterTree() => StripGlow.Changed += GlowChanged;
    public override void _ExitTree() { StripGlow.Changed -= GlowChanged; _healthScale.Release(); _fatigueScale.Release(); }

    /// <summary>Shows the sample with the art of the game folder of <paramref name="module"/>, read once on a worker; without a folder, its art or the kit's strip it hides.</summary>
    internal void Show(string? module)
    {
        if (module == _module) { if (module is not null && _art.Count > 0) Lay(); return; }
        (_module, _art, Visible) = (module, new Dictionary<int, Texture2D[]>(), false);
        if (module is null) return;
        ViewerEngineTeardown.Work.Track(Task.Run(() =>
        {
            var read = LauncherGameArt.Read(module, [.. AreaExperienceStripLayout.ArtNumbers, .. Vials]);
            if (!ViewerEngineTeardown.Work.Closing) Callable.From(() => { if (IsInstanceValid(this) && IsInsideTree() && _module == module) ArtRead(read); }).CallDeferred();
        }));
    }

    private static readonly int[] Vials = [AreaGameBarLayout.HealthVialArt, AreaGameBarLayout.FatigueVialArt, AreaGameBarLayout.EmptyVialArt];

    private void ArtRead(IReadOnlyDictionary<int, AreaInterfaceArtLoad> read)
    {
        if (Vials.Any(number => !read.TryGetValue(number, out var load) || load.Status != AreaInterfaceArtStatus.Ready)) return;
        _art = read.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready).ToDictionary(load => load.Number, load => load.Frames.Select(InterfaceHd.Texture).ToArray());
        _healthScale.Claim(_art, AreaGameBarLayout.HealthVialArt, AreaGameBarLayout.EmptyVialArt);
        _fatigueScale.Claim(_art, AreaGameBarLayout.FatigueVialArt, AreaGameBarLayout.EmptyVialArt);
        Lay();
    }

    // The kit's strip for the sample's screen, the views over it as the game lays them, and the parts cut out.
    private void Lay()
    {
        Visible = false;
        if (SteamwovenHud.Plan(Screen.X, Screen.Y) is not { } plan || SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set || SteamwovenKitComposer.Strip(plan, set, AreaBarStrip.Bottom).Value is not { } strip
            || AreaGameBarPanel.LoadKit(set, [strip.Board, .. strip.Layers]) is not { } boards || SteamwovenKitComposer.ExperienceSections(plan, set).Value is not { } sections
            || AreaGameBarPanel.LoadKit(set, sections.Values) is not { } lit) return;
        _strip.Set([.. boards.Where(board => board.Draw.Place is null)], Screen);
        _kitVials = KitGauges.Vials.ToDictionary(number => number, number => KitGauges.Of(set, number) is { } part ? SteamwovenKitStore.Texture(set, part.Id) : null);
        if (_kitVials.Values.Contains(null)) _kitVials = [];
        _lamps.Kit = sections.Keys.Zip(lit).ToDictionary(pair => pair.First, pair => pair.Second);
        var unit = (float)plan.StripScale;
        (_units.Position, _units.Scale) = (new(plan.StripLeft, plan.BottomStripY), new(unit, unit));
        foreach (var (view, place) in new[] { (_health, AreaGameBarLayout.HealthGauge), (_fatigue, AreaGameBarLayout.FatigueGauge) })
            (view.Position, view.Size) = (new(place.X, place.Y - AreaGameBarLayout.BottomTop), new(place.Width, place.Height));
        _glow.Place((_units.Position, unit));
        if (GetChildCount() == 1)
            foreach (var part in Parts)
                AddChild(new TextureRect { Texture = new AtlasTexture { Atlas = _picture.GetTexture(), Region = new Rect2((_units.Position + part.Position * unit).Round(), (part.Size * unit).Round()) }, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        Visible = true;
        Turn(atOnce: true);
    }

    private Dictionary<int, Texture2D?> _kitVials = [];

    // As in the game: the kit's vials when it has them all, else the pack's.
    private Texture2D Vial(int number) => _kitVials.GetValueOrDefault(number) ?? _art[number][0];

    internal void Turn(bool atOnce)
    {
        _age = 0;
        var (health, fatigue, progress) = Turns[_turn];
        atOnce |= !StripGlow.Smooth;
        var empty = Vial(AreaGameBarLayout.EmptyVialArt);
        _health.Set((int)(health * LifeBarRules.GaugeHeight), AreaGameBarLayout.HealthVialArt, Vial(AreaGameBarLayout.HealthVialArt), empty, AreaLifeBar.HealthColor, atOnce);
        _fatigue.Set((int)(fatigue * LifeBarRules.GaugeHeight), AreaGameBarLayout.FatigueVialArt, Vial(AreaGameBarLayout.FatigueVialArt), empty, AreaLifeBar.FatigueColor, atOnce);
        // The way back to the first turn is no gain.
        _lamps.Set(progress, _art, atOnce || _turn == 0);
        Light();
    }

    private void Light()
    {
        _glow.Vials(_health, _fatigue);
        _glow.Columns(_health.Level, false, _fatigue.Level);
    }

    private void GlowChanged()
    {
        if (!Visible) return;
        foreach (var gauge in new[] { _health, _fatigue }) gauge.StandAtOnce();
        Light();
        _glow.Write();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || (_age += delta) < TurnSeconds) return;
        _turn = (_turn + 1) % Turns.Length;
        Turn(atOnce: false);
    }
}
