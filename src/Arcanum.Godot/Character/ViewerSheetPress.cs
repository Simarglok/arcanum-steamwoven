using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What one press on a + or − of the character sheet did: one call of the session's point pool by the function of its page.</summary>
/// <param name="Message">The window's own line for the page.</param>
/// <param name="Stat">The primary stat of a row of the stats page: a refusal names it.</param>
/// <param name="Log">The line of the run's log.</param>
internal sealed record ViewerSheetPress(bool Changed, string Message, SessionPointResult Result, CharacterStat? Stat, string Log)
{
    /// <param name="row">The row of the page: a stat, a skill, a college or a discipline.</param>
    public static ViewerSheetPress Do(GameSessionOwner session, AreaSheetPage page, int row, bool spend, SpellData? spells)
    {
        var step = spend ? "spend" : "refund";
        switch (page)
        {
            case AreaSheetPage.Stat:
                var stat = spend ? AreaStatsPage.Spend(session, row) : AreaStatsPage.Refund(session, row);
                return Of(stat.Changed, stat.Message, stat.Result, $"ARC-UI-034 stat {step} row={row}", row >= 2 ? AreaStatsPage.StatOrder[row - 2] : null);
            case AreaSheetPage.Skill:
                var skill = spend ? AreaSkillsPage.Spend(session, row) : AreaSkillsPage.Refund(session, row);
                return Of(skill.Changed, skill.Message, skill.Result, $"ARC-UI-009 skill {step} row={row}");
            case AreaSheetPage.Tech:
                var tech = spend ? AreaTechPage.Spend(session, row) : AreaTechPage.Refund(session, row);
                return Of(tech.Changed, tech.Message, tech.Result, $"ARC-UI-076 tech {step} discipline={row}");
            default:
                var spell = spend ? AreaSpellsPage.Learn(session, row, spells) : AreaSpellsPage.Unlearn(session, row, spells);
                return Of(spell.Changed, spell.Message, spell.Result, $"ARC-MAGIC-008 spell {(spend ? "learn" : "unlearn")} college={row}");
        }
    }

    private static ViewerSheetPress Of(bool changed, string message, SessionPointResult result, string log, CharacterStat? stat = null) =>
        new(changed, message, result, stat, $"{log} changed={changed} failure={result.Failure} status={result.Change?.Status} points={result.Change?.Points}");
}
