namespace Arcanum.Presentation.Launcher;

public enum LauncherBackKind { Nothing, Keep, ToCancel, ToLine, UpOneFolder, ToOpener, ToPlay, ToQuit }

/// <summary>Where B leads.</summary>
/// <param name="Text">What the prompt says; empty when B does nothing.</param>
public readonly record struct LauncherBack(LauncherBackKind Kind, string Text);

/// <summary>Which page the player is on, and who opened a page below another: B leads back to that very line. No step of it loses a choice, since each is stored at once. (ARC-UI-6743)</summary>
public sealed class LauncherWay
{
    private readonly Stack<(LauncherPage Page, LauncherFocus Focus)> _openers = [];

    public LauncherPage Page { get; private set; }

    /// <summary>The tab that is marked: the page itself, or the one its line of pages began on. The first page opens others only in passing, so the page a lower one belongs to counts then.</summary>
    public LauncherPage Tab => LauncherModel.Tabs.Contains(Page) ? Page : _openers.Count > 0 && _openers.Last().Page is not LauncherPage.Play and var root ? root : LauncherModel.Above(Page);

    /// <summary>Opens a page from <paramref name="from"/>. A lower page remembers it; one of the five forgets who opened what.</summary>
    public void Open(LauncherPage page, LauncherFocus from = default)
    {
        if (page == Page) return;
        if (LauncherModel.Tabs.Contains(page)) _openers.Clear(); else _openers.Push((Page, from));
        Page = page;
    }

    /// <summary>Whether LB (-1) or RB (1) leads somewhere; in the list of folders they go ten rows.</summary>
    public bool Turns(int by) => Page == LauncherPage.Folders || At(by) is not null;

    /// <summary>LB or RB: the page before or after the marked tab. False at the ends.</summary>
    public bool Turn(int by)
    {
        if (Page == LauncherPage.Folders || At(by) is not { } page) return false;
        Open(page);
        return true;
    }

    private LauncherPage? At(int by)
    {
        for (var at = 0; at < LauncherModel.Tabs.Count; at++)
            if (LauncherModel.Tabs[at] == Tab) return at + by >= 0 && at + by < LauncherModel.Tabs.Count ? LauncherModel.Tabs[at + by] : null;
        return null;
    }

    /// <summary>Where B leads from <paramref name="focus"/>. It ends nothing by itself.</summary>
    public LauncherBack Back(LauncherState state, LauncherFocus focus, LauncherQuestion? question = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (question is not null) return new(LauncherBackKind.Keep, question.Keep);
        if (LauncherModel.Work(state) is not null) return focus.Spot == LauncherSpot.Cancel ? default : new(LauncherBackKind.ToCancel, "To Cancel");
        if (Page == LauncherPage.Folders && focus.Spot is not (LauncherSpot.Choice or LauncherSpot.Action)) return state.Folders?.Folder is not null ? new(LauncherBackKind.UpOneFolder, "Up") : ToOpener();
        if (focus.Spot is LauncherSpot.Choice or LauncherSpot.Action) return new(LauncherBackKind.ToLine, "To the list");
        if (!LauncherModel.Tabs.Contains(Page)) return ToOpener();
        if (Page != LauncherPage.Play) return new(LauncherBackKind.ToPlay, "To Play");
        return focus.Spot == LauncherSpot.Quit ? default : new(LauncherBackKind.ToQuit, "To Quit");
    }

    private LauncherBack ToOpener()
        => new(LauncherBackKind.ToOpener, "To " + (Opener is LauncherPage.Steam ? "the steps" : LauncherModel.NameOf(Opener)));

    private LauncherPage Opener => _openers.Count > 0 ? _openers.Peek().Page : LauncherModel.Above(Page);

    /// <summary>Goes to who opened this page and gives the focus that was there; null when it is not known, and the page then begins where it always does.</summary>
    public LauncherFocus? Return()
    {
        var known = _openers.TryPop(out var opener);
        Page = known ? opener.Page : LauncherModel.Above(Page);
        return known ? opener.Focus : null;
    }
}
