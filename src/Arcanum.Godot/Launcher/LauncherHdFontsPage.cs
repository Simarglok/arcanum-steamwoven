using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The launcher's tab "HD fonts": a row for the general text and for each place of the interface (<see cref="AreaHdFontPlaces"/>) with the fonts whose files are here and a sample in the font that draws
/// the place, and the button that puts this tab back to its defaults. The screen keeps the choices; Play stores them. (ARC-UI-6532)
/// </summary>
public partial class LauncherHdFontsPage : VBoxContainer
{
    private const int LabelWidth = 170, ListWidth = 270;
    private static readonly Color Dark = new(.15f, .1f, .05f), Grey = new(.3f, .3f, .3f);
    private static readonly HdTextFontChoice[] TextFonts = Enum.GetValues<HdTextFontChoice>();
    // A sample has the colours its texts have in the game: the general text, then the places by art.
    private static readonly Dictionary<int, (string Text, (byte R, byte G, byte B) Ink, Color Ground, float Scale)> Samples = new()
    {
        [AreaHdText.Art] = ("A quiet road leads north, 125 miles", (255, 255, 255), new(.07f, .06f, .06f), 1.6f),
        [27] = ("Strength  Level: 12", (255, 210, 0), new(.03f, .03f, .03f), 1.27f),
        [327] = ("Single Player", (236, 30, 18), new(.13f, .08f, .06f), .76f),
        [171] = ("0123456789", (255, 255, 255), new(.03f, .03f, .03f), 1.6f),
        [230] = ("95%  64%  100%", (255, 255, 255), new(.35f, .03f, .02f), 1.6f),
        [301] = ("Herbology  Healing Salve", (255, 255, 255), new(.2f, .2f, .21f), 1.27f),
        [371] = ("Healing Salve", (0, 0, 0), new(.86f, .76f, .56f), .7f),
        [28] = ("Minimum Level: 10", (255, 255, 0), new(.2f, .2f, .21f), 1.53f),
        [483] = ("Large sea creature seen at the landing", (0, 0, 0), new(.85f, .8f, .72f), 1.6f),
    };

    private readonly List<(AreaHdFontPlace Place, OptionButton List, List<AreaHdFontVariant> Offered)> _places = [];
    private readonly Dictionary<int, LauncherFontSample> _samples = [];
    private readonly List<HdTextFontChoice> _texts = [];
    internal readonly OptionButton _text;
    private readonly Button _defaults;
    private bool _filling;
    // The faces of the general text whose file is here, looked up once.
    private HashSet<AreaHdTextFontSpec>? _textFiles;
    // The game folder the samples' letters are read from.
    internal string? _module;

    /// <summary>The player asks the screen for another font or for the defaults.</summary>
    public event Action<Action<LauncherScreen>>? Asked;

    public LauncherHdFontsPage()
    {
        Name = "HdFontsPage";
        _text = Row(AreaHdText.Art, "General text", "HdTextFont", at => { var choice = _texts[at]; Asked?.Invoke(screen => screen.SetHdTextFont(choice)); });
        foreach (var place in AreaHdFontPlaces.Standard)
        {
            var offered = new List<AreaHdFontVariant>();
            _places.Add((place, Row(place.Art, place.Name, "HdFont" + place.Art, at => { var id = offered[at].Id; Asked?.Invoke(screen => screen.SetHdPlaceFont(place.Art, id)); }), offered));
        }
        var last = new HBoxContainer { Name = "DefaultsRow" };
        last.AddThemeConstantOverride("separation", 16);
        _defaults = LauncherPanel.MakeButton("FontsDefaults", "Back to defaults", () => Asked?.Invoke(screen => screen.ResetHdFonts()));
        _defaults.CustomMinimumSize = new Vector2(150, 30);
        last.AddChild(_defaults);
        last.AddChild(new Label { Text = "Resets this tab only.", Modulate = Grey });
        AddChild(last);
    }

