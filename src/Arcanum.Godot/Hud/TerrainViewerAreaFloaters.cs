using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-021 (alpha N4, slice 4 of docs/research/combat-hud.md): floating text in crash-site-area. Every attack the viewer runs through
// the session (the hero's on an NPC or an object, a projectile's strike, an NPC's on the hero or another NPC) makes the original's
// floaters (CombatFloaters, ledger CH12) at the options window's "text floaters" level, with the texts of the player's mes\combat.mes;
// they rise at the "float speed" step every 50 ms or more of wall time and fade (CH11) over their object: the hero, a companion or an
// NPC where it stands now, an object on its cell. The lines belong to the shown map: a new scene drops them.
public partial class TerrainViewerApp
{
    private protected const string HeroFloater = AreaFloaterDecisions.Hero;
    private protected AreaFloaterLayer? _floaters;
    private protected object? _floaterScene;
    // An owner's place (its cell and the pixel offset there) when the line was made, for an object no live lookup finds.
    private protected readonly Dictionary<string, (long X, long Y, int OffsetX, int OffsetY)> _floaterCells = new(StringComparer.Ordinal);
    // ARC-UI-5728: the map row of an object a line was made over, which says when the object is gone.
    private readonly Dictionary<string, AreaObjectRecord> _floaterRows = new(StringComparer.Ordinal);
    private string? _combatTextsModule;
    private Task<AreaCombatTexts>? _combatTextsTask;
    private AreaCombatTexts? _combatTexts;
    // Smokes step the lines by their own clock.
    private protected bool _floaterClockForSelfTest;

    /// <summary>Starts reading the floaters' texts for this module once (a reload, the cave or a map transfer reuses them).</summary>
    private void BindCombatTexts(TerrainViewerArguments arguments)
    {
        if (_combatTextsModule == arguments.ModulePath) return;
        _combatTextsModule = arguments.ModulePath; _combatTexts = null;
        var module = arguments.ModulePath;
        _combatTextsTask = SelfTestBootstrap ? Task.FromResult(AreaCombatTexts.Project("self-test: no game folder")) : Task.Run(() => AreaCombatTexts.Load(module));
    }

    /// <summary>The texts, waiting at most a second for a read still running (the project's text after that, read again next time).</summary>
    private protected AreaCombatTexts CombatTexts()
    {
        if (_combatTexts is { } read) return read;
        if (_combatTextsTask is not { } task) return AreaCombatTexts.Project("not bound");
        // A wait on the handle never throws for a faulted task (Task.Wait would).
        if (!task.IsCompleted && !((IAsyncResult)task).AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(1))) return AreaCombatTexts.Project("still loading");
        _combatTexts = task.IsCompletedSuccessfully ? task.Result : AreaCombatTexts.Project("load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _combatTextsTask = null;
        GD.Print($"ARC-UI-021 combat texts fromGame={_combatTexts.FromGame} detail={_combatTexts.Detail}");
        return _combatTexts;
    }

    private FloaterSide FloaterSideOf(string entity) =>
        AreaFloaterDecisions.SideOf(entity, other => _areaSession?.QueryCompanion(other).LedByPc == true);

    /// <summary>The floaters of an attack on a critter by <paramref name="attacker"/> on <paramref name="target"/> (entities, or the
    /// hero's <see cref="HeroFloater"/>).</summary>
    private protected void FloatCritterAttack(SessionAttackResult result, string attacker, string target) =>
        Float(AreaFloaterDecisions.Critter(result, attacker, target, FloaterSideOf));

    /// <summary>The floaters of the hero's attack on an object (a door, window, container, scenery, trap or item; a wall without a
    /// row), its lines over the object's cell.</summary>
    private void FloatObjectAttack(SessionObjectAttackResult result, string target, AreaObjectRecord? row, string? attacker = null)
    {
        // A portal's or scenery's entity names no inventory row: its cell comes from its map row.
        if (row is { WorldX: not null, WorldY: not null }) { _floaterCells[target] = MapPlace(row); _floaterRows[target] = row; }
        Float(AreaFloaterDecisions.Object(result, target, attacker, FloaterSideOf));
    }

