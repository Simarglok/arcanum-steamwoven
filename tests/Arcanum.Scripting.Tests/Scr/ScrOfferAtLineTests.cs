using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-4675 (ledger NSC1, IAT52): a change is offered to the host at its line, whatever the run printed, played or showed before it.</summary>
[TestClass]
public sealed class ScrOfferAtLineTests
{
    private const int Script = 501;
    private const byte AttacheeKind = 1, TriggererKind = 0, PlayerKind = 21;

    private static readonly (string Name, Clause Action)[] Changes =
    [
        ("kill", C(ScrCatalogue.Action.Kill, (AttacheeKind, 0))),
        ("toggle state", C(ScrCatalogue.Action.ToggleState, (AttacheeKind, 0))),
        ("destroy", C(ScrCatalogue.Action.Destroy, (AttacheeKind, 0))),
        ("stop attacking", C(ScrCatalogue.Action.StopAttacking, (AttacheeKind, 0))),
        ("set faction", C(ScrCatalogue.Action.SetFaction, (AttacheeKind, 0), N(3))),
        ("toggle invulnerability", C(ScrCatalogue.Action.ToggleInvulnerability, (AttacheeKind, 0))),
        ("rename", C(ScrCatalogue.Action.Rename, (AttacheeKind, 0), N(5))),
        ("walk to", C(ScrCatalogue.Action.WalkTo, (AttacheeKind, 0), N(1), N(2))),
        ("disband", C(ScrCatalogue.Action.CritterDisband, (AttacheeKind, 0))),
        ("make follow", C(ScrCatalogue.Action.MakeFollow, (AttacheeKind, 0), (TriggererKind, 0))),
        ("set reaction", C(ScrCatalogue.Action.SetReaction, (AttacheeKind, 0), (PlayerKind, 0), N(60))),
        ("adjust reaction", C(ScrCatalogue.Action.AdjustReaction, (AttacheeKind, 0), (PlayerKind, 0), N(-5))),
        ("set day standpoint", C(ScrCatalogue.Action.SetDayStandpoint, (AttacheeKind, 0), N(1), N(2))),
        ("change art number", C(ScrCatalogue.Action.ChangeArtNumber, (AttacheeKind, 0), N(3))),
        ("damage", C(ScrCatalogue.Action.Damage, (AttacheeKind, 0), N(5), N(0))),
    ];

    private static readonly ScrAdmissionSet Admission = new("test-offer-at-line", ScrAdmissionSet.S1.Conditions,
        ScrAdmissionSet.S1.Actions.Concat([ScrCatalogue.Action.Kill, ScrCatalogue.Action.ToggleState, ScrCatalogue.Action.Destroy, ScrCatalogue.Action.StopAttacking, ScrCatalogue.Action.SetFaction,
            ScrCatalogue.Action.ToggleInvulnerability, ScrCatalogue.Action.Rename, ScrCatalogue.Action.WalkTo, ScrCatalogue.Action.CritterDisband, ScrCatalogue.Action.MakeFollow, ScrCatalogue.Action.SetReaction,
            ScrCatalogue.Action.AdjustReaction, ScrCatalogue.Action.SetDayStandpoint, ScrCatalogue.Action.ChangeArtNumber, ScrCatalogue.Action.Damage, ScrCatalogue.Action.AddEffect,
            ScrCatalogue.Action.PlaySound, ScrCatalogue.Action.PlaySoundScheme, ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.PrintLine, ScrCatalogue.Action.PlayScriptEyeCandy]).Distinct(),
        ScrAdmissionSet.S1.ValueKinds, [ScrFocusKind.Triggerer, ScrFocusKind.Attachee, ScrFocusKind.Player]);

    private static readonly Clause[] Outputs =
    [
        C(ScrCatalogue.Action.PlaySound, N(3008)),
        C(ScrCatalogue.Action.PrintLine, N(1), N(0)),
        C(ScrCatalogue.Action.PlayScriptEyeCandy, N(30), (AttacheeKind, 0)),
    ];

    private static ScrRunResult Run(ScrRunOptions options, params Clause[] actions)
    {
        var host = new FakeHost();
        host.Attach(Npc, ScrPoint.Dying, Script, Program([.. actions.Select(Do), Do(C(ScrCatalogue.Action.ReturnRunDefault))]));
        return ScrDispatcher.RunObject(new(ScrPoint.Dying, Npc, Pc, null), host, options);
    }

    [TestMethod]
    public void Every_object_state_is_offered_at_its_line_after_printed_played_and_shown_output()
    {
        var offered = new List<ScrObjectStateRequest>();
        var options = new ScrRunOptions { Admission = Admission, ApplyAtAction = request => { offered.Add(request); return true; } };
        foreach (var (name, action) in Changes)
        {
            offered.Clear();
            var run = Run(options, [.. Outputs, action]);
            Assert.IsNull(run.FirstFailure(), name + ": " + run.FirstFailure() + run.Stop);
            Assert.AreEqual(1, offered.Count, name);
            Assert.AreEqual(0, run.Effects.ObjectStates.Count, name);
        }
    }

