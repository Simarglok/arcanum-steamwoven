namespace Arcanum.Executable.Tests;

/// <summary>ARC-DEV-3615: lookups on <see cref="PeImage"/> that only tests need.</summary>
internal static class PeImageFixture
{
    /// <summary>The section holding the absolute address, if any.</summary>
    public static PeSection? SectionAt(this PeImage image, uint address)
    {
        var rva = address - image.ImageBase;
        foreach (var section in image.Sections)
            if (rva >= section.VirtualAddress && rva - section.VirtualAddress < section.MappedSize) return section;
        return null;
    }
}
