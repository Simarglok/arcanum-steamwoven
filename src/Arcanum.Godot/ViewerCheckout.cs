namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4710: the source checkout above a Godot project folder. The game's and the tool project sit at different depths,
/// so a run from the source looks upwards for the root solution instead of counting folders.</summary>
internal static class ViewerCheckout
{
    private const string Marker = "Arcanum.Steamwoven.sln";

    /// <summary>The checkout that holds <paramref name="projectFolder"/>, or null when none does (a package).</summary>
    internal static string? Above(string projectFolder)
    {
        if (string.IsNullOrEmpty(projectFolder)) return null;
        for (var folder = new System.IO.DirectoryInfo(System.IO.Path.GetFullPath(projectFolder)); folder is not null; folder = folder.Parent)
            if (System.IO.File.Exists(System.IO.Path.Combine(folder.FullName, Marker))) return folder.FullName;
        return null;
    }
}
