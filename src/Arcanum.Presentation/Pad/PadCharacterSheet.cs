using Arcanum.Data.Messages;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>One step of a craft or a college: a degree or a spell.</summary>
/// <param name="Needs">What it asks for, or that it is known.</param>
public sealed record PadSheetStep(string Name, string Needs, bool Known);

/// <summary>A line of the character sheet and what the panel says while it has the focus.</summary>
/// <param name="Id">Names the line for the focus.</param>
/// <param name="Title">The heading of the panel.</param>
/// <param name="Text">What the line does, in the game's words.</param>
public sealed record PadSheetLine(string Id, string Name, string Value, string Title, string Text)
{
    /// <summary>Points go on this line: its page and row there; null for a value that follows from others.</summary>
    public (AreaSheetPage Page, int Row)? Points { get; init; }
    /// <summary>The steps bought since the sheet opened.</summary>
    public int Bought { get; init; }
    /// <summary>What the rules answer to one step more and to one step back now; null where no points can be moved.</summary>
    public PointChange? More { get; init; }
    public PointChange? Less { get; init; }
    /// <summary>The value in full, what the next step costs and what is missing.</summary>
    public IReadOnlyList<string> Facts { get; init; } = [];
    public IReadOnlyList<PadSheetStep> Steps { get; init; } = [];
    public PadColour? Ink { get; init; }
    /// <summary>The button of the skill pane that uses this skill.</summary>
    public SkillBarButton? Button { get; init; }
}

/// <summary>Lines under a heading, in a column of a part of the page.</summary>
public sealed record PadSheetGroup(int Part, int Column, string Heading, IReadOnlyList<PadSheetLine> Lines);

/// <summary>The pages of the hero's own sheet as the original's window shows them.</summary>
/// <param name="FloorPoints">The unspent points when the sheet opened; null while no point can be moved.</param>
public sealed record PadHeroPages(AreaCharacterSheetView View, AreaStatsPageView Stats, AreaSkillsPageView Skills, AreaTechPageView Crafts, AreaSchemesPageView? Schemes, int? FloorPoints)
{
    /// <summary>Another value whenever the pages may have changed. The window opens and closes without a new revision, so the floor of the points belongs to it. It does not keep the session.</summary>
    public static object StampOf(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return (ObjectMark.Of(session), session.Version.Revision, session.QueryHeroEditorFloor());
    }

    /// <summary>The pages of a session's hero or of the draft of a new one; null without a hero. <paramref name="identified"/> as in <see cref="AreaCharacterSheet.Build"/>.</summary>
    public static PadHeroPages? Of(GameSessionOwner session, AreaCharacterSheetTexts texts, SkillTexts? skillTexts, Func<EquipmentSlot, bool> identified)
    {
        ArgumentNullException.ThrowIfNull(session);
        return AreaCharacterSheet.Build(session, identified).View is { } view && AreaStatsPage.Build(session) is { } stats
            && AreaSkillsPage.Build(session, skillTexts, AreaHoverIndex.TextProfile) is { } skills && AreaTechPage.Build(session) is { } crafts
            ? new(view, stats, skills, crafts, AreaSchemesPage.BuildForHero(session, texts), session.QueryHeroEditorFloor()?.UnspentPoints) : null;
    }
}

/// <summary>
/// The character sheet as lines for the pad, from the pages the original's sheet is built from. Every value, cost and refusal is the game's (<see cref="GameSessionOwner.QueryHeroPoint"/>,
/// <see cref="AreaSheetRefusals"/>); only the words between them are the pad's.
/// </summary>
public sealed class PadCharacterSheet
{
    private readonly IPadCharacterPort _game;
    private readonly int? _floorPoints;
    private readonly AreaCharacterSheetTexts _texts;

    private PadCharacterSheet(IPadCharacterPort game, AreaCharacterSheetView view, AreaStatsPageView stats, AreaSkillsPageView skills, AreaTechPageView crafts, AreaSchemesPageView? schemes, int? floorPoints)
    {
        (_game, _floorPoints, _texts) = (game, floorPoints, game.Texts);
        (View, Schemes) = (view, schemes);
        Groups =
        [
            new(0, 0, "Attributes", [.. stats.Rows.Select(row => Attribute(row, view)), .. About(view)]),
            .. new[] { "Fighting", "Thieving", "Social", "Technical" }.Select((name, group) => new PadSheetGroup(0, 1 + group / 2, name, [.. skills.Rows.Skip(group * AreaSkillsPage.RowsPerGroup).Take(AreaSkillsPage.RowsPerGroup).Select(Skill)])),
            new(0, 3, _texts.Line(7), [.. view.Secondary.Select((value, i) => Plain($"derived {i}", _texts.DerivedName(i), $"{value.Value}", 118 + i))]),
            new(0, 3, _texts.Line(8), [.. view.Resistances.Select((value, i) => Plain($"resistance {i}", _texts.Line(12 + i), $"{value.Value} %", 127 + i))]),
            new(1, 0, "Crafts", [.. crafts.Rows.Select(Craft)]),
            .. new[] { 0, 1 }.Select(half => new PadSheetGroup(1, 1 + half, "Colleges of magick", [.. Enumerable.Range(half * 8, 8).Select(College).OfType<PadSheetLine>()])),
        ];
    }

