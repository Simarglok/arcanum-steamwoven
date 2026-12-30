using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// A companion the group was built without because it was dead is named again once it lives and stands on the shown map, its home map as well as another (ARC-COMBAT-6497): the viewer then builds the group with it.
/// Over the synthetic fixture of <see cref="AreaCompanionTests"/>.
/// </summary>
[TestClass]
public sealed class RaisedHomeCompanion6497Tests
{
    private static readonly SessionMapId Home = new(1), Other = new(2);

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static SessionLifeTarget Life(string entity) => SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed);

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void One_left_out_dead_comes_back_when_it_is_raised_on_the_shown_map(int map)
    {
        var template = AreaCompanionTests.SyntheticTemplate();
        var entity = template.Entity;
        using var session = ConversationSessionFixture.Create();
        Changed(session.ForceJoinParty(session.Version, entity).Disposition);
        var shown = new SessionMapId(map);
        Changed(session.ApplyChanges(session.Version, null,
            [.. AreaCompanionPlacement.Edits(template, shown, template.HomeWorld with { X = template.HomeWorld.X + 1 }, NeighborDirection.YPlus), new(Home, AreaCompanionPlacement.MapKey(entity), shown == Home ? null : map)]).Disposition);
        bool Dead(AreaSpeaker _) => session.QueryNpcKilled(entity);
        var bodies = new AreaCompanionBodies(new AreaBodyStrideTests.Live());

        Assert.AreEqual(1, bodies.Living(session, [template], Dead).Count);
        Assert.AreEqual(0, bodies.Raised(session, shown, Dead).Count, "one that lived all the time was never left out");

        Changed(session.Kill(session.Version, Life(entity)).Disposition);
        Assert.AreEqual(0, bodies.Living(session, [template], Dead).Count);
        Assert.AreEqual(0, bodies.Raised(session, shown, Dead).Count, "still dead");

        Changed(session.Heal(session.Version, Life(entity), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        CollectionAssert.AreEqual(new[] { entity }, bodies.Raised(session, shown, Dead).ToArray());
        Assert.AreEqual(0, bodies.Raised(session, map == 1 ? Other : Home, Dead).Count, "it stands on the shown map alone");

        Assert.AreEqual(1, bodies.Living(session, [template], Dead).Count);
        Assert.AreEqual(0, bodies.Raised(session, shown, Dead).Count, "the group holds it again");
    }

    /// <summary>What the viewer and the quest kit ask each frame (ARC-AI-6675): one death and one raise each have the group built again once; a group that keeps its dead (<paramref name="filtered"/> false) is not built at every revision.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_death_and_a_raise_each_ask_for_one_new_group(bool filtered)
    {
        var (steps, template) = AreaCompanionOrderTests.Load();
        var entity = template.Entity;
        using var session = ConversationSessionFixture.Create();
        Changed(session.ForceJoinParty(session.Version, entity).Disposition);
        var grid = new AreaGridSession(steps, SimulationTime.At(0));
        bool Dead(AreaSpeaker _) => session.QueryNpcKilled(entity);
        bool Fallen(AreaCompanion c) => Dead(c.Speaker);
        var bodies = new AreaCompanionBodies(new AreaBodyStrideTests.Live());
        bool Asked() => bodies.DeathsChanged(session, Home, Fallen, filtered ? Dead : null);
        void Build()
        {
            bodies.Group?.Record(session);
            bodies.Bind(filtered ? bodies.Living(session, [template], Dead) : [template], session, grid, Home, null);
        }
        void Again() { Build(); bodies.BuiltForDeaths(session, Fallen); }
        void Revise() => Changed(session.ApplyChanges(session.Version, null, [new(Home, MapChangeKey.ForEntity(entity, "test.mark"), session.Version.Revision)]).Disposition);
        void Quiet(string when) { Assert.IsFalse(Asked(), when); Revise(); Assert.IsFalse(Asked(), when + ", at a later revision"); }

        Assert.IsFalse(Asked(), "no group yet");
        Build();
        Quiet("all live");
        for (var round = 1; round <= 2; round++)
        {
            Changed(session.Kill(session.Version, Life(entity)).Disposition);
            Assert.IsTrue(Asked(), $"it died, round {round}");
            Again();
            Assert.AreEqual(filtered ? 0 : 1, bodies.Group!.Companions.Count);
            Quiet($"built after death {round}");
            Changed(session.Heal(session.Version, Life(entity), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
            Assert.AreEqual(filtered, Asked(), $"it is raised, round {round}: only a group without it is built again");
            if (filtered) Again();
            Assert.AreEqual(1, bodies.Group.Companions.Count);
            Quiet($"after raise {round}");
        }
    }
}
