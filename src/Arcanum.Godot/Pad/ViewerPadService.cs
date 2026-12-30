using System.Globalization;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The page of a townsperson's service in the client: prices and words from the model of the open window, and its click.</summary>
internal sealed class ViewerPadService(IViewerPadPagesHost client, PadPageFrame frame) : ViewerPadThings(client, frame), IPadServicePort
{
    private AreaItemServiceView? _view;

    protected override IPadThingsWindow? Window => Client.Service?.Panel;

    public AreaItemServiceView? Service
    {
        get { Fresh(); return _view ??= Client.Service?.Model.View(); }
    }

    public void Rest(string? item)
    {
        // The model knows on which thing the mouse or the pad rested last, and does nothing at the same one.
        if (Client.Service is not { } open || open.Model.Rest(item) is null) return;
        _view = open.Model.View();
        open.Panel.Rested(_view);
    }

    public void Order(string item)
    {
        if (Client.Service is not { } open) return;
        var before = open.Model.Last;
        Act(open.Panel, () =>
        {
            open.Panel.Click(item);
            _view = null;
            if (open.Model.Last is not { } step || ReferenceEquals(step, before)) return string.Empty;
            return step.Action switch
            {
                // The true name of a thing is known only now; one who knows little of it mends a part.
                AreaItemServiceAction.Done => $"{(open.Model.Kind == ItemServiceKind.Identify ? "Identified" : step.Condition is { Damage: > 0 } ? "Repaired in part" : "Repaired")}: {Items.Describe(item, examine: false)?.Name} for {step.Paid.ToString(CultureInfo.InvariantCulture)}",
                AreaItemServiceAction.NoMoney or AreaItemServiceAction.Refused => step.Text,
                _ => "It could not be done",
            };
        });
        Answered();
    }

    public void Leave() => Window?.Leave();

    protected override void Forget() => _view = null;
}