    private OptionButton Row(int art, string label, string name, Action<int> chosen)
    {
        var row = new HBoxContainer { Name = name + "Row" };
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(new Label { Text = label + ":", Modulate = Dark, CustomMinimumSize = new Vector2(LabelWidth, 30), VerticalAlignment = VerticalAlignment.Center });
        // A row may show what stands in for a missing font; picking that very font is a choice too.
        var list = new OptionButton { Name = name, CustomMinimumSize = new Vector2(ListWidth, 30), FitToLongestItem = false, AllowReselect = true };
        list.ItemSelected += index => { if (!_filling) chosen((int)index); };
        row.AddChild(list);
        var (text, ink, ground, scale) = Samples[art];
        row.AddChild(_samples[art] = new LauncherFontSample(text, ink, ground, scale));
        AddChild(row);
        return list;
    }

    /// <summary>Lists the fonts that can be drawn now and marks the one that draws each place: the chosen one, or what stands in for one whose file is missing. The HD pack and the choices are in force already.</summary>
    internal void Fill(LauncherSettings settings, bool busy)
    {
        _textFiles ??= [.. AreaHdTextFontSpec.All.Where(spec => AreaHdTextFont.ReadFile(spec) is not null)];
        _filling = true;
        try
        {
            _texts.Clear();
            _texts.AddRange(TextFonts.Where(choice => AreaHdTextFontSpec.For(choice) is { } spec ? _textFiles.Contains(spec) : choice == HdTextFontChoice.OriginalFont || InterfaceHd.Pack is not null));
            // Without the file of the chosen face the pack's redrawn frames are drawn, without a pack the original's.
            var shown = _texts.Contains(settings.HdTextFont) ? settings.HdTextFont : InterfaceHd.Pack is null ? HdTextFontChoice.OriginalFont : HdTextFontChoice.OldHdFont;
            Fill(_text, _texts.Select(choice => (HdTextFontChoices.Label(choice), choice == HdTextFontChoices.Default)), _texts.IndexOf(shown), busy);
            foreach (var (place, list, offered) in _places)
            {
                offered.Clear();
                offered.AddRange(place.Variants.Where(variant => AreaHdPlaceFont.CanDraw(place.Art, variant)));
                var drawn = place.Order(settings.HdPlaceFonts.Chosen.GetValueOrDefault(place.Art)).FirstOrDefault(offered.Contains) ?? place.Variant(AreaHdFontPlaces.OriginalId)!;
                Fill(list, offered.Select(variant => (variant.Name, variant.Id == place.Default)), offered.IndexOf(drawn), busy);
            }
            _defaults.Disabled = busy;
        }
        finally { _filling = false; }
        foreach (var sample in _samples.Values) sample.QueueRedraw();
    }

    private static void Fill(OptionButton list, IEnumerable<(string Name, bool Default)> items, int selected, bool busy)
    {
        string[] names = [.. items.Select(item => item.Default ? item.Name + " (default)" : item.Name)];
        if (!names.SequenceEqual(Enumerable.Range(0, list.ItemCount).Select(list.GetItemText)))
        {
            list.Clear();
            foreach (var name in names) list.AddItem(name);
        }
        list.Select(selected);
        list.Disabled = busy;
    }

    /// <summary>The rows as the model takes them; without fonts before the tab was shown for the first time.</summary>
    internal IReadOnlyList<LauncherFontChoice> Choices =>
    [
        Choice("General text", _text, AreaHdText.Art), .. _places.Select(row => Choice(row.Place.Name, row.List, row.Place.Art)),
    ];

    private static LauncherFontChoice Choice(string name, OptionButton list, int art) => new(name, [.. Enumerable.Range(0, list.ItemCount).Select(list.GetItemText)], list.Selected, Samples[art].Text);

