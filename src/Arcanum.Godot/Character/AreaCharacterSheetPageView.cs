using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-076: the skills page and the tech page of the character sheet in the original's look
/// (<see cref="AreaCharacterSheetPagesLayout"/>, ledger CHW10–CHW16): a control of 235 × 325 at the sheet's (503, 63), drawn in the page's own
/// coordinates. The skills page is art 29 with four group tabs (the shown group is kept between opens), four rows of a skill's name and
/// training, a level gauge of art 623, and a − and a + of arts 625 and 624; the tech page is art 30 with eight discipline buttons (the shown
/// discipline is kept), the header with the degree's name, the expertise, seven degree rows with their learned-degree icons and a + and a −
/// in the next and the last icon slot. The pointer over a part writes its text to the message window (a skill's as the type-7 hint). A
/// button takes the pointer on its rectangle (PROJECT).
/// </summary>
public partial class AreaCharacterSheetPageView : Control
{
    internal enum Page { Skills, Tech }
    private readonly record struct Hit(AreaPageHit Kind, int A);

    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private AreaCharacterSheetFonts? _fonts;
    private AreaCharacterSheetTexts _texts = AreaCharacterSheetTexts.Project("not set");
    internal AreaSkillsPageView? _skills;
    internal AreaTechPageView? _tech;
    internal Page _page = Page.Skills;
    private int _group, _discipline;
    private Hit? _hovered;
    // ARC-UI-5430: the + and − are push buttons, the group and discipline tabs a radio group, the rest hover regions.
    private readonly AreaHeldPress<Hit> _press = new(hit => hit.Kind switch
    {
        AreaPageHit.SkillPlus or AreaPageHit.SkillMinus or AreaPageHit.TechPlus or AreaPageHit.TechMinus => AreaPressKind.Push,
        AreaPageHit.GroupTab or AreaPageHit.DisciplineTab => AreaPressKind.Radio,
        _ => AreaPressKind.None,
    });
    private Vector2 _pointer;
    /// <summary>The part whose text the pointer's rest writes (the original's stored button id, ledger R6473-1).</summary>
    private Hit? _told;

    /// <summary>ARC-UI-5430 (ledger CHW29): whether a held degree + or − goes on with the button its step put under the pointer (the Original rules); read at each step. Null: no.</summary>
    public Func<bool>? HeldStepAlternates { get; set; }

    /// <summary>A skill's + (true) or − (false) pressed, and again at each repeat while it is held (ARC-UI-5430): the page row 0..15.</summary>
    public event Action<int, bool>? SkillPressed;
    /// <summary>A discipline's + or −.</summary>
    public event Action<int, bool>? TechPressed;
    /// <summary>The pointer is over a part (its text), or left (null).</summary>
    public event Action<AreaMessageEntry?>? HoverEntryRequested;
    public event Action<int>? SoundRequested;

    /// <summary>ARC-UI-088: the NPC sheet of a dialog (mode 2) shows no skill, degree + or −.</summary>
    public bool ReadOnly { get; set; }
    public int Group => _group;
    public int Discipline => _discipline;

    // ARC-UI-3035: the kit's sheet behind this page (the page draws its own panel art only while the kit has none).
    internal readonly AreaKitSheetView _kitSheet = new();
    // ARC-UI-3101: over the kit's sheet the skill group buttons and the discipline buttons are cut to their gold circle and cast the generated shadow (separate arts with the old stone in their edge pixels).
    internal readonly AreaKitRoundPartsLayer _round = new();
    private readonly List<AreaKitRoundPartsLayer.Item> _rings = [];
    // The kit's faces of the stone Add and Remove of the technology page. (ARC-UI-5960)
    internal readonly AreaKitFaceLayer _kitStones = new() { Name = "KitStones" };
    private readonly List<AreaKitFaceLayer.Item> _stones = [];

    public override void _EnterTree() => AreaKitSheets.Changed += QueueRedraw;

    public override void _ExitTree() => AreaKitSheets.Changed -= QueueRedraw;

    public override void _Ready()
    {
        Name = "SheetPages";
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
    }

    /// <summary>Shows the skills (true) or the tech page.</summary>
    public void ShowPage(bool skills)
    {
        _page = skills ? Page.Skills : Page.Tech;
        (_hovered, _told) = (null, null);
        _press.Drop();
        Visible = true;
        QueueRedraw();
    }

