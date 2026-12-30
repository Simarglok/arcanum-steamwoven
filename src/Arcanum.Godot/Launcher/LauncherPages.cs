using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The pages of the launcher screen with a button for each, in the order they were added: the first page always, a page of HD only while HD is On. With one page to show there are no buttons. A page is
/// any control: another one takes one more <see cref="Add"/>. The other pages are at least as high as the first, so what stands under them keeps its place. (ARC-UI-6538)
/// </summary>
public partial class LauncherPages : VBoxContainer
{
    private readonly List<(Button Button, Control Content, bool OfHd)> _pages = [];
    private readonly HBoxContainer _buttons = new() { Name = "Tabs" };
    private readonly Label _title;
    private bool _hd;

    /// <summary>The page shown, by its place among the added ones.</summary>
    public int Shown { get; private set; }

    /// <summary>Another page shows.</summary>
    public event Action? Turned;

    public LauncherPages(string title, Color colour)
    {
        Name = "Pages";
        var head = new HBoxContainer { Name = "Head" };
        head.AddChild(_buttons);
        head.AddChild(_title = new Label { Text = title, Modulate = colour, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 30), VerticalAlignment = VerticalAlignment.Center });
        AddChild(head);
    }

    public LauncherPages() : this("", Colors.Black) { }

    public void Add(string name, string text, Control content, bool ofHd)
    {
        var at = _pages.Count;
        var button = LauncherPanel.MakeButton("Tab" + name, text, () => Turn(at));
        button.ToggleMode = true;
        _pages.Add((button, content, ofHd));
        _buttons.AddChild(button);
        AddChild(content);
        Render();
    }

    /// <summary>Whether the pages of HD are offered; without them the first page shows.</summary>
    public void OfferHd(bool on)
    {
        _hd = on;
        if (!on && _pages[Shown].OfHd) Turn(0); else Render();
    }

    public void Turn(int page)
    {
        if (_pages[page].OfHd && !_hd) return;
        var turned = page != Shown;
        Shown = page;
        Render();
        if (turned) Turned?.Invoke();
    }

    /// <summary>Gives the page shown the height the first page has at the present width; called with every layout of the screen.</summary>
    public void Level()
    {
        if (Shown == 0) return;
        var first = _pages[0].Content;
        first.Size = new Vector2(Size.X, 0);
        _pages[Shown].Content.CustomMinimumSize = new Vector2(0, first.GetCombinedMinimumSize().Y);
    }

    /// <summary>More than one page is offered.</summary>
    internal bool Several => _buttons.Visible;

    /// <summary>The offered page before or after the one shown, and the focus on its button.</summary>
    internal void Step(int by)
    {
        var offered = Enumerable.Range(0, _pages.Count).Where(at => _hd || !_pages[at].OfHd).ToArray();
        if (offered.Length < 2) return;
        Turn(offered[Math.Clamp(Array.IndexOf(offered, Shown) + by, 0, offered.Length - 1)]);
        _pages[Shown].Button.GrabFocus();
    }

    private void Render()
    {
        var offered = _pages.Count(page => _hd || !page.OfHd);
        _buttons.Visible = offered > 1;
        _title.HorizontalAlignment = offered > 1 ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        for (var at = 0; at < _pages.Count; at++)
        {
            var (button, content, ofHd) = _pages[at];
            button.Visible = _hd || !ofHd;
            button.SetPressedNoSignal(at == Shown);
            content.Visible = at == Shown;
        }
    }
}
