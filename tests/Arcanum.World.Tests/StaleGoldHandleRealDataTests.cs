using Arcanum.Data.Area;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-4901 (ledger GH1..GH8) opt-in (DAT_ROOT, the game folder): the installed main map holds six NPCs whose gold handle names a stack another NPC lists
/// (Ashbury five: source indices 1162, 3030, 3377, 4068, 6955; Tarant one: 1461). The seed carries the named stack; in the Original setting a session reads one
/// amount through both NPCs and a receive lands in the shared stack, in Steamwoven each NPC reads its own list. Source indices are those of the aggregate read; counts only.
/// </summary>
[TestClass]
public sealed class StaleGoldHandleRealDataTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(505, 976, 1162, 5664)]
    [DataRow(505, 976, 3030, 5492)]
    [DataRow(505, 976, 3377, 4604)]
    [DataRow(969, 1026, 1461, 7070)]
    public void The_installed_NPCs_with_a_stale_gold_handle_share_the_named_stack_in_Original(int sectorX, int sectorY, int sharer, int stackOwner)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in stale gold handle check; this is not a synthetic pass."); return; }
        var result = AreaInsertDestroyOriginalTests.LoadAtSector(root, sectorX, sectorY);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        Assert.IsNotNull(build.Map, build.Detail);
        string Entity(int index) => "oid:" + snapshot.Objects.Single(o => o.Key.SourceIndex == index).Key.ObjectIdSha256;
        var seed = build.Map.Seed;
        var holder = seed.Holders.Single(h => h.Entity == Entity(sharer));
        var owner = seed.Holders.Single(h => h.Entity == Entity(stackOwner));
        Assert.IsNotNull(holder.StaleGoldHandle, "the seed carries the named stack");
        CollectionAssert.Contains(owner.Items.ToList(), holder.StaleGoldHandle, "the named stack is in the other NPC's list");
        Assert.AreEqual(1, seed.Holders.Count(h => h.StaleGoldHandle is not null && h.Entity == holder.Entity));
        var ownList = holder.Items.Select(entity => seed.Items.Single(item => item.Entity == entity)).First(item => item.Facts.Kind.Type == SessionItemType.Gold).Facts.Quantity!.Value;
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
            session.SelectRules(mode);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(snapshot.RuntimeMap), seed).Failure);
            var own = session.QueryNpcGold(owner.Entity)!.Value;
            var theirs = session.QueryNpcGold(holder.Entity)!.Value;
            Console.WriteLine($"ARC-DEV-4901 {mode} sharer {sharer} stack owner {stackOwner}: owner holds {own}, sharer reads {theirs}");
            if (mode == RuleMode.Original) Assert.AreEqual(own, theirs, "one stack");
            else Assert.AreEqual(ownList, theirs, "the first gold pile of its own list");
            Assert.AreEqual(GameSessionDisposition.Changed, session.GiveGoldToNpc(session.Version, holder.Entity, 7, GoldPile, Accept).Disposition);
            Assert.AreEqual(mode == RuleMode.Original ? own + 7 : own, session.QueryNpcGold(owner.Entity), mode + " owner after a receive");
            Assert.AreEqual(mode == RuleMode.Original ? own + 7 : ownList + 7, session.QueryNpcGold(holder.Entity), mode + " sharer after a receive");
        }
    }
}
