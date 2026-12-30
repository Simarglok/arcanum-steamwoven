using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// What the page "HD fonts" is made from: for the general text and each place of the interface (<see cref="AreaHdFontPlaces"/>) the fonts whose files are here and which of them draws it now, and the letters of the chosen
/// game folder for the samples. The screen keeps the choices; the host stores them. (ARC-UI-6532, ARC-UI-6745)
/// </summary>
internal sealed class LauncherHdFonts
{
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

    private readonly List<HdTextFontChoice> _texts = [];
    private readonly List<(AreaHdFontPlace Place, List<AreaHdFontVariant> Offered)> _places = [.. AreaHdFontPlaces.Standard.Select(place => (place, new List<AreaHdFontVariant>()))];
    private readonly Dictionary<int, AreaArtFontFace> _faces = [];
    // The faces of the general text whose file is here, looked up once.
    private HashSet<AreaHdTextFontSpec>? _textFiles;
    // The game folder the samples' letters are read from.
    private string? _module;

    /// <summary>The player asks the screen for another font or for the defaults.</summary>
    public event Action<Action<LauncherScreen>>? Asked;
    /// <summary>Other fonts, another one in force, or letters that were read.</summary>
    public event Action? Changed;

    /// <summary>The lines as the model takes them, the general text first; none before the page was shown for the first time.</summary>
    public IReadOnlyList<LauncherFontChoice> Choices { get; private set; } = [];

    /// <summary>Lists the fonts that can be drawn now and marks the one that draws each place: the chosen one, or what stands in for one whose file is missing. The HD pack and the choices are in force already.</summary>
    public void Fill(LauncherSettings settings)
    {
        _textFiles ??= [.. AreaHdTextFontSpec.All.Where(spec => AreaHdTextFont.ReadFile(spec) is not null)];
        _texts.Clear();
        _texts.AddRange(TextFonts.Where(choice => AreaHdTextFontSpec.For(choice) is { } spec ? _textFiles.Contains(spec) : choice == HdTextFontChoice.OriginalFont || InterfaceHd.Pack is not null));
        // Without the file of the chosen face the pack's redrawn frames are drawn, without a pack the original's.
        var shown = _texts.Contains(settings.HdTextFont) ? settings.HdTextFont : InterfaceHd.Pack is null ? HdTextFontChoice.OriginalFont : HdTextFontChoice.OldHdFont;
        var choices = new List<LauncherFontChoice>
        {
            new("General text", [.. _texts.Select(choice => Named(HdTextFontChoices.Label(choice), choice == HdTextFontChoices.Default))], _texts.IndexOf(shown), shown == settings.HdTextFont ? "" : HdTextFontChoices.Label(settings.HdTextFont)),
        };
        foreach (var (place, offered) in _places)
        {
            offered.Clear();
            offered.AddRange(place.Variants.Where(variant => AreaHdPlaceFont.CanDraw(place.Art, variant)));
            var chosen = settings.HdPlaceFonts.Chosen.GetValueOrDefault(place.Art);
            var drawn = place.Order(chosen).FirstOrDefault(offered.Contains) ?? place.Variant(AreaHdFontPlaces.OriginalId)!;
            choices.Add(new(place.Name, [.. offered.Select(variant => Named(variant.Name, variant.Id == place.Default))], offered.IndexOf(drawn), drawn.Id == (chosen ?? place.Default) ? "" : place.Variant(chosen ?? place.Default)?.Name ?? ""));
        }
        Choices = choices;
        Changed?.Invoke();

        static string Named(string name, bool usual) => usual ? name + " (default)" : name;
    }

    /// <summary>The font <paramref name="at"/> of the line <paramref name="number"/> was taken.</summary>
    public void Choose(int number, int at)
    {
        if (number == 0) { var choice = _texts[at]; Asked?.Invoke(screen => screen.SetHdTextFont(choice)); return; }
        var (place, offered) = _places[number - 1];
        var id = offered[at].Id;
        Asked?.Invoke(screen => screen.SetHdPlaceFont(place.Art, id));
    }

    public void Reset() => Asked?.Invoke(screen => screen.ResetHdFonts());

    private static int ArtOf(int number) => number == 0 ? AreaHdText.Art : AreaHdFontPlaces.Standard[number - 1].Art;

    /// <summary>The sample of the line <paramref name="number"/>.</summary>
    public LauncherFontLook Sample(int number)
    {
        var (art, (text, ink, ground, scale)) = (ArtOf(number), Samples[ArtOf(number)]);
        return new(text, ink, ground, scale, _faces.GetValueOrDefault(art));
    }

    /// <summary>The samples with the letters of the game folder of <paramref name="module"/>, read once on a worker; without a folder or its fonts they are left out.</summary>
    public void ReadLetters(string? module)
    {
        if (module == _module) return;
        DropLetters();
        if ((_module = module) is null) return;
        ViewerEngineTeardown.Work.Track(Task.Run(() =>
        {
            var read = LauncherGameArt.Read(module!, [.. Samples.Keys], new AreaInterfaceArtLimits(MaxFrames: 256));
            if (!ViewerEngineTeardown.Work.Closing) Callable.From(() =>
            {
                if (_module != module) return;
                foreach (var load in read.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready)) _faces[load.Number] = new AreaArtFontFace(load.Frames);
                Changed?.Invoke();
            }).CallDeferred();
        }));
    }

    /// <summary>The samples go with their letters.</summary>
    public void DropLetters()
    {
        _module = null;
        _faces.Clear();
    }

    /// <summary>How many places have the letters of their sample.</summary>
    internal int LettersRead => _faces.Count;
    internal void AskForSelfTest(Action<LauncherScreen> change) => Asked?.Invoke(change);
    internal IReadOnlyList<HdTextFontChoice> TextsOffered => _texts;
    internal IReadOnlyList<string> OfferedFor(int art) => [.. _places.Single(row => row.Place.Art == art).Offered.Select(variant => variant.Id)];
}
