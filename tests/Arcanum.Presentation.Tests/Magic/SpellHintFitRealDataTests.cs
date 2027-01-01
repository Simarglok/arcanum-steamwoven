using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): in the original's fonts the name of each of the eighty spells and what the hint tells of it stand on one line of the message window, at every aptitude.</summary>
[TestClass]
public sealed class SpellHintFitRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_name_and_the_amount_of_every_spell_share_the_titles_line()
    {
        const int line = 291, gap = 6;
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check of the hint's line; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Data!;
        var rules = MesFile.Parse(stack.Read(ContentPhase.Candidate(stack.Resolve("rules/effect.mes"), ContentLoadPhase.GameStart)!).Bytes!).File!;
        var art = AreaInterfaceArt.Load(stack, AreaTextFontLayout.RequiredArtNumbers, new AreaInterfaceArtLimits(MaxFrames: 256));
        int Width(int font, string text) => new AreaArtFont(art[font].Frames, allowHd: false).Measure(text).Width;
        var (wide, told) = (new List<string>(), new List<string>());
        foreach (var data in spells.Records.Records.Take(SpellRecord.CollegeSpells))
            for (var aptitude = -100; aptitude <= 100; aptitude++)
            {
                var amount = SpellAmountText.Headline(SpellAmountForecast.Of(SessionSpellRecords.Translate(data), new(new("mage", SpellObjectFacts.PcType, aptitude), new(true, 0, SpellBookRules.NoMastery),
                    number => EffectRules.ReadLoaded(rules, null, number) is { } rule ? SessionEffectDefinition.FromRule(rule) : null), GameDifficulty.Normal));
                if (amount.Length == 0) break;
                var free = line - Width(AreaTextFontLayout.TitleArt, spells.Texts.Name(data.Number)!) - Width(AreaTextFontLayout.TextArt, amount);
                if (aptitude == 34) told.Add($"{data.Number} {amount} [{free}]");
                if (free < gap) { wide.Add($"{data.Number} at {aptitude}: '{amount}' {free}"); break; }
            }
        Console.WriteLine(string.Join("\n", told));
        Assert.IsEmpty(wide, string.Join("; ", wide));
        Assert.IsGreaterThan(30, told.Count);
        // An item casts records beyond the colleges, which have a name and no description.
        var labels = AreaGameBarTexts.Project("test");
        for (var spell = SpellRecord.CollegeSpells; spell < SpellRecord.Count; spell++) Assert.AreEqual("", AreaHoverDescriptions.SpellHint(spell, null, spells, labels).Detail);
    }
}
