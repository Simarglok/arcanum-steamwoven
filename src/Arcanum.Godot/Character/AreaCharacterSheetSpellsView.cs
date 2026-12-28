using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-077: the spells page of the character sheet in the original's look (<see cref="AreaCharacterSheetSpellsLayout"/>, ledger CHW17–CHW22):
/// a control of 235 × 325 at the sheet's (503, 63), drawn in the page's own coordinates. Art 31 with sixteen college tabs (the shown college's
/// tab pressed), then the college's five spells, each a 32 × 32 icon (the next spell and the ones above it greyed), the name in Morph15 and the
/// minimum level in Pork12, a + over the next spell's icon and a − over the highest known one. The pointer over a tab or a spell writes its
/// hint to the message window. A button takes the pointer on its rectangle (PROJECT); a button acts on the press (ARC-UI-5430).
/// </summary>
public partial class AreaCharacterSheetSpellsView : Control
{
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private readonly Dictionary<int, Texture2D> _grey = [];
    private AreaCharacterSheetFonts? _fonts;
    private AreaCharacterSheetTexts _texts = AreaCharacterSheetTexts.Project("not set");
    internal AreaSpellsPageView? _spells;
    private AreaCharacterSheetSpellsLayout.Hit? _hovered;
    // ARC-UI-5430: the + and − are push buttons, the college tabs a radio group, the rows hover regions.
    private readonly AreaHeldPress<AreaCharacterSheetSpellsLayout.Hit> _press = new(hit => hit.Part switch
    {
        AreaCharacterSheetSpellsLayout.Part.Plus or AreaCharacterSheetSpellsLayout.Part.Minus => AreaPressKind.Push,
        AreaCharacterSheetSpellsLayout.Part.CollegeTab => AreaPressKind.Radio,
        _ => AreaPressKind.None,
    });
    private Vector2 _pointer;
    /// <summary>The part whose text the pointer's rest writes (the original's stored button id, ledger R6473-1).</summary>
    private AreaCharacterSheetSpellsLayout.Hit? _told;

    /// <summary>ARC-UI-5430 (ledger CHW29): whether a held + or − goes on with the button its step put under the pointer (the Original rules); read at each step. Null: no.</summary>
    public Func<bool>? HeldStepAlternates { get; set; }

    /// <summary>A college tab pressed (0..15).</summary>
    public event Action<int>? CollegeSelected;
    /// <summary>The + (true) or − of the shown college, pressed, and again while a refused one is held (ARC-UI-5430).</summary>
    public event Action<int, bool>? SpellPressed;
    /// <summary>The pointer is over a part (its entry), or left (null).</summary>
    public event Action<AreaMessageEntry?>? HoverEntryRequested;
    public event Action<int>? SoundRequested;
    /// <summary>The text bar entry of a spell 0..79 (the app builds it with the game bar's texts and the spell data); null: the page's own name line.</summary>
    public Func<int, AreaMessageEntry?>? SpellEntry { get; set; }
    /// <summary>ARC-UI-088: the NPC sheet of a dialog (mode 2) shows no + or −, and the next spell grey.</summary>
    public bool ReadOnly { get; set; }

    // ARC-UI-3035: the kit's sheet behind this page (the page draws its own panel art only while the kit has none).
    internal readonly AreaKitSheetView _kitSheet = new();
    // ARC-UI-3101: over the kit's sheet the college rings are cut to their gold circle and cast the generated shadow (they are separate arts with the old stone in their edge pixels).
    internal readonly AreaKitRoundPartsLayer _round = new();
    // The kit's faces of the stone Add and Remove. (ARC-UI-5960)
    internal readonly AreaKitFaceLayer _kitStones = new() { Name = "KitStones" };

    public override void _EnterTree() => AreaKitSheets.Changed += QueueRedraw;

    public override void _ExitTree() => AreaKitSheets.Changed -= QueueRedraw;

