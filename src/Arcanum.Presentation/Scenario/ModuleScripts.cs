using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-5362: the scripts and dialog files of a module and where it attaches them: the common input of the generated completability checks (epic #4341, layer 2).
/// </summary>
/// <param name="Scripts">Every script by number.</param>
/// <param name="Dialogs">Every dialog file the game can open: by the script whose name it bears, read as the original reads it; a file no script name leads to is left out.</param>
/// <param name="Roots">The scripts attached to a prototype, a placed object, a tile or a sector; not the dialog-override point, not trap scripts.</param>
/// <param name="PlacedRoots">The roots a map holds (not only a prototype or a terrain template).</param>
/// <param name="DialogOverrides">The scripts at a placed object's dialog-override point.</param>
/// <param name="Unread">Files and records the readers refused.</param>
public sealed record ModuleScripts(IReadOnlyDictionary<int, ScrProgram> Scripts, IReadOnlyDictionary<int, DlgDocument> Dialogs, IReadOnlySet<int> Roots, IReadOnlySet<int> PlacedRoots,
    IReadOnlySet<int> DialogOverrides, IReadOnlyList<string> Unread)
{
    private const int ScriptsField = 31, ScriptWords = 3, TileScriptWord = 4, SectorScriptWord = 2;
    private const uint TrapFlags = ScrCatalogue.FileFlag.NonmagicalTrap | ScrCatalogue.FileFlag.MagicalTrap;

    /// <summary>Reads every script, dialog file, prototype, sector and mobile of the module; nothing is run.</summary>
    /// <param name="mapPatch">Applies the module's <c>rules/map.patch</c> to each map's objects, as the original does when a map opens; false reads the maps as stored, as the inventory did.</param>
    public static ModuleScripts Read(ContentStack stack, bool mapPatch = true)
    {
        ArgumentNullException.ThrowIfNull(stack);
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var unread = new List<string>();
        var scripts = new SortedDictionary<int, ScrProgram>();
        var dialogs = new SortedDictionary<int, DlgDocument>();
        foreach (var name in content.Names.Names)
        {
            if (content.Script(name.Number) is { Status: ScriptContentStatus.Read, Program: { } program }) scripts[name.Number] = program;
            else unread.Add(name.ScriptPath);
            var dialog = content.Dialog(name.Number);
            if (dialog is { Status: ScriptContentStatus.Read, Document: { } document }) dialogs[name.Number] = document;
            else if (dialog.Status != ScriptContentStatus.NotFound) unread.Add(name.DialogPath);
        }

        var roots = new SortedSet<int>(); var placed = new SortedSet<int>(); var overrides = new SortedSet<int>();
        void Attach(int script, bool onMap)
        {
            if (script == 0 || !scripts.TryGetValue(script, out var program) || (program.FileFlags & TrapFlags) != 0) return;
            roots.Add(script);
            if (onMap) placed.Add(script);
        }
        void AttachPoints(WorldFieldValue? field, bool onMap)
        {
            foreach (var element in field?.Elements ?? [])
            {
                if (element.Key is < 0 or >= ScrPoint.Count || element.Words.Count != ScriptWords) continue;
                var script = unchecked((int)element.Words[2]);
                if (element.Key != ScrPoint.DialogOverride) Attach(script, onMap);
                else if (onMap && script != 0) overrides.Add(script);
            }
        }
        var prototypes = new Dictionary<int, WorldObject>();
        foreach (var number in catalog.PrototypeNumbers.Order())
        {
            if (catalog.ReadPrototype(number).Prototype is not { } prototype) { unread.Add($"prototype {number}"); continue; }
            prototypes[number] = prototype;
            AttachPoints(prototype.Fields.GetValueOrDefault(ScriptsField), onMap: false);
        }
        // An object's own scripts replace its prototype's as a whole.
        void Object(WorldObject o, bool onMap) =>
            AttachPoints(o.Fields.GetValueOrDefault(ScriptsField) ?? (o.PrototypeNumber is { } n ? prototypes.GetValueOrDefault((int)n)?.Fields.GetValueOrDefault(ScriptsField) : null), onMap);
        void Sector(string where, WorldSectorResult read, bool onMap)
        {
            if (read.Sector is not { } sector) { unread.Add(where); return; }
            if (sector.ObjectIssue is not null) unread.Add(where + " objects");
            foreach (var tile in sector.TileScripts) Attach(tile[TileScriptWord], onMap);
            if (sector.SectorScript is { } script) Attach(script[SectorScriptWord], onMap);
            foreach (var o in sector.Objects) Object(o, onMap);
        }
        AreaMapPlanStatus? refusal = null;
        var patch = mapPatch ? AreaMapPlans.ReadMapPatch(stack, null, out refusal) : null;
        if (refusal is { } why) unread.Add($"rules/map.patch {why}");
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles) Sector($"map {map.Name} sector {coordinate}", catalog.ReadSector(map, coordinate), onMap: true);
            var mobiles = patch is null ? catalog.ReadMobiles(map) : patch.ReadMobiles(catalog, map);
            unread.AddRange(mobiles.Issues.Select(i => $"map {map.Name} mobiles {i.Code}"));
            foreach (var o in mobiles.Objects) Object(o, onMap: true);
        }
        if (catalog.Maps.Count > 0)
            foreach (var path in stack.Keys("terrain/").Where(k => k.EndsWith(".sec", StringComparison.Ordinal)))
                Sector(path, catalog.ReadResolvedSector(catalog.Maps[0], new(new(0, 0), WorldSectorSourceKind.Template, path, null, null)), onMap: false);
        return new(scripts, dialogs, roots, placed, overrides, unread);
    }
}
