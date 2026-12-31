using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace Arcanum.TerrainViewer.Core;

/// <summary>One open descriptor of this process: its number, its kind (file, socket, pipe ...) and, for a file, its path.</summary>
public readonly record struct OpenDescriptor(int Number, string Kind, string Path)
{
    /// <summary>For the log, which may be quoted in an issue: a file by its last name only, never by its folder.</summary>
    public override string ToString() => $"{Number}:{Kind}" + (Path.Length == 0 ? "" : ":" + ShownName(Path));

    private static string ShownName(string path) =>
        path.StartsWith("/dev/", StringComparison.Ordinal) ? path
        : path == Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ? "~"
        : System.IO.Path.GetFileName(path) is { Length: > 0 } name ? name : path;
}

/// <summary>What this process has open, asked of the system without opening anything, so that two lists can be compared.</summary>
public static class OpenDescriptors
{
    private const int ListDescriptors = 1; // PROC_PIDLISTFDS
    private const int FileWithPath = 2; // PROC_PIDFDVNODEPATHINFO
    private const int EntrySize = 8; // struct proc_fdinfo: the number and the kind
    private const int FileInfoSize = 1200, PathOffset = 176; // struct vnode_fdinfowithpath and its vip_path
    private const uint FileKind = 1;

    [DllImport("libc", EntryPoint = "proc_pidinfo")]
    private static extern int DescribeProcess(int process, int flavor, ulong argument, byte[]? buffer, int size);

    [DllImport("libc", EntryPoint = "proc_pidfdinfo")]
    private static extern int DescribeDescriptor(int process, int descriptor, int flavor, byte[] buffer, int size);

    /// <summary>The descriptors in the order of their numbers. Only macOS is asked by name; elsewhere /dev/fd gives the numbers and the links' targets.</summary>
    public static IReadOnlyList<OpenDescriptor> List() => OperatingSystem.IsMacOS() ? ListOfMac() : ListOfFolder();

    /// <summary>What changed from <paramref name="before"/> to <paramref name="after"/>. <paramref name="assemblyFiles"/> are the files of the assemblies this process has loaded.</summary>
    public static DescriptorGrowth Compare(IReadOnlyList<OpenDescriptor> before, IReadOnlyList<OpenDescriptor> after, IEnumerable<string> assemblyFiles)
    {
        var assemblies = assemblyFiles.Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        var had = before.ToHashSet(); var has = after.ToHashSet();
        var perAssembly = before.Where(IsAssembly).GroupBy(descriptor => descriptor.Path).ToDictionary(group => group.Key, group => group.Count());
        var ofAssemblies = new List<OpenDescriptor>(); var others = new List<OpenDescriptor>();
        foreach (var descriptor in after.Where(descriptor => !had.Contains(descriptor)))
        {
            var held = IsAssembly(descriptor) ? perAssembly[descriptor.Path] = perAssembly.GetValueOrDefault(descriptor.Path) + 1 : int.MaxValue;
            (held <= DescriptorGrowth.PerAssembly ? ofAssemblies : others).Add(descriptor);
        }
        return new(ofAssemblies, others, [.. before.Where(descriptor => !has.Contains(descriptor))]);

        bool IsAssembly(OpenDescriptor descriptor) => descriptor.Path.Length != 0 && assemblies.Contains(Path.GetFileName(descriptor.Path));
    }

    private static OpenDescriptor[] ListOfMac()
    {
        var process = Environment.ProcessId;
        // The first answer is the room the table needs, with some to spare; a list that fills its buffer may be cut and is asked for again.
        for (var room = DescribeProcess(process, ListDescriptors, 0, null, 0) + 32 * EntrySize; room is > 0 and < 1 << 24; room *= 2)
        {
            var table = new byte[room]; var used = DescribeProcess(process, ListDescriptors, 0, table, room);
            if (used <= 0) break;
            if (used >= room) continue;
            var list = new OpenDescriptor[used / EntrySize]; var info = new byte[FileInfoSize];
            for (var index = 0; index < list.Length; index++)
            {
                var entry = table.AsSpan(index * EntrySize, EntrySize);
                var number = BinaryPrimitives.ReadInt32LittleEndian(entry); var kind = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
                list[index] = new(number, KindName(kind), kind == FileKind ? PathOf(process, number, info) : "");
            }
            return [.. list.OrderBy(descriptor => descriptor.Number)];
        }
        throw new InvalidOperationException("OPEN_DESCRIPTORS_UNREADABLE");
    }

    private static string PathOf(int process, int number, byte[] info)
    {
        if (DescribeDescriptor(process, number, FileWithPath, info, info.Length) != info.Length) return "(no path)";
        var path = info.AsSpan(PathOffset); var end = path.IndexOf((byte)0);
        return end == 0 ? "(no path)" : Encoding.UTF8.GetString(end < 0 ? path : path[..end]);
    }

    private static string KindName(uint kind) => kind switch
    {
        FileKind => "file", 2 => "socket", 3 => "shared-memory", 4 => "semaphore", 5 => "kqueue", 6 => "pipe", 7 => "fsevents", _ => $"kind-{kind}",
    };

    private static OpenDescriptor[] ListOfFolder() =>
        [.. new DirectoryInfo("/dev/fd").GetFileSystemInfos().Where(entry => int.TryParse(entry.Name, out _))
            .Select(entry => new OpenDescriptor(int.Parse(entry.Name, System.Globalization.CultureInfo.InvariantCulture), "open", entry.LinkTarget ?? "")).OrderBy(descriptor => descriptor.Number)];
}

/// <summary>The descriptors between two lists. The runtime keeps two open for each assembly file it has loaded, until the process ends, and loads an
/// assembly when code first needs it: on a slow or cancelled path that may be at any moment. Such a pair comes once per assembly and is no leak, so
/// <paramref name="OfAssemblies"/> is named and not judged; a third descriptor of one assembly is among <paramref name="Others"/>.</summary>
public sealed record DescriptorGrowth(IReadOnlyList<OpenDescriptor> OfAssemblies, IReadOnlyList<OpenDescriptor> Others, IReadOnlyList<OpenDescriptor> Closed)
{
    public const int PerAssembly = 2;

    /// <summary>More was opened than closed, the late assemblies apart.</summary>
    public bool Leaks => Others.Count > Closed.Count;

    public override string ToString() => $"opened=[{string.Join(", ", Others)}] closed=[{string.Join(", ", Closed)}] lateAssemblies=[{string.Join(", ", OfAssemblies)}]";
}