    public override void _Ready()
    {
        Name = "SheetSpells";
        var (x, y, width, height) = AreaCharacterSheetArtLayout.Panel;
        Position = new Vector2(x, y);
        Size = new Vector2(width, height);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        SetProcess(false);
        AreaArtTextDraw.Prepare(this);
        AddChild(_kitSheet);
        AddChild(_round);
        AddChild(_kitStones);
    }

    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaCharacterSheetFonts fonts, AreaCharacterSheetTexts texts)
    {
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        _texts = texts ?? throw new ArgumentNullException(nameof(texts));
        _grey.Clear();
    }

    public void ShowPage()
    {
        (_hovered, _told) = (null, null);
        _press.Drop();
        Visible = true;
        QueueRedraw();
    }

    public void Render(AreaSpellsPageView? spells)
    {
        _spells = spells;
        QueueRedraw();
        if (_hovered is null) return;
        // A press moves the + and − (the next and the last icon slot): the part under the pointer is found again.
        _hovered = HitAt(_pointer);
        // Its text comes with the next rest; a button still held keeps its own (0x538220).
        if (_told is not null && _press.Held is null) Tell(_hovered);
    }

    /// <summary>The pointer came to rest: the text of the part it entered is written, again at each rest (a hover entry shows only when nothing was stored in the last 3 s, ML2).</summary>
    internal void PointerRested()
    {
        if (Visible && _told is { } hit && EntryOf(hit) is { } entry) HoverEntryRequested?.Invoke(entry);
    }

    /// <summary>The pointer entered another part, or none: the text of the one it left goes at once (0x550720).</summary>
    private void Tell(AreaCharacterSheetSpellsLayout.Hit? part)
    {
        if (part == _told) return;
        var left = _told is not null;
        _told = part;
        if (left) HoverEntryRequested?.Invoke(null);
    }

    public void CloseView()
    {
        Tell(null);
        (_hovered, _spells) = (null, null);
        _press.Drop();
        Visible = false;
    }

    private Texture2D? Art(int number, int frame = 0) => AreaCharacterArtDraw.Art(_art, number, frame);

    private int Frames(int art) => _art.TryGetValue(art, out var frames) ? frames.Length : 1;

    private int Frame(int art, AreaCharacterSheetSpellsLayout.Hit hit, bool selected = false, int? frames = null) => selected ? AreaGameBarLayout.Frame(AreaBarButtonLook.Down, Math.Max(1, frames ?? Frames(art)))
        : AreaCharacterArtDraw.Frame(frames ?? Frames(art), _press.Held is not null, _press.Held == hit, _hovered == hit);

    private AreaCharacterSheetSpellsLayout.Hit? HitAt(Vector2 at) => _spells is null ? null : AreaCharacterSheetSpellsLayout.HitAt(at.X, at.Y, _spells,
        art => Art(art) is { } texture ? (texture.GetWidth(), texture.GetHeight()) : null, ReadOnly);

    /// <summary>The text bar entry of a hit: a college tab's, or the spell's (a row's, the + one's next, the − one's highest).</summary>
    private AreaMessageEntry? EntryOf(AreaCharacterSheetSpellsLayout.Hit hit)
    {
        if (_spells is null) return null;
        if (hit.Part == AreaCharacterSheetSpellsLayout.Part.CollegeTab) return AreaCharacterSheetSpellsLayout.CollegeEntry(_spells.Colleges[hit.Index]);
        var spell = _spells.College * AreaSpellsPage.Ranks + hit.Index;
        return SpellEntry?.Invoke(spell) ?? AreaMessageEntry.Text(AreaMessageKind.Hover, AreaSpellsPage.Hint(_spells.Spells[hit.Index]));
    }

    /// <summary>A copy of an icon with each pixel's grey (0x52C370 sums the three channels' lookups; the weights are not read, so the usual
    /// luminance is used, ledger CHW21 F0).</summary>
    private Texture2D Greyed(int art)
    {
        if (_grey.TryGetValue(art, out var known)) return known;
        return _grey[art] = InterfaceHd.Greyed(Art(art)!);
    }

    private void DrawArt(Texture2D? texture, (int X, int Y) place)
    {
        if (texture is not null) DrawTextureRect(texture, new Rect2(place.X, place.Y, texture.GetWidth(), texture.GetHeight()), false);
    }

    private void DrawText(AreaArtFontFace? face, string text, (int X, int Y) place, AreaSheetColour colour)
    {
        if (face is null || text.Length == 0) return;
        AreaArtTextDraw.Text(this, face, text, place.X, place.Y, AreaCharacterSheetArtLayout.Rgb(colour));
    }

    public override void _Draw()
    {
        if (_fonts is not { } fonts) { _round.Clear(); _kitStones.Show([]); return; }
        // ARC-UI-3035: the kit's sheet for this page, if any, stands behind and the page's own panel art is not drawn.
        _kitSheet.Set(AreaCharacterSheetSpellsLayout.BackgroundArt, Size);
        if (!_kitSheet.Shown) DrawArt(Art(AreaCharacterSheetSpellsLayout.BackgroundArt), (0, 0));
        if (_spells is null) { _round.Clear(); _kitStones.Show([]); return; }
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        for (var college = 0; college < AreaCharacterSheetSpellsLayout.Colleges; college++)
        {
            var art = AreaCharacterSheetSpellsLayout.CollegeArt(college);
            var hit = new AreaCharacterSheetSpellsLayout.Hit(AreaCharacterSheetSpellsLayout.Part.CollegeTab, college);
            var tab = Art(art, Frame(art, hit, selected: college == _spells.College));
            var place = AreaCharacterSheetSpellsLayout.CollegeTab(college);
            // ARC-UI-3320: over the kit's sheet the ring is the kit's face of the button in its look (idle, pressed, hover) where the kit holds one.
            if (_kitSheet.Shown && AreaKitSheets.RoundFace(art, Frame(art, hit, selected: college == _spells.College, frames: 3)) is { } face && AreaKitRoundPartsLayer.KitItem(art, face, place) is { } kit) rings.Add(kit);
            // ARC-UI-3101: else over the kit's sheet the ring goes through the round-part layer as the art's own frame.
            else if (_kitSheet.Shown && AreaKitRoundPartsLayer.Applies(art, tab)) rings.Add(new(art, tab!, new Rect2(place.X, place.Y, tab!.GetWidth(), tab.GetHeight())));
            else DrawArt(tab, place);
        }
        if (rings.Count > 0) _round.Show(rings); else _round.Clear();
        var rank = _spells.Rank;
        var stones = new List<AreaKitFaceLayer.Item>();
        for (var row = 0; row < AreaCharacterSheetSpellsLayout.Rows; row++)
        {
            var art = AreaCharacterSheetSpellsLayout.SpellArt(_spells.College, row);
            if (Art(art) is not null)
                DrawArt(AreaCharacterSheetSpellsLayout.Greyed(row, rank) ? Greyed(art) : Art(art), AreaCharacterSheetSpellsLayout.Icon(row));
            DrawText(fonts.Label, _spells.Spells[row].Name, AreaCharacterSheetSpellsLayout.Name(row), AreaCharacterSheetSpellsLayout.NameColour(row, rank, ReadOnly));
            DrawText(fonts.Pork, AreaCharacterSheetSpellsLayout.LevelText(_texts, _spells.Spells[row].MinimumLevel), AreaCharacterSheetSpellsLayout.Level(row),
                AreaCharacterSheetSpellsLayout.LevelColour(row, rank, ReadOnly));
        }
        if (!ReadOnly && AreaCharacterSheetSpellsLayout.PlusShown(rank))
            DrawStone(AreaCharacterSheetSpellsLayout.PlusArt, AreaCharacterSheetSpellsLayout.Icon(rank), new(AreaCharacterSheetSpellsLayout.Part.Plus, rank), stones);
        if (!ReadOnly && AreaCharacterSheetSpellsLayout.MinusShown(rank, _spells.FloorRank))
            DrawStone(AreaCharacterSheetSpellsLayout.MinusArt, AreaCharacterSheetSpellsLayout.Icon(rank - 1), new(AreaCharacterSheetSpellsLayout.Part.Minus, rank - 1), stones);
        _kitStones.Show(stones);
    }

    // The kit's face of the button's look in the art's rectangle, without it the art's own frame.
    private void DrawStone(int art, (int X, int Y) place, AreaCharacterSheetSpellsLayout.Hit hit, List<AreaKitFaceLayer.Item> stones)
    {
        if (AreaKitFaceLayer.Of(art, Frame(art, hit), Art(art), place) is { } stone) stones.Add(stone);
        else DrawArt(Art(art, Frame(art, hit)), place);
    }

    public override void _Notification(int what)
    {
        // ARC-UI-4836 (as ARC-UI-4794): the release never comes after the window loses the focus; the press goes, nothing is activated and no sound plays.
        if (what == NotificationWMWindowFocusOut)
        {
            if (!_press.Down) return;
            _press.Drop();
            QueueRedraw();
            return;
        }
        if (what != NotificationMouseExit || (_hovered is null && _told is null)) return;
        _hovered = null;
        Tell(null);
        QueueRedraw();
    }

    /// <summary>ARC-UI-5430: the polled mouse of a held button (ledger CHW29), once a frame while it is down.</summary>
    public override void _Process(double delta)
    {
        // A release that never reached the view must not leave a + spending.
        if (!AreaHeldButton.Down) { _press.Drop(); QueueRedraw(); }
        PollHeld((long)Time.GetTicksMsec());
    }

    internal void PollHeld(long now)
    {
        // A hidden view gets no release: nothing is held in it any more.
        if (!IsVisibleInTree()) _press.Drop();
        if (_press.Poll(HitAt(_pointer), now) is { } hit) PressOn(hit);
        if (!_press.Down) SetProcess(false);
    }

    /// <summary>A press record on a button (ledger CHW29): the chosen college's tab ignores it, everything else sounds and acts.</summary>
    private void PressOn(AreaCharacterSheetSpellsLayout.Hit hit)
    {
        if (hit.Part == AreaCharacterSheetSpellsLayout.Part.CollegeTab && hit.Index == _spells?.College) return;
        SoundRequested?.Invoke(AreaGameBarLayout.PressSound);
        Act(hit);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseMotion motion:
                _pointer = motion.Position;
                var over = HitAt(motion.Position);
                // A held button dragged onto another part leaves nothing and enters nothing (0x538220).
                if (_press.Held is not { } held || over is null || over == held) Tell(over);
                if (over == _hovered) break;
                _hovered = over;
                QueueRedraw();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _pointer = button.Position;
                var at = HitAt(button.Position);
                _hovered = at;
                if (button.Pressed)
                {
                    // As the world's held press: an event with no button down behind it has no repeats.
                    SetProcess(AreaHeldButton.Down);
                    if (_press.Press(at, (long)Time.GetTicksMsec()) is { } pressed) PressOn(pressed);
                }
                else if (_press.Release(at) is not null) SoundRequested?.Invoke(AreaGameBarLayout.ReleaseSound);
                QueueRedraw();
                AcceptEvent();
                break;
        }
    }

    private void Act(AreaCharacterSheetSpellsLayout.Hit hit)
    {
        if (_spells is null) return;
        switch (hit.Part)
        {
            case AreaCharacterSheetSpellsLayout.Part.CollegeTab: CollegeSelected?.Invoke(hit.Index); break;
            case AreaCharacterSheetSpellsLayout.Part.Plus: StepRank(_spells, true); break;
            case AreaCharacterSheetSpellsLayout.Part.Minus: StepRank(_spells, false); break;
        }
    }

    /// <summary>A college's + or −. A step taken remakes both buttons and puts the opposite one under the pointer: the original's next repeat takes the step back; Steamwoven takes one step for a press (ledger CHW29).</summary>
    private void StepRank(AreaSpellsPageView before, bool learn)
    {
        SpellPressed?.Invoke(before.College, learn);
        if (_spells is null || _spells.Rank == before.Rank) return;
        if (HeldStepAlternates?.Invoke() == true) _press.Forget(); else _press.Drop();
    }
}