    [TestMethod]
    public void An_effect_change_is_offered_at_its_line_after_output_and_every_change_keeps_the_action_order()
    {
        var order = new List<string>();
        var options = new ScrRunOptions
        {
            Admission = Admission,
            ApplyAtAction = request => { order.Add(request.Change.ToString()); return true; },
            ApplyStateAtAction = fragment => { order.Add("effect " + fragment.EffectChanges.Single().Effect); return true; },
        };
        var run = Run(options, [.. Outputs, C(ScrCatalogue.Action.AddEffect, (PlayerKind, 0), N(7), N(0)), C(ScrCatalogue.Action.StopAttacking, (AttacheeKind, 0)), .. Outputs, C(ScrCatalogue.Action.AddEffect, (PlayerKind, 0), N(8), N(0))]);
        CollectionAssert.AreEqual(new[] { "effect 7", nameof(ScrObjectStateChange.StopAttacking), "effect 8" }, order);
        Assert.AreEqual(0, run.Effects.EffectChanges.Count);
        Assert.AreEqual(2, run.Effects.Lines.Count, "the output is still the finish's");
    }

    [TestMethod]
    public void A_sound_scheme_and_a_deferred_call_are_session_state_and_hold_a_later_change()
    {
        var offered = new List<ScrObjectStateRequest>();
        var options = new ScrRunOptions { Admission = Admission, ApplyAtAction = request => { offered.Add(request); return true; } };
        foreach (var earlier in new[] { C(ScrCatalogue.Action.PlaySoundScheme, N(15), N(39)), C(ScrCatalogue.Action.CallScriptIn, N(Script), N(0), (AttacheeKind, 0), (TriggererKind, 0), N(10)) })
        {
            var run = Run(options, earlier, C(ScrCatalogue.Action.StopAttacking, (AttacheeKind, 0)));
            Assert.IsNull(run.FirstFailure(), run.FirstFailure()?.ToString());
            Assert.AreEqual((0, 1), (offered.Count, run.Effects.ObjectStates.Count), earlier.Type.ToString());
        }
    }

    [TestMethod]
    public void A_change_the_host_declines_is_collected_and_holds_every_later_one()
    {
        var offered = new List<ScrObjectStateRequest>();
        var options = new ScrRunOptions { Admission = Admission, ApplyAtAction = request => { offered.Add(request); return request.Change != ScrObjectStateChange.Rename; } };
        var run = Run(options, C(ScrCatalogue.Action.Rename, (AttacheeKind, 0), N(5)), C(ScrCatalogue.Action.StopAttacking, (AttacheeKind, 0)));
        Assert.AreEqual(1, offered.Count);
        CollectionAssert.AreEqual(new[] { ScrObjectStateChange.Rename, ScrObjectStateChange.StopAttacking }, run.Effects.ObjectStates.Select(r => r.Change).ToArray());
    }

    [TestMethod]
    public void A_deferred_call_applies_at_its_line_and_does_not_hold_a_later_change_back()
    {
        var order = new List<string>();
        var options = new ScrRunOptions { Admission = Admission, ApplyCallAtAction = _ => { order.Add("call"); return true; }, ApplyAtAction = _ => { order.Add("kill"); return true; } };
        var run = Run(options, C(ScrCatalogue.Action.CallScriptIn, N(Script), N(0), (TriggererKind, 0), (AttacheeKind, 0), N(5)), C(ScrCatalogue.Action.Kill, (AttacheeKind, 0)));
        CollectionAssert.AreEqual(new[] { "call", "kill" }, order);
        Assert.AreEqual(0, run.Effects.Calls.Count + run.Effects.ObjectStates.Count);
    }

    // ARC-SCRIPT-4672: a called script's dialog leaves its caller running (0x44B030); the conversation starts after the run, so it holds no later change back.
    [TestMethod]
    public void A_called_scripts_dialog_does_not_hold_a_later_change_of_the_caller_back()
    {
        var host = new FakeHost();
        host.Attach(Npc, ScrPoint.Dying, Script, Program(Do(C(ScrCatalogue.Action.CallScript, N(Script + 1), N(0), (TriggererKind, 0), (AttacheeKind, 0))),
            Do(C(ScrCatalogue.Action.Kill, (AttacheeKind, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        host.Scripts[Script + 1] = ScrScriptLookup.Of(Program(Do(C(ScrCatalogue.Action.Dialog, N(1)))));
        var admission = new ScrAdmissionSet("test-called-dialog", ScrAdmissionSet.S1.Conditions, Admission.Actions.Concat([ScrCatalogue.Action.CallScript, ScrCatalogue.Action.Dialog]).Distinct(),
            Admission.ValueKinds, Admission.FocusKinds);
        var offered = 0;
        var run = ScrDispatcher.RunObject(new(ScrPoint.Dying, Npc, Pc, null), host, new ScrRunOptions { Admission = admission, ApplyAtAction = _ => { offered++; return true; } });
        Assert.IsNotNull(run.Effects.Dialog, run.FirstFailure() + " " + run.Stop);
        Assert.AreEqual((1, 0), (offered, run.Effects.ObjectStates.Count));
    }
}
