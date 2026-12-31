using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The light and the glow of a creature whose first cell is outside the shown window (<see cref="AreaOutsideLights"/>): they are here once it has a body here, stand where it stands, and one that stays outside gives none. Invented rows.
/// </summary>
[TestClass]
public sealed class AreaOutsideLightsTests
{
    private const int WispPrototype = 28472;

    private static AreaObjectRecord Lit(AreaObjectRecord row, AreaScope scope) => row with
    {
        Scope = scope, PrototypeNumber = WispPrototype,
        EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot is < 12 or > 14), AreaAiHostRebindTests.Field(12, 0), AreaAiHostRebindTests.Field(13, 0x90080000), AreaAiHostRebindTests.Field(14, 0xA7583A)],
    };

    private static AreaAiNpc Npc(string entity, AreaObjectRecord row) => new(entity, row, new((int)row.WorldX!.Value, (int)row.WorldY!.Value));

    [TestMethod]
    public void The_light_of_one_that_came_in_is_here_once_and_moves_with_it()
    {
        using var f = AreaAiHostRebindTests.Open();
        var (a, b) = (Npc(f.A, Lit(f.RowA, AreaScope.Context)), Npc(f.B, Lit(f.RowB, AreaScope.Context)));
        IReadOnlyList<AreaAiNpc> scene = [a, b];
        var (lit, dark) = AreaOutsideLights.Part(scene, [a.Row], null, _ => false);
        CollectionAssert.AreEqual(new[] { a }, lit.ToArray());
        CollectionAssert.AreEqual(new[] { f.B }, dark.ToArray(), "the other one stays outside");
        var light = AreaCritterLights.Visitors(scene, scene, [], [], [], lit).Single();
        Assert.IsFalse(light.Lies, "the mover's pose stands it, dead or alive");
        Assert.AreEqual((a.Row.Key, (long)a.Origin.X, (long)a.Origin.Y), (light.Light.Object, light.Light.X, light.Light.Y));
        var stood = AreaCritterLights.Place(light.Light, new AreaCritterPose(a.Row.Key, a.Origin.X + 3, a.Origin.Y, -120, 60));
        Assert.AreEqual((a.Origin.X + 3L, (long)a.Origin.Y, light.Light.OffsetX, light.Light.OffsetY), (stood.X, stood.Y, stood.OffsetX, stood.OffsetY));
        Assert.AreEqual(0, AreaCritterLights.Visitors(scene, scene, [], [], [f.A], lit).Count, "a light the session recalculated takes its place");
        Assert.AreEqual(0, AreaCritterLights.Visitors(scene, scene, [], [], []).Count);
    }

    [TestMethod]
    public void One_that_stays_outside_or_is_gone_or_is_the_windows_own_is_not_among_them()
    {
        using var f = AreaAiHostRebindTests.Open();
        var (own, ring) = (Npc(f.A, Lit(f.RowA, AreaScope.Core)), Npc(f.B, Lit(f.RowB, AreaScope.Context)));
        var (lit, dark) = AreaOutsideLights.Part([own, ring], [], null, _ => false);
        Assert.AreEqual(0, lit.Count);
        CollectionAssert.AreEqual(new[] { f.B }, dark.ToArray());
        (lit, dark) = AreaOutsideLights.Part([own, ring], [ring.Row], null, entity => entity == f.B);
        Assert.AreEqual(0, lit.Count, "destroyed or switched off");
        CollectionAssert.AreEqual(new[] { f.B }, dark.ToArray(), "its recalculated light goes too");
        (lit, dark) = AreaOutsideLights.Part([own], [], null, _ => false);
        Assert.AreEqual((0, 0), (lit.Count, dark.Count));
    }

    [TestMethod]
    public void The_glow_of_one_that_came_in_is_here_once()
    {
        using var f = AreaAiHostRebindTests.Open();
        var (own, ring) = (Lit(f.RowA, AreaScope.Core), Lit(f.RowB, AreaScope.Context));
        CollectionAssert.AreEqual(new[] { own.Key }, AreaWispGlows.Rows([own, ring], AreaOutsideLights.Rows([], null)).Select(one => one.Row.Key).ToArray(), "one that stays outside");
        CollectionAssert.AreEqual(new[] { own.Key, ring.Key }, AreaWispGlows.Rows([own, ring], AreaOutsideLights.Rows([ring, ring, own], null)).Select(one => one.Row.Key).ToArray());
        Assert.AreEqual(1, AreaWispGlows.Rows([own], [ring with { PrototypeNumber = 28470 }]).Count, "no wisp");
    }
}
