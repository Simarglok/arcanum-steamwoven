using System.Text.RegularExpressions;
using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

// ARC-DEV-5686: an image the rendering thread still holds is not disposed under it.
[TestClass]
public sealed class SoleOwnerReleaseTests
{
    private sealed class Shared { public int Owners = 1; public int Disposed; }

    private static SoleOwnerRelease<Shared> Create() => new(item => item.Owners <= 1, item => item.Disposed++);

    [TestMethod]
    public void AnObjectOnlyTheCallerHoldsIsDisposedAtOnce()
    {
        var release = Create(); var item = new Shared();
        release.Release(item);
        Assert.AreEqual((1, 0), (item.Disposed, release.Pending));
    }

    [TestMethod]
    public void AnObjectSomeoneElseHoldsWaitsAndIsDisposedOnce()
    {
        var release = Create(); var item = new Shared { Owners = 2 };
        release.Release(item);
        Assert.AreEqual((0, 1), (item.Disposed, release.Drain()));
        item.Owners = 1;
        Assert.AreEqual(0, release.Drain());
        Assert.AreEqual(0, release.Drain());
        Assert.AreEqual(1, item.Disposed);
    }

    [TestMethod]
    public void ALaterReleaseTakesTheFreedObjectsAndKeepsTheHeldOnes()
    {
        var release = Create();
        var freed = new Shared { Owners = 2 }; var held = new Shared { Owners = 2 }; var last = new Shared();
        release.Release(freed); release.Release(held);
        freed.Owners = 1;
        release.Release(last);
        Assert.AreEqual((1, 0, 1, 1), (freed.Disposed, held.Disposed, last.Disposed, release.Pending));
    }

    /// <summary>The client gives a texture no image that a plain <c>using</c> or <c>Dispose()</c> releases: such an image is a <c>HeldImage</c>.</summary>
    [TestMethod]
    public void TheClientDisposesNoImageItGaveToATexture()
    {
        var faults = ClientFiles().SelectMany(file => Faults(File.ReadAllText(file)).Select(name => $"{Path.GetFileName(file)}: {name}")).ToArray();
        Assert.AreEqual(0, faults.Length, string.Join("; ", faults));
    }

    private static string[] ClientFiles()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Arcanum.Steamwoven.sln"))) root = root.Parent;
        Assert.IsNotNull(root, "the repository root");
        var files = Directory.GetFiles(Path.Combine(root.FullName, "src", "Arcanum.Godot"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToArray();
        Assert.IsTrue(files.Length > 100, $"{files.Length} client files");
        return files;
    }

    [TestMethod]
    public void TheCheckSeesEachFormOfTheFault()
    {
        Assert.AreEqual(1, Faults("{ using var image = Make(); texture.Update(image); }").Count());
        Assert.AreEqual(1, Faults("{ using (ready) hd = ImageTexture.CreateFromImage(ready); }").Count());
        Assert.AreEqual(1, Faults("{ var a = new Image(); var t = ImageTexture.CreateFromImage(a); a.Dispose(); }").Count());
        Assert.AreEqual(1, Faults("{ using var image = Make(); var t = _createTexture(image); }").Count());
        Assert.AreEqual(1, Faults("{ using Image image = Make(); texture.Update(image); }").Count());
        Assert.AreEqual(1, Faults("{ using (var image = Make()) texture.Update(image); }").Count());
        Assert.AreEqual(1, Faults("{ using var frame = Read(); TransitionPanel().SetStill(frame); }").Count());
        Assert.AreEqual(0, Faults("{ using HeldImage image = Make(); texture.Update(image); }").Count());
        Assert.AreEqual(0, Faults("{ using var image = Read(); Look(image); }\n    }\n    { texture.Update(image); }").Count());
    }

    /// <summary>The client updates a texture from no image it keeps in a field: written again, such an image changes under the rendering thread (ARC-DEV-5745).</summary>
    [TestMethod]
    public void TheClientUpdatesNoTextureFromAnImageItKeeps()
    {
        var faults = ClientFiles().SelectMany(file => KeptUpdates(File.ReadAllText(file)).Select(name => $"{Path.GetFileName(file)}: {name}")).ToArray();
        Assert.AreEqual(0, faults.Length, string.Join("; ", faults));
        Assert.AreEqual("_image,_lightImage", string.Join(',', KeptUpdates("_texture.Update(_image); _texture!.Update(_lightImage!); texture.Update(image);")));
    }

    // Sees only a field given by its own name (_name); a local alias, this._name or _name.Value is not seen.
    private static IEnumerable<string> KeptUpdates(string source) => Regex.Matches(source, @"\.Update\((_\w+)!?\)").Select(match => match.Groups[1].Value);

    // One member at a time: a name is a fault when the member both gives it to a texture (or to the transition panel, which makes one)
    // and releases it plainly. An image handed on through any other method is not seen.
    private static IEnumerable<string> Faults(string source) =>
        Regex.Split(source, @"\r?\n    \}\r?\n").SelectMany(member =>
            Regex.Matches(member, @"(?:CreateFromImage|_createTexture|\.Update|\.SetImage|\.SetStill)\((\w+)(?:\.Value)?\)").Select(match => match.Groups[1].Value).Distinct()
                .Where(name => Regex.IsMatch(member, $@"using \(?(?:var|Image\??) {name}\b|using \({name}\)|\b{name}\??\.Dispose\(\)")));
}