    /// <summary>The samples with the letters of the game folder of <paramref name="module"/>, read once on a worker; without a folder or its fonts they are left out.</summary>
    internal void ShowSamples(string? module)
    {
        if (module == _module) return;
        DropSamples();
        if ((_module = module) is null) return;
        ViewerEngineTeardown.Work.Track(Task.Run(() =>
        {
            var read = LauncherGameArt.Read(module!, [.. Samples.Keys], new AreaInterfaceArtLimits(MaxFrames: 256));
            if (!ViewerEngineTeardown.Work.Closing) Callable.From(() =>
            {
                if (!IsInstanceValid(this) || !IsInsideTree() || _module != module) return;
                foreach (var load in read.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready)) _samples[load.Number].Show(new AreaArtFontFace(load.Frames));
            }).CallDeferred();
        }));
    }

    /// <summary>The samples go with their letters.</summary>
    internal void DropSamples()
    {
        _module = null;
        foreach (var sample in _samples.Values) sample.Show(null);
    }

    internal IReadOnlyCollection<LauncherFontSample> SamplesShown => [.. _samples.Values.Where(sample => sample.Shown)];
    internal void AskForSelfTest(Action<LauncherScreen> change) => Asked?.Invoke(change);
    internal LauncherFontSample SampleOf(int art) => _samples[art];
    internal IReadOnlyList<HdTextFontChoice> TextsOffered => _texts;
    internal IReadOnlyList<string> OfferedFor(int art) => [.. _places.Single(row => row.Place.Art == art).Offered.Select(variant => variant.Id)];
}

/// <summary>A short text in the font of one place, drawn as the game draws it, in one size for all fonts of the place. (ARC-UI-6532)</summary>
public partial class LauncherFontSample : Control
{
    private const int Edge = 8, Margin = 4;
    private readonly string _text;
    private readonly (byte R, byte G, byte B) _ink;
    private readonly float _scale;
    private AreaArtFontFace? _face;

    public LauncherFontSample(string text, (byte R, byte G, byte B) ink, Color ground, float scale)
    {
        (_text, _ink, _scale) = (text, ink, scale);
        Name = "Sample";
        (ClipContents, MouseFilter, SizeFlagsHorizontal, CustomMinimumSize) = (true, MouseFilterEnum.Ignore, SizeFlags.ExpandFill, new Vector2(0, 30));
        // The letters are blended in their own way, the ground is not: it stands behind them as a child.
        var back = new ColorRect { Color = ground, ShowBehindParent = true, MouseFilter = MouseFilterEnum.Ignore };
        back.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(back);
        AreaArtTextDraw.Prepare(this);
        Shown = false;
    }

    public LauncherFontSample() : this("", (0, 0, 0), Colors.White, 1) { }

    /// <summary>Whether there are letters to draw; without them the place in the row stays empty.</summary>
    internal bool Shown { get => GetChild<ColorRect>(0).Visible; private set => GetChild<ColorRect>(0).Visible = value; }

    internal void Show(AreaArtFontFace? face)
    {
        _face = face;
        Shown = face is not null;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_face is not { } face) return;
        var (width, (top, bottom)) = (face.Font.Measure(_text).Width, Ink(face));
        if (width <= 0 || bottom <= top) return;
        var scale = Math.Min(_scale, Math.Min((Size.Y - 2 * Margin) / (bottom - top), (Size.X - 2 * Edge) / width));
        AreaArtTextDraw.Text(this, face, _text, Edge, (int)Math.Round((Size.Y - (bottom + top) * scale) / 2), _ink, scale: scale);
    }

    // The rows of the text's ink, in original pixels: the tails of a font file hang out of the original's frames, and the frames have empty rows.
    private (float Top, float Bottom) Ink(AreaArtFontFace face)
    {
        var (top, bottom) = (float.MaxValue, float.MinValue);
        foreach (var number in face.Font.Layout(_text).Select(placed => placed.Glyph.Frame).Distinct())
        {
            if (face.PlaceBox(number, AreaArtTextBlend.Coverage) is { } box) { (top, bottom) = (Math.Min(top, box.Position.Y), Math.Max(bottom, box.End.Y)); continue; }
            if (AreaArtLetters.Beyond(number)) continue; // no frame of the font's to measure
            // A redrawn letter keeps to its frame, but its ink may be a pixel longer than the original's.
            var (frame, more) = (face.Frames[number], face.IsHd(number) ? 1 : 0);
            for (var row = 0; row < frame.Height; row++)
                for (var column = 0; column < frame.Width; column++)
                {
                    var at = (row * frame.Width + column) * 4;
                    if (frame.Rgba[at + 3] == 0 || frame.Rgba[at] <= 16) continue;
                    (top, bottom) = (Math.Min(top, row - more), Math.Max(bottom, row + 1 + more));
                    break;
                }
        }
        return (top, bottom);
    }
}
