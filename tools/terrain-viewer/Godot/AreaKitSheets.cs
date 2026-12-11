using Arcanum.Presentation.Steamwoven;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3035 (census G06 to G10): the kit sheets the character sheet's pages lay over the kit's background (<c>backdrop.char_maint</c> of ARC-UI-2461) in place of their own panel arts 29, 30, 31 and 567. The bar panel publishes
/// the sheets of the set (the table's size at the step) exactly while it draws the character window's kit background under the open window (ARC-UI-3182: the creation editor's screen publishes its own the same way, see <see cref="AreaKitSheets.PublishMenu"/>); the pages read them as they read the window zone (one bar panel lives at a time) and redraw on
/// <see cref="Changed"/>. ARC-UI-3320: with the sheets go the faces of the pages' round buttons (<see cref="RoundFace"/>). A page whose sheet is not here draws its own art as before; nothing is published without a complete kit background, with the HD option off or after the window closes.
/// </summary>
internal static class AreaKitSheets
{
    /// <summary>ARC-UI-3182: one publisher's parts: the sheets, the round buttons' faces and the flat controls' faces. The bar panel (the in-game windows) and the menu screens (the creation editor) each keep their own, so neither clobbers the other.</summary>
    private sealed class Source
    {
        internal readonly Dictionary<int, Texture2D> Sheets = [];
        internal readonly Dictionary<int, Texture2D[]> Rounds = [], Faces = [];

        /// <summary>Whether the parts offered are the ones held now (nothing to change).</summary>
        internal bool Same(IReadOnlyDictionary<int, Texture2D>? sheets, IReadOnlyDictionary<int, Texture2D[]>? rounds, IReadOnlyDictionary<int, Texture2D[]>? faces) =>
            Sheets.Count == (sheets?.Count ?? 0) && (sheets is null || sheets.All(pair => Sheets.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value)))
            && SameFaces(Rounds, rounds) && SameFaces(Faces, faces);