    /// <summary>ARC-COMBAT-1138: the damage line of an object (or a ground item) that damage without an attacker reached (a spell, a trap, a burn, a
    /// script), over the object's cell; shown at "text floaters" 2 only, in white (CH12, CH13).</summary>
    private void FloatObjectDamage(string target, AreaObjectRecord? row, CombatFloaterHit hit)
    {
        if (row is { WorldX: not null, WorldY: not null }) { _floaterCells[target] = MapPlace(row); _floaterRows[target] = row; }
        Float(AreaFloaterDecisions.ObjectDamage(target, hit));
    }

    private void Float(AreaFloat line)
    {
        if (line.Hit is null || _readyMode != TerrainViewerMode.Area || _readyArea is null) return;
        var floaters = AreaFloaterDecisions.Lines(line, _gameSettings.Floats, CombatTexts().Text);
        if (floaters.Count == 0) return;
        var layer = FloaterLayer();
        DropFloatersOfOldScene(layer);
        foreach (var (owner, _) in floaters)
            if (FloaterPlace(owner) is { } place) _floaterCells[owner] = place;
        if (!AreaFloaterDecisions.AddLines(layer.Field, line, floaters)) GD.Print($"ARC-UI-021 floater refused struck={line.Struck} attacker={line.Attacker} (field full)");
        GD.Print($"ARC-UI-021 floaters attacker={line.Attacker} struck={line.Struck} level={_gameSettings.Floats} lines={string.Join("|", floaters.Select(f => $"{f.Floater.Over}:{f.Floater.Color}:{f.Floater.Text}"))}");
        layer.Redraw();
    }

    /// <summary>A line of text over <paramref name="owner"/> in the damage lines' own queue (0x4D5450). No level is asked here, as only the attacks do; at the "text floaters" level 0 the draw shows none of them (0x4D5310).</summary>
    private protected void FloatText(string owner, string text, FloaterColor color)
    {
        if (_readyMode != TerrainViewerMode.Area || _readyArea is null || text.Length == 0) return;
        var layer = FloaterLayer();
        DropFloatersOfOldScene(layer);
        if (FloaterPlace(owner) is { } place) _floaterCells[owner] = place;
        if (!layer.Field.Add(owner, text, color)) GD.Print($"ARC-UI-6758 floater refused owner={owner} (field full)");
        layer.Redraw();
    }

    // ARC-SCRIPT-050, ARC-UI-1997: the float lines (23) of the dialog scripts the viewer ran, over their speakers. The original hands them to the dialog
    // interface's float callback (0x568430 → its speech display 0x568540), which makes a text bubble over the speaker (0x4D5FE0, ledger TB19): white for
    // anyone, green for a PC, living the "text duration" setting. The same queue carries the lines of tile scripts, of the followers' comments and of a
    // greeting that opens no window.
    private protected int _scriptFloats;

    // ARC-DEV-298 (B20): the float lines of tile scripts (owner, text), queued when the run was applied.
    private protected readonly Queue<(string Owner, string Text, string? Listener, int Voice)> _tileScriptFloats = new();

    /// <summary>The bubble clock: the real one (the original's timeGetTime), or the smoke's own.</summary>
    private long BubbleNowMs() => _floaterClockForSelfTest ? BubbleClockForSelfTest : (long)Time.GetTicksMsec();

    internal long BubbleClockForSelfTest { get; set; }

    /// <summary>ARC-UI-1997: a text bubble over <paramref name="owner"/> (the speech display makes one): the owner's old bubble is replaced; true when it was made.</summary>
    private protected bool Bubble(string owner, string text, bool dialogLine = false, bool persistent = false, string? listener = null)
    {
        if (_readyMode != TerrainViewerMode.Area || _readyArea is null || string.IsNullOrWhiteSpace(text)) return false;
        var layer = FloaterLayer();
        DropFloatersOfOldScene(layer);
        if (FloaterPlace(owner) is { } place) _floaterCells[owner] = place;
        layer.Bubbles.SetTextDuration(_gameSettings.TextDuration);
        layer.AddBubble(owner, text, AreaFloaterDecisions.ColourOf(owner), BubbleNowMs());
        _bubbleGone.Note(owner, BubbleOwnerGone(owner));
        if (persistent) layer.Bubbles.SetLife(owner, TextBubbleRules.Persistent, BubbleNowMs());
        if (!dialogLine) _scriptFloats++;
        // ARC-UI-2055 (ledger TB26): the speech display also turns an idle living speaker to its listener, for every caller that passes one.
        if (listener is not null) FaceListenerOf(owner, listener);
        return true;
    }

