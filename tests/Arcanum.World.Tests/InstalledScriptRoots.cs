using Arcanum.Data.Content;
using Arcanum.Data;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-3524: the census roots of an installed game, read through the production readers: every prototype's scripts, every map's own sector files (objects, tile and sector scripts) and mobiles,
/// the terrain templates, every dialog file's return lines and the slide scripts. An object without its own script field takes its prototype's, as the original does. Counts of what a reader refused are kept.</summary>
internal sealed record InstalledScriptRoots(ScriptContextCensus Census, int Attachments, int PrototypeAttachments, int DialogReturnLines, int UnreadRecords)
{
    private const int ScriptsField = 31;

    public static InstalledScriptRoots Read(string gameRoot, string moduleName = ContentMountPlan.DefaultModule)
    {
        var plan = ContentMountPlan.Discover(gameRoot, moduleName).Plan ?? throw new InvalidOperationException("SCRIPT_CENSUS_MOUNT");
        var opened = ContentStack.Open(plan);
        using var stack = opened.Stack ?? throw new InvalidOperationException("SCRIPT_CENSUS_STACK_" + opened.Status);
        using var content = ScriptContent.Over(stack);
        var census = new ScriptContextCensus(number => content.Script(number) switch
        {
            { Status: ScriptContentStatus.Read, Program: { } program } => new(program, false),
            { Status: ScriptContentStatus.NoName or ScriptContentStatus.NotFound } => new(null, true),
            _ => new(null, false),
        });
        var catalog = WorldCatalog.Open(stack);
        var unread = 0; var attachments = 0; var prototypeAttachments = 0;
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        void Scripts(WorldFieldValue? field, int type, int? prototype)
        {
            foreach (var element in field?.Elements ?? [])
            {
                if (element.Words.Count != 3 || element.Words[2] is <= 0 or > ScrCatalogue.MaxScriptNumber || element.Key is < 0 or >= ScrPoint.Count) continue;
                attachments++;
                census.Attachment(element.Key, type, prototype, (int)element.Words[2]);
            }
        }
        void Object(WorldObject instance)
        {
            var proto = instance.PrototypeNumber is { } number ? Prototype(number) : null;
            if (!instance.Fields.TryGetValue(ScriptsField, out var field))
            {
                if (proto is null) { unread++; return; }
                field = proto.Fields.GetValueOrDefault(ScriptsField);
            }
            Scripts(field, instance.Type, instance.PrototypeNumber);
        }
        void Sector(WorldSectorResult read)
        {
            if (read.Sector is not { } sector) { unread++; return; }
            if (sector.ObjectIssue is not null) unread++;
            foreach (var item in sector.Objects) Object(item);
            // Tile script: flags, tile, the attachment's flags and counters, script, spare. Sector script: flags, counters, script.
            foreach (var tile in sector.TileScripts.Where(t => t.Count >= 5 && t[4] > 0)) { attachments++; census.Add(new(ScriptContextCensus.TileKind, tile[4], 0)); }
            if (sector.SectorScript is { Count: 3 } own && own[2] > 0) { attachments++; census.Add(new(ScriptContextCensus.SectorKind, own[2], 0)); }
        }

        foreach (var number in catalog.PrototypeNumbers.Order())
        {
            if (Prototype(number) is not { } proto) { unread++; continue; }
            var before = attachments;
            Scripts(proto.Fields.GetValueOrDefault(ScriptsField), proto.Type, number);
            prototypeAttachments += attachments - before;
        }
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles) Sector(catalog.ReadSector(map, coordinate));
            var mobiles = catalog.ReadMobiles(map);
            unread += mobiles.Issues.Count;
            foreach (var item in mobiles.Objects) Object(item);
        }
        var any = catalog.Maps[0];
        foreach (var path in stack.Keys("terrain/").Where(k => k.EndsWith(".sec", StringComparison.Ordinal)))
            Sector(catalog.ReadResolvedSector(any, new(new(0, 0), WorldSectorSourceKind.Template, path, null, null)));

        // Dialog return lines: a player reply whose response is -N resumes the speaker's dialog script at line N.
        var returns = 0;
        foreach (var name in content.Names.Names)
        {
            var dialog = content.Dialog(name.Number);
            if (dialog.Status is ScriptContentStatus.NoName or ScriptContentStatus.NotFound or ScriptContentStatus.Empty) continue;
            if (dialog.Document is not { } document) { unread++; continue; }
            foreach (var line in document.Records.Where(r => r.Role == DlgRecordRole.Player && r.ResponseValue is < 0).Select(r => -r.ResponseValue!.Value).Distinct())
            {
                returns++;
                census.Add(new(ScriptContextCensus.DialogKind, name.Number, line));
            }
        }
        foreach (var kind in Enum.GetValues<AreaSlideKind>()) census.Add(new(ScriptContextCensus.SlideKind, AreaSlideScripts.ScriptOf(kind), 0));
        // Walk while the content is open: every program a context needs is read here.
        census.Walk();
        return new(census, attachments, prototypeAttachments, returns, unread);
    }
}