    public AreaCharacterSheetView View { get; }
    public AreaSchemesPageView? Schemes { get; }
    public IReadOnlyList<PadSheetGroup> Groups { get; }
    public IEnumerable<PadSheetLine> Lines => Groups.SelectMany(group => group.Lines);

    /// <summary>The points spent since the sheet opened; 0 when no step can be taken back.</summary>
    public int Spent => _floorPoints is { } floor && Lines.Any(line => line.Bought > 0) ? Math.Max(1, floor - View.UnspentPoints) : 0;

    /// <summary>The sheet that is open; null while none is.</summary>
    public static PadCharacterSheet? Of(IPadCharacterPort game)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (game.Person is { } person) return new(game, person.View, person.Stats, person.Skills, person.Tech, AreaSchemesPage.Build(game.Texts, person.AutoLevelScheme), null);
        return game.Hero is { } hero ? new(game, hero.View, hero.Stats, hero.Skills, hero.Crafts, hero.Schemes, hero.FloorPoints) : null;
    }

    private PadSheetLine Attribute(AreaStatRow row, AreaCharacterSheetView view)
    {
        var (title, text) = Hint(AreaCharacterSheetArtLayout.RowHint(row.Index), row.Label);
        var mark = row.Stat is null ? AreaSheetMark.None : view.Stats[row.Index - 2].Mark;
        var (value, fact) = row.Index switch
        {
            0 => ($"{view.HitPoints}/{view.MaxHitPoints}", $"{view.HitPoints} of {view.MaxHitPoints}; {row.Value} bought"),
            1 => ($"{view.Fatigue}/{view.MaxFatigue}", $"{view.Fatigue} of {view.MaxFatigue}; {row.Value} bought"),
            // The number in brackets tells what the colour does.
            _ => (mark == AreaSheetMark.None ? $"{row.Effective}" : $"{row.Effective} ({row.Value})", row.Effective == row.Value ? string.Empty : $"{row.Effective} now; {row.Value} without effects"),
        };
        return Points(new($"stat {row.Index}", title, value, title, text)
        {
            Ink = mark switch { AreaSheetMark.Raised => PadPicture.Green, AreaSheetMark.Lowered => PadPicture.Red, _ => null },
        }, AreaSheetPage.Stat, row.Index, row.Value - row.FloorValue, row.NextCost, fact);
    }

    private IEnumerable<PadSheetLine> About(AreaCharacterSheetView view)
    {
        yield return Plain("experience", "Experience", $"{view.Experience}", 101);
        yield return Plain("next level", _texts.Line(2), view.ToNextLevel?.ToString() ?? "?", 101);
        yield return Plain("alignment", "Alignment", $"{view.Alignment}", 102);
        yield return Plain("aptitude", "Aptitude", view.MagickAptitude > 0 ? $"{view.MagickAptitude} magick" : view.TechAptitude > 0 ? $"{view.TechAptitude} tech" : "0", 108);
    }

    private PadSheetLine Skill(AreaSkillRow row)
    {
        var need = AreaSkillsHover.Hint(row, _texts).Value;
        return Points(new($"skill {row.Index}", row.Name, $"{row.Level}", row.Name, row.Description ?? string.Empty)
        {
            Button = Enum.GetValues<SkillBarButton>().Where(button => HotkeyBarRules.ButtonSkill((int)button) == row.Index).Select(button => (SkillBarButton?)button).FirstOrDefault(),
        }, AreaSheetPage.Skill, row.Index, row.Points - row.FloorPoints, row.NextPointKeyStat == 0 ? 0 : 1, $"Level {row.Level} of 20{(row.TrainingName is { } training ? ", " + training : "")}", need);
    }

    private PadSheetLine Craft(AreaTechRow row)
    {
        const int most = TechDegreeRules.MaxDegree;
        var (name, next) = (_texts.TechDisciplineName(row.Discipline), row.Degree < most ? _texts.TechDegreeDescription(row.Discipline, row.Degree + 1) : string.Empty);
        var minimum = _texts.Interface(17, "Minimum IN");
        return Points(new($"craft {row.Discipline}", name, $"{row.Degree} of {most}", name, Join(_texts.TechDisciplineDescription(row.Discipline), next))
        {
            Steps = [.. Enumerable.Range(1, most).Select(degree => new PadSheetStep(string.Join(": ", new[] { _texts.TechDegreeName(degree), _texts.SchematicName(row.Discipline, degree) }.OfType<string>()),
                degree <= row.Degree ? "known" : $"{minimum}: {AutoLevelRules.DegreeMinimumIntelligence(degree)}", degree <= row.Degree))],
        }, AreaSheetPage.Tech, row.Discipline, row.Degree - row.FloorDegree, row.Degree < most ? 1 : 0, $"{_texts.TechDegreeName(row.Degree)}{(row.CountingDegree < row.Degree ? "; counts as " + _texts.TechDegreeName(row.CountingDegree) : "")}");
    }

    private PadSheetLine? College(int college)
    {
        if (_game.College(college) is not { } page) return null;
        var (tab, willpower) = (page.Colleges[college], _texts.Interface(AreaGameBarTexts.WillpowerLabel, "Minimum WP"));
        return Points(new($"college {college}", tab.Name, $"{page.Rank} of {AreaSpellsPage.Ranks}", tab.Name, Join(tab.Description, page.NextSpell is { } next ? $"{next.Name}: {next.Description}" : null))
        {
            Steps = [.. page.Spells.Select(spell => new PadSheetStep(spell.Name,
                spell.State == AreaSpellState.Known ? "known" : $"{_texts.Line(1)}: {spell.MinimumLevel}, {willpower}: {spell.MinimumWillpower}", spell.State == AreaSpellState.Known))],
        }, AreaSheetPage.Spell, college, page.Rank - page.FloorRank, page.Rank < AreaSpellsPage.Ranks ? 1 : 0, tab.Mastered ? "Mastered" : "");
    }

    private PadSheetLine Plain(string id, string name, string value, int hint) => Hint(hint, name) is var (title, text) ? new(id, name, value, title, text) : throw new InvalidOperationException();

    /// <summary>The track and index of a line in the pool of points.</summary>
    private static (AdvancementTrack Track, int Index) TrackOf(AreaSheetPage page, int row) => page switch
    {
        AreaSheetPage.Stat => AreaStatsPage.Track(row), AreaSheetPage.Skill => AreaSkillsPage.Track(row), AreaSheetPage.Tech => (AdvancementTrack.TechDiscipline, row), _ => (AdvancementTrack.College, row),
    };

    // A cost of 0 says that the line has no step more.
    private PadSheetLine Points(PadSheetLine line, AreaSheetPage page, int row, int bought, int cost, params string[] facts)
    {
        facts = [.. facts.Where(fact => fact.Length > 0)];
        var (track, index) = TrackOf(page, row);
        if (_game.Point(track, index, spend: true) is not { } more || _game.Point(track, index, spend: false) is not { } less) return line with { Points = (page, row), Facts = facts };
        if (more.Changed) cost = more.Points;
        // The rules look at the points, and at a level an effect lowers, before the maximum; a full line would name a cost or a stat to raise.
        else if (cost == 0) more = more with { Status = PointChangeStatus.AtMaximum };
        var missing = more.Changed ? null : Refusal(page, row, more, spend: true);
        var most = more.Status == PointChangeStatus.AtMaximum;
        // A step back that something else holds; that nothing was bought needs no word.
        var holds = bought > 0 && !less.Changed ? Refusal(page, row, less, spend: false) : null;
        return line with
        {
            Points = (page, row), Bought = Math.Max(0, bought), More = more, Less = less,
            Facts = [.. facts, .. new[] { most ? null : $"The next step costs {cost} point{(cost == 1 ? "" : "s")}", missing, bought > 0 ? $"+{bought} now, can be taken back" : null, holds }.OfType<string>()],
        };
    }

    // The original's message of the refused press. It has none for the last degree and the last spell but a wrong one.
    private string Refusal(AreaSheetPage page, int row, PointChange change, bool spend)
    {
        if (change.Status == PointChangeStatus.AtMaximum && page is AreaSheetPage.Tech or AreaSheetPage.Spell) return "This is the most there is";
        var words = change.Status == PointChangeStatus.NotEnoughPoints ? "Not enough points" : spend ? "It cannot be raised now" : "It cannot be taken back now";
        return AreaSheetRefusals.Message(_texts, page, spend, new(GameSessionDisposition.Rejected, GameSessionFailure.PointRefused, change, default), words,
            page == AreaSheetPage.Stat && row >= 2 ? AreaStatsPage.StatOrder[row - 2] : null) ?? words;
    }

    // A text of the pointer: its first line is the title.
    private (string Title, string Text) Hint(int id, string name) => _texts.Hint(id)?.ReplaceLineEndings("\n").Split('\n', 2) switch
    {
        [var title, var text] => (title.Trim(), text.Trim()), [var text] => (name, text.Trim()), _ => (name, string.Empty)
    };

    private static string Join(params string?[] texts) => string.Join("\n", texts.Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text!.Trim()));
}