    /// <summary>
    /// ARC-UI-2055 (ledger TB26): the stop-and-face step of the speech display for a float line or a bark: a living speaker that runs no animation of its own turns to its listener; the listener never turns. An
    /// NPC speaker turns through the AI host (<see cref="AreaAiHost.FaceListener"/>), the hero through the hero request host's rotate starter (<see cref="FaceRequest"/>: refused for a hero that cannot act or has a main run).
    /// Nothing turns for a listener that is the speaker itself (the script float line over the PC) or one with no cell here. True when the speaker was turned (the hero: when its rotate starter started a turn).
    /// </summary>
    private protected bool FaceListenerOf(string speaker, string listener)
    {
        if (speaker == listener) return false;
        if (speaker != HeroFloater) return AreaAiHostNow()?.FaceListener(speaker, listener) ?? false;
        if (FloaterCell(listener) is not { } at || _worldActor.Session is not AreaGridSession grid) return false;
        var result = HeroRequests.Apply(FaceRequest.TowardWorld(grid.Chart, at.X, at.Y));
        _heroFaceListenerForSelfTest = result;
        GD.Print($"ARC-UI-2055 hero speaker faces its listener={listener} outcome={result.Outcome} rotation={result.Rotation?.ToString() ?? "-"}");
        return result.Rotation is not null;
    }

    // ARC-UI-4173: the answer of the last turn of the speaking hero toward its listener; read by the floaters smoke.
    private protected HeroRequestResult? _heroFaceListenerForSelfTest;

    /// <summary>The open dialog's speaker as a bubble owner (its entity id), or null.</summary>
    private string? DialogBubbleOwner() => _conversationSpeaker is { } speaker ? AreaConversationState.EntityId(speaker.Row) : null;

    /// <summary>
    /// ARC-UI-2027 (ledger TB23): the NPC's line in an open dialog is a persistent bubble over the NPC (life −2: it
    /// does not age while the window is open); the window lists only the PC's options. The speaker's old bubble is replaced. A dialog that no longer awaits a reply (its final line) shows the line with the default life.
    /// </summary>
    private void ShowDialogLineBubble(string text, bool persistent)
    {
        if (DialogBubbleOwner() is not { } owner) return;
        // The reply's own float lines (a script's float over the speaker) ran before the answer is shown: they go first, so the answer's bubble is the one that stays.
        TickScriptFloats();
        if (!Bubble(owner, text, dialogLine: true, persistent: persistent)) return;
        GD.Print($"ARC-UI-2027 dialog line bubble owner={owner} persistent={persistent} text={text}");
    }

    /// <summary>ARC-UI-2027 (ledger TB24): a processed reply removes the speaker's bubble before the answer shows.</summary>
    private void RemoveDialogLineBubble()
    {
        if (DialogBubbleOwner() is { } owner && _floaters is { } layer && layer.Bubbles.Remove(owner)) layer.Redraw();
    }

    /// <summary>ARC-UI-2027 (ledger TB25): the dialog's end gives the speaker's bubble its default life from now (it was persistent).</summary>
    private void ExpireDialogLineBubble(AreaSpeaker? speaker)
    {
        if (speaker is not null) ExpireDialogLineBubbleOf(AreaConversationState.EntityId(speaker.Row));
    }

