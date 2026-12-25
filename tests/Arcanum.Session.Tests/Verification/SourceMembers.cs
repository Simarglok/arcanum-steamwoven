using System.Text.RegularExpressions;

namespace Arcanum.Session.Tests.Verification;

/// <summary>
/// Names a member of the source the way the verification registers do: by project and member, and by its type only where two types of the
/// project share the member name. No name holds a file path, so moving a file or splitting a class into files changes no register.
/// </summary>
internal static partial class SourceMembers
{
    /// <summary>The project a source file belongs to: the name of the project file in the nearest folder above it.</summary>
    internal static string Project(string root, string file)
    {
        for (var folder = Path.GetDirectoryName(file); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            var full = Path.Combine(root, folder);
            if (Directory.Exists(full) && Directory.EnumerateFiles(full, "*.csproj").Order(StringComparer.Ordinal).FirstOrDefault() is { } project)
                return Path.GetFileNameWithoutExtension(project);
        }
        // A folder of sources other projects link (src/Arcanum.Input.Godot) goes by its own name.
        return file.Split('/') is [_, var linked, _, ..] ? linked : throw new InvalidOperationException($"{file}: no project file in a folder above it");
    }

    /// <summary>For each line, the type that encloses it (nested types with a dot, <c>Outer.Inner</c>; empty outside a type). A type's own
    /// declaration line counts as inside it, its closing brace does not. Read from the indentation, which the repository keeps.</summary>
    internal static string[] EnclosingTypes(string[] lines)
    {
        var result = new string[lines.Length];
        var open = new List<(int Indent, string Name, bool Body)>();
        for (var i = 0; i < lines.Length; i++)
        {
            var text = lines[i].Trim();
            var indent = lines[i].Length - lines[i].TrimStart().Length;
            var declared = TypeDeclaration().Match(lines[i]);
            if (declared.Success)
            {
                open.RemoveAll(t => t.Indent >= indent);
                open.Add((indent, declared.Groups[1].Value, text.EndsWith('{')));
            }
            else if (text.StartsWith('{') && open.Count > 0 && open[^1].Indent == indent) open[^1] = open[^1] with { Body = true };
            // A type with a body ends at its brace, one without (a record of one line) before the next code line that is not deeper.
            else if (text.StartsWith('}')) open.RemoveAll(t => t.Indent >= indent);
            else if (text.Length > 0 && text[0] is not ('/' or '#' or ')')) open.RemoveAll(t => !t.Body && t.Indent >= indent);
            result[i] = string.Join('.', open.Select(t => t.Name));
        }
        return result;
    }

    /// <summary>Compares the names a register writes with the members the code has. A name without a type stands for the only type of the
    /// project that has the member; it is ambiguous when two types have it, and a name with a type stands for that type alone.</summary>
    /// <returns>Members no name covers, names that cover no member, and names without a type that two or more types answer to.</returns>
    internal static (List<SourceMember> Missing, List<SourceMember> Stale, List<SourceMember> Ambiguous) Compare(
        IReadOnlyCollection<SourceMember> names, IReadOnlyCollection<SourceMember> members)
    {
        var written = names.ToHashSet();
        var byBareName = members.Distinct().ToLookup(m => m with { Type = "" });
        var missing = members.Distinct().Where(m => !written.Contains(m) && !written.Contains(m with { Type = "" })).ToList();
        var stale = written.Where(n => n.Type.Length == 0 ? !byBareName.Contains(n) : !byBareName[n with { Type = "" }].Contains(n)).ToList();
        var ambiguous = written.Where(n => n.Type.Length == 0 && (byBareName[n].Count() > 1 || written.Any(o => o != n && o with { Type = "" } == n))).ToList();
        return (missing, stale, ambiguous);
    }

    [GeneratedRegex(@"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|internal|protected|static|sealed|abstract|partial|readonly|ref|file|unsafe|new)\s+)*(?:record\s+struct|record\s+class|record|class|struct|interface)\s+(\w+)")]
    private static partial Regex TypeDeclaration();
}

/// <summary>A member (all its overloads) of a type of a project; <paramref name="Type"/> is empty in a register name that needs no type.</summary>
internal sealed record SourceMember(string Project, string Type, string Member)
{
    public override string ToString() => $"{Project}{(Type.Length > 0 ? "/" + Type : "")}#{Member}";
}
