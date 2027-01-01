using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The cost of a spell in every place that tells it, held against what the cast takes (<see cref="SpellPrice.Cast"/>, which <c>SessionSpellForecastTests</c> holds against a real cast). Names and costs are invented.</summary>
[TestClass]
public sealed class ToldSpellCostTests
{
    private const int Spell = 15, College = 3, Cost = 5;

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.ASCII.GetBytes(text)).File!;

    private static SpellData Data()
    {
        var list = new StringBuilder();
        for (var spell = 0; spell < SpellRecord.Count; spell++)
            list.Append($"{{{SpellRecordTable.FirstMessage(spell)}}}{{AoE: Tgt_Self}}\n{{{SpellRecordTable.FirstMessage(spell) + 1}}}{{{(spell == Spell ? $"Cost: {Cost}, Maintain: (1@10)" : "")}}}\n");
        var load = SpellData.Create(Mes(string.Concat(Enumerable.Range(10, 25).Select(n => $"{{{n}}}{{type {n}}}\n"))), Mes(string.Concat(Enumerable.Range(0, SpellRecord.Count).Select(n => $"{{{n}}}{{Spell {n}}}\n"))),
            Mes(list.ToString()), SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original);
        Assert.AreEqual(SpellDataStatus.Read, load.Status, $"{load.Refusal}");
        return load.Data!;
    }

    private static GameSessionOwner Hero(CharacterRace race, bool mastered)
    {
        int[] stats = [8, 8, 8, 8, 8, 8, 18, 8, 0, 0];
        var hero = new SessionHeroDefinition(16089, race, CharacterGender.Male, stats, 15, 10, 0, null, null, 385, []);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var session = AreaTransitionCoordinator.CreateSession(Arcanum.World.Tests.ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner!;
        session.OpenHeroEditor();
        for (var rank = 0; rank < 5; rank++) Assert.IsTrue(AreaSpellsPage.Learn(session, College, null).Changed, $"rank {rank + 1}");
        if (mastered) Assert.AreEqual(GameSessionFailure.None, session.MasterHeroCollege(session.Version, College).Failure);
        session.CloseHeroEditor();
        return session;
    }

    [TestMethod]
    [DataRow(CharacterRace.Human, false, 5, 5)]
    [DataRow(CharacterRace.Dwarf, false, 10, 10)]
    [DataRow(CharacterRace.Human, true, 3, 2)]
    [DataRow(CharacterRace.Dwarf, true, 6, 5)]
    public void Every_place_tells_what_the_cast_takes_and_the_originals_number_under_its_rules(CharacterRace race, bool mastered, int taken, int original)
    {
        var data = Data();
        using var session = Hero(race, mastered);
        var paid = SessionSpellCaster.ForecastAmounts(session, SessionSpellRecords.Translate(data.Records[Spell]), null)!.Price.Cast;
        Assert.AreEqual(taken, paid, "what BEGIN charges");
        Told(paid);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.SelectRules(RuleMode.Original));
        Told(original);

        void Told(int cost)
        {
            var mode = session.Rules.Mode;
            var row = AreaHoverDescriptions.SpellRow(session, data, Spell)!;
            Assert.AreEqual((int?)cost, row.Cost, $"{mode}: the sheet's page, the editor's and the quick slots' of the gamepad");
            Assert.AreEqual((int?)cost, AreaSpellCasting.Known(session, data).Single(one => one.Spell == Spell).Cost, $"{mode}: the pane of spells");
            StringAssert.Contains(AreaHoverDescriptions.SpellHint(Spell, row, data, AreaGameBarTexts.Project("test")).Value, $": {cost}  (", $"{mode}: the hint");
            var ranks = session.QueryHeroSpellBook()!.Ranks;
            var companion = AreaSpellsPage.BuildFor(data, College, ranks, mastered ? College : -1, race, AutoLevelRules.DefaultSpellWillpower, null, 0, session.Rules.Interface.MasteredSpellCostToldShort);
            Assert.AreEqual((int?)cost, companion.Spells[0].Cost, $"{mode}: a companion's page");
        }
    }
}