    /// <summary>
    /// ARC-UI-2048 (ledger TB29, TB30): the end callback's life −1 on whatever bubble the speaker owns now (a speaker owns at most one): its start becomes now and its life the default. The original's
    /// final line sets the same value in the same call and frame, so that restart changes nothing and the final line's bubble lives one default life from the dialog's end;
    /// a bubble that is not the dialog line (a float line made while the dialog waited) is restarted by the close too. A speaker with no cell on the shown map keeps its bubble (created, not drawn).
    /// </summary>
    private protected void ExpireDialogLineBubbleOf(string owner)
    {
        if (_floaters is not { } layer) return;
        layer.Bubbles.SetLife(owner, TextBubbleRules.DefaultLife, BubbleNowMs());
    }

    // ARC-UI-2034 (ledger TB16): the last destroyed-or-off state read for each bubble owner.
    private readonly TextBubbleGoneWatch<string> _bubbleGone = new();

    /// <summary>ARC-UI-2034 (TB16): <see cref="AreaFloaterDecisions.OwnerGone"/> over the session and the shown map's removed set (the one the view and the step rules use).</summary>
    private protected bool BubbleOwnerGone(string owner) => _areaSession is { } session && AreaFloaterDecisions.OwnerGone(owner,
        created => session.QueryCreatedObject(created) is not null,
        // ARC-WORLD-5877: a companion carried here is no row of the map, so its own record is asked.
        entity => _inventoryHost?.Map(CurrentAreaMap) is { } map && map.TryGetRow(entity, out var row) ? AreaIsRemoved(row.Key) : KnownObjects()?.Gone(entity) == true);

    /// <summary>ARC-UI-2034 (TB16): an object destroyed or switched off takes its bubble with it (the original's object teardown and off-flag setter call the bubble remove, ledger TB16); death removes nothing.</summary>
    private void RemoveBubblesOfGoneObjects(AreaFloaterLayer layer)
    {
        if (layer.Bubbles.Count == 0) { _bubbleGone.Step([], _ => false); return; }
        var removed = false;
        foreach (var owner in _bubbleGone.Step(layer.Bubbles.Bubbles.Select(b => b.Owner).ToArray(), BubbleOwnerGone))
        {
            if (!layer.Bubbles.Remove(owner)) continue;
            removed = true;
            GD.Print($"ARC-UI-2034 bubble removed owner={owner} (object destroyed or off)");
        }
        if (removed) layer.Redraw();
    }

    /// <summary>ARC-UI-5728 (ledger TB34, 0x45DA20 → 0x4D5620): a kill, whatever dealt it (a blow, a spell, poison, a script), first drops the victim's lines still queued below the box.</summary>
    private void DropQueuedFloaters(string victim)
    {
        var owner = victim == SessionSpellCaster.Hero ? HeroFloater : victim;
        // The cast host's steps before this kill wait for the frame's drain: their lines were made before it.
        AreaFloaterDecisions.FloatCasterSteps(new CasterDamageLive(this));
        if (_floaters is not { } layer || !layer.Field.DropQueued(owner)) return;
        layer.Redraw();
        GD.Print($"ARC-UI-5728 floaters queued lines dropped at the kill owner={owner}");
    }

    /// <summary>ARC-UI-5728 (TB34): <see cref="AreaFloaterDecisions.LinesGone"/> over the session, with the row the line was made over or the critter's own (a companion's by its home map).</summary>
    private protected bool FloaterOwnerGone(string owner) => _areaSession is { } session && AreaFloaterDecisions.LinesGone(owner,
        created => session.QueryCreatedObject(created) is not null, item => session.IsItemDestroyed(item) || FloaterItemOff(session, item), named =>
        {
            var companion = CompanionRow(named);
            return (_floaterRows.GetValueOrDefault(named) ?? companion ?? EntityRow(named)) is { } row && AreaProjectileFlights.GoneNow(session, CurrentAreaMap, ObjectTargets(), companion is not null, row);
        });

    // An item lying on the map that a script switched off or that was thrown (types 5 to 14; any other object's off flag is its row's test).
    private bool FloaterItemOff(GameSessionOwner session, string item) =>
        _inventoryHost is { } host && (_floaterRows.GetValueOrDefault(item) ?? EntityRow(item)) is { Type: >= 5 and <= 14 } && host.IsOff(session, CurrentAreaMap, item);

