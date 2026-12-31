using System.Collections.Immutable;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>The pre-made browser's art buttons (window descriptor 0x5C5270, button table 0x5C51B0; ledger MW17).</summary>
public enum AreaPremadeBrowserButton { Start, Back, Previous, Next }

/// <summary>
/// ARC-UI-066: the original look of the pre-made character browser (window 13), read from its descriptor 0x5C5270, open 0x545870,
/// redraw 0x5458D0, button callback 0x5459F0 and the character draw 0x5448E0 it shares with the new-character window (ledger
/// MW17–MW21, MW26). The background 766 `PreGenCharacterBase` (800 × 400) is the window at (0, 41) between the strips 336 and 335 (MW1).
/// Four art buttons: Start 321 `NextBut` and Back 323 `BackBut` in the bottom strip, Previous 283 `Big_Grn_L` and Next 284
/// `Big_Grn_R` beside the portrait. The browsed hero shows its large portrait, its player name, gender, race and background name
/// centred in their fields, its background's story (or its race's text) and fifteen stats "ST: 8" in the art fonts 229 `Flare12Font`
/// (body) and 27 `morph15font` (titles, player name); each field is filled black before its text. Coordinates here are the 800 × 600 screen's. Godot-free.
/// </summary>
public static class AreaPremadeBrowserArtLayout
{
    public const int ScreenWidth = 800, ScreenHeight = 600;
    public const int BackgroundArt = 766, TopStripArt = 336, BottomStripArt = 335, StartArt = 321, BackArt = 323, PreviousArt = 283, NextArt = 284;
    /// <summary>The art fonts (MW14, table 0x5C4030 = 229, 27): fonts 0x64C210 (white), 0x64C218 (red) and 0x64C240 (gold) are art 229 `Flare12Font`, 0x64C214 (white)
    /// and 0x64C21C (red) art 27 `morph15font` (ARC-UI-2267: the ledger had them as 27 and 171 `Cloister18Font`, so the body text drew in the title face).</summary>
    public const int TextFontArt = 229, NameFontArt = 27;
    public const int WindowTop = AreaSaveListArtLayout.WindowTop, BottomStripTop = AreaSaveListArtLayout.BottomStripTop;
    /// <summary>The portrait's draw (0x4CE640: the large image, PO3).</summary>
    public const int PortraitSize = PortraitCatalogue.LargeSize;
    /// <summary>MainMenu.mes: the buttons' hints (7003 Start, 7002 Previous Screen), the stats' title "Initial Stats" (739), the race
    /// text's title "Race" (745), the race names 720 + race, the gender names 740 + gender and the race texts 770 + 2 × race + gender
    /// (MW19).</summary>
    public const int StartHint = 7003, BackHint = 7002, StatsTitleMessage = 739, RaceTitleMessage = 745, RaceNameBase = 720, GenderNameBase = 740,
        RaceTextBase = 770;
    /// <summary>stat.mes: a stat's short label is message 500 + its number (0x4B0390, 0x4B0F90).</summary>
    public const int StatLabelBase = 500;
    /// <summary>A background story is shown for a description number above 1000, the default text (0x544D36).</summary>
    public const int DefaultDescription = BackgroundTable.DefaultDescription;

    public static IReadOnlyList<int> ArtNumbers { get; } = [BackgroundArt, TopStripArt, BottomStripArt, StartArt, BackArt, PreviousArt, NextArt, TextFontArt, NameFontArt];

    /// <summary>The fields of the character draw 0x5448E0 and the redraw 0x5458D0 (the window's rectangles 0x5C4EC0..0x5C5090 and
    /// 0x5C4ED0, 41 rows lower on the screen).</summary>
    public static (int X, int Y) Portrait { get; } = (95, WindowTop + 28);
    public static (int X, int Y, int Width, int Height) PortraitFill { get; } = (95, WindowTop + 28, 64, 64);
    public static (int X, int Y, int Width, int Height) Name { get; } = (46, WindowTop + 183, 228, 19);
    public static (int X, int Y, int Width, int Height) Gender { get; } = (66, WindowTop + 243, 186, 19);
    public static (int X, int Y, int Width, int Height) Race { get; } = (66, WindowTop + 293, 186, 19);
    public static (int X, int Y, int Width, int Height) Background { get; } = (66, WindowTop + 343, 186, 19);
    public static (int X, int Y, int Width, int Height) StatsTitle { get; } = (339, WindowTop + 23, 409, 19);
    /// <summary>The story's field (filled black, and the story's rectangle) and the race text's title and body within it.</summary>
    public static (int X, int Y, int Width, int Height) Description { get; } = (350, WindowTop + 155, 395, 212);
    public static (int X, int Y, int Width, int Height) RaceTitle { get; } = (350, WindowTop + 159, 395, 19);
    public static (int X, int Y, int Width, int Height) RaceText { get; } = (350, WindowTop + 185, 395, 182);

