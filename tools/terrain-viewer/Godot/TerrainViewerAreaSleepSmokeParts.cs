using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaSleep.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (self-test and smoke): the window and the chain as they stand.
    internal bool SleepOpenForSelfTest => SleepOpen;

    internal AreaRestRun? RestForSelfTest => _rest;

    internal AreaSleepPanel? SleepPanelForSelfTest => _sleepPanel;

    /// <summary>The window's art content has read and is ready (it reads in the background; false in the self-test).</summary>
    internal bool SleepArtReadyForSelfTest => _sleepArtTask is { IsCompleted: true, IsCompletedSuccessfully: true } task && task.Result.Ready;

    internal IReadOnlyList<string> RestLogForSelfTest => _restLog;

    internal void OpenSleepForSelfTest(AreaObjectKey? bed = null) => OpenSleep(bed);

    internal AreaBedOccupancy BedOccupancyForSelfTest => _bedOccupancy;

    internal string? SleepStatusForSelfTest => _sleepStatus;

    internal void SleepPressedForSelfTest(int button) => SleepPressed(button);

    internal int RestPressesForSelfTest => _restPresses;

    internal void TickSleepForSelfTest(long hostMs) { _clockHostMs = hostMs; TickSleep(hostMs); }
}
