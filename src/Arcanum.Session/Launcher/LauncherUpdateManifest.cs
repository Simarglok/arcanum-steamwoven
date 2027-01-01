using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Arcanum.Session.Launcher;

/// <summary>The systems a published build has a package for.</summary>
public enum LauncherUpdateSystem { MacArm64, WindowsX64, LinuxX64 }

/// <summary>One package of a published build: the asset's name in the release, its exact size and its SHA-256 (lower-case hex).</summary>
public sealed record LauncherUpdatePackageInfo(LauncherUpdateSystem System, string File, long Bytes, string Sha256);

/// <summary>A published build as its <c>build.json</c> describes it. <see cref="Time"/> is the commit time of the packaged commit: it decides
/// which of two builds is newer, because one day can have several.</summary>
public sealed record LauncherUpdateManifest(string Tag, string Commit, string Date, DateTimeOffset Time, IReadOnlyList<LauncherUpdatePackageInfo> Packages)
{
    /// <summary>The asset's name in every published release.</summary>
    public const string FileName = "build.json";
    public const int Schema = 1;
    /// <summary>A longer file is not read.</summary>
    public const int MaxBytes = 64 * 1024;
    /// <summary>A package said to be larger is refused.</summary>
    public const long MaxPackageBytes = 1024L * 1024 * 1024;
    private const int MaxPackages = 16;
    private const string TimeForm = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    private static readonly Regex TagForm = new(@"\Anightly-[0-9]{4}-[0-9]{2}-[0-9]{2}(-[0-9]{1,3})?\z", RegexOptions.CultureInvariant);
    // A plain name only: it becomes part of an address and names nothing on the disk.
    private static readonly Regex FileForm = new(@"\A[A-Za-z0-9][A-Za-z0-9_-]*(\.[A-Za-z0-9_-]+)+\z", RegexOptions.CultureInvariant);

    public LauncherUpdatePackageInfo? For(LauncherUpdateSystem system) => Packages.FirstOrDefault(package => package.System == system);

    /// <summary>Whether this build is newer than the running one. The same commit, or a running build made by hand from a later commit, is not offered
    /// a step back; without the running build's time nothing is offered.</summary>
    public bool NewerThan(string? commit, DateTimeOffset? time)
        => commit is not null && time is { } own && !Commit.StartsWith(commit, StringComparison.OrdinalIgnoreCase) && Time > own;

    /// <summary>The system as <c>build.json</c> calls it.</summary>
    private static string NameOf(LauncherUpdateSystem system) => system switch { LauncherUpdateSystem.MacArm64 => "macos-arm64", LauncherUpdateSystem.WindowsX64 => "windows-x64", _ => "linux-x64" };

    public static bool IsTag(string? tag) => tag is not null && TagForm.IsMatch(tag);

    /// <summary>The build of a <c>build.json</c>, or null when anything this launcher uses is missing or not of its form. Unknown keys and
    /// packages of unknown systems are passed over.</summary>
    public static LauncherUpdateManifest? Parse(ReadOnlyMemory<byte> json)
    {
        if (json.Length is 0 or > MaxBytes) return null;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number
                || !schema.TryGetInt32(out var number) || number != Schema) return null;
            if (Text(root, "tag") is not { } tag || !IsTag(tag) || Text(root, "commit") is not { Length: 40 } commit || !commit.All(Uri.IsHexDigit)
                || Text(root, "date") is not { } date || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                || ParseTime(Text(root, "time")) is not { } time || !root.TryGetProperty("packages", out var list) || list.ValueKind != JsonValueKind.Array
                || list.GetArrayLength() is 0 or > MaxPackages) return null;
            var packages = new List<LauncherUpdatePackageInfo>();
            foreach (var entry in list.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) return null;
                LauncherUpdateSystem? system = null;
                if (Text(entry, "system") is { } called)
                    foreach (var one in Enum.GetValues<LauncherUpdateSystem>()) if (NameOf(one) == called) system = one;
                if (system is null) continue;
                if (Text(entry, "file") is not { Length: <= 128 } file || !FileForm.IsMatch(file) || !entry.TryGetProperty("bytes", out var size)
                    || size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var bytes) || bytes is <= 0 or > MaxPackageBytes
                    || Text(entry, "sha256") is not { Length: 64 } sum || !sum.All(Uri.IsHexDigit) || packages.Any(package => package.System == system)) return null;
                packages.Add(new(system.Value, file, bytes, sum.ToLowerInvariant()));
            }
            return new(tag, commit.ToLowerInvariant(), date, time, packages.AsReadOnly());
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>This build in the form <see cref="Parse"/> reads.</summary>
    internal JsonObject ToJson() => new()
    {
        ["schema"] = Schema, ["tag"] = Tag, ["commit"] = Commit, ["date"] = Date, ["time"] = Time.UtcDateTime.ToString(TimeForm, CultureInfo.InvariantCulture),
        ["packages"] = new JsonArray(Packages.Select(package => (JsonNode)new JsonObject
        {
            ["system"] = NameOf(package.System), ["file"] = package.File, ["bytes"] = package.Bytes, ["sha256"] = package.Sha256,
        }).ToArray()),
    };

    /// <summary>Two builds with equal packages are equal, whatever list holds them.</summary>
    public bool Equals(LauncherUpdateManifest? other)
        => other is not null && Tag == other.Tag && Commit == other.Commit && Date == other.Date && Time == other.Time && Packages.SequenceEqual(other.Packages);

    public override int GetHashCode() => HashCode.Combine(Tag, Commit, Date, Time);

    /// <summary>A commit time as the package stamp and <c>build.json</c> write it (UTC, <c>2026-12-28T01:02:03Z</c>).</summary>
    public static DateTimeOffset? ParseTime(string? text)
        => DateTimeOffset.TryParseExact(text, TimeForm, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time) ? time : null;

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