    /// <summary>The stats in drawing order (table 0x5C5130, stat numbers): strength, constitution, dexterity, beauty, intelligence,
    /// willpower, perception, charisma, then carry weight, damage bonus, AC adjustment, speed, heal rate, poison recovery and reaction
    /// modifier.</summary>
    public static IReadOnlyList<int> StatOrder { get; } = [0, 2, 1, 3, 4, 6, 5, 7, 8, 9, 10, 11, 12, 13, 14];

    /// <summary>The stats' rectangles in the same order (0x5C4F50, 16 bytes each): four columns of 50, 50, 139 and 142..147 at x 346,
    /// 406, 472 and 618, rows from the window's y 46.</summary>
    public static IReadOnlyList<(int X, int Y, int Width, int Height)> StatFields { get; } =
    [
        (346, WindowTop + 46, 50, 15), (346, WindowTop + 66, 50, 15), (346, WindowTop + 86, 50, 15), (346, WindowTop + 106, 50, 15),
        (406, WindowTop + 46, 50, 15), (406, WindowTop + 66, 50, 15), (406, WindowTop + 86, 50, 15), (406, WindowTop + 106, 50, 15),
        (472, WindowTop + 46, 139, 15), (472, WindowTop + 66, 139, 15), (472, WindowTop + 86, 139, 15), (472, WindowTop + 106, 139, 15),
        (618, WindowTop + 46, 142, 15), (618, WindowTop + 65, 147, 15), (618, WindowTop + 86, 147, 15),
    ];

    /// <summary>The text colours (MW14): 0x64C210 and 0x64C214 (250, 250, 250), 0x64C218 and 0x64C21C (255, 50, 50).</summary>
    public static (byte R, byte G, byte B) White { get; } = (250, 250, 250);
    public static (byte R, byte G, byte B) Red { get; } = (255, 50, 50);

    /// <summary>The Steamwoven stat of an original stat number 0..14 (the primary stats keep their numbers; 8..14 are the derived
    /// stats from carry weight, which Steamwoven numbers after its magick and tech points).</summary>
    public static CharacterStat Stat(int number) => number switch
    {
        >= 0 and <= 7 => (CharacterStat)number,
        >= 8 and <= 14 => CharacterStat.CarryWeight + (number - 8),
        _ => throw new ArgumentOutOfRangeException(nameof(number)),
    };

    /// <summary>A button's art and its top-left on the screen: Start and Back (table flag 1) at (675, 55) and (69, 55) of the bottom
    /// strip, Previous and Next (flag 0) at the screen's (43, 118) and (244, 118) (button create 0x5461C0, MW12).</summary>
    public static (int Art, int X, int Y) Button(AreaPremadeBrowserButton button) => button switch
    {
        AreaPremadeBrowserButton.Start => (StartArt, 675, BottomStripTop + 55),
        AreaPremadeBrowserButton.Back => (BackArt, 69, BottomStripTop + 55),
        AreaPremadeBrowserButton.Previous => (PreviousArt, 43, 118),
        AreaPremadeBrowserButton.Next => (NextArt, 244, 118),
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };

    /// <summary>The button's hint message in MainMenu.mes, or null (the arrows carry none, -1).</summary>
    public static int? Hint(AreaPremadeBrowserButton button) => button switch
    {
        AreaPremadeBrowserButton.Start => StartHint,
        AreaPremadeBrowserButton.Back => BackHint,
        AreaPremadeBrowserButton.Previous or AreaPremadeBrowserButton.Next => null,
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };

    /// <summary>The x a one-line text of <paramref name="width"/> starts at in <paramref name="field"/>: centred when narrower (the
    /// free width halved toward zero), else at the field's left (0x542DF0).</summary>
    public static int Centred((int X, int Y, int Width, int Height) field, int width) => width < field.Width ? field.X + (field.Width - width) / 2 : field.X;

