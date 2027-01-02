using System.Globalization;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// What an attribute moves: the values that follow from it, now and with one point more, and what the panel tells of it: the skills that lean on it, how far it lets them go, and what it opens next. Every number is a rule of the
/// game (<see cref="CharacterStatsSnapshot.DerivedFrom"/>, <see cref="SkillRules.KeyStatCap"/>, <see cref="AutoLevelRules"/>, <see cref="MaintainBarRules"/>); only the words are the pad's.
/// </summary>
public static class PadAttributeWords
{
    /// <summary>What a point given to health or fatigue adds to the most of it (0x43D5A0, 0x45D670).</summary>
    public const int PoolPoint = 4;
    private const int MostOpened = 4, Colleges = 16;

    /// <summary>The attribute each of the eight values of the sheet follows from, in their order there.</summary>
    public static IReadOnlyList<CharacterStat> Sources { get; } =
    [
        CharacterStat.Strength, CharacterStat.Strength, CharacterStat.Dexterity, CharacterStat.Dexterity, CharacterStat.Constitution, CharacterStat.Constitution, CharacterStat.Beauty, CharacterStat.Charisma,
    ];

    private static readonly CharacterStat[] Derived =
    [
        CharacterStat.CarryWeight, CharacterStat.DamageBonus, CharacterStat.AcAdjustment, CharacterStat.Speed, CharacterStat.HealRate, CharacterStat.PoisonRecovery, CharacterStat.ReactionModifier, CharacterStat.MaxFollowers,
    ];

    /// <summary>A value of the sheet as the page writes it: what is added to something else has its sign.</summary>
    public static string Shown(int derived, int value) => (Derived[derived] is CharacterStat.DamageBonus or CharacterStat.AcAdjustment or CharacterStat.ReactionModifier && value > 0 ? "+" : "") + value.ToString(CultureInfo.InvariantCulture);

    /// <summary>What a line of the sheet says with one point more on an attribute; null when it stays, or when the point cannot be given now.</summary>
    /// <param name="stat">The line of the attribute.</param>
    public static string? Then(PadCharacterSheet sheet, string stat, string line)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(line);
        if (sheet.Lines.FirstOrDefault(one => one.Id == stat) is not { More.Changed: true, Points.Row: var index } || sheet.Stats.Rows[index] is not { Stat: { } moved, Effective: var now }) return null;
        if (line is "stat 0" or "stat 1")
        {
            var (health, view) = (line == "stat 0", sheet.View);
            var more = moved == CharacterStat.Willpower ? 1 : moved == (health ? CharacterStat.Strength : CharacterStat.Constitution) ? 2 : 0;
            return more == 0 ? null : health ? $"{view.HitPoints + more}/{view.MaxHitPoints + more}" : $"{view.Fatigue + more}/{view.MaxFatigue + more}";
        }
        if (!line.StartsWith("derived ", StringComparison.Ordinal) || !int.TryParse(line.AsSpan(8), out var derived) || Sources[derived] != moved) return null;
        var change = Of(derived, now + 1) - Of(derived, now);
        return change == 0 ? null : Shown(derived, sheet.View.Secondary[derived].Value + change);
    }

    /// <summary>The line follows from this attribute, whether a point can be given or not.</summary>
    public static bool Follows(PadCharacterSheet sheet, string stat, string line)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(line);
        if (sheet.Lines.FirstOrDefault(one => one.Id == stat) is not { Points.Row: var index } || sheet.Stats.Rows[index].Stat is not { } moved) return false;
        return line switch
        {
            "stat 0" => moved is CharacterStat.Strength or CharacterStat.Willpower, "stat 1" => moved is CharacterStat.Constitution or CharacterStat.Willpower,
            _ => line.StartsWith("derived ", StringComparison.Ordinal) && int.TryParse(line.AsSpan(8), out var derived) && Sources[derived] == moved,
        };
    }

    private static int Of(int derived, int value) => CharacterStatsSnapshot.DerivedFrom(Derived[derived], value);

    /// <summary>What the panel says of an attribute beside its text.</summary>
    /// <param name="college">The page of a college; null when it has none.</param>
    public static IReadOnlyList<PadSheetNote> Of(PadCharacterSheet sheet, PadSheetLine line, Func<int, AreaSpellsPageView?> college)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(college);
        if (line.Points is not { Page: AreaSheetPage.Stat, Row: var index } || sheet.Stats.Rows[index] is not { Stat: { } stat, Effective: var now }) return [];
        var (notes, opens, free) = (new List<PadSheetNote>(), new List<(int Need, string Name)>(), line.More is { Changed: true });
        AreaSkillRow[] mine = [.. sheet.Skills.Rows.Where(row => row.KeyStat == stat)];
        if (mine.Length > 0)
        {
            notes.Add(new("Skills that lean on it", Strong: true));
            notes.Add(new(string.Join(", ", mine.Select(row => row.Name)), Ink: PadPicture.Dim));
            Gate("They go to level", SkillRules.KeyStatCap);
            opens.AddRange(mine.Where(row => row.NextPointKeyStat > now).Select(row => (row.NextPointKeyStat, $"{row.Name} {SkillRules.LevelPerPoint * (row.Points + 1)}")));
        }
        if (stat == CharacterStat.Intelligence)
        {
            Gate("Crafts go to degree", value => Enumerable.Range(0, TechDegreeRules.MaxDegree + 1).Last(degree => degree == 0 || AutoLevelRules.DegreeMinimumIntelligence(degree) <= value));
            Gate("Active spells at most", MaintainBarRules.OpenSlots);
        }
        if (stat == CharacterStat.Willpower)
            opens.AddRange(Enumerable.Range(0, Colleges).Select(college).Where(page => page is not null && page.Rank < page.Spells.Count).Select(page => page!.Spells[page.Rank])
                .Where(spell => spell.MinimumLevel <= sheet.View.Level && spell.MinimumWillpower > now).Select(spell => (spell.MinimumWillpower, spell.Name)));
        if (opens.Count > 0)
        {
            var need = opens.Min(one => one.Need);
            string[] names = [.. opens.Where(one => one.Need == need).Select(one => one.Name)];
            notes.Add(new($"{line.Title} {need} opens", Strong: true));
            notes.Add(new(string.Join(", ", names.Take(MostOpened)) + (names.Length > MostOpened ? $" and {names.Length - MostOpened} more" : ""), Ink: need == now + 1 && free ? PadPicture.Taken : PadPicture.Dim));
        }
        return notes;

        // How far it goes now, and with which value of the attribute it goes further.
        void Gate(string words, Func<int, int> most)
        {
            var (here, next) = (most(now), Enumerable.Range(now + 1, Math.Max(0, 20 - now)).FirstOrDefault(value => most(value) > most(now)));
            var soon = free && next == now + 1;
            notes.Add(new(words, $"{here}", soon ? $"{most(next)}" : null));
            if (next > 0 && !soon) notes.Add(new($"{most(next)} from {line.Title} {next}", Ink: PadPicture.Dim));
        }
    }
}
