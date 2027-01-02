using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadSchematics"/> asks of the client.</summary>
internal interface IViewerPadSchematicsHost
{
    /// <summary>What the sheets are read from: the session and its revision, the data (null while they are read), and the NPC whose sheets they are, null for the hero. Window: the game's own window is open, where an NPC builds too; else it is the sheet of the character. Null while neither is open.</summary>
    (ObjectMark Session, long Revision, AreaSchematicData? Data, string? Npc, bool Window)? Schematics { get; }
    AreaSchematicsBook? ReadSchematics();
    AreaSchematicData? SchematicData { get; }
    /// <summary>The sheets for the draft of a new character.</summary>
    AreaSchematicsBook? ReadSchematics(GameSessionOwner draft);
    /// <summary>The picture of a record in the original's window; null until it is read.</summary>
    Texture2D? SchematicArt(int art);
    string ItemName(int description);
    string NpcName(string npc);
    /// <summary>The picture a thing of this prototype has in the bag.</summary>
    Texture2D? PrototypePicture(int prototype);
    /// <summary>Builds by this sheet, as the button of the window does.</summary>
    /// <returns>What the game says to that.</returns>
    string? Assemble(AreaSchematicsView sheet);
}

/// <summary>The schematics for the pad: of the hero and of an NPC, or of the draft in the editor of a new character. The sheets are read again only when the session, the data or the builder changed, as the window does it.</summary>
/// <param name="draft">The draft of the new character; null for the game itself.</param>
internal sealed class ViewerPadSchematics(IViewerPadSchematicsHost client, Func<GameSessionOwner?>? draft = null) : IPadSchematicsPort
{
    private object? _read;
    private AreaSchematicsBook? _book;

    public AreaSchematicsBook? Book
    {
        get
        {
            var (made, now) = (draft?.Invoke(), draft is null ? client.Schematics : null);
            object? stamp = made is not null ? (ObjectMark.Of(made), made.Version.Revision, client.SchematicData) : now;
            if (!Equals(_read, stamp)) (_read, _book) = (stamp, made is not null ? client.ReadSchematics(made) : now is null ? null : client.ReadSchematics());
            return _book;
        }
    }

    public bool Builds => draft is null && client.Schematics is { } open && (open.Window || open.Npc is null);
    /// <summary>The NPC who builds in the game's window.</summary>
    public string? NpcBuilder => client.Schematics is { Window: true, Npc: { } npc } ? client.NpcName(npc) : null;
    public string NameOf(AreaSchematicSlot slot) => client.ItemName(slot.Description);
    public string? Build(AreaSchematicsView sheet) => client.Assemble(sheet);
}