    /// <summary>
    /// The lines of a text in a field <paramref name="width"/> wide, each glyph with its x from the line's left, as the text draw
    /// 0x535570 breaks them with 0x535C40 (MW26): a line ends at a line feed, or before the character that would pass the width (the
    /// last character counts its width, the others their advance) at the last space or after the last hyphen before it; the line
    /// holds its break character and the next starts after it. A line with no space or hyphen to break at ends its part. The text's
    /// parts are split at the two characters <c>\n</c>, each broken on its own, and <c>\t</c> are five spaces (0x5418A0, 0x541830,
    /// MW21). a tab advances the last frame's centre x plus 20, counts that frame's width as the last character and draws nothing (MW26, ARC-UI-3493); PROJECT: another character without a glyph is skipped (the
    /// glyph lookup of 0x535D10 for them is not read).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> Wrap(AreaArtFont font, string text, int width) => Wrap(font, text, width, out _);

    /// <summary><see cref="Wrap(AreaArtFont, string, int)"/> that also says whether every character was placed (<paramref name="complete"/>
    /// false: a scan that passed the width with no break stopped the draw, MW26).</summary>
    public static IReadOnlyList<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> Wrap(AreaArtFont font, string text, int width, out bool complete) =>
        Wrap(font, text, width, false, out complete);