    /// <summary>ARC-UI-5728 (TB34; 0x43CFF0 and 0x43D0E0 → 0x4D56C0): an object destroyed or switched off loses its damage lines at once.</summary>
    private void RemoveFloatersOfGoneObjects(AreaFloaterLayer layer)
    {
        if (layer.Field.Count == 0) { _floaterRows.Clear(); return; }
        if (!layer.Field.RemoveGone(FloaterOwnerGone)) return;
        layer.Redraw();
        GD.Print("ARC-UI-5728 floaters of a destroyed or switched-off object removed");
    }

    private protected void TickScriptFloats() => AreaFloaterDecisions.ScriptFloats(new ScriptFloatLive(this));

    private sealed class ScriptFloatLive(TerrainViewerApp app) : IAreaScriptFloatLive
    {
        public int TakeFadeClears() => (app._conversationHost?.Scripts.TakeFadeClears() ?? 0) + (app._useScriptHost?.Host.TakeFadeClears() ?? 0);

        /// <summary>ARC-UI-2034 (TB16): a script's fade (action 103; in single player) empties the bubble table.</summary>
        public void ClearBubbles(int fades)
        {
            if (app._floaters is not { } layer) return;
            layer.Bubbles.Clear();
            layer.Redraw();
            GD.Print($"ARC-UI-2034 fade clear-all runs={fades}");
        }

        public bool TryTakeTileLine(out AreaBubbleLine line)
        {
            line = default;
            if (!app._tileScriptFloats.TryDequeue(out var tile)) return false;
            line = new(tile.Owner, tile.Text, tile.Listener, tile.Voice, FromTile: true);
            return true;
        }

        public IReadOnlyList<AreaBubbleLine> TakeDialogLines() => app._conversationHost?.Scripts is not { } scripts ? []
            : [.. scripts.TakeFloats().Select(line => new AreaBubbleLine(line.Speaker == scripts.Pc ? HeroFloater : line.Speaker.Code, line.Text,
                AreaFloaterDecisions.OwnerOf(line.Listener), line.Voice, FromTile: false))];

        public bool Bubble(AreaBubbleLine line) => app.Bubble(line.Owner, line.Text, listener: line.Listener);

        public void PlayVoice(AreaBubbleLine line)
        {
            app.PlayScriptFloatVoice(line.Voice);
            GD.Print($"{(line.FromTile ? "ARC-DEV-298" : "ARC-SCRIPT-050")} float owner={line.Owner} floated={app._scriptFloats} voice={line.Voice} text={line.Text}");
        }
    }

    // ARC-SCRIPT-3124 (exe read 0x44B1F0 → 0x568430 → 0x568540 → 0x5688D0).
    /// <summary>A script float line starts its DLG line's voice with the bubble (the listener is the hero, whose gender picks the file); a line without a voice (−1) leaves a playing voice alone.</summary>
    private void PlayScriptFloatVoice(int voice)
    {
        if (voice >= 0 && _audio is not null) ExecuteVoice(new(Arcanum.Presentation.Audio.DialogVoiceCommandKind.Play, voice));
    }

    private protected AreaFloaterLayer FloaterLayer()
    {
        if (_floaters is { } layer) return layer;
        // ARC-DEV-156 (B28): the lines in the original's font art 229 when it read (the viewer's font without a game folder).
        _floaters = new AreaFloaterLayer(TextFonts()?.Text) { Anchor = FloaterAnchor, BubbleAnchor = owner => ConversationOpen && _conversationPanel is { StandsBack: true } && owner == DialogBubbleOwner() ? null : TextAnchor(owner), BubbleSpace = () => AreaBubbleSpace.Of(GetViewport().GetVisibleRect().Size, _composition.PlayViewCentred, _conversationPanel?.RepliesRect) };
        AddChild(_floaters);
        // First among the app's children: on its layer it draws under the diagnostic HUD.
        MoveChild(_floaters, 0);
        _floaterScene = ObjectMark.Of(_readyArea);
        return _floaters;
    }

