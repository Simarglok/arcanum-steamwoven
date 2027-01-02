using Arcanum.Data.Messages;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>One step of a craft or a college: a degree or a spell.</summary>
/// <param name="Needs">What it asks for, or that it is known.</param>
public sealed record PadSheetStep(string Name, string Needs, bool Known);

/// <summary>A line of the panel beside the lines: words, or a name with its value.</summary>
/// <param name="Then">What the value becomes with one point more.</param>
/// <param name="Strong">It heads what stands below it.</param>
public sealed record PadSheetNote(string Text, string Detail = "", string? Then = null, PadColour? Ink = null, bool Strong = false);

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
    public IReadOnlyList<PadSheetNote> Facts { get; init; } = [];
    /// <summary>What it is, in a few words under the title.</summary>
    public string Under { get; init; } = string.Empty;
    /// <summary>Its points now and how many there can be.</summary>
    public (int Now, int Most) Filled { get; init; }
    public IReadOnlyList<PadSheetStep> Steps { get; init; } = [];
    public PadColour? Ink { get; init; }
    /// <summary>The button of the skill pane that uses this skill.</summary>
    public SkillBarButton? Button { get; init; }
}

/// <summary>Lines under a heading, in a column of a part of the page. The heading may be empty.</summary>
public sealed record PadSheetGroup(int Part, int Column, string Heading, IReadOnlyList<PadSheetLine> Lines);

/// <summary>The pages of the hero's own sheet as the original's window shows them.</summary>
/// <param name="FloorPoints">The unspent points when the sheet opened; null while no point can be moved.</param>
public sealed record PadHeroPages(AreaCharacterSheetView View, AreaStatsPageView Stats, AreaSkillsPageView Skills, AreaTechPageView Crafts, AreaSchemesPageView? Schemes, int? FloorPoints)
{
    /// <summary>The way to the next level in thousandths; null without the data of the experience.</summary>
    public int? Progress { get; init; }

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
            ? new(view, stats, skills, crafts, AreaSchemesPage.BuildForHero(session, texts), session.QueryHeroEditorFloor()?.UnspentPoints) { Progress = session.QueryHeroExperience()?.Progress } : null;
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
    private readonly List<AreaSpellsPageView> _colleges = [];

    private PadCharacterSheet(IPadCharacterPort game, AreaCharacterSheetView view, AreaStatsPageView stats, AreaSkillsPageView skills, AreaTechPageView crafts, AreaSchemesPageView? schemes, int? floorPoints)
    {
        (_game, _floorPoints, _texts) = (game, floorPoints, game.Texts);
        (View, Schemes, Stats, Skills) = (view, schemes, stats, skills);
        Groups =
        [
            new(0, 0, "Attributes", [.. stats.Rows.Where(row => row.Stat is not null).Concat(stats.Rows.Where(row => row.Stat is null)).Select(row => Attribute(row, view))]),
            new(0, 1, "", [.. About(view)]),
            .. SkillGroups.Select((name, group) => new PadSheetGroup(1, group, name, [.. skills.Rows.Skip(group * AreaSkillsPage.RowsPerGroup).Take(AreaSkillsPage.RowsPerGroup).Select(Skill)])),
            new(0, 2, _texts.Line(7), [.. view.Secondary.Select((value, i) => Plain($"derived {i}", _texts.DerivedName(i), PadAttributeWords.Shown(i, value.Value), 118 + i) with { Under = $"It follows from {Called(PadAttributeWords.Sources[i])}", Facts = Origin(i) })]),
            new(0, 3, _texts.Line(8), [.. view.Resistances.Select((value, i) => Plain($"resistance {i}", _texts.Line(12 + i), $"{value.Value} %", 127 + i) with { Under = "Resistance" })]),
            new(2, 0, "Crafts", [.. crafts.Rows.Select(Craft)]),
            .. new[] { 0, 1 }.Select(half => new PadSheetGroup(2, 1 + half, "Colleges of magick", [.. Enumerable.Range(half * 8, 8).Select(College).OfType<PadSheetLine>()])),
        ];
    }