    /// <summary>With <paramref name="breakWords"/> (ARC-UI-4072, Steamwoven, OH24) a word with no break that passes the width is broken
    /// after the last character that fits (at least one character a line), so every character is placed.</summary>
    public static IReadOnlyList<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> Wrap(AreaArtFont font, string text, int width, bool breakWords, out bool complete)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        var lines = new List<IReadOnlyList<(int, AreaArtGlyph)>>();
        complete = true;
        foreach (var part in text.Split("\\n", StringSplitOptions.None))
            complete &= Lines(font, part.Replace("\\t", "     ", StringComparison.Ordinal), width, breakWords, lines);
        return lines;
    }

    private static bool Lines(AreaArtFont font, string text, int width, bool breakWords, List<IReadOnlyList<(int, AreaArtGlyph)>> lines)
    {
        for (var start = 0; start < text.Length;)
        {
            var end = Break(font, text, start, width);
            if (end < 0)
            {
                if (!breakWords) return false;
                end = LastFitting(font, text, start, width);
                // A space right after the broken word's last letter goes with it, so the next line does not start with it.
                if (end + 1 < text.Length && text[end + 1] == ' ') end++;
            }
            var fine = new List<(int FineX, AreaArtGlyph Glyph)>();
            var x = 0;
            for (var i = start; i <= end && i < text.Length; i++)
            {
                var (advance, _, glyph) = Metrics(font, text[i]);
                if (glyph is { } shown) fine.Add((x, shown));
                x += advance;
            }
            AreaArtGlyphs.Squeeze(fine, width);
            lines.Add(fine.Select(placed => AreaArtGlyphs.At(placed.FineX, placed.Glyph)).ToList());
            start = end + 1;
        }
        return true;
    }

    /// <summary>0x535C40: the index of the character a line from <paramref name="start"/> ends at (drawn with it), the text's length
    /// when the rest fits, or -1 when it does not fit and has no break.</summary>
    private static int Break(AreaArtFont font, string text, int start, int width)
    {
        var x = 0;
        var candidate = -1;
        for (var i = start; i < text.Length; i++)
        {
            var character = text[i];
            if (character == '\n') return i;
            var (advance, glyphWidth, _) = BreakMetrics(font, character);
            if (character == ' ') candidate = i;
            if (x + (i + 1 < text.Length ? advance : glyphWidth) > width * AreaArtGlyph.Fine) return candidate;
            x += advance;
            if (character == '-') candidate = i;
        }
        return text.Length;
    }

    /// <summary>The last character of a word broken by characters from <paramref name="start"/> whose glyph still ends inside the width;
    /// <paramref name="start"/> itself when not even one fits.</summary>
    private static int LastFitting(AreaArtFont font, string text, int start, int width)
    {
        var x = 0;
        for (var i = start; i < text.Length; i++)
        {
            var (advance, glyphWidth, _) = BreakMetrics(font, text[i]);
            if (x + glyphWidth > width * AreaArtGlyph.Fine) return Math.Max(start, i - 1);
            x += advance;
        }
        return text.Length - 1;
    }

    // ARC-UI-4283: the wrap measures with the original's glyphs (also for the HD text font), so every text breaks where it does with HD off.
    private static (int Advance, int Width, AreaArtGlyph? Glyph) BreakMetrics(AreaArtFont font, char character) =>
        character == '\t' ? (font.TabAdvanceU, font.TabWidthU, null) : font.Glyph(character, true) is { } glyph ? (glyph.AdvanceU, glyph.WidthU, glyph) : (0, 0, null);

    // ARC-UI-4283: advances and widths are in fine units (1/16 original pixel; an original glyph's are its pixels times 16).
    private static (int Advance, int Width, AreaArtGlyph? Glyph) Metrics(AreaArtFont font, char character) =>
        character == '\t' ? (font.TabAdvanceU, font.TabWidthU, null) : font.Glyph(character) is { } glyph ? (glyph.AdvanceU, glyph.WidthU, glyph) : (0, 0, null);

    /// <summary>The effective stats of a hero definition at its start, in <see cref="StatOrder"/>: its stored stats under its race and
    /// gender effects (as the session's hero owner reads them); null when the owner refuses them. ARC-UI-068: with the
    /// stat part of a chosen background's effect (<paramref name="background"/>, the background cause) too, as the new character's
    /// object carries it (BD5), and what the background number (<paramref name="number"/>) makes of the ground the new character stands on. No pre-made hero has a background of the ground (theirs are 39 to 50).</summary>
    public static IReadOnlyList<int>? StatValues(SessionHeroDefinition hero, StatEffectDefinition? background = null, int number = SessionBackgrounds.None)
    {
        ArgumentNullException.ThrowIfNull(hero);
        var races = hero.RaceEffect is null ? ImmutableDictionary<CharacterRace, StatEffectDefinition>.Empty
            : ImmutableDictionary<CharacterRace, StatEffectDefinition>.Empty.Add(hero.Race, hero.RaceEffect);
        var genders = hero.GenderEffect is null ? ImmutableDictionary<CharacterGender, StatEffectDefinition>.Empty
            : ImmutableDictionary<CharacterGender, StatEffectDefinition>.Empty.Add(hero.Gender, hero.GenderEffect);
        if (hero.Stats.Count != SessionHeroLimits.StoredStats.Length
            || CharacterStatsOwner.Create(new(hero.Race, hero.Gender, new(races, genders), CharacterStatLimits.Default)).Owner is not { } owner) return null;
        for (var index = 0; index < hero.Stats.Count; index++)
            if (owner.SetBase(SessionHeroLimits.StoredStats[index], hero.Stats[index]).Disposition == CharacterStatsDisposition.Rejected) return null;
        if (background is not null && owner.AddEffect(background, EffectCause.Background).Disposition == CharacterStatsDisposition.Rejected) return null;
        if (owner.Query(AreaCreationGround.Context(number)).Snapshot is not { } snapshot) return null;
        return [.. StatOrder.Select(number => snapshot.GetEffective(Stat(number)))];
    }

    public static bool Contains((int X, int Y, int Width, int Height) rect, double x, double y) => AreaSaveListArtLayout.Contains(rect, x, y);
}

/// <summary>
/// ARC-UI-066: what the browser draws of one pre-made hero. <see cref="DescriptionTitle"/> is null for a background story (drawn in
/// <see cref="AreaPremadeBrowserArtLayout.Description"/>) and the race text's title "Race" otherwise (the text then in
/// <see cref="AreaPremadeBrowserArtLayout.RaceText"/>). Texts are the game's bytes as characters (the art font's glyph is the byte).
/// </summary>
public sealed record AreaPremadeBrowserView(int Index, string Name, string Gender, string Race, string BackgroundName, string? DescriptionTitle,
    string Description, string StatsTitle, IReadOnlyList<string> Stats, int Portrait);

