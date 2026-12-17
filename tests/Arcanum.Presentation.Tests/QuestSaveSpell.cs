using Arcanum.Data.Magic;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-DEV-4423: the set-up the save scenarios share with the windowed smokes' <c>StartMaintainedSpellForSmoke</c>.</summary>
internal static class QuestSaveSpell
{
    /// <summary>The first maintained college spell the hero can start at themself (from the data, no spell named), at once and holding a slot of the maintain bar; its run.</summary>
    public static int Start(QuestWorld world)
    {
        var caster = world.Caster ?? throw new InvalidOperationException("QUEST_NO_CAST_HOST");
        var session = world.Session;
        foreach (var record in world.AimLive.Records!.Where(r => r.Run is { MaintainPeriod: > 0, Technology: false } && r.Data.Number < SpellRecord.CollegeSpells && r.Data.Enabled
            && HotkeyBarRules.SpellIcon(r.Data.Number) is not null && !r.Of(SpellRunAction.Begin).Any(c => c.Type == SpellComponentType.Damage)))
        {
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = 1000 });
            var attempt = caster.CastAt(SessionSpellCaster.Hero, record.Data.Number, SessionSpellCaster.Hero, SpellLocation.None);
            if (attempt is not { Outcome: SpellCastAttemptOutcome.Started, RunId: { } id }) continue;
            caster.Release(id);
            if (session.QueryMaintainBar().SlotOf(id) is not null) return id;
            if (session.QuerySpellRuns()[id] is not null) caster.Act(new(SessionSpellRunActionKind.ForceEnd, id));
        }
        Assert.Fail("no maintained spell took a slot of the maintain bar");
        return 0;
    }
}
