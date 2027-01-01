using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-2461 (SWI-RUN-2, SWI-RUN-3, SWI-RUN-5): the viewer's holder of the baked Steamwoven kit: it finds the folder of the baked sets (<see cref="SteamwovenKitRoot"/>), reads the set of a step once, and loads a part's PNG into a texture
/// the first time it is drawn. A set, a part or a file that does not read gives null, never an exception, and the caller draws the pack's frame of the original art instead (SWI-RUN-3, ARC-UI-3143). Only the open window's background and the plate of the open menu stay
/// resident: <see cref="Retain"/> drops every other background and plate, and a change of step drops the old step's textures. The strips and the buttons' faces stay loaded.
/// </summary>
internal static class SteamwovenKitStore
{
    private static readonly Dictionary<SteamwovenStep, SteamwovenKitSet?> Sets = [];
    internal static readonly Dictionary<string, Texture2D?> Textures = [];
    private static readonly HashSet<string> Reported = [];
    private static SteamwovenKitSkips _skips = new(line => GD.Print(line));
    private static string? _rootOverride;
    private static bool _overridden;
    private static string? _root;
    private static bool _resolved;
    private static SteamwovenStep? _current;
    private static readonly Dictionary<string, HashSet<string>> Retained = [];

    /// <summary>True in an automated run (a smoke or the self-test): the kit is then read only from <c>ARC_STEAMWOVEN_KIT</c> or a smoke's own override, so a kit baked in the owner's checkout cannot change what the other smokes see.</summary>
    public static bool AutomatedRun { get; set; }

    /// <summary>The folder of the baked sets for this run, or null when there is none or the kit is turned off (<c>ARC_STEAMWOVEN_KIT=off</c>).</summary>
    public static string? Root
    {
        get
        {
            if (_overridden) return _rootOverride;
            if (_resolved) return _root;
            _resolved = true;
            var env = System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName);
            if (AutomatedRun && string.IsNullOrWhiteSpace(env)) { _root = null; return null; }
            string?[] starts = [System.IO.Directory.GetCurrentDirectory(), System.AppContext.BaseDirectory, ProjectSettings.GlobalizePath("res://"), System.IO.Path.GetDirectoryName(OS.GetExecutablePath())];
            _root = SteamwovenKitRoot.Resolve(env, starts.Where(start => start is not null)!, [InstalledHd.KitFolder]);
            return _root;
        }
    }

    /// <summary>ARC-DEV-3475: the one start-up line: the folder this run chose and the usable parts at each of the four steps. It reads the manifests only; no set is held and no texture loaded.</summary>
    public static void LogStartup() =>
        GD.Print(SteamwovenKitStartup.Line(Root, System.Environment.GetEnvironmentVariable(SteamwovenKitRoot.EnvName), AutomatedRun));

    /// <summary>ARC-DEV-3475: a line about the kit that would repeat with every apply is printed once (until the next <see cref="Reset"/>).</summary>
    public static void PrintOnce(string line)
    {
        if (Reported.Add("line:" + line)) GD.Print(line);
    }

    /// <summary>The smoke's own folder (a synthetic kit), or none; the sets and textures read so far are forgotten.</summary>
    public static void UseRoot(string? root)
    {
        (_overridden, _rootOverride) = (true, root);
        Reset();
    }

    /// <summary>Back to the folder the environment and the checkout say.</summary>
    public static void ClearOverride()
    {
        (_overridden, _rootOverride) = (false, null);
        Reset();
    }

    /// <summary>Forgets every set and texture (a rebaked kit is read again).</summary>
    public static void Reset()
    {
        // The textures are not disposed: a node may still draw one, and the engine frees it with its last reference.
        Sets.Clear(); Reported.Clear(); Textures.Clear(); Retained.Clear(); _record = null; _current = null; _skips = new(line => GD.Print(line));
    }

    /// <summary>The baked set of a step, read once; null with no folder, no manifest or a manifest of another step.</summary>
    public static SteamwovenKitSet? SetFor(SteamwovenStep step)
    {
        // A step is the only one in memory (SWI-RUN-5): when the step in use changes, every other step's textures go.
        if (_current != step) { _current = step; DropOtherSteps(step); }
        if (Sets.TryGetValue(step, out var known)) return known;
        var root = Root;
        SteamwovenKitSet? set = null;
        if (root is not null)
        {
            set = SteamwovenKitSet.Read(root, step, out var problem);
            if (problem is not null && Reported.Add("set:" + step)) GD.Print("ARC-UI-2461 kit: " + problem);
            if (set is not null) set.Skips = _skips;
        }
        Sets[step] = set;
        return set;
    }

    /// <summary>Looks for the folder again: an archive of the HD was installed since.</summary>
    public static void Rescan()
    {
        _resolved = false;
        Reset();
    }

    private static void DropOtherSteps(SteamwovenStep step)
    {
        // The keys are file paths; the set of a step is a folder of its own beside the others.
        var folder = Root is { } root ? System.IO.Path.Combine(root, SteamwovenKitSet.FolderName(step)) + System.IO.Path.DirectorySeparatorChar : null;
        foreach (var key in Textures.Keys.Where(key => folder is null || !key.StartsWith(folder, StringComparison.Ordinal)).ToList())
            Drop(key);
    }

    private static string Key(SteamwovenKitSet set, string id) => set.PathOf(id);

    private static void Drop(string key)
    {
        Textures.Remove(key);
    }

    /// <summary>The texture of a part of the set, loaded on first use and checked against the manifest's size; null (reported once) when the file does not read or is another size.</summary>
    public static Texture2D? Texture(SteamwovenKitSet set, string id)
    {
        if (!set.TryGet(id, out var part)) return null;
        var key = Key(set, id);
        if (Textures.TryGetValue(key, out var cached)) return cached;
        Texture2D? texture = null;
        try
        {
            var problem = "";
            var image = part.Webp ? GodotWebp.KitPart(set.PathOf(id), part, out problem) : Image.LoadFromFile(set.PathOf(id));
            if (problem.Length > 0) _skips.Report(id, set.Step, problem);
            else if (image is null || image.GetWidth() != part.Width || image.GetHeight() != part.Height)
            {
                _skips.Report(id, set.Step, $"the file is not {part.Width} x {part.Height}");
            }
            else
            {
                if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
                texture = ImageTexture.CreateFromImage(image);
                texture.SetMeta(KitPartMeta, id); // ARC-UI-4215: the source overlay names a drawn kit texture by it
            }
        }
        catch (Exception exception)
        {
            _skips.Report(id, set.Step, $"did not load: {exception.Message}");
        }
        Textures[key] = texture;
        return texture;
    }

    private static (string Key, Texture2D? Texture)? _record;

    /// <summary>ARC-UI-4230: the texture of a schematic record's part, loaded when first asked and kept as the only resident record picture (a window that pages through the 134 records never holds more than one; each is 1062 x 810 master px at the top
    /// step); null (reported once) when the part does not load.</summary>
    public static Texture2D? Record(SteamwovenKitSet set, string id)
    {
        var key = Key(set, id);
        if (_record is { } held && held.Key == key) return held.Texture;
        var texture = Texture(set, id);
        Textures.Remove(key);
        _record = (key, texture);
        return texture;
    }

    /// <summary>SWI-RUN-5: <paramref name="owner"/> (the open window's background, the open menu's plate) says which <c>backdrop.</c> and <c>sheet.</c> parts (ARC-UI-3035: the character sheet's page sheets) and which hardware of its own (<see cref="SteamwovenKitTable.IsWindowHardware"/>) of <paramref name="set"/> it holds now; every such texture no owner holds is released.</summary>
    public static void Retain(string owner, SteamwovenKitSet set, IReadOnlyCollection<string> ids)
    {
        Retained[owner] = [.. ids];
        foreach (var id in set.Ids)
        {
            if (!(id.StartsWith("backdrop.", StringComparison.Ordinal) || id.StartsWith("sheet.", StringComparison.Ordinal) || id.StartsWith("fixture.", StringComparison.Ordinal) || id.StartsWith("grid.", StringComparison.Ordinal) || SteamwovenKitTable.IsWindowHardware(id)) || Retained.Values.Any(held => held.Contains(id))) continue;
            Drop(Key(set, id));
        }
    }

    /// <summary>ARC-UI-4215: the meta of a loaded texture that holds its kit part id.</summary>
    public static readonly StringName KitPartMeta = "arc_kit_part";

    /// <summary>ARC-UI-4215: the kit part id of a texture this store loaded (or a canvas texture over one, or a cell of one), or null.</summary>
    public static string? PartOf(Texture2D? texture) =>
        texture is CanvasTexture { DiffuseTexture: { } inner } ? PartOf(inner) : texture is AtlasTexture { Atlas: { } sheet } ? PartOf(sheet) : texture is ImageTexture image && image.HasMeta(KitPartMeta) ? image.GetMeta(KitPartMeta).AsString() : null;

    /// <summary>ARC-UI-4215: why the runtime skipped the part (its ARC-DEV-3475 line), or null.</summary>
    public static string? SkipReason(string id, SteamwovenStep step) => _skips.ReasonOf(id, step);
}

