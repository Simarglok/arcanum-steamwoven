using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-WORLD-4984 measurement (<c>DAT_ROOT</c>, the game folder, and <c>ARC_LOAD_ALLOC=1</c>): the main-map window load of the
/// viewer's worker (<see cref="AreaMapLoadOperation.Execute"/>), run headless for a walk of window moves around the soak's town sector, with the
/// perf probe's <c>load.worker.*</c> spans (the worker thread's allocated bytes) averaged over the warm loads. It prints the table and one
/// fingerprint per load of what was admitted and verified (the snapshot's inputs, objects, commands and lighting), so a before/after pair can
/// show the same files are read. It asserts only that every load completes; the numbers are evidence, not a gate.</summary>
[TestClass]
public sealed class MapWindowLoadAllocationRealDataTests
{
    private static readonly Regex SpanLine = new(@"span name=(?<name>load\.worker[^ ]*) ms=(?<ms>[0-9.]+) alloc-kib=(?<kib>[0-9]+)", RegexOptions.CultureInvariant);

    [TestMethod, TestCategory("RealData"), DoNotParallelize]
    public void A_walk_of_main_map_window_moves_reports_its_worker_allocation_per_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in measurement; this is not a synthetic pass."); return; }
        if (Environment.GetEnvironmentVariable("ARC_LOAD_ALLOC") != "1") { Assert.Inconclusive("ARC_LOAD_ALLOC=1 runs the opt-in measurement; this is not a synthetic pass."); return; }
        var loads = int.TryParse(Environment.GetEnvironmentVariable("ARC_LOAD_ALLOC_LOADS"), NumberStyles.None, CultureInfo.InvariantCulture, out var asked) ? Math.Clamp(asked, 2, 64) : 13;
        // The soak's town sector (tools/local_dev/smoke.py TOWN) and a walk east and back, one sector per move, as the soak's window moves go.
        (int X, int Y)[] walk = [(1409, 1314), (1410, 1314), (1411, 1314), (1411, 1315), (1410, 1315), (1409, 1315), (1408, 1315), (1408, 1314)];
        var spans = new List<(int Load, string Name, double Ms, long Kib)>();
        var wasEnabled = PerfProbe.Enabled; var sink = PerfProbe.Sink; var current = 0; var wasSharing = ContentStack.SharingEnabled;
        // The viewer shares the content stack's index between its loads (ContentStack.OpenShared); the measurement does as it does.
        ContentStack.EnableSharing();
        PerfProbe.Enable();
        PerfProbe.Sink = line =>
        {
            if (SpanLine.Match(line) is { Success: true } m)
                lock (spans) spans.Add((current, m.Groups["name"].Value, double.Parse(m.Groups["ms"].Value, CultureInfo.InvariantCulture), long.Parse(m.Groups["kib"].Value, CultureInfo.InvariantCulture)));
        };
        var prints = new List<string>();
        try
        {
            for (current = 0; current < loads; current++)
            {
                var (x, y) = walk[current % walk.Length];
                var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
                    "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed",
                    "--area-map-sector", $"{x},{y}"]);
                var result = AreaMapLoadOperation.Execute(current + 1, arguments, CancellationToken.None);
                prints.Add($"{x},{y} {Fingerprint(result)} plan={PlanPrint(root, x, y)}");
            }
        }
        finally { PerfProbe.Sink = sink; PerfProbe.Enable(wasEnabled); ContentStack.EnableSharing(wasSharing); }

        // The first load is cold (the shared archive directories, the transitions and the resident memos); the table averages the warm ones.
        var warm = spans.Where(s => s.Load > 0).ToArray();
        var report = new StringBuilder();
        report.AppendLine(CultureInfo.InvariantCulture, $"ARC-WORLD-4984 load-alloc loads={loads} warm={loads - 1}");
        foreach (var group in warm.GroupBy(s => s.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            report.AppendLine(CultureInfo.InvariantCulture, $"ARC-WORLD-4984 load-alloc span={group.Key} mib={group.Average(s => s.Kib) / 1024.0:F1} ms={group.Average(s => s.Ms):F0}");
        foreach (var group in spans.Where(s => s.Load == 0).GroupBy(s => s.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            report.AppendLine(CultureInfo.InvariantCulture, $"ARC-WORLD-4984 load-alloc cold span={group.Key} mib={group.Average(s => s.Kib) / 1024.0:F1}");
        foreach (var print in prints) report.AppendLine("ARC-WORLD-4984 load-alloc print " + print);
        Console.Write(report.ToString());
        Assert.AreEqual(loads, prints.Count);
        Assert.IsTrue(warm.Any(s => s.Name == "load.worker"), "the probe printed the worker's spans");
    }

    /// <summary>What the window's plan admits: every file and input identity and the limits the owner builds under.</summary>
    private static string PlanPrint(string root, int x, int y)
    {
        using var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;
        var created = AreaMapPlans.CreateWindow(stack, WorldCatalog.Open(stack), "Arcanum1-024-fixed", new(x, y), data: Arcanum.Data.Fixes.DataFixProfile.Steamwoven);
        var plan = created.Plan ?? throw new InvalidOperationException("PLAN_" + created.Status);
        var text = new StringBuilder();
        foreach (var file in plan.Files) text.Append(CultureInfo.InvariantCulture, $"{file.Key}|{file.Path}|{file.Member};");
        foreach (var input in plan.Plan.Identities) text.Append(CultureInfo.InvariantCulture, $"{input.Key}|{input.Length}|{input.Sha256};");
        var l = plan.Limits;
        text.Append(CultureInfo.InvariantCulture, $"{l.MaxObjects}|{l.MaxPrototypes}|{l.MaxAggregateRecords}|{l.MaxAggregateBytes}|{l.MaxManagedBytes}|{l.MaxRetainedBytes}|{l.MaxBuildPhaseBytes}|{l.MaxVisuals}|{l.MaxPresentSectors}|{l.MaxResourceInputs}|{l.MaxTerrainTemplates}");
        return $"{plan.Plan.Identities.Count}/{l.MaxObjects}/{l.MaxPrototypes}/{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16]}";
    }

    /// <summary>What a load admitted and verified: every input's key, length and SHA-256, the object and command counts and the lighting state.</summary>
    private static string Fingerprint(TerrainLoadResult result)
    {
        var area = result.Area ?? throw new InvalidOperationException("AREA_REQUIRED");
        var text = new StringBuilder();
        foreach (var input in area.Snapshot.Inputs) text.Append(CultureInfo.InvariantCulture, $"{input.Key}|{input.Length}|{input.Sha256};");
        text.Append(CultureInfo.InvariantCulture, $"objects={area.Snapshot.Objects.Count};commands={area.Plan.Commands.Count};lit={area.Lighting is not null};");
        text.Append(CultureInfo.InvariantCulture, $"unlit={area.UnlitReason};local={area.Lighting?.Local?.ObjectLightCount};carried={area.Lighting?.CarriedLightFailure}");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
        return $"inputs={area.Snapshot.Inputs.Count} objects={area.Snapshot.Objects.Count} commands={area.Plan.Commands.Count} lit={area.Lighting is not null} hash={hash} deep={DeepHash(result, area)}";
    }

    /// <summary>ARC-WORLD-5149: a hash of the content the load keeps: every object's key, location, disposition and its direct and effective fields (slot,
    /// presence, origin, number, fingerprint and element words), every terrain record, and the step evidence digest, so a change to how the build reads
    /// can be shown to keep what it reads.</summary>
    private static string DeepHash(TerrainLoadResult result, AreaLoadResult area)
    {
        var text = new StringBuilder();
        foreach (var o in area.Snapshot.Objects)
        {
            text.Append(CultureInfo.InvariantCulture, $"{o.Key}|{o.Type}|{o.PrototypeNumber}|{o.RawSha256}|{o.SemanticSha256}|{o.Scope}|{o.SerializedLocation}|{o.WorldX},{o.WorldY}|{o.Disposition}|{o.SchemaReady}{o.PlacementReady}{o.RequiredLayersReady}:");
            foreach (var list in new[] { o.DirectFields, o.EffectiveFields })
            {
                foreach (var f in list)
                {
                    text.Append(CultureInfo.InvariantCulture, $"{f.Slot},{f.Presence},{f.Origin},{f.Number},{f.Fingerprint}");
                    foreach (var e in f.Elements) { text.Append('['); text.Append(e.Key); foreach (var w in e.Words) { text.Append(','); text.Append(w); } text.Append(']'); }
                    text.Append(';');
                }
                text.Append('/');
            }
            text.Append('\n');
        }
        foreach (var t in area.Snapshot.Terrain) text.Append(CultureInfo.InvariantCulture, $"{t.Key}|{t.RawArt}|{t.LookupArt}|{t.WorldX},{t.WorldY};");
        text.Append("steps=").Append(result.AreaStepSnapshot?.InputIdentity.EvidenceSha256);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }
}
