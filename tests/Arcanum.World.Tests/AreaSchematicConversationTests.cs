using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-TECHNOLOGY-006: the AREA conversation host's schematic port for the dialog action SU (ledger NC1–NC2). Synthetic content:
/// the invented SCR of <see cref="AreaReactionConversationTests"/> and an invented DLG whose reply carries SU.</summary>
[TestClass]
public sealed class AreaSchematicConversationTests
{
    private const string Dialog = "{1}{Shall I build it?}{}{}{}{}{}" + "{2}{Build it.}{}{1}{}{0}{su}";

    [TestMethod]
    public void Su_ends_the_talk_and_names_the_speaker_as_crafter_once()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var talk = f.Host.Begin(f.Speaker).Conversation!;
        Assert.IsNull(f.Host.SchematicCrafter);
        Assert.AreEqual(DialogOptionTransition.Schematics, talk.Options[0].Transition);
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual(DialogEndKind.SchematicWindow, talk.End!.Kind);
        Assert.AreEqual(f.Entity, f.Host.TakeSchematicCrafter());
        Assert.IsNull(f.Host.TakeSchematicCrafter(), "taken once");
        Assert.IsTrue(f.Host.EndReaction());
    }

    [TestMethod]
    public void Su_for_a_dead_speaker_or_hero_is_rejected()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var talk = f.Host.Begin(f.Speaker).Conversation!;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(f.Entity, new(), LifeState.Unharmed)).Disposition);
        talk.Select(talk.Options[0].Token);
        Assert.AreEqual(DialogConversationFailureKind.CommandRejected, talk.Failure!.Kind, "the original's open refuses a dead crafter");
        Assert.IsNull(f.Host.SchematicCrafter);
    }

    // ARC-WORLD-4665: the open (0x56D130) asks the dead test 0x45D8D0, so a crafter whose maximum is under its damage with no death (no mark) is
    // refused; the session builds its life through the host's target (here an invented one: damage 500 over the default facts' maximum).
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void Su_for_a_speaker_whose_maximum_is_under_its_damage_is_rejected(RuleMode rules)
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog, rules: rules);
        Assert.AreEqual(rules, f.Session.Rules.Mode);
        // The life falls while the talk is open (a speaker dead at its start runs no dialog point 9, 0x4449B0).
        var talk = f.Host.Begin(f.Speaker).Conversation!;
        f.Session.NpcLifeTarget = entity => entity == f.Entity ? SessionLifeTarget.Critter(f.Entity, new(), new LifeState(500, 0, 0, LifeConditions.None, 0)) : null;
        Assert.IsFalse(f.Session.QueryNpcDead(f.Entity), "no death ran, so no mark");
        Assert.IsTrue(f.Session.QueryNpcDeadByLife(f.Entity), "dead by its life");
        talk.Select(talk.Options[0].Token);
        Assert.AreEqual(DialogConversationFailureKind.CommandRejected, talk.Failure!.Kind);
        Assert.IsNull(f.Host.SchematicCrafter);
    }
}
