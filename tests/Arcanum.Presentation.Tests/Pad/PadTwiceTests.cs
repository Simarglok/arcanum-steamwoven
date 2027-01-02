using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The rule of two quick presses (<see cref="PadStack.QuietAfterA"/>): the second A within its time does nothing, on no page.</summary>
[TestClass]
public sealed class PadTwiceTests
{
    // Every page as it opens. A new page fails the test below until it has a scene here.
    internal static IEnumerable<Func<PadScene>> Scenes() =>
    [
        .. PadBagPageTests.Scenes(), .. PadReadingPageTests.Scenes(), .. PadTypingPageTests.Scenes(), .. PadMenuPagesTests.Scenes(), .. PadTalkPageTests.Scenes(), .. PadWorldPageTests.Scenes(),
        .. PadListTests.Scenes(), .. PadLogbookPageTests.Scenes(), .. PadCharacterPageTests.Scenes(), .. PadChoicePageTests.Scenes(), .. PadTurnPageTests.Scenes(), .. PadNamesPageTests.Scenes(), .. PadFatePageTests.Scenes(), .. PadRestPageTests.Scenes(),
        .. PadLandMapPageTests.Scenes(), .. PadTownMapPageTests.Scenes(), .. PadSchematicsPageTests.Scenes(), .. PadSpellsPageTests.Scenes(), .. PadSlotsPageTests.Scenes(), .. PadCompanionsPageTests.Scenes(), .. PadPutPageTests.Scenes(),
        .. PadExchangePageTests.Scenes(), .. PadTradePageTests.Scenes(), .. PadPocketPageTests.Scenes(), .. PadActiveSpellsTests.Scenes(),
    ];

    private static readonly ControllerButtons[] Once = [A], Twice = [A, A];

    [TestMethod]
    public void Two_quick_presses_change_what_one_changes_on_every_page()
    {
        var (seen, wrong, acted) = (new HashSet<Type>(), new List<string>(), 0);
        foreach (var open in Scenes())
        {
            var first = open();
            var stack = first.Pad.Stack;
            seen.UnionWith(stack.Layers.Select(page => page.GetType()));
            var page = stack.Top;
            var places = page.Elements().Where(element => element.TakesFocus).Select(element => (string?)element.Id).DefaultIfEmpty(null).ToArray();
            var action = page.Layer.Rows.Entries.FirstOrDefault(row => row.Button == A)?.Id;
            foreach (var place in places)
            {
                // A letter that is typed is the one thing that may come in quick succession.
                var quick = action is not null && page.Quick(action, place);
                Assert.IsTrue(!quick || page is PadTypingPage && place != PadTypingPage.Done, $"{first.Name}, {place}: only a key of the letters is quick");
                if (quick) continue;
                var (none, once, twice) = (After(open(), place, []), After(open(), place, Once), After(open(), place, Twice));
                if (once != none) acted++;
                if (once != twice) wrong.Add($"{first.Name}, {place}: {once} // {twice}");
            }
        }
        Assert.AreEqual("", string.Join("\n", wrong));
        Assert.IsGreaterThan(30, acted, "the presses did something");
        var pages = typeof(PadStack).Assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IPadPage))).Except([typeof(PadOriginalPage)]);
        Assert.AreEqual("", string.Join(", ", pages.Except(seen).Select(type => type.Name)), "every page has a scene");
    }

    // What the player sees and the game was told, after the presses and some calm.
    private static string After(PadScene scene, string? place, ControllerButtons[] presses)
    {
        var pad = scene.Pad;
        if (place is not null) pad.Stack.SetFocus(place);
        pad.Wait(.02); scene.Follow();
        for (var i = 0; i < 2; i++)
        {
            if (i < presses.Length) pad.Quick(presses[i]); else pad.Wait(.034);
            scene.Follow();
        }
        pad.Wait(.5); scene.Follow();
        return Seen(scene);
    }

    internal static string Seen(PadScene scene)
    {
        var stack = scene.Pad.Stack;
        return string.Join(" > ", stack.Layers.Select(page => page.Layer.Id)) + " | " + stack.Focus + " | " + scene.Orders() + " | "
            + string.Join(";", stack.Layers.SelectMany(page => page.Elements()).Select(element => $"{element.Id}={element.Text}{element.Detail}{element.Marked}"));
    }

    private static (PadStack Stack, TestPage Page, Action<string, ControllerButtons, double> Play) Client()
    {
        var page = new TestPage(new("page", PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("sort", "Sort", Y)), new PadElement("a", PadElementKind.Entry, new(100, 100, 300, 72), "a", 24));
        var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), page));
        var last = "window";
        stack.Follow(last);
        void Play(string screen, ControllerButtons held, double seconds) { stack.Play(last, [], new(held), PadHoldMode.Hold, seconds); stack.Follow(last = screen); }
        Play("window", None, .02);
        return (stack, page, Play);
    }

    [TestMethod]
    public void An_A_that_changed_a_window_of_the_original_is_followed_by_the_wait_too()
    {
        // The window takes the press; the page comes some frames later.
        var (stack, page, play) = Client();
        play("window", A, .02); play("window", None, .02);
        Assert.IsFalse(stack.RefusesA, "nothing changed yet, and the windows of the original keep their own time");
        play("page", None, .05);
        Assert.IsTrue(stack.RefusesA);
        play("page", A, .05); play("page", None, .02);
        Assert.IsEmpty(page.Done);
        play("page", None, .25); play("page", A, .02); play("page", None, .02);
        CollectionAssert.AreEqual(new[] { "use a" }, page.Done);
    }

    [TestMethod]
    public void Another_button_brings_no_wait_and_a_hold_is_meant()
    {
        var (stack, page, play) = Client();
        play("window", A, .02); play("window", None, .02); play("window", B, .02); play("page", None, .02);
        Assert.IsFalse(stack.RefusesA, "B changed the window, not the A before it");
        play("page", A, .02); play("page", None, .02); play("page", Y, .02); play("page", None, .02); play("page", Y, .02); play("page", None, .02);
        CollectionAssert.AreEqual(new[] { "use a", "sort a", "sort a" }, page.Done, "Y knows no wait");
        page.Done.Clear();
        play("page", A, .02); play("page", A, .25); play("page", A, .25); play("page", None, .02);
        CollectionAssert.AreEqual(new[] { "more a" }, page.Done, "a hold that began early");
    }

    [TestMethod]
    public void It_lasts_a_quarter_of_a_second_and_another_device_ends_it()
    {
        var (stack, _, play) = Client();
        play("page", None, .02); play("page", A, .02); play("page", None, .02); play("page", None, .2);
        Assert.IsTrue(stack.RefusesA);
        play("page", None, .05);
        Assert.IsFalse(stack.RefusesA);
        play("page", A, .02); play("page", None, .02);
        Assert.IsTrue(stack.RefusesA);
        stack.Changed();
        Assert.IsFalse(stack.RefusesA);
    }
}
