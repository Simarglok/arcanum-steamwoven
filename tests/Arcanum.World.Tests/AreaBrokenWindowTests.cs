using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-5758 (ledger LK12, OD8, 0x4F06E0): which art id a door or window has after a break, a map change, a load and a script's change art number. Invented portals; no original data.</summary>
[TestClass]
public sealed class AreaBrokenWindowTests
{
    private const uint Whole = 0x3000_0000u | (110u << 19) | (2u << 11), Busted = Whole | 0x200;
    private const string Window = "sector:1:7", Door = "sector:1:8";

    private static AreaPortal Portal(string entity, long x, uint art, int flags = 0) =>
        new(new(new string('a', 64), 1, AreaSourceKind.Static, null, 0, x, new string('b', 64), 1), entity, new(x, 5), new(OpenableKind.Portal, flags, 0, (int)((art >> 14) & 31)),
            new((art & 0x400) != 0, 2, 2), 10, false, []) { DataArt = art };

    private static AreaPortals Portals(uint windowArt = Whole, int flags = 0) => AreaPortals.Of(new(1), [Portal(Window, 10, windowArt, flags), Portal(Door, 20, Whole | 0x400)]);

    private static ObjectBreak? Break(GameSessionOwner session, AreaPortals portals, string entity)
    {
        var portal = portals.ByEntity(entity)!;
        return session.DamageObject(session.Version, new(portals.Map, entity, new()
        {
            Kind = DamageableObjectKind.Portal, Points = 6, Material = ObjectMaterial.Cloth, Window = !portal.Art.Door, Openable = portal.Baseline,
        }), 6).Hit?.Break;
    }

    private static uint? ArtOf(GameSessionOwner session, AreaPortals portals, string entity) =>
        portals.ChangedArts(session).TryGetValue(portals.ByEntity(entity)!.Key, out var art) ? art : null;

    [TestMethod]
    public void ABrokenWindowHasItsBustedArtAtOnceAfterAMapChangeAndAfterALoad()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var portals = Portals();
        Assert.AreEqual(0, portals.ChangedArts(session).Count, "whole: the art of the map data");
        Assert.AreEqual(ObjectBreak.WindowBusted, Break(session, portals, Window));
        Assert.AreEqual(Busted, ArtOf(session, portals, Window));
        // Another map's portals with the same entity are not touched; the map opened again builds its portals anew over the same session.
        Assert.AreEqual(0, AreaPortals.Of(new(2), [Portal(Window, 10, Whole)]).ChangedArts(session).Count);
        Assert.AreEqual(Busted, ArtOf(session, Portals(), Window), "the map opened again");
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Assert.AreEqual(Busted, ArtOf(loaded, Portals(), Window), "a save and a load");
        Assert.AreEqual(1, Portals().ChangedArts(loaded).Count, "the door beside it keeps its art");
    }

    [TestMethod]
    public void AnOpenWindowBreaksToFrameZeroAndASecondBreakChangesNothing()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var portals = Portals(Whole | (1u << 14));
        Break(session, portals, Window);
        Assert.AreEqual(Busted, ArtOf(session, portals, Window));
        Break(session, portals, Window);
        Assert.AreEqual(Busted, ArtOf(session, portals, Window));
    }

    [TestMethod]
    public void ADestroyedDoorTakesNoBustedArt()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var portals = Portals();
        Assert.AreEqual(ObjectBreak.Destroyed, Break(session, portals, Door));
        Assert.AreEqual(0, portals.ChangedArts(session).Count);
    }

    [TestMethod]
    public void AWindowTheMapDataHoldsBustedKeepsItsOwnArt()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        Assert.AreEqual(0, Portals(Busted, LockRules.BustedBit).ChangedArts(session).Count);
    }

    // Ledger AD1: change art number writes the number bits only, so the busted bit stays whichever came first.
    [TestMethod]
    public void AScriptsArtNumberAndTheBreakGiveTheSameArtInEitherOrder()
    {
        const uint other = 0x3000_0000u | (90u << 19) | (2u << 11);
        foreach (var scriptFirst in new[] { true, false })
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var portals = Portals();
            if (!scriptFirst) Break(session, portals, Window);
            session.SetObjectArt(session.Version, portals.Map, Window, other, Whole);
            Assert.AreEqual(scriptFirst ? other : other | 0x200, ArtOf(session, portals, Window));
            if (scriptFirst) Break(session, portals, Window);
            Assert.AreEqual(other | 0x200, ArtOf(session, portals, Window), $"script first {scriptFirst}");
        }
    }
}