    private void ForgetFloaterScene() => _floaterScene = null; // the next frame drops the lines (a load on the shown map)
    /// <summary>A new scene drops the lines of the old one (and the cells kept for them).</summary>
    private void DropFloatersOfOldScene(AreaFloaterLayer layer)
    {
        if (ReferenceEquals(_floaterScene, ObjectMark.Of(_readyArea))) return;
        layer.Field.Clear(); layer.Bubbles.Clear(); _floaterCells.Clear(); _floaterRows.Clear(); _floaterScene = ObjectMark.Of(_readyArea); layer.Redraw();
    }

    /// <summary>
    /// ARC-DEV-296 (B42, B39): the damage the cast host applied since the last frame that is no weapon swing or shot (a spell's, a trap's, a
    /// burn's, a script's) floats its lines over the victim as the original's damage function does (CH12), and the experience awards a
    /// spell or a PC-placed trap earned (ARC-DEV-295) show their level-up messages and level the followers like a weapon's.
    /// </summary>
    private protected void TickCasterDamage() => AreaFloaterDecisions.DrainCasterDamage(new CasterDamageLive(this));

    private bool CasterCurrent => _spellCaster is { } caster && ReferenceEquals(caster.Owner, _areaSession);

    private sealed class CasterDamageLive(TerrainViewerApp app) : IAreaCasterDamageLive
    {
        public bool CasterCurrent => app.CasterCurrent;
        public IReadOnlyList<SessionSpellDamageStep> TakeDamageSteps() => app._spellCaster!.TakeDamageSteps();
        public IReadOnlyList<SessionExperienceAward> TakeExperienceAwards() => app._spellCaster!.TakeExperienceAwards();
        public FloaterSide SideOf(string entity) => app.FloaterSideOf(entity);
        public void Float(AreaFloat line) => app.Float(line);
        public void LevelFollowers(SessionExperienceAward award) => app.LevelAreaFollowers(award);
    }

    // ARC-AI-1638, ARC-AI-1680 (0x4B4390 asks 0x4AEAB0 inside the damage step, at the moment of each hit):
    /// <summary>
    /// The cast host's callback for a spell, trap or burn step that has just landed. A follower it brings below a fifth says its near-death line then, so its can-speak gate reads
    /// the state after this step and not after a later step of the same frame; a script's step asked it already in its answer.
    /// </summary>
    private void AskNearDeathOfCastStep(SessionSpellDamageStep step)
    {
        // A caster left over from another session (a quick load) asks nothing against the new one.
        if (!AreaFloaterDecisions.AsksNearDeath(step, CasterCurrent)) return;
        if (FollowerHurt(step.Victim, step.Life) is { } near)
            GD.Print($"ARC-AI-1638 near-death follower={near.Speaker} lines={near.Lines.First}-{near.Lines.Last} at-cast-step attacker={step.Attacker ?? "-"}");
    }

    /// <summary>Each frame: a new scene drops the lines; otherwise they rise (every 50 ms or more) and are drawn where their objects are.</summary>
    private protected void TickFloaters()
    {
        TickScriptFloats();
        TickCasterDamage();
        if (_floaters is not { } layer) return;
        DropFloatersOfOldScene(layer);
        RemoveBubblesOfGoneObjects(layer);
        RemoveFloatersOfGoneObjects(layer);
        layer.Level = _gameSettings.Floats;
        // ARC-UI-1997: the Text Duration line changes the live bubbles' life at once, then the real clock ages them.
        if (layer.Bubbles.TextDuration != _gameSettings.TextDuration) layer.Bubbles.SetTextDuration(_gameSettings.TextDuration);
        // An expired last bubble needs one more draw, to be wiped from the surface.
        var expired = layer.Bubbles.Tick(BubbleNowMs());
        if (expired || layer.Bubbles.Count > 0) layer.Redraw();
        if (layer.Field.Count == 0) return;
        if (!_floaterClockForSelfTest) layer.Field.Advance((long)Time.GetTicksMsec(), _gameSettings.FloatSpeed);
        layer.Redraw();
    }

