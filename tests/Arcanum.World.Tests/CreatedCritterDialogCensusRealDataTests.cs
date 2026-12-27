using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-4634 reachability census (DAT_ROOT = the game folder): the critters the game creates at run time (a monster generator's template NPCs, the prototypes a script's
/// create object names as a number, the summon spells' prototype numbers; create object with a variable prototype and the four list summons are not resolved) that carry a dialog script, and whether that dialog can make them follow the party (a DLG "jo" operation, or a
/// make-follow action its dialog runs reach). Ids and counts only; no game text.</summary>
[TestClass]
public sealed class CreatedCritterDialogCensusRealDataTests
{
    private const int ScriptsField = 31, NpcFlagsField = 69, PrototypeOffset = 20;
    private const uint GeneratorNpc = 0x80000;

    [TestMethod, TestCategory("RealData")]
    public void Created_critters_with_a_dialog_script_and_their_follow_paths_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new SortedSet<int>();
        foreach (var key in stack.Keys("dlg/"))
            if (join.IsMatch(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray())) && int.TryParse(key.AsSpan(4, 5), out var number)) joining.Add(number);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        WorldFieldValue? Field(WorldObject placed, int slot) =>
            placed.Fields.TryGetValue(slot, out var own) ? own : placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(slot) : null;
        static int? Dialog(WorldFieldValue? scripts) => (scripts?.Elements ?? []).Where(e => e.Key == ScrPoint.Dialog && e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber)
            .Select(e => (int?)(int)e.Words[2]).FirstOrDefault();

        var attached = new SortedSet<int>();
        void Attached(WorldFieldValue? scripts) { foreach (var e in scripts?.Elements ?? []) if (e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber) attached.Add((int)e.Words[2]); }
        // 1. Monster generators: a map NPC with the generator bit; its copies take all its fields (0x4BA910 → 0x43CC30), so the template's dialog is the copy's.
        var generators = new SortedSet<string>(StringComparer.Ordinal); var generatorCount = 0;
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
            {
                if (placed.Type != 16 || Field(placed, NpcFlagsField)?.Number is not { } flags || (unchecked((uint)flags) & GeneratorNpc) == 0) continue;
                generatorCount++;
                if (Dialog(Field(placed, ScriptsField)) is { } dialog) generators.Add($"{map.Name}:{placed.PrototypeNumber}:d{dialog}");
                Attached(Field(placed, ScriptsField));
            }

        // 2. Script-created critters: create object (52) with a number prototype (PG8: + 20); scripts that also make follow (21).
        var created = new SortedSet<int>(); var createAndFollow = new SortedSet<int>(); var variable = 0; var makeFollow = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in stack.Keys("scr/"))
        {
            if (!int.TryParse(key.AsSpan(4, 5), out var number) || content.Script(number).Program is not { } program) continue;
            var clauses = program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).ToArray();
            var creates = clauses.Where(c => c.Type == ScrCatalogue.Action.CreateObject).ToArray();
            foreach (var create in creates)
                if (create.Kind(0) == (byte)ScrValueKind.Number) created.Add(create.Value(0) + PrototypeOffset); else variable++;
            if (creates.Length > 0 && clauses.Any(c => c.Type == ScrCatalogue.Action.MakeFollow)) createAndFollow.Add(number);
            foreach (var follow in clauses.Where(c => c.Type == ScrCatalogue.Action.MakeFollow)) makeFollow.Add($"s{number}:f{follow.Kind(0)}/{follow.Value(0)}:l{follow.Kind(1)}/{follow.Value(1)}");
        }

        // 3. Summons with a prototype (MG8: + 20); the four list summons are not resolved here.
        var spells = SpellData.Open(stack, SpellRecordMode.LikeOriginal, Arcanum.Data.Fixes.DataFixProfile.Original).Data!.Records.Records;
        var summoned = new SortedSet<int>(spells.SelectMany(r => r.Components).Select(c => c.Data).OfType<SummonData>().Where(s => s.Prototype > 0).Select(s => s.Prototype + PrototypeOffset));

        string Speakers(IEnumerable<int> numbers) => string.Join(" ", numbers.Select(n => (n, Prototype(n))).Where(p => p.Item2 is { Type: 16 or 15 } && Dialog(p.Item2.Fields.GetValueOrDefault(ScriptsField)) is not null)
            .Select(p => $"p{p.n}:d{Dialog(p.Item2!.Fields.GetValueOrDefault(ScriptsField))}"));
        ScriptContextCensus.Lookup Read(int number) => content.Script(number) switch
        {
            { Status: ScriptContentStatus.Read, Program: { } program } => new(program, false),
            { Status: ScriptContentStatus.NoName or ScriptContentStatus.NotFound } => new(null, true),
            _ => new(null, false),
        };
        string Follow(int dialog)
        {
            var census = new ScriptContextCensus(Read);
            census.Add(new(ScriptContextCensus.DialogKind, dialog, 0));
            if (content.Dialog(dialog).Document is { } document)
                foreach (var line in document.Records.Where(r => r.Role == DlgRecordRole.Player && r.ResponseValue is < 0).Select(r => -r.ResponseValue!.Value).Distinct())
                    census.Add(new(ScriptContextCensus.DialogKind, dialog, line));
            var follows = census.Walk().Any(c => census.Reaches(c, ScrCatalogue.Action.MakeFollow));
            return $"d{dialog}:jo={joining.Contains(dialog)}:mf={follows}";
        }
        var dialogs = generators.Select(g => int.Parse(g[(g.LastIndexOf(":d", StringComparison.Ordinal) + 2)..]))
            .Concat(created.Concat(summoned).Select(n => Prototype(n)).Where(p => p is { Type: 16 or 15 }).Select(p => Dialog(p!.Fields.GetValueOrDefault(ScriptsField))).OfType<int>()).Distinct().Order();
        foreach (var n in created.Concat(summoned)) Attached(Prototype(n)?.Fields.GetValueOrDefault(ScriptsField));
        var reach = new ScriptContextCensus(Read);
        foreach (var n in attached) reach.Add(new(ScriptContextCensus.CallKind, n, 0));
        var reaching = string.Join(",", reach.Walk().Where(c => reach.Reaches(c, ScrCatalogue.Action.MakeFollow)).Select(c => c.Script).Distinct().Order());
        var paths = string.Join(" ", dialogs.Select(Follow));
        Console.WriteLine($"ARC-SCRIPT-4634 generators={generatorCount} with-dialog={string.Join(" ", generators)}");
        Console.WriteLine($"ARC-SCRIPT-4634 script-created={created.Count} variable={variable} speakers={Speakers(created)} create+follow-scripts={string.Join(",", createAndFollow)}");
        Console.WriteLine($"ARC-SCRIPT-4634 summoned={summoned.Count} speakers={Speakers(summoned)} make-follow-scripts={makeFollow.Count}");
        Console.WriteLine($"ARC-SCRIPT-4634 created-attached={attached.Count} reach-make-follow={reaching} follow-paths={paths}");
        // The record of 2026-12-16: 27 generators, 8 of them with a dialog script (7 dialogs); one script-created prototype with a dialog, no summon with one; no created critter's
        // dialog joins ("jo") or reaches make follow; the one attached script that reaches it (2201, on a generator copy without a dialog) makes its critter follow a named NPC
        // nearby, not the PC. The way a created speaker follows the party is the hero's mind control (spell flag 0x8000000: the forced join under the caster, ARC-SCRIPT-4634).
        Assert.AreEqual((27, 8, "p27412:d2985", "", "", "2201"), (generatorCount, generators.Count, Speakers(created), Speakers(summoned), string.Join(",", createAndFollow), reaching));
        Assert.IsFalse(paths.Contains("=True", StringComparison.Ordinal), paths);
    }
}
