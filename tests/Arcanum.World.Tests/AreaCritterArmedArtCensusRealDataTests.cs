using System.Diagnostics;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Simulation.Movement;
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
        var arts = new AreaCritterArtFiles(Name, path => stack.Resolve(path).Winner is not null, (path, count) =>
        {
            var clock = Stopwatch.StartNew();
            var start = stack.ReadStart(stack.Resolve(path).Winner!, count).Bytes;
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

    /// <summary>The bodies the concealment 0x45EE90 refuses under the Original rules (ledger ST1, R6478-3): the dog among them, no race's body, and none that is drawn crouching.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_bodies_without_a_crouch_art_are_animals_automata_and_unique_npcs()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var tables = new[] { AreaMappingRole.MonsterNames, AreaMappingRole.UniqueNpcNames }
            .ToDictionary(role => role, role => AreaObjectArt.ReadNameTable(stack.Read(stack.Resolve(AreaObjectArt.MappingPath(role)).Winner!).Bytes!)!);
        string? Name(AreaMappingRole role, int number) => tables[role].GetValueOrDefault(number);
        var arts = new AreaCritterArtFiles(Name, path => stack.Resolve(path).Winner is not null, (path, count) => stack.Resolve(path).Winner is { } winner ? stack.ReadStart(winner, count).Bytes : null);
        var sources = stack.Plan.SearchOrder.Where(s => s.Kind == ContentSourceKind.Archive).Select((s, i) => (Key: new AreaInputKey(AreaSourceRole.Archive, i), s.Path)).ToDictionary(s => s.Key, s => s.Path);
        using var archives = new AreaArtArchives();
        var differ = new List<string>();
        // Null: the body has no stand, so nothing wears it.
        bool? Crouches(uint body)
        {
            if (AreaCreatedCritterArt.Load(body, sources, Name, archives).Visual is not { } visual) return null;
            var has = arts.Armed(body, new(AreaBodyMoveArt.Concealed, 0, 0)) is not { Missing: true };
            if (has == (AreaBodyMoveArt.LoadArmed(visual, sources[visual.Entry.Source], AreaBodyMoveArt.Concealed, 0, 0, archives).Status == AreaBodyMoveStatus.ArtMissing)) differ.Add($"0x{body:X8}");
            return has;
        }
        var races = Enumerable.Range(0, 10).SelectMany(n => Enumerable.Range(0, 9).Select(a => Crouches((2u << 28) | ((uint)(n & 1) << 27) | ((uint)(n / 2) << 24) | ((uint)a << 20)))).ToArray();
        string[] Without(AreaMappingRole role, uint art, int shift) =>
            [.. tables[role].Where(row => Crouches(art | ((uint)row.Key << shift)) == false).Select(row => row.Value).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        var monsters = Without(AreaMappingRole.MonsterNames, 12u << 28, 23);
        var unique = Without(AreaMappingRole.UniqueNpcNames, 13u << 28, 20);
        Console.WriteLine($"crouch races={races.Count(r => r == true)} without={races.Count(r => r == false)} monsters-without={monsters.Length} [{string.Join(",", monsters)}] unique-without={unique.Length} [{string.Join(",", unique)}]");
        Assert.AreEqual(0, differ.Count, "the rule and the drawing disagree: " + string.Join(",", differ));
        Assert.IsTrue(races.Any(r => r == true) && races.All(r => r != false), "every race's body crouches");
        Assert.AreEqual((23, 25), (monsters.Length, unique.Length));
    }

    /// <summary>The stealth walk every installed body is drawn with, for every weapon part and shield it can show, is the file its step is timed by (#6340).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_stealth_walk_is_drawn_from_the_art_that_times_it()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var tables = new[] { AreaMappingRole.MonsterNames, AreaMappingRole.UniqueNpcNames }
            .ToDictionary(role => role, role => AreaObjectArt.ReadNameTable(stack.Read(stack.Resolve(AreaObjectArt.MappingPath(role)).Winner!).Bytes!)!);
        string? Name(AreaMappingRole role, int number) => tables[role].GetValueOrDefault(number);
        byte[]? Start(string path, int count) => stack.Resolve(path).Winner is { } winner ? stack.ReadStart(winner, count).Bytes : null;
        var arts = new AreaCritterArtFiles(Name, path => stack.Resolve(path).Winner is not null, Start);
        var sources = stack.Plan.SearchOrder.Where(s => s.Kind == ContentSourceKind.Archive).Select((s, i) => (Key: new AreaInputKey(AreaSourceRole.Archive, i), s.Path)).ToDictionary(s => s.Key, s => s.Path);
        var bodies = Enumerable.Range(0, 10).SelectMany(n => Enumerable.Range(0, 9).Select(a => (2u << 28) | ((uint)(n & 1) << 27) | ((uint)(n / 2) << 24) | ((uint)a << 20)))
            .Concat(tables[AreaMappingRole.MonsterNames].SelectMany(row => Enumerable.Range(0, 8).Select(a => (12u << 28) | ((uint)row.Key << 23) | ((uint)a << 20))))
            .Concat(tables[AreaMappingRole.UniqueNpcNames].Select(row => (13u << 28) | ((uint)row.Key << 20)));
        using var archives = new AreaArtArchives();
        var names = new HashSet<string>(); var differ = new List<string>(); int drawn = 0, compared = 0, walks = 0, strides = 0;
        foreach (var body in bodies)
        {
            if (AreaCreatedCritterArt.Load(body, sources, Name, archives).Visual is not { } visual || !names.Add(AreaDataOwner.CritterArtPath(body, Name))) continue;
            var path = sources[visual.Entry.Source];
            if (AreaBodyMoveArt.Load(visual, path, archives) is not { Status: AreaBodyMoveStatus.Ready } moves) continue;
            drawn++;
            var loads = new Dictionary<(int, int, int), AreaBodyArmedLoad>();
            var own = new HashSet<GaitStride>();
            foreach (var weapon in Enumerable.Range(0, 15)) foreach (var shield in new[] { 0, 1 })
            {
                if (arts.Timing(body, weapon, shield) is not { } timing) continue;
                var shown = moves.Showing(ActorDiagnosticAction.Sneak, weapon, shield, (a, w, s) => loads.TryGetValue((a, w, s), out var load) ? load : loads[(a, w, s)] = AreaBodyMoveArt.LoadArmed(visual, path, a, w, s, archives));
                var art = shown.For(ActorDiagnosticAction.Sneak)!;
                if (shown.Sneak is null) walks++;
                var header = ArtDecoder.InspectHeader(Start(art.Name, ArtDecoder.HeaderBytes)!);
                var stride = header.PhysicalGroupCount > 2 && GaitStride.Of(ArtDecoder.InspectFrameTable(Start(art.Name, ArtDecoder.FrameTableEnd(header))!)) is { IsValid: true } read ? read : shown.Sneak is null ? GaitTiming.HumanFixed.Walk : GaitTiming.HumanFixed.Sneak;
                compared++; own.Add(stride);
                if (stride != timing.Sneak) differ.Add($"0x{body:X8} weapon {weapon} shield {shield}: {art.Name}");
            }
            if (own.Count > 1) strides++;
        }
        Console.WriteLine($"stealth-art bodies={drawn} compared={compared} drawn-as-walk={walks} bodies-with-several-strides={strides} differ={differ.Count}\n" + string.Join("\n", differ.Take(20)));
        Assert.IsTrue(drawn >= 100 && compared > 1000 && strides > 0, "the installed bodies were not read");
        Assert.AreEqual(0, differ.Count, "a stealth walk would be timed by another ART than the one it is drawn with");
    }
}
