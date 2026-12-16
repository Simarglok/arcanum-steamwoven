using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Traversal;

/// <summary>
/// ARC-AI-4687: a step assessed in a scratch (the route plan's path) is the step <see cref="AreaStepSnapshot.Assess(AreaStepRequest, IReadOnlyDictionary{AreaObjectKey, AreaPortalPassage}?)"/>
/// gives for the same request: verdict, reason, evidence and order, over every directed step of an invented map with blocked and unknown terrain,
/// blocking, open, unknown and critter objects, walls, opening pieces, windows and doors of every rule and runtime passage; the scratch's
/// assessment is refilled by its next step and the object evidence is shared between steps.
/// </summary>
[TestClass]
public sealed class AreaStepScratchTests
{
    private const int Size = 12;

    private static AreaObjectKey Key(int n) => new(new string('a', 64), 1, AreaSourceKind.Static, 0, n, 1000L + n, n.ToString("x64"), 1);

    private static AreaStepSnapshot Map()
    {
        // The sector admits 64 × 64 cells, each with terrain; the objects and walls stay in the first Size × Size.
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
        {
            var cell = new AreaStepCell(x, y);
            // Indoor tile art (bit 8 clear) west of x = 6, outdoor east of it, for the leaving-only doors.
            var raw = x < 6 ? 0u : 1u << 8;
            terrain[cell] = ((x * 7 + y * 3) % 17) switch
            {
                0 => new AreaStepTerrainEvidence(cell, raw, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, AreaStepTerrainSource.TileName, "TEST_BLOCKED"),
                1 => new AreaStepTerrainEvidence(cell, raw, CardinalTraversalCoverage.Unknown, null, null, "TEST_TERRAIN_UNKNOWN"),
                _ => new AreaStepTerrainEvidence(cell, raw, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST"),
            };
        }
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>();
        var n = 0;
        for (var x = 0; x < Size; x++) for (var y = 0; y < Size; y++)
        {
            var cell = new AreaStepCell(x, y);
            var list = new List<AreaStepObjectEvaluation>();
            switch ((x + 2 * y) % 7)
            {
                case 0: list.Add(new(Key(n++), cell, 3, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "SCENERY")); break;
                case 1: list.Add(new(Key(n++), cell, 3, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.NotApplicable, CardinalTraversalDisposition.Open, "FLAT")); break;
                case 2: list.Add(new(Key(n++), cell, 16, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "NPC", 3, 9)); break;
                case 3:
                    list.Add(new(Key(n++), cell, 5, CardinalTraversalCoverage.Unknown, CardinalTraversalApplicability.Unknown, null, "OBJECT_UNKNOWN"));
                    list.Add(new(Key(n++), cell, 3, CardinalTraversalCoverage.Supported, CardinalTraversalApplicability.NotApplicable, CardinalTraversalDisposition.Open, "FLAT"));
                    break;
                case 4: if (y % 3 == 0) list.Add(new(Key(n++), cell, 1, CardinalTraversalCoverage.Unknown, CardinalTraversalApplicability.Unknown, null, "PORTAL_UNKNOWN")); break;
            }
            if (list.Count > 0) objects[cell] = [.. list];
        }
        var walls = new Dictionary<AreaStepCell, AreaStepWallEdge[]>();
        for (var x = 0; x < Size; x++) for (var y = 0; y < Size; y++)
        {
            var cell = new AreaStepCell(x, y);
            var edge = 2 * ((x + y) % 4) + 1;
            AreaStepWallEdge? wall = ((x * 5 + y) % 9) switch
            {
                0 => new AreaStepWallEdge(Key(500 + n++), cell, edge, false),
                1 => new AreaStepWallEdge(Key(500 + n++), cell, edge, true),
                2 => new AreaStepWallEdge(Key(500 + n++), cell, edge, false, AreaStepEdgeRule.Unknown, "EDGE_TEST_UNKNOWN"),
                3 => new AreaStepWallEdge(Key(500 + n++), cell, 5, false, AreaStepEdgeRule.WindowJump, "WINDOW_PIECE_JUMP"),
                4 => new AreaStepWallEdge(Key(500 + n++), cell, edge, false, AreaStepEdgeRule.Block, "DOOR_CLOSED", RawRotation: edge - 1),
                5 => new AreaStepWallEdge(Key(500 + n++), cell, edge, false, AreaStepEdgeRule.Pass, "DOOR_OPEN", RawRotation: edge),
                6 => new AreaStepWallEdge(Key(500 + n++), cell, edge, false, AreaStepEdgeRule.Leaving, "PORTAL_LOCKED_LEAVING_ONLY", RawRotation: edge),
                7 => new AreaStepWallEdge(Key(500 + n++), cell, edge, false, AreaStepEdgeRule.Leaving, "PORTAL_LOCK_DEPENDS_ON_HOUR", RawRotation: edge - 1),
                _ => null,
            };
            if (wall is not null) walls[cell] = [wall];
        }
        return new(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 3, [(0, 0)], terrain, objects, walls);
    }

    // Runtime passages for some of the map's doors: every passage kind, and doors left at their T0 rule.
    private static IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage> Passages()
    {
        var passages = new Dictionary<AreaObjectKey, AreaPortalPassage>();
        var doors = Enumerable.Range(0, 2000).Select(n => Key(500 + n)).ToList();
        for (var i = 0; i < doors.Count; i++) if (i % 5 != 4) passages[doors[i]] = (AreaPortalPassage)(i % 4);
        return passages;
    }

    private static readonly (int Dx, int Dy)[] Deltas = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];

