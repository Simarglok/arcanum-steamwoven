using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The kit's sheet of the reading window, behind the window's own drawing. It starts where the desk under it starts (<see cref="SteamwovenKitTable.ReadingSheetPlace"/>), between two units; the engine puts a control only on whole units, so this one covers the
/// window and draws the sheet at its place. (ARC-UI-5991)
/// </summary>
internal sealed partial class AreaReadingSheet : Control
{
    /// <summary>The sheet on show, or null (the window draws its own art).</summary>
    internal Texture2D? Texture { get; private set; }

    internal bool Shown => Texture is not null;

    /// <summary>The sheet's rectangle, window units.</summary>
    internal static Rect2 Place { get; } = new((float)SteamwovenKitTable.ReadingSheetPlace.X, (float)SteamwovenKitTable.ReadingSheetPlace.Y, (float)SteamwovenKitTable.ReadingSheetPlace.Width, (float)SteamwovenKitTable.ReadingSheetPlace.Height);

    internal AreaReadingSheet()
    {
        Name = "KitSheet";
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        ShowBehindParent = true;
    }

    /// <summary>Takes the published sheet for the paper or picture <paramref name="art"/>; none for null or an art without one.</summary>
    internal void Set(int? art)
    {
        var texture = art is { } number ? AreaKitSheets.For(number) : null;
        if (ReferenceEquals(texture, Texture)) return;
        Texture = texture;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Texture is not null) DrawTextureRect(Texture, Place, false);
    }
}
