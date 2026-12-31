using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Arcanum.Data.Fixes;

/// <summary>
/// DF12 (ARC-SCRIPT-6942, owner decision 2027-01-01, both rule modes): the masters of the sixteen colleges offer the test for the mastery of their college. The mastery itself asks for all five spells of the college (0x4B1CF0, ledger SB7), and
/// the offers do not, so a hero without them passes the test for nothing; the water master asks for the five spells of Divination instead of his own. Under the fix every reply that leads to an offer asks for the five spells of the
/// master's college. The numbers are the installed dialogs' records (no game text).
/// </summary>
public static partial class MasteryTestFix
{
    public const string Row = "DF12";

    /// <summary>The dialog of the first college's master; the others follow in the order of the colleges.</summary>
    public const int FirstDialog = 1970;

    internal const int Colleges = 16;

    /// <summary>One row for each record of the NPC that begins an offer.</summary>
    public static IReadOnlyList<DlgDataFix> Fixes { get; } =
    [
        .. Offers("mm_conveyance", 0, "cdd1dc209a3845a05e5a19cde08475d55d37c8191bdc8431153d78cc876983de", 101),
        .. Offers("mm_divination", 1, "88ce95e5181870e3c6ac5cb00b97036d5c56a678b8b4266b2fcaaea4d178d871", 101),
        .. Offers("mm_air", 2, "e4c55d1f34943325bd866dd538f5a28968e27d07e795bca0e617ed6ab3da5c18", 101),
        .. Offers("mm_earth", 3, "b3b35c4703a06f1963c1fe84d0b814c0abe7ab1667e02a5e89d63679440b665a", 101),
        .. Offers("mm_fire", 4, "477442211eec6ac75dc1f887dc40369ea3d8376ae4d602d4ef1a50a350978e8b", 101),
        .. Offers("mm_water", 5, "a7f42893de753b08d404871686b94a1a2b4840364ad70286de500d9eafd53748", 260, 415),
        .. Offers("mm_force", 6, "4bc2ed0e3e11b6dcd7bc829ab8a2f5d4f844ccf3b1f3c90fdb1bda7637381f5e", 101),
        .. Offers("mm_mental", 7, "8c84c2fcc5b2cb0ca42a4bd4eeb3a6225790ee1df88ceb9be0dc4ac9c514b658", 101),
        .. Offers("mm_meta", 8, "618a33f31bb4f18ff01664f30e3252b2b6f8ca4ef3f0bbc6e7b24ed7be775eb3", 101),
        .. Offers("mm_morph", 9, "65c5b7a21ce605216c4b37d0ef358dbc926315912cc27ae4ee9af114dbe3cff7", 107),
        .. Offers("mm_nature", 10, "323a37dca3cfe977c642c0a2412bcbffd7d6751e4561f0ba00742283b5ff16ed", 101),
        .. Offers("mm_necro_black", 11, "3d41adf2c98ba266ed2ff122b1e382b79553622741faf0104c7836c058627c11", 101),
        .. Offers("mm_necro_white", 12, "46dd048dce844b142c127d72d5e1f154adafd9331ba575bd5f157fb38902057e", 101),
        .. Offers("mm_phantasm", 13, "d43a70ab8395dd07662835484302001fd9248f0337912956342e6cf792137d32", 101),
        .. Offers("mm_summoning", 14, "707416ac9a4a2fc09e1484ee0e27efd4784a711660f44423a040fdf536c31876", 100),
        .. Offers("mm_temporal", 15, "23623fc8ed966df7336bdcc35cc5f8ce3e06dea0678f2060fc91287ae2630335", 101),
    ];

    private static IEnumerable<DlgDataFix> Offers(string name, int college, string sha256, params int[] records) =>
        records.Select(record => new DlgDataFix(Row, $"dlg/{FirstDialog + college:00000}{name}.dlg", sha256, DlgFixOperation.AskFiveSpells, record) { College = college });

    /// <summary>
    /// The defect: player replies that lead to the NPC record <paramref name="offer"/> without a test of the five spells of <paramref name="college"/>. The test is added at the end of the condition; one of another college is turned to this one.
    /// Null when no reply lacks it.
    /// </summary>
    internal static byte[]? AskFiveSpells(byte[] bytes, DlgDocument document, int offer, int college)
    {
        if (!document.TryGetRecord(offer, out var named) || named!.Role != DlgRecordRole.Npc) return null;
        var asked = string.Create(CultureInfo.InvariantCulture, $"sc{college} 5");
        var edited = bytes;
        // From the end of the file, so that the places before an edit stay.
        foreach (var condition in document.Records.Where(r => r.Role == DlgRecordRole.Player && r.ResponseValue == offer).Select(r => r.Condition).OrderByDescending(field => field.PayloadOffset))
        {
            var text = Encoding.Latin1.GetString(condition.Bytes.ToArray());
            var fixedText = FiveSpells().IsMatch(text) ? FiveSpells().Replace(text, asked) : text.Length == 0 ? asked : $"{text}, {asked}";
            if (fixedText == text) continue;
            edited = [.. edited[..condition.PayloadOffset], .. Encoding.Latin1.GetBytes(fixedText), .. edited[(condition.PayloadOffset + condition.Length)..]];
        }
        return ReferenceEquals(edited, bytes) ? null : edited;
    }

    [GeneratedRegex(@"\bsc\s*\d+ 5\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FiveSpells();
}