/// <summary>ARC-UI-066: the browser's art and texts read from the game folder (MainMenu.mes, stat.mes, the background texts and the
/// portrait catalogue).</summary>
public sealed record AreaPremadeBrowserArtContent(IReadOnlyDictionary<int, AreaInterfaceArtLoad> Art, MesFile? MainMenu, MesFile? Stats,
    BackgroundTable? Backgrounds, PortraitCatalogue? Portraits, string Detail)
{
    /// <summary>True when every art and text table read: the browser then shows the original look (all or nothing, as every one is in
    /// the installed game).</summary>
    public bool ArtReady => Ready(AreaPremadeBrowserArtLayout.ArtNumbers);

    /// <summary>ARC-UI-068: the same for the new-character window (its background and arrows instead of the browser's background).</summary>
    public bool NewCharacterArtReady => Ready(AreaNewCharacterArtLayout.ArtNumbers);

    /// <summary>ARC-UI-069: the opening shop's strips and buttons read (the shop draws no text of its own).</summary>
    public bool ShopArtReady => AreaShopArtLayout.ArtNumbers.All(number => Art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready
        && load.Frames.Count > 0);

    private bool Ready(IReadOnlyList<int> numbers) => numbers.All(number => Art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready
        && load.Frames.Count > 0) && MainMenu is not null && Stats is not null && Backgrounds is not null;

    /// <summary>Every art either character window draws (ARC-UI-068: one read serves both; ARC-UI-069: and the opening shop; ARC-UI-3120: and the message window of the editor and the shop).</summary>
    public static IReadOnlyList<int> AllArtNumbers { get; } =
        [.. AreaPremadeBrowserArtLayout.ArtNumbers.Union(AreaNewCharacterArtLayout.ArtNumbers).Union(AreaShopArtLayout.ArtNumbers).Union(AreaMessageLayout.MenuArtNumbers)];

    public AreaArtFont? TextFont => ArtReady || NewCharacterArtReady ? new(Art[AreaPremadeBrowserArtLayout.TextFontArt].Frames) : null;
    public AreaArtFont? NameFont => ArtReady || NewCharacterArtReady ? new(Art[AreaPremadeBrowserArtLayout.NameFontArt].Frames) : null;

    public static AreaPremadeBrowserArtContent Empty(string reason) => new(new Dictionary<int, AreaInterfaceArtLoad>(), null, null, null, null, reason);

    /// <summary>Reads the art and the tables from the game folder of <paramref name="modulePath"/>; failures are reported, never
    /// thrown. The frame limit is raised to 256 for the fonts' 225 frames.</summary>
    public static AreaPremadeBrowserArtContent Load(string modulePath)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) return Empty($"not read ({found.Status} {found.Detail})");
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return Empty($"not read (content stack {opened.Status})");
        using var stack = opened.Stack!;
        var art = AreaInterfaceArt.Load(stack, AllArtNumbers, new AreaInterfaceArtLimits(MaxFrames: 256));
        var failed = art.Values.Where(load => load.Status != AreaInterfaceArtStatus.Ready).Select(load => $"{load.Number} {load.Status} {load.Detail}").ToList();
        var menu = AreaStartingHero.Table(stack, AreaMainMenuTexts.MainMenuPath, ContentLoadPhase.GameStart, required: true, out var menuDetail);
        var stats = AreaStartingHero.Table(stack, AreaLevelTexts.StatPath, ContentLoadPhase.GameStart, required: true, out var statDetail);
        var backgrounds = BackgroundTable.Load(stack);
        var portraits = PortraitCatalogue.Load(stack);
        var tables = new[] { menuDetail, statDetail, backgrounds.Table is null ? $"backgrounds {backgrounds.Status} {backgrounds.File}" : null,
            portraits.Catalogue is null ? $"portraits {portraits.Status} {portraits.File}" : null }.Where(detail => detail is not null);
        return new(art, menu, stats, backgrounds.Table, portraits.Catalogue,
            $"art {art.Count - failed.Count}/{art.Count} read{(failed.Count == 0 ? "" : " (" + string.Join("; ", failed) + ")")}"
            + string.Concat(tables.Select(detail => "; " + detail)));
    }

    /// <summary>The large image of portrait <paramref name="id"/> from the game folder of <paramref name="modulePath"/>.</summary>
    public AreaPortraitFile Portrait(string modulePath, int id)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) return new(id, AreaPortraitStatus.NotRead, null, null, $"{found.Status} {found.Detail}");
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return new(id, AreaPortraitStatus.NotRead, null, null, $"content stack {opened.Status}");
        using var stack = opened.Stack!;
        return AreaPortraits.Load(stack, Portraits, [id], AreaPremadeBrowserArtLayout.PortraitSize)[id];
    }

    /// <summary>The browsed hero's view from its load, or null when the load or the tables are not ready.</summary>
    public AreaPremadeBrowserView? View(int index, AreaHeroLoad load)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (!ArtReady || load is not { Status: AreaHeroStatus.Ready, Definition: { } definition, Read.Hero: { } hero }) return null;
        if (AreaPremadeBrowserArtLayout.StatValues(definition) is not { } values) return null;
        var description = Backgrounds!.Text(hero.BackgroundDescription);
        var story = hero.BackgroundDescription > AreaPremadeBrowserArtLayout.DefaultDescription && description.Status != BackgroundTextStatus.Missing;
        var stats = AreaPremadeBrowserArtLayout.StatOrder.Select((number, slot) =>
            $"{Text(Stats, AreaPremadeBrowserArtLayout.StatLabelBase + number)}: {values[slot]}").ToArray();
        return new(index, Latin1(hero.PlayerName.ToArray()), Text(MainMenu, AreaPremadeBrowserArtLayout.GenderNameBase + hero.Gender),
            Text(MainMenu, AreaPremadeBrowserArtLayout.RaceNameBase + hero.Race), Latin1(description.Name.Span),
            story ? null : Text(MainMenu, AreaPremadeBrowserArtLayout.RaceTitleMessage),
            story ? Latin1(description.Body.Span) : Text(MainMenu, AreaPremadeBrowserArtLayout.RaceTextBase + 2 * hero.Race + hero.Gender),
            Text(MainMenu, AreaPremadeBrowserArtLayout.StatsTitleMessage), stats, hero.Portrait);
    }

    /// <summary>
    /// ARC-UI-068: the new-character window's view of <paramref name="creation"/>, or null when the art or the tables are not ready or the
    /// character cannot be made. The character draw (MW18–MW20) of the window's object: its gender, race and portrait; the background's
    /// name and story by the description number the last background press set (none: the prototype's, 0, which reads 1000; MW19); its stats under its
    /// race, gender and that background's effect; the name field's text in the name's place (MW29).
    /// </summary>
    public AreaNewCharacterView? NewCharacterView(AreaNewCharacter creation)
    {
        ArgumentNullException.ThrowIfNull(creation);
        if (!NewCharacterArtReady || creation.Hero(out _) is not { Definition: { } definition }) return null;
        var background = creation.Chosen is { } chosen ? AreaStartingHero.StatEffect(creation.Generic.Effects?.Invoke(chosen.Effect)) : null;
        if (AreaPremadeBrowserArtLayout.StatValues(definition, background, creation.Background) is not { } values) return null;
        // The object's field 0x102: the last background press's number, else the generic prototype's (0 installed).
        var number = creation.Chosen?.Description ?? definition.BackgroundDescription;
        var description = Backgrounds!.Text(number);
        var story = number > AreaPremadeBrowserArtLayout.DefaultDescription && description.Status != BackgroundTextStatus.Missing;
        var (race, gender) = ((int)creation.Race, creation.Gender == CharacterGender.Female ? 0 : 1);
        var raceTitle = Text(MainMenu, AreaPremadeBrowserArtLayout.RaceTitleMessage);
        var raceText = Text(MainMenu, AreaPremadeBrowserArtLayout.RaceTextBase + 2 * race + gender);
        var stats = AreaPremadeBrowserArtLayout.StatOrder.Select((stat, slot) =>
            $"{Text(Stats, AreaPremadeBrowserArtLayout.StatLabelBase + stat)}: {values[slot]}").ToArray();
        var character = new AreaPremadeBrowserView(-1, Latin1(creation.Name.AsSpan()), Text(MainMenu, AreaPremadeBrowserArtLayout.GenderNameBase + gender),
            Text(MainMenu, AreaPremadeBrowserArtLayout.RaceNameBase + race), Latin1(description.Name.Span), story ? null : raceTitle,
            story ? Latin1(description.Body.Span) : raceText, Text(MainMenu, AreaPremadeBrowserArtLayout.StatsTitleMessage), stats, creation.Portrait);
        return new(character, creation.TypingName, Text(MainMenu, AreaNewCharacterArtLayout.GenderTextBase + gender), raceTitle, raceText);
    }

    /// <summary>A message's bytes as characters, or "" when the table lacks it (the original draws its "Error! Missing line" text, F0).</summary>
    private static string Text(MesFile? table, int number) => table?.Find(number) is { } message ? Latin1(message.Bytes.Span) : "";

    private static string Latin1(ReadOnlySpan<byte> bytes) => System.Text.Encoding.Latin1.GetString(bytes);
}
