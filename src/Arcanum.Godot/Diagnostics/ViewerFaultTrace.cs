// smoke zones: as src/Arcanum.Godot/TerrainViewerWorld.cs
namespace Arcanum.TerrainViewer;

/// <summary>The one log line of a fault in a frame: the exception's type and the methods it passed.</summary>
internal static class ViewerFaultTrace
{
    internal static string Of(Exception error)
    {
        var type = $"type={error.GetType().FullName}";
        // The trace must never replace the fault it reports.
        try
        {
            var frames = new System.Diagnostics.StackTrace(error, false).GetFrames()
                .Select(f => f.GetMethod() is { } m ? $"{m.DeclaringType?.FullName}.{m.Name}" : "?").Take(24);
            return type + " at " + string.Join(" < ", frames);
        }
        catch (Exception) { return type; }
    }
}
