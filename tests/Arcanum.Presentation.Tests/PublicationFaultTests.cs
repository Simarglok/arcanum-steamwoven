using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The log line of a failed scene publication names the fault and no folder of the player's.</summary>
[TestClass]
public sealed class PublicationFaultTests
{
    private static Exception Thrown(Exception error)
    {
        try { throw error; }
        catch (Exception caught) { return caught; }
    }

    [TestMethod]
    public void The_type_the_message_and_the_methods_are_named()
    {
        var text = PublicationFault.Describe(Thrown(new KeyNotFoundException("no frame 'missing-key'")));
        StringAssert.StartsWith(text, "KeyNotFoundException: no frame 'missing-key' | at ");
        StringAssert.Contains(text, nameof(PublicationFaultTests) + "." + nameof(Thrown));
        Assert.IsFalse(text.Contains(".cs", StringComparison.Ordinal), text);
    }

    [TestMethod]
    [DataRow("Could not find file '/Users/some body/Library/Application Support/Game/a b.dat'.", "Could not find file '<path>/a b.dat'.")]
    [DataRow("""Could not find file 'C:\Users\some body\Game\a.dat'.""", "Could not find file '<path>/a.dat'.")]
    [DataRow("/Users/somebody/a.dat is gone", "<path>/a.dat is gone")]
    [DataRow("Could not find file '/Volumes/Bob's Disk/Games/Arcanum/a.dat'.", "Could not find file '<path>/a.dat'.")]
    [DataRow("frame 3/4 of art/critter/HMM.art", "frame 3/4 of art/critter/HMM.art")]
    public void The_folders_of_a_path_are_left_out(string message, string logged)
        => StringAssert.StartsWith(PublicationFault.Describe(new IOException(message)), "IOException: " + logged + " | at ");

    [TestMethod]
    public void The_home_folder_is_not_named_when_the_path_ends_with_it()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        StringAssert.StartsWith(PublicationFault.Describe(new IOException($"Access to the path '{home}' is denied; '{home}/Library/a.dat' too")),
            "IOException: Access to the path '<home>' is denied; '<home><path>/a.dat' too | at ");
    }

    [TestMethod]
    public void A_long_message_is_cut_and_an_exception_never_thrown_has_no_methods()
    {
        var text = PublicationFault.Describe(new InvalidOperationException(new string('x', 5000) + "\nsecond"));
        Assert.IsTrue(text.Length < 500 && text.EndsWith("... | at ", StringComparison.Ordinal), text);
    }
}
