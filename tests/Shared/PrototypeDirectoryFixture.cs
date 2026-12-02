using System.Globalization;

namespace Arcanum.Data.Characters;

/// <summary>
/// A lookup over one loose prototype directory: file <c>NNNNNN - *.pro</c> by number, ASCII case-insensitive on the
/// extension. More than one match is <see cref="PrototypeFileStatus.Ambiguous"/>. For tests only: it sees no archive and no
/// other folder, while game code reads prototypes through <see cref="Content.ContentPrototypes"/> (ARC-DATA-026), the files
/// the original reads.
/// </summary>
internal static class PrototypeDirectoryFixture
{
    public static Func<int, PrototypeFile> Lookup(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        return number =>
        {
            if (number is < 0 or > 999_999) return new(PrototypeFileStatus.Missing, null);
            var prefix = number.ToString("D6", CultureInfo.InvariantCulture) + " - ";
            string[] matches;
            try
            {
                matches = Directory.EnumerateFiles(directory, prefix + "*")
                    .Where(path => Path.GetFileName(path).EndsWith(".pro", StringComparison.OrdinalIgnoreCase)).ToArray();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(PrototypeFileStatus.Unreadable, null); }
            if (matches.Length == 0) return new(PrototypeFileStatus.Missing, null);
            if (matches.Length > 1) return new(PrototypeFileStatus.Ambiguous, null);
            try
            {
                var info = new FileInfo(matches[0]);
                if (info.Length > PremadeHeroReader.MaxPrototypeBytes) return new(PrototypeFileStatus.TooLarge, null);
                return new(PrototypeFileStatus.Found, File.ReadAllBytes(matches[0]));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new(PrototypeFileStatus.Unreadable, null); }
        };
    }
}
