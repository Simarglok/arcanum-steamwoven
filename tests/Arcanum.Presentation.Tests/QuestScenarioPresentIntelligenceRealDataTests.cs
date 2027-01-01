using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in ARC-SCRIPT-6927 (<c>DAT_ROOT</c>, the game folder): installed dialog 1066 offers its reply 820, which asks for intelligence 12, to a hero whose intelligence rose from 8 to 12 after the talk host was made, and no
/// more when it fell back. Identifiers only.</summary>
[TestClass]
public sealed class QuestScenarioPresentIntelligenceRealDataTests
{
    private const int Script = 1066, Reply = 820;

    [TestMethod, TestCategory("RealData")]
    public void Reply_820_of_dialog_1066_follows_the_present_intelligence()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        var document = data.Content!.Dialog(Script, DataFixProfile.Steamwoven).Document!;
        Assert.IsTrue(document.TryGetRecord(Reply, out _));
        var node = document.Records.Where(record => record.Id < Reply && record.Role == DlgRecordRole.Npc).MaxBy(record => record.Id)!;
        using var stage = new DialogStage(Script, data, _ => { });
        bool Offered() { var talk = stage.Begin(document, node.Id); Assert.IsNull(talk.Failure); return talk.Options.Any(option => option.ResponseId.Value == Reply); }
        void Change(int by) => Assert.AreEqual(GameSessionDisposition.Changed, stage.Session.AddHeroEffect(stage.Session.Version,
            new SessionEffectDefinition(160 + by, [new(EffectAttributeKind.Stat, (int)CharacterStat.Intelligence, EffectChangeOperator.Add, by)]), EffectCause.Spell).Disposition);
        Assert.AreEqual(8, stage.Host.Pc.Intelligence);
        Assert.IsFalse(Offered(), "8");
        Change(4);
        Assert.IsTrue(Offered(), "12");
        Change(-1);
        Assert.IsFalse(Offered(), "11");
    }
}
