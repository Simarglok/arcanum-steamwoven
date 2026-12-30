using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What the hero's throw is launched at (ARC-COMBAT-6465, ledger R6465-1 to R6465-3): the line's blocker comes before the pressed object, a critter there leaves no object to hit, and a press on a clear tile names none. Synthetic rows on invented cells.</summary>
[TestClass]
public sealed class AreaHeroThrowThingTests
{
    private static readonly CellCoord Hero = AreaAiHostRebindTests.HeroCell, Between = new(Hero.X + 2, Hero.Y), Far = new(Hero.X + 4, Hero.Y);

    public class ThingLive : DispatchProxy
    {
        internal GameSessionOwner Session = null!;
        internal AreaCombatHost Combat = null!;
        internal AreaObjectRecord[] Rows = [];
        internal AreaLineOfFire Line = null!;
        internal AreaObjectTargets Objects = null!;
        internal AreaSpellCastMap? Casts;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Session" => Session, "get_Combat" => Combat, "get_Rows" => Rows, "get_Map" => 1, "HeroLineOfFire" => Line, "get_ObjectTargets" => Objects, "get_CastMap" => Casts,
            _ => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null,
        };
    }

    private static AreaFieldValue None(int slot, AreaPresence presence) => new(slot, presence, AreaValueOrigin.Instance, null, [], null);

    // A scenery with ten hit points, or a wall piece whose art is given.
    private static AreaObjectRecord Row(int type, char id, CellCoord cell, long art = 0) =>
        new(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, id, id * 100L, new string(id, 64), 100), 0, type, 9999, "p", "p", "r", "s", AreaScope.Core, null, cell.X, cell.Y,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
            [
                .. new (int Slot, long Value)[] { (0, art), (18, 0), (19, 0), (21, 1), (22, 2), (25, 0), (26, 10), (27, 0), (28, 0), (29, 4), (36, 0), (38, 0), (24, -1) }.Select(f => AreaAiHostRebindTests.Field(f.Slot, f.Value)),
                None(30, AreaPresence.Array), None(31, AreaPresence.Empty),
            ], true, true, true);

    [TestMethod]
    [DataRow("none", true, AreaHeroBlockerKind.Object, 'e')]
    [DataRow("none", false, null, ' ')]
    [DataRow("thing", true, AreaHeroBlockerKind.Object, 'g')]
    [DataRow("thing", false, AreaHeroBlockerKind.Object, 'g')]
    [DataRow("wall", true, AreaHeroBlockerKind.Wall, 'f')]
    [DataRow("wall", false, AreaHeroBlockerKind.Wall, 'f')]
    [DataRow("critter", true, null, ' ')]
    public void The_lines_blocker_comes_before_the_pressed_object(string between, bool press, AreaHeroBlockerKind? kind, char id)
    {
        using var f = AreaAiHostRebindTests.Open();
        AreaObjectRecord aimed = Row(3, 'e', Far), thing = Row(3, 'g', Between), wall = Row(0, 'f', Between, 4 << 11);
        AreaObjectRecord[] rows = between switch { "thing" => [aimed, thing], "wall" => [aimed, wall], _ => [aimed] };
        var standing = new Dictionary<CellCoord, AreaObjectRecord>();
        if (between == "critter") standing[Between] = f.RowB;
        var program = DispatchProxy.Create<IProjectileLive, ThingLive>();
        var live = (ThingLive)(object)program;
        (live.Session, live.Combat, live.Rows) = (f.Session, f.Combat, rows);
        live.Objects = new(1, rows, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        live.Line = new(AreaAiHostRebindTests.Sector(0, 0), rows, new HashSet<AreaObjectKey>(), standing, _ => false, _ => false, _ => null);

        var named = new AreaProjectileFlights(program).HeroThrowThing(f.Session, Hero, Far, press ? aimed.Key : null);

        Assert.AreEqual(kind, named?.Kind);
        if (named is null) return;
        Assert.AreEqual(new string(id, 64), named.Row.Key.ObjectIdSha256);
        Assert.AreEqual((kind == AreaHeroBlockerKind.Wall, kind == AreaHeroBlockerKind.Object), (named.Thrown.Wall, named.Thrown.Target is not null));
    }
}
