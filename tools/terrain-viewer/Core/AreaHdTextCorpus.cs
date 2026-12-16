using System.Text;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Data.Technology;
using Arcanum.Presentation.Scenario;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core;

/// <summary>
/// ARC-UI-4283 (AC4): the installed texts the layout check lays out, as the viewer decodes them (byte for byte, Latin-1): the dialog's NPC lines and player replies (every <c>dlg/*.dlg</c>), the logbook's quest and rumor texts, the schematic
/// descriptions and the descriptions of the skills and spells (the message window's body texts). Godot-free; nothing here is kept in git (the texts are read from the player's installation).
/// </summary>
public sealed record AreaHdTextCorpus(IReadOnlyList<string> NpcLines, IReadOnlyList<string> Replies, IReadOnlyList<string> Logbook, IReadOnlyList<string> Schematics,
    IReadOnlyList<string> SkillTexts, IReadOnlyList<string> SpellTexts, string Detail)
{
    /// <summary>A message of a skill or spell file is a description (not a name or a label) from this many characters.</summary>
    public const int DescriptionLength = 30;

    public static AreaHdTextCorpus Load(ContentStack stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        var (npc, replies) = (new List<string>(), new List<string>());
        var files = 0;
        foreach (var key in stack.Keys("dlg/").Where(key => key.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            if (stack.Resolve(key).Winner is not { } winner || stack.Read(winner) is not { Status: ContentReadStatus.Read, Bytes: { } bytes }) continue;
            DlgDocument document;
            try { document = DlgReader.Read(bytes); }
            catch (DlgException) { continue; }
            files++;
            foreach (var record in document.Records)
            {
                var text = Encoding.Latin1.GetString(record.Text.Bytes.ToArray());
                if (text.Length > 0) (record.Role == DlgRecordRole.Npc ? npc : replies).Add(text);
            }
        }
        var logbook = new List<string>();
        if (LogbookTexts.Load(stack) is { Status: LogbookTextStatus.Ready, Texts: { } texts })
            foreach (var file in new[] { texts.QuestLog, texts.QuestLogLow, texts.Rumors, texts.RumorsLow })
                logbook.AddRange((file?.Messages ?? []).Select(message => Encoding.Latin1.GetString(message.Bytes.Span)).Where(text => text.Length > 0));
        var schematics = new List<string>();
        if (SchematicCatalog.Open(stack) is { Catalog: { } catalog })
            schematics.AddRange(catalog.Records.Select(record => catalog.Text(record.DescriptionText)).OfType<string>().Where(text => text.Length > 0));
        return new(npc, replies, logbook, schematics, Descriptions(stack, "mes/skill.mes"), Descriptions(stack, "mes/spell.mes"),
            $"dlg files={files} npc={npc.Count} replies={replies.Count} logbook={logbook.Count} schematics={schematics.Count}");
    }

    private static IReadOnlyList<string> Descriptions(ContentStack stack, string path)
    {
        if (stack.Resolve(path).Winner is not { } winner || stack.Read(winner) is not { Status: ContentReadStatus.Read, Bytes: { } bytes }) return [];
        return MesFile.Parse(bytes) is { File: { } file }
            ? [.. file.Messages.Select(message => Encoding.Latin1.GetString(message.Bytes.Span)).Where(text => text.Length >= DescriptionLength)] : [];
    }
}