/// <summary>
/// ARC-UI-2461: draws kit parts into their device rectangles: the strip art, the hardware layers, the shadows at the strips' ends. The parts are exact when the baked pixels are the device pixels (sampled nearest, SWI-LAY-5) and scaled otherwise (linear);
/// the whole view takes one sampling, nearest only while every part in it is exact. A part's clipped rectangle is the window's part of it: what lies beyond the clip (a layer past its strip's edge, an end cap's brass) is cut, not squeezed.
/// </summary>
internal sealed partial class SteamwovenKitView : Control
{
    internal readonly List<(Texture2D Texture, SteamwovenKitDraw Draw)> _items = [];

    public SteamwovenKitView()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.TopLeft);
    }

    /// <summary>True when every part drawn is exact (the view is sampled nearest).</summary>
    internal bool AllExact => _items.All(item => item.Draw.Exact);

    public void Set(IReadOnlyList<(Texture2D Texture, SteamwovenKitDraw Draw)> items, Vector2 windowSize)
    {
        Position = Vector2.Zero; Size = windowSize;
        _items.Clear(); _items.AddRange(items);
        TextureFilter = _items.Count == 0 || AllExact ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var (texture, draw) in _items)
        {
            var (rect, clip) = (draw.Rect, draw.Clip);
            if (clip.Width <= 0 || clip.Height <= 0 || rect.Width <= 0 || rect.Height <= 0) continue;
            var (sx, sy) = ((float)texture.GetWidth() / rect.Width, (float)texture.GetHeight() / rect.Height);
            if (AreaSourceProbe.On) AreaSourceProbe.Kit(this, new Rect2(clip.X, clip.Y, clip.Width, clip.Height), draw.PartId);
            DrawTextureRectRegion(texture, new Rect2(clip.X, clip.Y, clip.Width, clip.Height), new Rect2((clip.X - rect.X) * sx, (clip.Y - rect.Y) * sy, clip.Width * sx, clip.Height * sy));
        }
    }
}