        internal void Replace(IReadOnlyDictionary<int, Texture2D>? sheets, IReadOnlyDictionary<int, Texture2D[]>? rounds, IReadOnlyDictionary<int, Texture2D[]>? faces)
        {
            Sheets.Clear(); Rounds.Clear(); Faces.Clear();
            if (sheets is not null) foreach (var pair in sheets) Sheets[pair.Key] = pair.Value;
            if (rounds is not null) foreach (var pair in rounds) Rounds[pair.Key] = pair.Value;
            if (faces is not null) foreach (var pair in faces) Faces[pair.Key] = pair.Value;
        }
    }

    private static readonly Source Bar = new(), Menu = new();

    /// <summary>The kit sheet that replaces the page art <paramref name="art"/>, or null (the page draws its own art).</summary>
    internal static Texture2D? For(int art) => Bar.Sheets.GetValueOrDefault(art) ?? Menu.Sheets.GetValueOrDefault(art);

    /// <summary>The arts whose page draws its sheet from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> ShownForSelfTest => [.. Bar.Sheets.Keys.Union(Menu.Sheets.Keys).Order()];

    /// <summary>ARC-UI-3182: the arts, round buttons and flat controls the bar panel publishes now (none while a menu screen is up), for the self-test.</summary>
    internal static (IReadOnlyCollection<int> Sheets, IReadOnlyCollection<int> Rounds, IReadOnlyCollection<int> Faces) BarShownForSelfTest => ([.. Bar.Sheets.Keys], [.. Bar.Rounds.Keys], [.. Bar.Faces.Keys]);

    /// <summary>ARC-UI-3182: the arts whose page draws its sheet from the menu screen's kit now (the creation editor), for the self-test.</summary>
    internal static IReadOnlyCollection<int> MenuShownForSelfTest => [.. Menu.Sheets.Keys.Order()];

    /// <summary>The sheets shown by the kit changed; the pages redraw.</summary>
    internal static event Action? Changed;

    /// <summary>
    /// ARC-UI-3320: the kit face of the round button the page shows with <paramref name="art"/> in the look of <paramref name="frame"/> (the original's frame order: 0 idle, 1 pressed, 2 hover; a state the set lacks is the idle face), or null (the button
    /// keeps the art's own frame). The faces are straight-alpha textures of the master's size, cut to the ring's circle; they are drawn through the round-part layer.
    /// </summary>
    internal static Texture2D? RoundFace(int art, int frame) =>
        (Bar.Rounds.TryGetValue(art, out var faces) || Menu.Rounds.TryGetValue(art, out faces)) ? faces[Math.Clamp(frame, 0, faces.Length - 1)] : null;

    /// <summary>The arts whose round button draws from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> RoundShownForSelfTest => [.. Bar.Rounds.Keys.Union(Menu.Rounds.Keys).Order()];

    /// <summary>
    /// ARC-UI-3341: the kit face of the flat control the window shows with <paramref name="art"/> (<see cref="SteamwovenKitTable.WindowFaces"/>) in the look of <paramref name="frame"/> (as <see cref="RoundFace"/>), or null (the window draws the art's own
    /// frame). The faces are straight-alpha textures of the master's size, drawn through an <see cref="AreaKitFaceLayer"/> over the art's rectangle.
    /// </summary>
    internal static Texture2D? Face(int art, int frame) => (Bar.Faces.TryGetValue(art, out var faces) || Menu.Faces.TryGetValue(art, out faces)) ? faces[Math.Clamp(frame, 0, faces.Length - 1)] : null;

    /// <summary>The arts whose flat control draws from the kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> FacesShownForSelfTest => [.. Bar.Faces.Keys.Union(Menu.Faces.Keys).Order()];

    /// <summary>ARC-UI-3182: the arts whose flat control draws from the menu screen's kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> MenuFacesShownForSelfTest => [.. Menu.Faces.Keys.Order()];

    /// <summary>ARC-UI-3182: the arts whose round button draws from the menu screen's kit now, for the self-test.</summary>
    internal static IReadOnlyCollection<int> MenuRoundShownForSelfTest => [.. Menu.Rounds.Keys.Order()];

    /// <summary>Publishes the sheets and, with them, the round buttons' and the flat controls' faces (three textures each, idle, pressed, hover); null clears them. The bar panel's own: the menu screens publish through <see cref="PublishMenu"/>.</summary>
    internal static void Publish(IReadOnlyDictionary<int, Texture2D>? sheets, IReadOnlyDictionary<int, Texture2D[]>? rounds = null, IReadOnlyDictionary<int, Texture2D[]>? faces = null) => Replace(Bar, sheets, rounds, faces);

    /// <summary>ARC-UI-3182: the creation editor's screen publishes the character window's sheets and faces while its kit body shows (the bar panel is hidden in the menu screens and publishes nothing there); null clears them. The bar panel's publish does not touch these.</summary>
    internal static void PublishMenu(IReadOnlyDictionary<int, Texture2D>? sheets, IReadOnlyDictionary<int, Texture2D[]>? rounds = null, IReadOnlyDictionary<int, Texture2D[]>? faces = null) => Replace(Menu, sheets, rounds, faces);

    private static void Replace(Source source, IReadOnlyDictionary<int, Texture2D>? sheets, IReadOnlyDictionary<int, Texture2D[]>? rounds, IReadOnlyDictionary<int, Texture2D[]>? faces)
    {
        if (source.Same(sheets, rounds, faces)) return;
        source.Replace(sheets, rounds, faces);
        Changed?.Invoke();
    }

    private static bool SameFaces(Dictionary<int, Texture2D[]> held, IReadOnlyDictionary<int, Texture2D[]>? next) =>
        held.Count == (next?.Count ?? 0) && (next is null || next.All(pair => held.TryGetValue(pair.Key, out var known) && known.SequenceEqual(pair.Value)));
}