    /// <summary>The cell an owner stands on now (<see cref="FloaterPlace"/>).</summary>
    private protected (long X, long Y)? FloaterCell(string owner) => FloaterPlace(owner) is { } place ? (place.X, place.Y) : null;

    /// <summary>
    /// ARC-UI-5699 (ledger TB12, CH11): where an owner's body is drawn now, its cell and the pixel offset there, which its bubble and its floaters share: the hero's drawn placement, a companion or a critter the AI moved
    /// (<see cref="AreaBodyStand"/>, the eye candy's too), else a map row's cell and offsets, a created object's or a carried companion's body's; else the place it had when its line was made. Asked every frame a text shows, so nothing is allocated for a standing body.
    /// </summary>
    private protected (long X, long Y, int OffsetX, int OffsetY)? FloaterPlace(string owner)
    {
        if (owner == HeroFloater)
        {
            if (_worldActor.Session is not AreaGridSession grid) return null;
            var state = grid.State;
            var at = grid.Chart.ToWorld(state.CommittedCell);
            var (x, y) = _worldActor.DrawnOffset(state);
            return (at.X, at.Y, x, y);
        }
        var group = _areaCompanions is { } led && led.Map.RuntimeMap == CurrentAreaMap ? led : null;
        var ai = _aiHost is { } host && ReferenceEquals(host.Session, _areaSession) && host.Scene.RuntimeMap == CurrentAreaMap ? host : null;
        if (AreaBodyStand.Moved(owner, group, ai?.Movers, ai?.NowMs ?? 0) is { } moved) return (moved.CellX, moved.CellY, moved.OffsetX, moved.OffsetY);
        if ((_floaterRows.GetValueOrDefault(owner) is { Type: >= 5 and <= 14 } struck ? struck : _inventoryHost?.Map(CurrentAreaMap) is { } map && map.TryGetRow(owner, out var own) ? own : null) is { WorldX: not null, WorldY: not null } row) return MapPlace(row);
        if (_areaSession?.QueryCreatedObject(owner) is { } made && made.Map.RuntimeMap == CurrentAreaMap)
            return (made.Cell.X, made.Cell.Y, made.OffsetX, made.OffsetY);
        // A companion carried here that died is in no group and on no row of this map; it lies where the session recorded it, so the number that killed it has a place. (ARC-UI-5915.)
        if (KnownObjects()?.Place(owner) is { } lies) return (lies.Cell.X, lies.Cell.Y, lies.OffsetX, lies.OffsetY);
        return _floaterCells.TryGetValue(owner, out var kept) ? kept : null;
    }

    /// <summary>The place an object's map row puts it at.</summary>
    private protected static (long X, long Y, int OffsetX, int OffsetY) MapPlace(AreaObjectRecord row)
    {
        var (x, y) = AreaBodyStand.MapOffset(row);
        return (row.WorldX!.Value, row.WorldY!.Value, x, y);
    }

    /// <summary>ARC-UI-2289: a floater's anchor, the bubble's (<see cref="TextAnchor"/>); the layer takes the 90 px rise itself, in the original's pixels at the screen's whole factor.</summary>
    private protected Vector2? FloaterAnchor(string owner) => TextAnchor(owner);

    /// <summary>ARC-UI-1997, ARC-UI-5699 (TB12): the screen point of the owner's tile with its pixel offsets and the original's (40, 20): the anchor of its drawn body.</summary>
    private protected Vector2? TextAnchor(string owner)
    {
        if (_canvas is null || _readyArea is not { } area || _readyMode != TerrainViewerMode.Area || FloaterPlace(owner) is not { } place) return null;
        var chart = area.Plan.Chart;
        var projected = TerrainGeometry.Project(checked((int)(place.X - chart.OriginX)), checked((int)(place.Y - chart.OriginY)));
        return _canvas.GetGlobalTransformWithCanvas() * new Vector2(projected.X + place.OffsetX + TextBubbleRules.AnchorX, projected.Y + place.OffsetY + TextBubbleRules.AnchorY);
    }
}
