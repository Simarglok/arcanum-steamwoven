using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The AI host names the decoy to the hostility and danger rules by the record's name number (0x4AB990, 0x4AABE0). Invented NPCs of the rebind tests' fixture, no original data.</summary>
[TestClass]
public sealed class AreaAiHostDecoyTests
{
    private const int NameSlot = 21, OtherName = 6400;

    private static AreaAiHostRebindTests.Fixture Open(RuleMode mode, int intelligence, int name)
    {
        var f = AreaAiHostRebindTests.Open(perceptionA: intelligence, changeB: row => row with { EffectiveFields = [.. row.EffectiveFields.Select(field => field.Slot == NameSlot ? AreaAiHostRebindTests.Field(NameSlot, name) : field)] });
        f.Session.SelectRules(mode);
        f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, new CellCoord(58, 9))]));
        return f;
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, 4, HostilityRules.DecoyName, true, TargetValidity.Valid), DataRow(RuleMode.Original, 4, HostilityRules.DecoyName, true, TargetValidity.Valid)]
    [DataRow(RuleMode.Steamwoven, 5, HostilityRules.DecoyName, true, TargetValidity.Decoy), DataRow(RuleMode.Original, 5, HostilityRules.DecoyName, true, TargetValidity.Decoy)]
    [DataRow(RuleMode.Steamwoven, 5, OtherName, false, TargetValidity.Valid), DataRow(RuleMode.Original, 5, OtherName, false, TargetValidity.Valid)]
    public void The_name_of_the_record_makes_the_decoy(RuleMode mode, int intelligence, int name, bool decoy, TargetValidity expected)
    {
        using var f = Open(mode, intelligence, name);
        var host = f.Host!;
        Assert.AreEqual((decoy, false), (host.Find(f.B)!.Decoy, host.Find(f.A)!.Decoy));
        Assert.AreEqual(expected, HostilityRules.Validate(host, f.A, f.B, f.Session.Rules.Combat));
        Assert.AreEqual(decoy && intelligence < HostilityRules.DecoyIntelligence, HostilityRules.DecoyFor(host.Find(f.A)!, host.Find(f.B)!));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void The_setter_gives_the_decoy_no_danger(RuleMode mode)
    {
        foreach (var (name, state) in new[] { (HostilityRules.DecoyName, DangerState.None), (OtherName, DangerState.Flee) })
        {
            using var f = Open(mode, 4, name);
            Assert.IsTrue(f.Host!.SpellFlee(f.B, f.A), "the setter answers");
            Assert.AreEqual(state, f.Session.QueryDanger(f.B).State, $"name {name}");
        }
    }
}
