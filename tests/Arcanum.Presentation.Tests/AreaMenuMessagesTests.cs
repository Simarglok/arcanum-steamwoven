using Arcanum.Presentation.Hud;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>What the bottom message window shows under the six menu windows (ledger MW27, MW32), one rule for all of them.</summary>
[TestClass]
public sealed class AreaMenuMessagesTests
{
    private const int Accept = 7003, Back = 7002;
    private static readonly AreaMainMenuTexts Texts = AreaMainMenuTexts.From(number => number switch
    {
        AreaMainMenuTexts.ButtonHintTitle => "Title", Accept => "Next", Back => "Previous", _ => null,
    }, "test");

    private static AreaMenuMessages Over(AreaMenuWindow window)
    {
        var messages = new AreaMenuMessages();
        messages.Show(window);
        return messages;
    }

    [TestMethod]
    [DataRow(AreaMenuWindow.PickCharacter)]
    [DataRow(AreaMenuWindow.NewCharacter)]
    [DataRow(AreaMenuWindow.CharacterEditor)]
    [DataRow(AreaMenuWindow.Shop)]
    public void A_button_writes_its_hint_and_leaving_it_blanks(AreaMenuWindow window)
    {
        var messages = Over(window);
        Assert.IsNull(messages.Log.Shown, "blank at rest");
        messages.Point(Texts, Accept, 0);
        Assert.AreEqual(AreaMessageEntry.Text(AreaMessageKind.Hover, "Title\nNext"), messages.Log.Shown);
        messages.Point(Texts, Back, 1);
        Assert.AreEqual("Title\nPrevious", messages.Log.Shown!.Title);
        messages.Point(Texts, null, 2);
        Assert.IsNull(messages.Log.Shown);
        Assert.AreEqual(0, messages.Log.Count, "a hint is never stored");
    }

    [TestMethod]
    public void A_text_the_game_lacks_is_not_written()
    {
        var messages = Over(AreaMenuWindow.NewCharacter);
        messages.Point(Texts, 7050, 0);
        Assert.IsNull(messages.Log.Shown);
        messages.Point(AreaMainMenuTexts.Project("no game"), Accept, 0);
        Assert.IsNull(messages.Log.Shown);
    }

    // 0x550770, 0x5509C0: no icon, no history, no three seconds before or after it.
    [TestMethod]
    public void The_name_refusal_is_plain_text_that_the_next_hint_replaces_at_once()
    {
        var messages = Over(AreaMenuWindow.NewCharacter);
        messages.Point(Texts, Accept, 10_000);
        messages.Write("Refused");
        var draw = AreaMessageLayout.Draw(messages.Log.Shown!);
        Assert.IsNull(draw.Icon);
        var text = draw.Texts.Single();
        Assert.AreEqual((AreaMessageLayout.Window, AreaMessageFont.Text, "Refused", true, true), (text.Rect, text.Font, text.Text, text.Centre, text.Middle));
        Assert.AreEqual(0, messages.Log.Count);
        Assert.IsFalse(messages.Point(Texts, Accept, 10_001));
        Assert.AreEqual("Refused", messages.Log.Shown!.Title, "a move over the same button writes nothing");
        messages.Point(Texts, Back, 10_002);
        Assert.AreEqual("Title\nPrevious", messages.Log.Shown!.Title);
        messages.Write("Refused");
        messages.Point(Texts, null, 10_003);
        Assert.IsNull(messages.Log.Shown, "leaving the button clears it");
    }

    // 0x546EE0: only a button with a hint number calls the clear.
    [TestMethod]
    public void Moves_outside_the_hinted_buttons_keep_a_refusal()
    {
        var messages = Over(AreaMenuWindow.NewCharacter);
        messages.Write("Refused");
        messages.Point(Texts, null, 0);
        Assert.AreEqual("Refused", messages.Log.Shown!.Title);
    }

    [TestMethod]
    public void The_refusal_shows_within_the_pause_of_a_stored_message()
    {
        var messages = Over(AreaMenuWindow.CharacterEditor);
        messages.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "No points"), 1_000);
        messages.Write("Refused");
        Assert.AreEqual("Refused", messages.Log.Shown!.Title);
    }

    [TestMethod]
    public void A_hint_within_three_seconds_of_a_stored_message_is_dropped_and_leaving_still_blanks()
    {
        var messages = Over(AreaMenuWindow.CharacterEditor);
        messages.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "No points"), 1_000);
        messages.Point(Texts, Accept, 4_000);
        Assert.AreEqual("No points", messages.Log.Shown!.Title);
        messages.Point(Texts, Accept, 9_000);
        Assert.AreEqual("No points", messages.Log.Shown!.Title, "the hint is dropped, not kept for later");
        messages.Point(Texts, null, 9_001);
        Assert.IsNull(messages.Log.Shown);
        messages.Point(Texts, Accept, 9_002);
        Assert.AreEqual("Title\nNext", messages.Log.Shown!.Title);
    }

    [TestMethod]
    public void Another_window_starts_blank_and_the_same_button_writes_its_hint_again()
    {
        var messages = Over(AreaMenuWindow.CharacterEditor);
        messages.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "No points"), 0);
        messages.Point(Texts, Accept, 5_000);
        messages.Show(AreaMenuWindow.Shop);
        Assert.IsNull(messages.Log.Shown);
        messages.Point(Texts, Accept, 5_001);
        Assert.AreEqual("Title\nNext", messages.Log.Shown!.Title);
        messages.Show(AreaMenuWindow.Shop);
        Assert.IsNotNull(messages.Log.Shown, "a redraw of the same window keeps the text");
        messages.Show(null);
        messages.Show(AreaMenuWindow.NewCharacter);
        Assert.IsNull(messages.Log.Shown);
        Assert.AreEqual(1, messages.Log.Count, "the history stays for the scroll areas, as in the original");
        messages.Reset();
        Assert.AreEqual((0, true), (messages.Log.Count, messages.Log.Shown is null), "the end of the menu empties it");
    }

    [TestMethod]
    public void The_menu_gives_the_name_refusal_once_a_press()
    {
        var menu = new AreaMainMenu(Texts, null) { Notice = "a note" };
        Assert.IsFalse(menu.NameRefused);
        Assert.IsNull(menu.TakeNameRefusal(), "another notice is not written into the window");
    }
}
