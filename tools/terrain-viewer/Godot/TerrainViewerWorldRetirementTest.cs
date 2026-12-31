using Arcanum.Input;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private async Task WorldOriginalReloadReadbackAsync(TerrainLoadResult result)
    {
        if (!_nativeSmoke || result.TraversalSnapshot?.InputIdentity.Kind != Arcanum.Data.Traversal.CardinalTraversalInputKind.AuthenticatedOriginal)
            throw new InvalidOperationException("Original native reload requires guarded input.");
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("GRID original reload: " + why); }
        _worldActor.Configure(result.TraversalSnapshot!, SimulationTime.At(0));
        _worldGridInput = new(); RetireWorldLifecycle(); _worldTestTime = SimulationTime.At(0); _worldFocused = true;
        if (WorldModal) ToggleWorldSettings(); GetViewport().GuiReleaseFocus(); SelectSimulatedPadForSelfTest();
        var none = new RawInputFrame(-1, default);
        // Frames carry the selected pad's current stick level (no keyboard actor route).
        void Frame(int numerator) => WorldFrameForSelfTest(none, new[] { SimulatedPadLevel() }, .1, observationTime: SimulationTime.At(numerator,16));
        Frame(1); Frame(2); Frame(3);
        _worldTestTime = SimulationTime.At(1);
        SimulatedSectorKey(Key.S, true); SimulatedSectorKey(Key.A, true);
        Frame(17);
        var retired = _worldActor.Session!; var epoch = retired.EvidenceEpoch; var previousLoad = _lastLoad;
        // The palette Reload action (ARC-INPUT-001; no L key), while a step is accepted.
        _worldTestTime = SimulationTime.At(9,8); PaletteReload();
        Require(ReferenceEquals(retired,_worldActor.Session) && _worldReloadPending && ReferenceEquals(previousLoad,_lastLoad), "Reload loaded before settlement");
        Frame(19); Frame(20);
        Require(ReferenceEquals(retired,_worldActor.Session) && retired.State.Phase == MovementPhase.Returning
            && retired.State.Anchor.U == ExactScalar.Create(49,8), "early Reload did not return");
        Frame(21);
        Require(!ReferenceEquals(previousLoad,_lastLoad) && retired.State.Phase == MovementPhase.Settled
            && retired.State.CommittedCell == new CellCoord(6,1), "Reload not started after real arrival");
        await (_lastLoad ?? throw new InvalidOperationException("Reload task missing."));
        var successor = _worldActor.Session;
        Require(successor is not null && !ReferenceEquals(retired,successor) && successor.EvidenceEpoch > epoch
            && successor.EvidenceEpoch == _generation && successor.State.LastOpportunity is null
            && successor.State.CommittedCell == new CellCoord(6,1) && _worldLifecycleSession is null
            && !_worldReloadPending && !_worldResetPending, "reload epoch/actor/pending ownership");
        var reloadStatus = _worldPanel?.FindChild("PaletteActionStatus", true, false) as Label;
        Require(reloadStatus?.Text == $"Reload done: generation {_generation} published; actor at spawn.", "palette did not show the reload outcome");
        Require(!_coordinator.TryPublish(epoch, () => throw new InvalidOperationException("stale reload result published")), "old publication remained current");
        ReleaseSimulatedPadForSelfTest();
        GD.Print("ARC-WORLD-003 original reload PASS palette Reload deferred until early-return CenterArrived; fresh guarded snapshot epoch/empty successor/retired publication rejected");
    }

    internal async Task WorldRetirementMatrixForSelfTestAsync(TerrainViewerArguments arguments, TerrainLoadResult result)
    {
        if (!SelfTestBootstrap) throw new InvalidOperationException("Synthetic test bootstrap required.");
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("GRID retirement: " + why); }
        var none = new RawInputFrame(-1, default);
        // The actor moves by the selected pad's stick; Reset scene/Reload are palette actions.
        var held = StickLevel(new(-1,1));
        void Frame(int time, RawInputFrame? pad = null) => WorldFrameForSelfTest(none, new[] { pad ?? SimulatedPadLevel() }, .1, observationTime: SimulationTime.At(time));
        void Prepare()
        {
            _worldTestTime = SimulationTime.At(0); _worldObservationTime = null;
            _worldActor.Configure(result.TraversalSnapshot!, SimulationTime.At(0), StepDuration.Of(8));
            _worldGridInput = new(); RetireWorldLifecycle(); _worldFocused = true;
            SelectSimulatedPadForSelfTest(); PublishWorldSelection(); Frame(1); Frame(2); Frame(3);
            _worldTestTime = SimulationTime.At(10);
            SimulatedSectorKey(Key.S, true); SimulatedSectorKey(Key.A, true);
            Frame(11, held); Frame(12, held);
            Require(_worldActor.Session!.State.Phase == MovementPhase.OutboundBeforeEntry, "moving setup");
        }
        foreach (var release in new[] { 12, 14, 16 })
        {
            Prepare(); var retired = _worldActor.Session!; var oldQueue = _worldGridInput;
            _worldTestTime = SimulationTime.At(release); PaletteResetScene();
            Require(ReferenceEquals(retired, _worldActor.Session) && _worldResetPending && !_worldGate.IsOpen, "Reset scene must defer replacement");
            Frame(release + 1, held); Frame(release + 2, held);
            Require(ReferenceEquals(retired, _worldActor.Session) && retired.State.Action == MovementAction.Walk,
                "accepted return/finish must remain old Walk session");
            if (release == 12)
                Require(retired.State.Anchor.U == ExactScalar.Create(49,8) && retired.State.CommittedCell == new CellCoord(6,1), "early13 literal anchor/cell");
            else Require(retired.State.CommittedCell == new CellCoord(7,1), "entry precedes equality/late neutral");
            Frame(20, held); Frame(21, held);
            var last = retired.LastAdvance!;
            Require(retired.State.Phase == MovementPhase.Settled && retired.State.CommittedCell == new CellCoord(release == 12 ? 6 : 7,1), "old generation exact center");
            Require(last.Movement.Events.Count(e => e.Kind == MovementEventKind.CenterArrived) == 1
                && last.Movement.Events.Single(e => e.Kind == MovementEventKind.CenterArrived).Time == SimulationTime.At(release == 12 ? 14 : 18), "exact real arrival, no reset teleport event");
            Require(!ReferenceEquals(retired, _worldActor.Session) && !_worldResetPending && !_worldReloadPending && _worldLifecycleSession is null
                && _worldActor.Session!.State.CommittedCell == new CellCoord(6,1) && _worldActor.Session.State.LastOpportunity is null,
                "explicit successor starts clean at diagnostic spawn");
            try { oldQueue.Observe(_worldActor.Session!, SimulationTime.At(22), ActorIntent.Neutral); throw new InvalidOperationException("old queue accepted successor"); }
            catch (InvalidOperationException error) when (error.Message == "GRID_OBSERVATION_RETIRED_SESSION") { }
            ClearSimulatedSectorKeys(); _worldAdapter.Clear();
            Frame(22); Frame(23); Frame(24,held); Frame(25,held);
            Require(_worldActor.Session!.State.LastOpportunity!.Value.MaterialIntentKey.Sequence == 0, "old input sequence leaked into successor");
        }
        // Pending reload without actual arguments must fail, never masquerade as
        // reset. Fault disposal clears the live scene only after old settlement.
        Prepare(); var beforeReload = _worldActor.Session!; _arguments = null;
        _worldTestTime = SimulationTime.At(12); RequestWorldLifecycle(true);
        Frame(13, held); Frame(14, held);
        try { Frame(15, held); throw new InvalidOperationException("missing reload succeeded"); }
        catch (InvalidOperationException error) when (error.Message == "GRID_RELOAD_ARGUMENTS_REQUIRED") { }
        Require(beforeReload.State.Phase == MovementPhase.Settled && _worldActor.Session is null
            && !_worldResetPending && !_worldReloadPending && _worldLifecycleSession is null
            && _hud!.Text.Contains("failure stage=ActorPlan", StringComparison.Ordinal)
            && (_worldPanel?.FindChild("PaletteActionStatus", true, false) as Label)?.Text.StartsWith("Scene FAILED: stage=ActorPlan", StringComparison.Ordinal) == true,
            "missing reload arguments did not fail closed and visibly");
        PublishSyntheticForSelfTest(arguments, result);
        // Both catalogue/grid consumers use this production scope. Exercise
        // async success AND failure with an active session and pending reload;
        // reference/state identity proves no pending live inputs were consumed.
        foreach (var fail in new[] { false, true })
        {
            Prepare(); _worldTestTime = SimulationTime.At(12); RequestWorldLifecycle(true);
            var actor = _worldActor; var state = actor.Session!.State; var queue = _worldGridInput;
            var adapter = _worldAdapter; var reducer = _worldReducer; var gate = _worldGate;
            var camera = _camera; var cameraState = camera!.State; var follow = camera.FollowState;
            var plan = _readyDiagnosticPlan; var clock = _worldTestTime; var frontier = queue.CompleteFrontier;
            var pending = queue.CompleteThrough(SimulationTime.At(12)).Length;
            var processing = IsProcessing(); var processingInput = IsProcessingInput(); var visible = _canvas!.ActorVisibleForReadback;
            try
            {
                await WithWorldReadbackScopeAsync(result, async () =>
                {
                    Require(!ReferenceEquals(actor,_worldActor) && !ReferenceEquals(queue,_worldGridInput)
                        && !ReferenceEquals(reducer,_worldReducer) && !ReferenceEquals(gate,_worldGate)
                        && _worldLifecycleSession is null && !_worldReloadPending, "readback not isolated");
                    _worldActor.Advance(SimulationTime.At(1), [new InputBatch(SimulationTime.At(0), [MovementInput.Set(0,ActorIntent.Toward(NeighborDirection.XPlus))])]);
                    _canvas.SetActorVisibilityForReadback(false); _canvas.SetStaticVisibilityForReadback(false);
                    _camera!.ResetWorld(WorldAnchor,WorldViewport,3); await NextFrameAsync();
                    // Native events really enter the viewport while the render
                    // catalogue replaces a detached session across awaits. An
                    // explicit test callback must still reach the app directly.
                    _worldTestTime = SimulationTime.At(2);
                    _Input(new InputEventMouseMotion { Position = new(799,599) });
                    var detachedQueue = _worldGridInput;
                    _worldActor.Configure(result.TraversalSnapshot!, SimulationTime.At(2));
                    var successor = _worldActor.Session;
                    _worldTestTime = SimulationTime.At(3);
                    GetViewport().PushInput(new InputEventMouseMotion { Position = new(798,599), Relative = new(-1,0) });
                    await NextFrameAsync();
                    Require(ReferenceEquals(successor,_worldActor.Session) && detachedQueue.CompleteFrontier is null,
                        "native input entered detached replacement session");
                    Require(!IsProcessingInput(), "readback native input ownership");
                    if (fail) throw new InvalidOperationException("owned readback failure");
                });
                Require(!fail, "expected failure missing");
            }
            catch (InvalidOperationException error) when (fail && error.Message == "owned readback failure") { }
            Require(ReferenceEquals(actor,_worldActor) && ReferenceEquals(state,_worldActor.Session!.State)
                && ReferenceEquals(queue,_worldGridInput) && ReferenceEquals(adapter,_worldAdapter)
                && ReferenceEquals(reducer,_worldReducer) && ReferenceEquals(gate,_worldGate)
                && ReferenceEquals(camera,_camera) && _camera!.State == cameraState && _camera.FollowState == follow
                && ReferenceEquals(plan,_readyDiagnosticPlan) && _worldTestTime == clock
                && ReferenceEquals(_worldLifecycleSession,actor.Session) && _worldReloadPending && !_worldResetPending
                && queue.CompleteFrontier == frontier && queue.CompleteThrough(SimulationTime.At(12)).Length == pending
                && IsProcessing() == processing && IsProcessingInput() == processingInput
                && _canvas.ActorVisibleForReadback == visible && _canvas.StaticVisibleForReadback,
                "async success/failure leaked ownership/state/visibility");
        }
        // Failure/new publication clears old pending lifecycle; a successor may
        // not execute an old reset or carry its observation queue/sequence.
        var oldSession = _worldActor.Session!; var generation = _coordinator.BeginGeneration();
        PublishSyntheticFailureForSelfTest(TerrainViewerMode.WorldDiagnostic, new(TerrainViewerErrorCode.RenderFailure,Stage:TerrainViewerFailureStage.Upload));
        Require(_worldLifecycleSession is null && !_worldReloadPending && _worldActor.Session is null, "failure retirement");
        PublishSyntheticForSelfTest(arguments,result);
        Require(!_coordinator.TryPublish(generation-1, () => throw new InvalidOperationException("stale failure published"))
            && _worldLifecycleSession is null && _worldActor.Session!.State.LastOpportunity is null, "stale app publication");
        Prepare(); var aborted = _worldActor.Session!; var abortedState = aborted.State;
        var retiredPanel = _worldPanel!;
        // Compare native connection-list cardinality across synchronous ownership
        // transitions: a Variant's custom Callable does not retain managed
        // Action identity. No other app initialization/await occurs here.
        int Connections() => global::Godot.Input.Singleton.GetSignalConnectionList(global::Godot.Input.SignalName.JoyConnectionChanged).Count;
        var nativeWindow = GetWindow();
        int FocusConnections() => nativeWindow.GetSignalConnectionList(Window.SignalName.FocusExited).Count
            + nativeWindow.GetSignalConnectionList(Window.SignalName.FocusEntered).Count;
        var connectedCount = Connections(); var focusCount = FocusConnections(); InitializeWorld();
        Require(_worldInitialized && connectedCount > 0 && Connections() == connectedCount && FocusConnections() == focusCount,
            "repeat initialization changed subscriptions");
        _worldPreferredZoom = 3; _worldZoomPending = true;
        ExitWorld(); ExitWorld();
        Require(_worldActor.Session is null && _worldLifecycleSession is null && !_worldResetPending && !_worldReloadPending
            && ReferenceEquals(aborted.State,abortedState) && aborted.State.Phase == MovementPhase.OutboundBeforeEntry,
            "exit disposal manufactured settlement or retained lifecycle");
        var retiredQueue = _worldGridInput;
        Require(!_worldInitialized && Connections() == connectedCount - 1 && FocusConnections() == focusCount - 2 && _worldPanel is null
            && retiredPanel.GetParent() is null && retiredPanel.IsQueuedForDeletion(), "teardown did not consume panel/subscription ownership");
        Require(!_worldZoomPending && _worldZoomStore.Load() == 3, "teardown did not flush pending zoom");
        ExitWorld();
        Require(Connections() == connectedCount - 1 && ReferenceEquals(retiredQueue, _worldGridInput) && ReferenceEquals(aborted.State, abortedState), "repeat exit changed disposed state");
        var focusedAfterExit = _worldFocused;
        nativeWindow.EmitSignal(Window.SignalName.FocusExited);
        Require(_worldFocusWindow is null && _worldFocused == focusedAfterExit, "retired window signal retained focus ownership");
        SendPaletteChordForSelfTest();
        Require(!retiredPanel.IsOpen && _worldPanel is null, "inactive input opened panel");
        // Legitimate later initialization reacquires exactly one subscription
        // and one live panel. Test the native HUD event, not a direct Toggle call.
        InitializeWorld(); var successorPanel = _worldPanel!; InitializeWorld();
        Require(_worldInitialized && Connections() == connectedCount && FocusConnections() == focusCount && ReferenceEquals(successorPanel, _worldPanel)
            && !ReferenceEquals(retiredPanel, successorPanel) && this.ChildList().OfType<DiagnosticInputSettingsPanel>().Count() == 1
            && !_worldGate.IsOpen && _worldPreferredZoom == 3,
            "reinitialization duplicated or lost ownership or bypassed quarantine");
        var settingsButton = _hud!.GetNode<VBoxContainer>("TerrainDiagnosticPanel/DiagnosticContents")
            .ChildList().OfType<Button>().Single(button => button.Text == "Diagnostic palette (Ctrl+Shift+F9)");
        settingsButton.EmitSignal(BaseButton.SignalName.Pressed);
        Require(successorPanel.IsOpen, "reowned HUD settings subscription absent or duplicated");
        settingsButton.EmitSignal(BaseButton.SignalName.Pressed);
        Require(!successorPanel.IsOpen, "reowned HUD close subscription absent or duplicated");
        _worldTestTime = SimulationTime.At(0);
        PublishSyntheticForSelfTest(arguments,result);
        _worldFocused = true; ClearSimulatedSectorKeys(); _worldAdapter.Clear(); _worldReducer.SetStartupDevices(new[] { SimulatedPadId });
        Frame(1); Require(!_worldGate.IsOpen,"first neutral reinitialization opened gate");
        Frame(2); Require(_worldGate.IsOpen,"second complete neutral reinitialization did not open gate");
        // Synthetic signal delivery proves subscription ownership, not OS focus.
        // Separate native main-window probe observes actual loss/return.
        var simulation = _worldFocusSimulationForSelfTest;
        _worldFocusSimulationForSelfTest = false;
        var positionAfterReinitialization = _worldActor.State.Position;
        var transitions = 0;
        _worldInputTraceForSelfTest = line => { if (line.Contains("NativeFocus:transition", StringComparison.Ordinal)) transitions++; };
        try
        {
            nativeWindow.EmitSignal(Window.SignalName.FocusExited);
            Require(!_worldFocused && !_worldGate.IsOpen && !_camera!.FollowState.RecenterArmed,
                "reinitialized window loss missed quarantine");
            nativeWindow.EmitSignal(Window.SignalName.FocusExited);
            Require(transitions == 1, "duplicate window loss observed twice");
            nativeWindow.EmitSignal(Window.SignalName.FocusEntered);
            Require(_worldFocused && !_worldGate.IsOpen && transitions == 2,
                "window return bypassed neutral or duplicated subscription");
            var pressed = held with { Confirm = true };
            Frame(3, pressed); Frame(4, held); Frame(5, pressed);
            Require(!_worldGate.IsOpen && _worldActor.State.Position == positionAfterReinitialization,
                "a held button or one frame without it rearmed window return");
            Frame(6, held); Frame(7, held);
            Require(_worldGate.IsOpen, "window return with the stick still held failed two complete frames without a button");
        }
        finally { _worldInputTraceForSelfTest = null; _worldFocusSimulationForSelfTest = simulation; }
        GD.Print("ARC-WORLD-003 window signal ownership PASS synthetic loss/idempotence/return/held-neutral rearm/retire-reinitialize; OS focus requires separate native probe");
        SendPaletteChordForSelfTest();
        Require(successorPanel.IsOpen,"reinitialized palette chord missing or duplicated");
        SendPaletteChordForSelfTest();
        Require(!successorPanel.IsOpen,"reinitialized palette chord did not close once");
        PublishSyntheticForSelfTest(arguments, result); Prepare();
        var reownedSession = _worldActor.Session!; var reownedState = reownedSession.State;
        ExitWorld(); ExitWorld();
        Require(!_worldInitialized && Connections() == connectedCount - 1 && FocusConnections() == focusCount - 2 && _worldPanel is null && _worldActor.Session is null
            && ReferenceEquals(reownedSession.State, reownedState) && reownedState.Phase == MovementPhase.OutboundBeforeEntry,
            "reowned disposal manufactured CenterArrived or retained subscriptions");
        Require(oldSession.State.Phase == MovementPhase.OutboundBeforeEntry, "failure disposal manufactured CenterArrived");
        // Leave one live initialization with a pending preference: the host
        // tree exit must flush it and retire children without republishing.
        InitializeWorld(); _worldZoomPending = true; _worldPreferredZoom = 2;
        GD.Print("ARC-WORLD-003 retirement/ownership PASS production palette Reset scene early/equality/late/settled replacement/retired queue/reload missing args/async readback success-failure/stale app publication/once-owned teardown/pending zoom flush/retired window signals/reinitialization/native HUD subscription/exit disposal distinct from CenterArrived");
    }
}