    [TestMethod]
    public void A_step_assessed_in_a_scratch_is_the_step_the_request_assesses_over_every_directed_step()
    {
        var map = Map();
        var scratch = AreaStepScratch.Create();
        var verdicts = new Dictionary<string, int>();
        var rich = 0;
        foreach (var passages in new[] { null, Passages() })
            for (var x = -1; x <= Size; x++) for (var y = -1; y <= Size; y++) for (var d = 0; d < 8; d++)
            {
                var from = new AreaStepCell(x, y);
                var to = new AreaStepCell(x + Deltas[d].Dx, y + Deltas[d].Dy);
                var direction = (CardinalTraversalDirection)d;
                var expected = map.Assess(map.Request(from, to, direction), passages);
                var actual = map.Assess(from, to, direction, passages, scratch);
                Same(expected, actual);
                verdicts[actual.ReasonCode] = verdicts.GetValueOrDefault(actual.ReasonCode) + 1;
                if (actual.Objects.Count > 0 && actual.Gaps.Count > 0 && actual.Portals.Count > 0) rich++;
            }
        // The map reaches every verdict of the step rules (PATH_BRANCH_UNAVAILABLE needs a context the declared one never has).
        foreach (var reason in new[] { "DESTINATION_OUTSIDE_ADMITTED_AREA", "SOURCE_OUTSIDE_ADMITTED_AREA", "DESTINATION_TERRAIN_BLOCKED",
                     "WALL_EDGE_BLOCKED", "DESTINATION_OBJECT_BLOCKER", "SHOULDER_OBJECT_BLOCKER", "REQUIRED_EVIDENCE_UNAVAILABLE", "WINDOW_JUMP", "COMPLETE_NONBLOCKING_EVIDENCE" })
            Assert.IsTrue(verdicts.GetValueOrDefault(reason) > 0, $"no step reached {reason}: {string.Join(", ", verdicts.Select(v => $"{v.Key}={v.Value}"))}");
        Assert.IsTrue(rich > 0, "no step had objects, gaps and portals together");
    }