    public void Render(AreaSkillsPageView? skills, AreaTechPageView? tech)
    {
        (_skills, _tech) = (skills, tech);
        QueueRedraw();
        if (_hovered is null) return;
        // A press can move the + and − (the next and the last icon slot): the part under the pointer is found again.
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
    private void Tell(Hit? part)
    {
        if (part == _told) return;
        var left = _told is not null;
        _told = part;
        if (left) HoverEntryRequested?.Invoke(null);
    }

    public void CloseView()
    {
        Tell(null);
        (_hovered, _skills, _tech) = (null, null, null);
        _press.Drop();
        Visible = false;
    }

    private Texture2D? Art(int number, int frame = 0) => AreaCharacterArtDraw.Art(_art, number, frame);

    private int Frames(int art) => _art.TryGetValue(art, out var frames) ? frames.Length : 1;

    private int Frame(int art, Hit hit, bool selected = false, int? frames = null) => selected ? AreaGameBarLayout.Frame(AreaBarButtonLook.Down, Math.Max(1, frames ?? Frames(art)))
        : AreaCharacterArtDraw.Frame(frames ?? Frames(art), _press.Held is not null, _press.Held == hit, _hovered == hit);

    private int Skill(int row) => _group * AreaCharacterSheetPagesLayout.GroupRows + row;

    private int Degree => _tech?.Rows[_discipline].Degree ?? 0;

    /// <summary>The buttons first, the plus and minus of a row (created before the tabs and regions in the exe, so they win the hit test),
    /// then the tabs, then the regions.</summary>
    private Hit? HitAt(Vector2 at)
    {
        bool In(int art, (int X, int Y) place) => Art(art) is { } texture
            && AreaCharacterSheetPagesLayout.Inside((place.X, place.Y, texture.GetWidth(), texture.GetHeight()), at.X, at.Y);
        if (_page == Page.Skills)
        {
            if (_skills is null) return null;
            for (var row = 0; row < AreaCharacterSheetPagesLayout.GroupRows && !ReadOnly; row++)
            {
                if (In(AreaCharacterSheetPagesLayout.SkillPlusArt, AreaCharacterSheetPagesLayout.SkillPlus(row))) return new(AreaPageHit.SkillPlus, row);
                if (In(AreaCharacterSheetPagesLayout.SkillMinusArt, AreaCharacterSheetPagesLayout.SkillMinus(row))) return new(AreaPageHit.SkillMinus, row);
            }
            for (var group = 0; group < AreaCharacterSheetPagesLayout.Groups; group++)
                if (In(AreaCharacterSheetPagesLayout.GroupTabArtBase + group, AreaCharacterSheetPagesLayout.GroupTab(group))) return new(AreaPageHit.GroupTab, group);
            for (var row = 0; row < AreaCharacterSheetPagesLayout.GroupRows; row++)
                if (AreaCharacterSheetPagesLayout.Inside(AreaCharacterSheetPagesLayout.SkillRegion(row), at.X, at.Y)) return new(AreaPageHit.SkillRow, row);
            return null;
        }
        if (_tech is null) return null;
        var degree = Degree;
        if (!ReadOnly && AreaCharacterSheetPagesLayout.PlusShown(degree) && In(AreaCharacterSheetPagesLayout.TechPlusArt, AreaCharacterSheetPagesLayout.DegreeSlot(degree)))
            return new(AreaPageHit.TechPlus, degree);
        if (!ReadOnly && AreaCharacterSheetPagesLayout.MinusShown(degree, _tech.Rows[_discipline].FloorDegree) && In(AreaCharacterSheetPagesLayout.TechMinusArt,
            AreaCharacterSheetPagesLayout.DegreeSlot(degree - 1))) return new(AreaPageHit.TechMinus, degree);
        for (var discipline = 0; discipline < AreaCharacterSheetPagesLayout.Disciplines; discipline++)
            if (In(AreaCharacterSheetPagesLayout.DisciplineArtBase + discipline, AreaCharacterSheetPagesLayout.DisciplineTab(discipline))) return new(AreaPageHit.DisciplineTab, discipline);
        if (AreaCharacterSheetPagesLayout.Inside(AreaCharacterSheetPagesLayout.HeaderRegion, at.X, at.Y)) return new(AreaPageHit.TechHeader, 0);
        for (var k = 1; k <= AreaCharacterSheetPagesLayout.Degrees; k++)
            if (AreaCharacterSheetPagesLayout.Inside(AreaCharacterSheetPagesLayout.DegreeRegion(k), at.X, at.Y)) return new(AreaPageHit.TechDegree, k);
        return null;
    }

    /// <summary>The text bar entry of a hit (null: nothing to show).</summary>
    private AreaMessageEntry? EntryOf(Hit hit)
    {
        AreaMessageEntry? Text(string? text) => string.IsNullOrEmpty(text) ? null : AreaMessageEntry.Text(AreaMessageKind.Hover, text);
        switch (hit.Kind)
        {
            case AreaPageHit.GroupTab: return Text(_texts.Hint(AreaCharacterSheetPagesLayout.GroupHint(hit.A)));
            case AreaPageHit.SkillRow or AreaPageHit.SkillPlus or AreaPageHit.SkillMinus:
                return _skills is { } skills ? AreaSkillsHover.Hint(skills.Rows[Skill(hit.A)], _texts) : null;
            case AreaPageHit.DisciplineTab: return Text(AreaTechPage.DisciplineHint(_texts, hit.A));
            case AreaPageHit.TechHeader: return Text(_texts.Hint(AreaCharacterSheetPagesLayout.HeaderHint));
            case AreaPageHit.TechDegree: return Text(AreaTechPage.DegreeHint(_texts, _discipline, hit.A));
            case AreaPageHit.TechPlus: return Text(AreaTechPage.DegreeHint(_texts, _discipline, hit.A + 1));
            case AreaPageHit.TechMinus: return Text(AreaTechPage.DegreeHint(_texts, _discipline, hit.A));
            default: return null;
        }
    }

    public override void _Draw()
    {
        _stones.Clear();
        if (_fonts is not { } fonts) { _round.Clear(); _kitStones.Show(_stones); return; }
        // ARC-UI-3035: the kit's sheet for this page, if any, stands behind and the page's own panel art is not drawn.
        _kitSheet.Set(_page == Page.Skills ? AreaCharacterSheetPagesLayout.SkillsBackgroundArt : AreaCharacterSheetPagesLayout.TechBackgroundArt, Size);
        _rings.Clear();
        if (_page == Page.Skills) DrawSkills(fonts); else DrawTech(fonts);
        if (_rings.Count > 0) _round.Show(_rings); else _round.Clear();
        _kitStones.Show(_stones);
    }

    /// <summary>
    /// ARC-UI-3101, ARC-UI-3320: a round tab (a skill group or a discipline): over the kit's sheet it goes through the round-part layer, with the kit's face of the button in the look it has (the original's three frames' order: idle, pressed, hover)
    /// where the kit holds one, else with the art's own frame; without the kit's sheet it is drawn as before.
    /// </summary>
    private void DrawTab(int art, (int X, int Y) place, Hit hit, bool selected)
    {
        if (_kitSheet.Shown && AreaKitSheets.RoundFace(art, Frame(art, hit, selected, 3)) is { } face && AreaKitRoundPartsLayer.KitItem(art, face, place) is { } kit) { _rings.Add(kit); return; }
        var frame = Frame(art, hit, selected);
        var texture = Art(art, frame);
        if (_kitSheet.Shown && AreaKitRoundPartsLayer.Applies(art, texture)) _rings.Add(new(art, texture!, new Rect2(place.X, place.Y, texture!.GetWidth(), texture.GetHeight())));
        else DrawArt(art, place, frame);
    }

    /// <summary>
    /// ARC-UI-5500 (ledger CHW24): the read-only sheet has no + and −, and the original shows the plain domes its page art 29 paints in their places. The kit's sheet holds black sockets there, so the domes are cut out of the page's own art and
    /// stand in the sockets, through the round-part layer (<see cref="AreaSheetPlainDomes"/>). The slots of the technology and spells pages are empty in the original too.
    /// </summary>
    private void AddPlainDomes()
    {
        const int page = AreaCharacterSheetPagesLayout.SkillsBackgroundArt;
        if (!ReadOnly || !_kitSheet.Shown || AreaKitRingFaces.SuppressedForSelfTest.Contains(page) || Art(page) is not { } art || art.GetWidth() != AreaSheetPlainDomes.PageWidth || art.GetHeight() != AreaSheetPlainDomes.PageHeight) return;
        foreach (var dome in AreaSheetPlainDomes.Of(redrawn: art is HdInterfaceTexture { IsHd: true }))
            _rings.Add(new(page, art, new Rect2(dome.X, dome.Y, dome.Size, dome.Size), Cut: dome.Cut, Region: new Rect2(dome.SourceX, dome.SourceY, dome.Size, dome.Size)));
    }

    private void DrawArt(int art, (int X, int Y) place, int frame = 0)
    {
        if (Art(art, frame) is { } texture) DrawTextureRect(texture, new Rect2(place.X, place.Y, texture.GetWidth(), texture.GetHeight()), false);
    }

    private void DrawText(AreaArtFontFace? face, string text, int x, int y, AreaSheetColour colour)
    {
        if (face is null || text.Length == 0) return;
        AreaArtTextDraw.Text(this, face, text, x, y, AreaCharacterSheetArtLayout.Rgb(colour));
    }

    /// <summary>ARC-UI-5666: a + or − of the skills page: over the kit's sheet the kit's layers (plate, symbol, overlay of the look) in the sheet's socket, through the round-part layer; without the sheet or the parts the art's own frame. The hit area is the art's rectangle.</summary>
    private void DrawSign(int art, (int X, int Y) place, Hit hit)
    {
        if (_kitSheet.Shown && AreaKitRingFaces.Layers(art, Frame(art, hit, selected: false, 3), GetViewportRect().Size) is { } layers && AreaKitRoundPartsLayer.KitItem(art, layers, place) is { } kit) _rings.Add(kit);
        else DrawArt(art, place, Frame(art, hit));
    }

    private void DrawSkills(AreaCharacterSheetFonts fonts)
    {
        if (!_kitSheet.Shown) DrawArt(AreaCharacterSheetPagesLayout.SkillsBackgroundArt, (0, 0));
        if (_skills is null) return;
        for (var group = 0; group < AreaCharacterSheetPagesLayout.Groups; group++)
        {
            var art = AreaCharacterSheetPagesLayout.GroupTabArtBase + group;
            DrawTab(art, AreaCharacterSheetPagesLayout.GroupTab(group), new(AreaPageHit.GroupTab, group), selected: group == _group);
        }
        AddPlainDomes();
        for (var row = 0; row < AreaCharacterSheetPagesLayout.GroupRows; row++)
        {
            var skill = _skills.Rows[Skill(row)];
            var y = AreaCharacterSheetPagesLayout.RowY(row);
            DrawText(fonts.Label, skill.Name, 17, y, AreaSheetColour.White);
            DrawText(fonts.Label, AreaCharacterSheetPagesLayout.TrainingText(skill.TrainingName), 17 + fonts.Label.Font.Measure(skill.Name).Width, y, AreaSheetColour.White);
            var width = AreaCharacterSheetPagesLayout.GaugeVisible(skill.Level);
            if (width > 0 && Art(AreaCharacterSheetPagesLayout.GaugeArt) is { } gauge)
            {
                var (gx, gy) = AreaCharacterSheetPagesLayout.Gauge(row);
                var place = new Rect2(gx, gy, width, AreaCharacterSheetPagesLayout.GaugeHeight);
                if (AreaKitGauges.Item(AreaCharacterSheetPagesLayout.GaugeArt, place, this, (0, width, AreaCharacterSheetPagesLayout.GaugeWidth)) is { } kit) _stones.Add(kit);
                else DrawTextureRectRegion(gauge, place, new Rect2(0, 0, width, AreaCharacterSheetPagesLayout.GaugeHeight));
            }
            if (ReadOnly) continue;
            DrawSign(AreaCharacterSheetPagesLayout.SkillMinusArt, AreaCharacterSheetPagesLayout.SkillMinus(row), new(AreaPageHit.SkillMinus, row));
            DrawSign(AreaCharacterSheetPagesLayout.SkillPlusArt, AreaCharacterSheetPagesLayout.SkillPlus(row), new(AreaPageHit.SkillPlus, row));
        }
    }

    private void DrawTech(AreaCharacterSheetFonts fonts)
    {
        if (!_kitSheet.Shown) DrawArt(AreaCharacterSheetPagesLayout.TechBackgroundArt, (0, 0));
        if (_tech is null) return;
        for (var discipline = 0; discipline < AreaCharacterSheetPagesLayout.Disciplines; discipline++)
        {
            var art = AreaCharacterSheetPagesLayout.DisciplineArtBase + discipline;
            DrawTab(art, AreaCharacterSheetPagesLayout.DisciplineTab(discipline), new(AreaPageHit.DisciplineTab, discipline), selected: discipline == _discipline);
        }
        var row = _tech.Rows[_discipline];
        var degree = row.Degree;
        var (ix, iy) = AreaCharacterSheetPagesLayout.HeaderIcon;
        DrawText(fonts.Icons, AreaCharacterSheetPagesLayout.HeaderGlyph(_discipline).ToString(), ix, iy, AreaSheetColour.White);
        var header = $"{_texts.TechDisciplineName(_discipline)} {_texts.TechDegreeName(degree)}";
        var (cx, hy) = AreaCharacterSheetPagesLayout.HeaderText;
        DrawText(fonts.Nick, header, cx - (fonts.Nick?.Font.Measure(header).Width ?? 0) / 2, hy, AreaSheetColour.White);
        var (ex, ey) = AreaCharacterSheetPagesLayout.Expertise;
        DrawText(fonts.Flare, row.Expertise.ToString(), ex, ey, AreaSheetColour.Blue);
        for (var i = 0; i < AreaCharacterSheetPagesLayout.Degrees; i++)
        {
            var colour = AreaCharacterSheetPagesLayout.DegreeColour(i, degree);
            var (nx, ny) = AreaCharacterSheetPagesLayout.DegreeName(i);
            // The row's schematic (0x56EA10); a degree without one keeps the degree's own name (PROJECT). The components line is not drawn yet.
            DrawText(fonts.Nick, _texts.SchematicName(_discipline, i + 1) ?? _texts.TechDegreeName(i + 1), nx, ny, colour);
            if (i < degree) DrawArt(AreaCharacterSheetPagesLayout.DegreeIcon(_discipline), AreaCharacterSheetPagesLayout.DegreeSlot(i));
        }
        if (!ReadOnly && AreaCharacterSheetPagesLayout.PlusShown(degree))
            DrawStone(AreaCharacterSheetPagesLayout.TechPlusArt, AreaCharacterSheetPagesLayout.DegreeSlot(degree), new(AreaPageHit.TechPlus, degree));
        if (!ReadOnly && AreaCharacterSheetPagesLayout.MinusShown(degree, row.FloorDegree))
            DrawStone(AreaCharacterSheetPagesLayout.TechMinusArt, AreaCharacterSheetPagesLayout.DegreeSlot(degree - 1), new(AreaPageHit.TechMinus, degree));
    }

    // The kit's face of the button's look in the art's rectangle, without it the art's own frame.
    private void DrawStone(int art, (int X, int Y) place, Hit hit)
    {
        if (AreaKitFaceLayer.Of(art, Frame(art, hit), Art(art), place) is { } stone) _stones.Add(stone);
        else DrawArt(art, place, Frame(art, hit));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut)
        {
            // ARC-UI-4794: the release never comes; the press goes, nothing is activated.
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

    /// <summary>A press record on a button (ledger CHW29): the chosen tab ignores it, everything else sounds and acts.</summary>
    private void PressOn(Hit hit)
    {
        if (hit.Kind == AreaPageHit.GroupTab && hit.A == _group || hit.Kind == AreaPageHit.DisciplineTab && hit.A == _discipline) return;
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

    private void Act(Hit hit)
    {
        switch (hit.Kind)
        {
            case AreaPageHit.GroupTab: _group = hit.A; break;
            case AreaPageHit.DisciplineTab: _discipline = hit.A; break;
            case AreaPageHit.SkillPlus: SkillPressed?.Invoke(Skill(hit.A), true); break;
            case AreaPageHit.SkillMinus: SkillPressed?.Invoke(Skill(hit.A), false); break;
            case AreaPageHit.TechPlus: StepDegree(true); break;
            case AreaPageHit.TechMinus: StepDegree(false); break;
        }
    }

    /// <summary>A degree's + or −. A step taken remakes both buttons and puts the opposite one under the pointer: the original's next repeat takes the step back; Steamwoven takes one step for a press (ledger CHW29).</summary>
    private void StepDegree(bool plus)
    {
        var before = Degree;
        TechPressed?.Invoke(_discipline, plus);
        if (Degree == before) return;
        if (HeldStepAlternates?.Invoke() == true) _press.Forget(); else _press.Drop();
    }
}
