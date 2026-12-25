using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4749: when movies play and why not (the viewer's movies smoke keeps the real decoder and the screen).</summary>
[TestClass]
public sealed class AreaMovieRulesTests
{
    [TestMethod]
    public void Movies_play_in_the_packaged_game_or_where_a_check_turns_them_on()
    {
        Assert.IsTrue(AreaMovieRules.Enabled(false, false, true));
        Assert.IsFalse(AreaMovieRules.Enabled(false, true, true));
        Assert.IsFalse(AreaMovieRules.Enabled(false, false, false));
        Assert.IsTrue(AreaMovieRules.Enabled(true, true, false));
    }

    [TestMethod]
    public void The_refusal_names_the_first_thing_missing_and_asks_nothing_further()
    {
        AreaMovieTable Unasked() => throw new AssertFailedException("the table is not asked");
        Assert.AreEqual(AreaMovieRules.NotGameBuildRefusal, AreaMovieRules.Refusal(false, () => throw new AssertFailedException("decoder"), "X", Unasked));
        Assert.AreEqual("movies need ffmpeg (unpack or copy the game again, install it or set X)", AreaMovieRules.Refusal(true, () => true, "X", Unasked));
        Assert.AreEqual("the movie table is not read: no game folder", AreaMovieRules.Refusal(true, () => false, "X", () => AreaMovieTable.None("no game folder")));
    }

    [TestMethod]
    public void A_queue_of_loading_pictures_needs_no_decoder()
    {
        Assert.IsTrue(AreaMovieRules.Refuses(true, true, false, () => null));
        Assert.IsTrue(AreaMovieRules.Refuses(false, false, false, () => null));
        Assert.IsFalse(AreaMovieRules.Refuses(false, true, false, () => "no decoder"));
        Assert.IsTrue(AreaMovieRules.Refuses(false, true, true, () => "no decoder"));
        Assert.IsFalse(AreaMovieRules.Refuses(false, true, true, () => null));
    }
}