    public static IReadOnlyList<string> SkillGroups { get; } = ["Fighting", "Thieving", "Social", "Technical"];

    public AreaCharacterSheetView View { get; }
    public AreaStatsPageView Stats { get; }
    /// <summary>The pages of the colleges, read once with the sheet.</summary>
    public IReadOnlyList<AreaSpellsPageView> Colleges => _colleges;
    public AreaSkillsPageView Skills { get; }
    public AreaSchemesPageView? Schemes { get; }
    /// <inheritdoc cref="PadHeroPages.Progress"/>
    public int? Progress { get; private init; }
    public IReadOnlyList<PadSheetGroup> Groups { get; }
    public IEnumerable<PadSheetLine> Lines => Groups.SelectMany(group => group.Lines);

    /// <summary>The points spent since the sheet opened; 0 when no step can be taken back.</summary>
    public int Spent => _floorPoints is { } floor && Lines.Any(line => line.Bought > 0) ? Math.Max(1, floor - View.UnspentPoints) : 0;

    /// <summary>The sheet that is open; null while none is.</summary>
    public static PadCharacterSheet? Of(IPadCharacterPort game)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (game.Person is { } person) return new(game, person.View, person.Stats, person.Skills, person.Tech, AreaSchemesPage.Build(game.Texts, person.AutoLevelScheme), null);
        return game.Hero is { } hero ? new(game, hero.View, hero.Stats, hero.Skills, hero.Crafts, hero.Schemes, hero.FloorPoints) { Progress = hero.Progress } : null;
    }

    private string Called(CharacterStat stat) => Hint(AreaCharacterSheetArtLayout.RowHint(Stats.Rows.First(row => row.Stat == stat).Index), stat.ToString()).Title;

    // Where a value comes from that follows from an attribute, without and with what things and spells do to it.
    private IReadOnlyList<PadSheetNote> Origin(int derived)
    {
        var row = Stats.Rows.First(row => row.Stat == PadAttributeWords.Sources[derived]);
        return [new(Called(row.Stat!.Value), $"{row.Effective}"), .. row.Effective == row.Value ? [] : new PadSheetNote[] { new("Without things and spells", $"{row.Value}") }];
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
        int[] next = row.Index switch { 0 => [view.MaxHitPoints], 1 => [view.MaxFatigue], _ => [] };
        return Points(new($"stat {row.Index}", title, value, title, text)
        {
            Under = row.Stat is null ? string.Empty : "Attribute", Filled = row.Index switch { 0 => (view.HitPoints, view.MaxHitPoints), 1 => (view.Fatigue, view.MaxFatigue), _ => default },
            Ink = mark switch { AreaSheetMark.Raised => PadPicture.Green, AreaSheetMark.Lowered => PadPicture.Red, _ => null },
        }, AreaSheetPage.Stat, row.Index, row.Value - row.FloorValue, row.NextCost, row.Stat is null ? new("At most", $"{next[0]}", $"{next[0] + PadAttributeWords.PoolPoint}") : new("A point raises it by one"), new PadSheetNote(fact));
    }

    private IEnumerable<PadSheetLine> About(AreaCharacterSheetView view)
    {
        yield return Plain("experience", "Experience", $"{view.Experience}", 101) with { Facts = [new(_texts.Line(2), view.ToNextLevel?.ToString() ?? "?")] };
        yield return Plain("alignment", "Alignment", view.Alignment switch { > 0 => "good", < 0 => "evil", _ => "neutral" }, 102) with { Facts = [new("From -100 to 100", $"{view.Alignment}")] };
        yield return Plain("aptitude", "Aptitude", view.MagickAptitude > 0 ? $"{view.MagickAptitude} magick" : view.TechAptitude > 0 ? $"{view.TechAptitude} tech" : "0", 108);
    }

    private PadSheetLine Skill(AreaSkillRow row)
    {
        var need = AreaSkillsHover.Hint(row, _texts).Value;
        // A point that can be given now is worth no more than the attribute allows; before that the line says what comes once the attribute is raised.
        var key = Stats.Rows.First(one => one.Stat == row.KeyStat).Effective;
        var then = Math.Min(key >= row.NextPointKeyStat ? SkillRules.KeyStatCap(key) : SkillRules.MaxLevel, row.Level + SkillRules.LevelPerPoint);
        return Points(new($"skill {row.Index}", row.Name, $"{row.Level}", row.Name, row.Description ?? string.Empty)
        {
            Under = $"{SkillGroups[row.Index / AreaSkillsPage.RowsPerGroup]}, by {Called(row.KeyStat)}", Filled = (row.Points, SkillRules.MaxPoints),
            Button = Enum.GetValues<SkillBarButton>().Where(button => HotkeyBarRules.ButtonSkill((int)button) == row.Index).Select(button => (SkillBarButton?)button).FirstOrDefault(),
        }, AreaSheetPage.Skill, row.Index, row.Points - row.FloorPoints, row.NextPointKeyStat == 0 ? 0 : 1, new("Level", $"{row.Level}", $"{then}"), new PadSheetNote($"Level {row.Level} of 20{(row.TrainingName is { } training ? ", " + training : "")}"), new PadSheetNote(need));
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
        }, AreaSheetPage.Tech, row.Discipline, row.Degree - row.FloorDegree, row.Degree < most ? 1 : 0, null, new PadSheetNote($"{_texts.TechDegreeName(row.Degree)}{(row.CountingDegree < row.Degree ? "; counts as " + _texts.TechDegreeName(row.CountingDegree) : "")}"));
    }

    private PadSheetLine? College(int college)
    {
        if (_game.College(college) is not { } page) return null;
        _colleges.Add(page);
        var (tab, willpower) = (page.Colleges[college], _texts.Interface(AreaGameBarTexts.WillpowerLabel, "Minimum WP"));
        return Points(new($"college {college}", tab.Name, $"{page.Rank} of {AreaSpellsPage.Ranks}", tab.Name, Join(tab.Description, page.NextSpell is { } next ? $"{next.Name}: {next.Description}" : null))
        {
            Steps = [.. page.Spells.Select(spell => new PadSheetStep(spell.Name,
                spell.State == AreaSpellState.Known ? "known" : $"{_texts.Line(1)}: {spell.MinimumLevel}, {willpower}: {spell.MinimumWillpower}", spell.State == AreaSpellState.Known))],
        }, AreaSheetPage.Spell, college, page.Rank - page.FloorRank, page.Rank < AreaSpellsPage.Ranks ? 1 : 0, null, new PadSheetNote(tab.Mastered ? "Mastered" : ""));
    }

    private PadSheetLine Plain(string id, string name, string value, int hint) => Hint(hint, name) is var (title, text) ? new(id, name, value, title, text) : throw new InvalidOperationException();

    /// <summary>The track and index of a line in the pool of points.</summary>
    private static (AdvancementTrack Track, int Index) TrackOf(AreaSheetPage page, int row) => page switch
    {
        AreaSheetPage.Stat => AreaStatsPage.Track(row), AreaSheetPage.Skill => AreaSkillsPage.Track(row), AreaSheetPage.Tech => (AdvancementTrack.TechDiscipline, row), _ => (AdvancementTrack.College, row),
    };

    // A cost of 0 says that the line has no step more. Next: what one point more brings; null where the steps tell it.
    private PadSheetLine Points(PadSheetLine line, AreaSheetPage page, int row, int bought, int cost, PadSheetNote? next, params PadSheetNote[] facts)
    {
        facts = [.. facts.Where(fact => fact.Text.Length > 0)];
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
            Facts =
            [
                .. facts, .. most ? [] : next is null || cost != 1 ? [new($"The next step costs {cost} point{(cost == 1 ? "" : "s")}")] : next.Then is null ? [next] : new PadSheetNote[] { new("With one point more", Strong: true), next },
                .. new PadSheetNote?[]
                {
                    missing is null ? null : new(missing, Ink: PadPicture.Red), bought <= 0 ? null : new(holds is null ? $"+{bought} now, can be taken back" : $"+{bought} now", Ink: PadPicture.Taken, Strong: true), holds is null ? null : new(holds, Ink: PadPicture.Red),
                }.OfType<PadSheetNote>(),
            ],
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
