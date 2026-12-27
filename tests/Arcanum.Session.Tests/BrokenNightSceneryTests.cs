using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Residency;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>A broken night lamp at a load of its sector (ledger R5759-3, R6292-1 to R6292-3). Invented lamps on an invented exterior; the session's clock starts at 15:00 and the respawn comes after two days.</summary>
[TestClass]
public sealed class BrokenNightSceneryTests
{
    private const long Hour = 3_600_000;
    private static readonly CellCoord LampCell = new(10, 20);

    private static SessionObjectTarget Lamp(bool? outdoor = true, string entity = "sector:0:7") => new(Exterior, entity, new()
    {
        Kind = DamageableObjectKind.Scenery, Points = 6, Material = ObjectMaterial.Cloth, Respawning = true, RespawnDelay = -2880, Cell = LampCell, NightOutdoor = outdoor,
    });

    private static GameSessionOwner Owner(RuleMode rules)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf(), Rules = rules }).Owner!;
        Open(owner);
        return owner;
    }

    private static void Open(GameSessionOwner owner)
    {
        Assert.AreEqual(ResidencyStatus.Open, owner.OpenResidency(Exterior, []).Status);
        Assert.AreEqual(SectorsOpenStatus.Open, owner.OpenSectors(Exterior, new(16, 16), SectorCacheLimits.TryCreate(8, out var eight) == SectorCacheLimitsFailure.None ? eight : null));
    }

    private static void Touch(GameSessionOwner owner, params CellCoord[] cells) => Assert.AreEqual(GameSessionFailure.None, owner.TouchSectors(owner.Version, Exterior, cells).Failure);

    // Eight other sectors fill the cache, so the lamp's goes; then it loads again.
    private static void Reload(GameSessionOwner owner)
    {
        Touch(owner, Enumerable.Range(2, 8).Select(x => new CellCoord(x * 64, 512)).ToArray());
        Assert.IsFalse(owner.QuerySectorLoaded(Exterior, new(0, 0))!.Value);
        Touch(owner, LampCell);
    }

    private static void Advance(GameSessionOwner owner, long hours)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, hours * Hour, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        owner.ProcessEvents(new NoWorld());
    }

    private static void Break(GameSessionOwner owner, SessionObjectTarget lamp) =>
        Assert.AreEqual(ObjectBreak.SceneryRespawns, owner.DamageObject(owner.Version, lamp, 6).Hit!.Break);

    private sealed class NoWorld : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static SessionObjectCondition Condition(GameSessionOwner owner, SessionObjectTarget lamp) => owner.QueryObject(lamp).Condition;

    [TestMethod]
    public void OriginalASectorLoadByNightBringsTheBrokenLampBackAndOneByDayTakesItAway()
    {
        using var owner = Owner(RuleMode.Original);
        var lamp = Lamp();
        Touch(owner, LampCell);
        Advance(owner, 5);
        Break(owner, lamp);
        Touch(owner, LampCell);
        Assert.AreEqual(SessionObjectCondition.Off, Condition(owner, lamp), "20:00: its sector is loaded already, nothing folds");
        var before = owner.Version;
        Reload(owner);
        Assert.AreEqual(SessionObjectCondition.StandsBroken, Condition(owner, lamp));
        Assert.AreNotEqual(before, owner.Version, "a recorded change is a revision");
        Assert.AreEqual(1, owner.QueryEvents().Count(e => e.Kind == SessionEventKinds.ObjectRespawn), "its respawn stays pending");
        Advance(owner, 12);
        Assert.AreEqual(SessionObjectCondition.StandsBroken, Condition(owner, lamp), "8:00: the hourly refresh passes a broken lamp by");
        Reload(owner);
        Assert.AreEqual(SessionObjectCondition.Off, Condition(owner, lamp), "a load by day switches it off");
        Advance(owner, 12);
        Assert.AreEqual(SessionObjectCondition.Off, Condition(owner, lamp), "20:00 alone brings nothing back");
        Reload(owner);
        Advance(owner, 24);
        Assert.AreEqual(SessionObjectCondition.Whole, Condition(owner, lamp), "the respawn ends it");
        Assert.AreEqual(0, owner.QueryEvents().Count(e => e.Kind == SessionEventKinds.ObjectRespawn));
    }

    [TestMethod]
    public void SteamwovenTheBrokenLampStaysAwayUntilItsRespawn()
    {
        using var owner = Owner(RuleMode.Steamwoven);
        var (lamp, indoor) = (Lamp(), Lamp(outdoor: false, entity: "sector:0:8"));
        Advance(owner, 5);
        Break(owner, lamp);
        Break(owner, indoor);
        Touch(owner, LampCell);
        Reload(owner);
        Assert.AreEqual((SessionObjectCondition.Off, SessionObjectCondition.Off), (Condition(owner, lamp), Condition(owner, indoor)));
        Advance(owner, 48);
        Assert.AreEqual((SessionObjectCondition.Whole, SessionObjectCondition.Whole), (Condition(owner, lamp), Condition(owner, indoor)));
    }

    [TestMethod]
    public void OriginalAnIndoorLampComesBackByDayTooAndABrokenBrazierDoesNot()
    {
        using var owner = Owner(RuleMode.Original);
        var (indoor, brazier, elsewhere) = (Lamp(outdoor: false), Lamp(outdoor: null, entity: "sector:0:8"), Lamp(outdoor: false, entity: "sector:1:1"));
        elsewhere = elsewhere with { Baseline = elsewhere.Baseline with { Cell = new(70, 20) } };
        Break(owner, indoor);
        Break(owner, brazier);
        Break(owner, elsewhere);
        Touch(owner, LampCell);
        Assert.AreEqual((SessionObjectCondition.StandsBroken, SessionObjectCondition.Off, SessionObjectCondition.Off), (Condition(owner, indoor), Condition(owner, brazier), Condition(owner, elsewhere)),
            "15:00: the lamp, not the scenery without the night flag, not the lamp of a sector that did not load");
    }

    [TestMethod]
    public void ALampThatCameBackIsHitAndBrokenAgainAndKeepsItsOneRespawn()
    {
        using var owner = Owner(RuleMode.Original);
        var lamp = Lamp(outdoor: false);
        Break(owner, lamp);
        Touch(owner, LampCell);
        Assert.AreEqual(ObjectBreak.None, owner.DamageObject(owner.Version, lamp, 2).Hit!.Break, "it can be hurt");
        Assert.AreEqual(new SessionObjectState(2, 4, SessionObjectCondition.StandsBroken), owner.QueryObject(lamp), "a hit that leaves it whole does not mend it");
        Break(owner, lamp);
        Assert.AreEqual(SessionObjectCondition.Off, Condition(owner, lamp));
        Assert.AreEqual(1, owner.QueryEvents().Count(e => e.Kind == SessionEventKinds.ObjectRespawn));
        Reload(owner);
        Assert.AreEqual(SessionObjectCondition.StandsBroken, Condition(owner, lamp), "its cell is still known");
    }

    [TestMethod]
    public void ASaveKeepsTheLampAndItsRespawn()
    {
        using var owner = Owner(RuleMode.Original);
        var lamp = Lamp(outdoor: false);
        Break(owner, lamp);
        Touch(owner, LampCell);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(SessionObjectCondition.StandsBroken, Condition(restored, lamp));
        Advance(restored, 48);
        Assert.AreEqual(SessionObjectCondition.Whole, Condition(restored, lamp));

        // A broken lamp of a save from before the cell was recorded waits for its respawn.
        using var old = Owner(RuleMode.Original);
        Break(old, lamp);
        old.ApplyChanges(old.Version, null, [new(Exterior, MapChangeKey.ForEntity(lamp.Entity, GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Off)]);
        Touch(old, LampCell);
        Assert.AreEqual(SessionObjectCondition.Off, Condition(old, lamp));
    }
}
