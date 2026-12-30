using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadSchematics"/> asks of the client.</summary>
internal interface IViewerPadSchematicsHost
{
    /// <summary>What the sheets are read from: the session and its revision, the data (null while they are read) and the NPC who builds, null for the hero; null while the window is closed.</summary>
    (ObjectMark Session, long Revision, AreaSchematicData? Data, SessionNpcCrafter? Crafter)? Schematics { get; }
    AreaSchematicsBook? ReadSchematics();
    string ItemName(int description);
    string NpcName(string npc);
    /// <summary>The picture a thing of this prototype has in the bag.</summary>
    Texture2D? PrototypePicture(int prototype);
    /// <summary>Presses the assemble button of the window at this sheet.</summary>
    /// <returns>What the window says to that.</returns>
    string? Assemble(AreaSchematicsView sheet);
}

/// <summary>The schematics for the pad's page. The sheets are read again only when the session, the data or the builder changed, as the window does it.</summary>
internal sealed class ViewerPadSchematics(IViewerPadSchematicsHost client, PadMeasure measure) : IPadSchematicsPort
{
    private (ObjectMark Session, long Revision, AreaSchematicData? Data, SessionNpcCrafter? Crafter)? _read;
    private AreaSchematicsBook? _book;

    public bool Open => client.Schematics is not null;

    public AreaSchematicsBook? Book
    {
        get
        {
            var now = client.Schematics;
            if (!Equals(_read, now)) (_read, _book) = (now, now is null ? null : client.ReadSchematics());
            return _book;
        }
    }

    public string? NpcBuilder => client.Schematics?.Crafter is { } crafter ? client.NpcName(crafter.Npc) : null;
    public string NameOf(AreaSchematicSlot slot) => client.ItemName(slot.Description);
    public string? Build(AreaSchematicsView sheet) => client.Assemble(sheet);
    public double Measure(string text, double size, bool heavy) => measure(text, size, heavy);
}