/// <summary>
/// ARC-UI-3035: the page's kit sheet, a node behind its own drawing (the page's rectangle in its own units, sampled linearly because the baked sheet is not at the page's unit size). The page asks <see cref="Set"/> after each
/// change of the kit sheets or of its own page and draws its own panel art only while <see cref="Shown"/> is false.
/// </summary>
internal sealed partial class AreaKitSheetView : TextureRect
{
    internal AreaKitSheetView()
    {
        Name = "KitSheet";
        ExpandMode = ExpandModeEnum.IgnoreSize; StretchMode = StretchModeEnum.Scale;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        ShowBehindParent = true;
        Visible = false;
    }

    /// <summary>True while the sheet of the kit shows for this page (the page draws no panel art of its own).</summary>
    internal bool Shown => Visible;

    /// <summary>Takes the published sheet for the page art <paramref name="art"/> (or none) and fits it to the page's size.</summary>
    internal void Set(int art, Vector2 size)
    {
        var texture = AreaKitSheets.For(art);
        Texture = texture; Position = Vector2.Zero; Size = size; Visible = texture is not null;
    }
}

/// <summary>
/// ARC-UI-3182: what a window draws from the kit over its background besides the background itself, loaded for the menu screens that hold a game window as their body (the creation editor's character sheet, the opening shop's barter frame): the sheets of
/// the pages, the faces of the round buttons and of the flat controls and the window's fixtures, each the set holds at the table's size and that loads. The bar panel loads the same for the in-game windows (ARC-UI-3035, ARC-UI-3320, ARC-UI-3341,
/// ARC-UI-3098); a screen's layer (<see cref="AreaKitTwoStripLayer"/>) keeps these resident with its body and its view publishes them through <see cref="AreaKitSheets.PublishMenu"/> and <see cref="AreaKitFixtures.PublishMenu"/>.
/// A part missing or not loading is left out: the page draws its own art and the frame its stand-in, the screen's background stays.
/// </summary>
internal sealed record AreaKitWindowParts(IReadOnlyDictionary<string, Texture2D>? Fixtures, IReadOnlyDictionary<int, Texture2D>? Sheets, IReadOnlyDictionary<int, Texture2D[]>? Rounds, IReadOnlyDictionary<int, Texture2D[]>? Faces)
{
    /// <summary>Loads the parts of <paramref name="window"/> from <paramref name="set"/>; the ids of the textures that must stay resident with the screen's body are added to <paramref name="held"/>.</summary>
    internal static AreaKitWindowParts Load(SteamwovenKitSet set, SteamwovenKitWindow window, List<string> held)
    {
        Dictionary<string, Texture2D>? fixtures = null;
        Dictionary<int, Texture2D>? sheets = null;
        Dictionary<int, Texture2D[]>? rounds = null, faces = null;
        if (window == SteamwovenKitWindow.Character)
        {
            foreach (var art in SteamwovenKitTable.Sheets.Keys)
                if (SteamwovenKitComposer.Sheet(set, art) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { (sheets ??= [])[art] = texture; held.Add(part.Id); }
            foreach (var art in SteamwovenKitTable.RoundFaces.Keys)
                if (SteamwovenKitComposer.RoundFace(set, art) is { } face && AreaGameBarPanel.LoadFace(set, face) is { } textures) (rounds ??= [])[art] = textures;
        }
        foreach (var (art, spec) in SteamwovenKitTable.WindowFaces)
            if (spec.Window == window && SteamwovenKitComposer.WindowFace(set, art) is { } face && AreaGameBarPanel.LoadFace(set, face) is { } textures) (faces ??= [])[art] = textures;
        foreach (var id in SteamwovenKitTable.PartsOf(window))
            if (SteamwovenKitComposer.Fixture(set, id) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { (fixtures ??= [])[id] = texture; held.Add(part.Id); }
        return new(fixtures, sheets, rounds, faces);
    }
}