    [TestMethod]
    public void A_scratch_refills_its_one_assessment_and_shares_the_object_evidence_between_steps()
    {
        var map = Map();
        var scratch = AreaStepScratch.Create();
        var first = map.Assess(new(3, 4), new(4, 4), (CardinalTraversalDirection)5, null, scratch);
        var firstObjects = first.Objects.ToList();
        var second = map.Assess(new(3, 5), new(3, 6), (CardinalTraversalDirection)3, null, scratch);
        Assert.AreSame(first, second, "one assessment per scratch");
        Assert.AreEqual(new AreaStepCell(3, 6), first.To, "the earlier result now speaks for the later step");
        var again = map.Assess(new(3, 4), new(4, 4), (CardinalTraversalDirection)5, null, scratch);
        CollectionAssert.AreEqual(firstObjects, again.Objects.ToList(), "the same object evidence, by reference");
        // A plain assessment is its own and never changes.
        var plain = map.Assess(map.Request(new(3, 4), new(4, 4), (CardinalTraversalDirection)5));
        Assert.AreNotSame(plain, map.Assess(map.Request(new(3, 4), new(4, 4), (CardinalTraversalDirection)5)));
        map.Assess(new(5, 5), new(6, 6), (CardinalTraversalDirection)4, null, scratch);
        Assert.AreEqual(new AreaStepCell(4, 4), plain.To);
        // The request of a scratch's step is made when asked, for the step it now holds.
        Assert.AreEqual(new AreaStepCell(6, 6), again.Request.To);
        Assert.AreEqual(map.DeclaredContext.Fingerprint, again.ContextFingerprint);
    }

    private static void Same(AreaStepAssessment expected, AreaStepAssessment actual)
    {
        var at = $"{expected.From} {expected.Direction}";
        Assert.AreEqual(expected.Coverage, actual.Coverage, at);
        Assert.AreEqual(expected.Disposition, actual.Disposition, at);
        Assert.AreEqual(expected.ReasonCode, actual.ReasonCode, at);
        Assert.AreEqual(expected.From, actual.From, at);
        Assert.AreEqual(expected.To, actual.To, at);
        Assert.AreEqual(expected.Direction, actual.Direction, at);
        Assert.AreSame(expected.InputIdentity, actual.InputIdentity, at);
        Assert.AreEqual(expected.EvidenceEpoch, actual.EvidenceEpoch, at);
        Assert.AreSame(expected.DestinationTerrain, actual.DestinationTerrain, at);
        Assert.AreEqual(expected.WallBlocker, actual.WallBlocker, at);
        Assert.AreEqual(expected.WindowJump, actual.WindowJump, at);
        Assert.AreEqual(expected.CompleteCoverage, actual.CompleteCoverage, at);
        CollectionAssert.AreEqual(expected.Portals.ToList(), actual.Portals.ToList(), at);
        Assert.AreEqual(expected.Objects.Count, actual.Objects.Count, at);
        for (var i = 0; i < expected.Objects.Count; i++)
        {
            AreaStepObjectEvidence e = expected.Objects[i], a = actual.Objects[i];
            Assert.AreEqual((e.Role, e.Cell, e.Key, e.ObjectType, e.Coverage, e.Applicability, e.Disposition, e.ReasonCode, e.CurrentHpMinimum, e.CurrentHpMaximum),
                (a.Role, a.Cell, a.Key, a.ObjectType, a.Coverage, a.Applicability, a.Disposition, a.ReasonCode, a.CurrentHpMinimum, a.CurrentHpMaximum), at);
        }
        Assert.AreEqual(expected.Gaps.Count, actual.Gaps.Count, at);
        for (var i = 0; i < expected.Gaps.Count; i++)
            Assert.AreEqual((expected.Gaps[i].ReasonCode, expected.Gaps[i].Cell, expected.Gaps[i].Object, expected.Gaps[i].Role),
                (actual.Gaps[i].ReasonCode, actual.Gaps[i].Cell, actual.Gaps[i].Object, actual.Gaps[i].Role), at);
        Assert.AreEqual(expected.Request.ProfileId, actual.Request.ProfileId, at);
        Assert.AreEqual(expected.Request.EvidenceSha256, actual.Request.EvidenceSha256, at);
        Assert.AreEqual(expected.ContextFingerprint, actual.ContextFingerprint, at);
    }
}
