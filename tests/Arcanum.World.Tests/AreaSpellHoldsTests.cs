using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4766: the parts of the shared hold and trait rules that need no session (the session-bound parts are the opt-in quest scenarios').</summary>
[TestClass]
public sealed class AreaSpellHoldsTests
{
    [TestMethod]
    public void No_session_means_no_hold_no_form_and_no_step_refusal()
    {
        Assert.AreEqual(default, AreaSpellHolds.Hero(null));
        Assert.AreEqual(default, AreaSpellHolds.HeroForms(null));
        Assert.IsFalse(AreaSpellHolds.HeroStepsHeld(null));
        var holds = new AreaSpellHolds();
        Assert.IsNull(holds.Take(new SpellCastEvent(SpellCastEventKind.HoldStarted, 1, Object: SessionSpellCaster.Hero), null, () => throw new InvalidOperationException(), _ => throw new InvalidOperationException()));
    }

    [TestMethod]
    public void Only_the_heros_monster_body_apply_is_told_back_and_only_its_events_are_taken()
    {
        var trait = new AreaTraitEquipment();
        Assert.IsTrue(trait.Take(new SpellCastEvent(SpellCastEventKind.TraitApplied, 1, Object: SessionSpellCaster.Hero)));
        Assert.IsFalse(trait.Take(new SpellCastEvent(SpellCastEventKind.TraitApplied, 1, Object: "npc")));
        Assert.IsFalse(trait.Take(new SpellCastEvent(SpellCastEventKind.TraitRestored, 1, Object: SessionSpellCaster.Hero)));
        var shown = 0;
        trait.Drain(null, null, null, _ => shown++, _ => { });
        Assert.AreEqual((0, "no session or inventory host"), (shown, trait.Result), "a restore without a session is given up");
    }
}
