using System.Diagnostics;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder): every installed body in every armour it has a stand for is timed by its art id (<see cref="AreaCritterArtFiles.Armed"/>) as the drawing's ART read whole
/// (<see cref="AreaBodyMoveArt.LoadArmed"/>) is: the skill, the throw, the attack and the low attack with every weapon part, with and without a shield. Numbers only.
/// </summary>
[TestClass]
public sealed class AreaCritterArmedArtCensusRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_body_is_timed_by_its_art_id_as_by_the_art_it_is_drawn_with()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var tables = new[] { AreaMappingRole.MonsterNames, AreaMappingRole.UniqueNpcNames }
            .ToDictionary(role => role, role => AreaObjectArt.ReadNameTable(stack.Read(stack.Resolve(AreaObjectArt.MappingPath(role)).Winner!).Bytes!)!);
        string? Name(AreaMappingRole role, int number) => tables[role].GetValueOrDefault(number);
        int headers = 0; double headerMs = 0, slowest = 0;
        var arts = new AreaCritterArtFiles(Name, path => stack.Resolve(path).Winner is not null, path =>
        {
            var clock = Stopwatch.StartNew();
            var start = stack.ReadStart(stack.Resolve(path).Winner!, ArtDecoder.HeaderBytes).Bytes;
            var ms = clock.Elapsed.TotalMilliseconds; headers++; headerMs += ms; slowest = Math.Max(slowest, ms);
            return start;
        });
        var sources = stack.Plan.SearchOrder.Where(s => s.Kind == ContentSourceKind.Archive).Select((s, i) => (Key: new AreaInputKey(AreaSourceRole.Archive, i), s.Path)).ToDictionary(s => s.Key, s => s.Path);
        var bodies = Enumerable.Range(0, 10).SelectMany(n => Enumerable.Range(0, 9).Select(a => (2u << 28) | ((uint)(n & 1) << 27) | ((uint)(n / 2) << 24) | ((uint)a << 20)))
            .Concat(tables[AreaMappingRole.MonsterNames].SelectMany(row => Enumerable.Range(0, 8).Select(a => (12u << 28) | ((uint)row.Key << 23) | ((uint)a << 20))))
            .Concat(tables[AreaMappingRole.UniqueNpcNames].Select(row => (13u << 28) | ((uint)row.Key << 20)));
        var requests = new[] { new AreaAiAttackArtRequest(12, 0, 0), new AreaAiAttackArtRequest(14, 0, 0) }
            .Concat(from animation in new[] { 20, 21 } from weapon in Enumerable.Range(0, 15) from shield in new[] { 0, 1 } select new AreaAiAttackArtRequest(animation, weapon, shield)).ToArray();
        using var archives = new AreaArtArchives();
        var differ = new List<string>(); int drawn = 0, compared = 0, missing = 0, skill = 0, thrown = 0; var names = new HashSet<string>(); double wholeMs = 0; var whole = 0;
        // The whole ART of a file is read once here too: the requests of a body often end at the same one.
        foreach (var body in bodies)
        {
            if (AreaCreatedCritterArt.Load(body, sources, Name, archives).Visual is not { } visual) continue;
            // An art id that is drawn as another body's file (an elf's plate is a human's) is compared once.
            if (!names.Add(AreaDataOwner.CritterArtPath(body, Name))) continue;
            drawn++;
            var known = new Dictionary<(int, int, int), AreaAiAttackArt?>();
            foreach (var wanted in requests)
            {
                var mine = arts.Armed(body, wanted);
                AreaAiAttackArt? theirs;
                if (mine is { Missing: false } && known.TryGetValue((mine.Animation, mine.Weapon, mine.Shield), out var seen)) theirs = seen;
                else
                {
                    var clock = Stopwatch.StartNew();
                    var load = AreaBodyMoveArt.LoadArmed(visual, sources[visual.Entry.Source], wanted.Animation, wanted.Weapon, wanted.Shield, archives);
                    if (load.Art is not null) { wholeMs += clock.Elapsed.TotalMilliseconds; whole++; }
                    theirs = load.Status == AreaBodyMoveStatus.ArtMissing ? AreaAiAttackArt.NoFile(wanted)
                        : load.Art is { } art ? new(load.Animation, load.Weapon, load.Shield, art.FramesPerGroup, art.ActionFrame, art.FramesPerSecond) : null;
                    if (theirs is { Missing: false }) known[(theirs.Animation, theirs.Weapon, theirs.Shield)] = theirs;
                }
                compared++;
                if (mine is { Missing: true }) missing++;
                else if (mine is not null && wanted.Animation == 12) skill++;
                else if (mine is not null && wanted.Animation == 14) thrown++;
                if (mine != theirs) differ.Add($"0x{body:X8} {wanted}: {mine} != {theirs}");
            }
        }
        Console.WriteLine($"armed-art bodies={drawn} compared={compared} missing={missing} skill={skill} throw={thrown} differ={differ.Count} headers={headers} header-ms avg={headerMs / Math.Max(headers, 1):F3} max={slowest:F3} whole-ms avg={wholeMs / Math.Max(whole, 1):F3} ({whole})\n"
            + string.Join("\n", differ.Take(20)));
        Assert.IsTrue(drawn >= 100 && missing > 0 && skill > 0 && thrown > 0, "the installed bodies were not read");
        Assert.AreEqual(0, differ.Count, "a body would be timed by another ART than the one it is drawn with");
    }
}
