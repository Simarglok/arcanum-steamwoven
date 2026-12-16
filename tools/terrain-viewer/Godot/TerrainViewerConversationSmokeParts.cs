using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Presentation.Audio;
using Arcanum.Scripting.Dialog;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerConversation.cs; the game names none of them.
public partial class ViewerToolsApp
{
    private bool _conversationScripted { get => DialogFlow.Scripted; set => DialogFlow.Scripted = value; }

    private int _finalLineStartsForSelfTest => DialogFlow.FinalLineStarts;

    private int _deadTalkStarts => DialogFlow.DeadTalkStarts;

    private AreaConversationStartStatus? _deadTalkStatus => DialogFlow.DeadTalkStatus;

    private void PresentTalkStart(AreaConversationHost host, AreaSpeaker speaker, AreaConversationStart start, bool replaceWindows) => DialogFlow.PresentTalkStart(host, speaker, start, replaceWindows);

    private void BeginScriptedConversation(AreaSpeaker speaker, Arcanum.Scripting.Scr.ScrDialogStart dialog) => DialogFlow.BeginScriptedConversation(speaker, dialog);
}
