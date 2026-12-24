using System.Text.Json;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Simulation.Tests.Fixtures;

namespace Arcanum.Simulation.Tests;

[TestClass]
public sealed class EventJsonTests
{
    /// <summary>
    /// ARC-DEV-5602: the client prints every movement event as JSON (<c>ARC-WORLD-003 event=</c>). The .NET 10 serializer also examines the constructor of
    /// a type it only writes and refuses a span parameter, so the text is compared whole.
    /// </summary>
    [TestMethod]
    public void A_movement_event_with_an_assessment_has_the_same_json_on_every_runtime()
    {
        var step = new MovementEvent(T(0), 3, MovementEventKind.StepStarted, Key(), null, Open(Key()));
        const string key = """{"Binding":{"ChartId":"SYNTHETIC_CHART","ActorId":"ACTOR","ContextId":"FIXTURE_CONTEXT","CapabilitiesProfileId":"CAP","CapabilitiesFingerprint":"CAP_FP","AssessmentProfileId":"PROFILE","InputFingerprint":"INPUT_FP","EvidenceEpoch":7},"From":{"X":0,"Y":0},"To":{"X":1,"Y":0},"Direction":5,"StartTime":{"Value":{"Numerator":0,"Denominator":1,"IsValid":true},"IsValid":true},"OpportunityId":1,"ProposedStepId":1,"MaterialIntentKey":{"Time":{"Value":{"Numerator":0,"Denominator":1,"IsValid":true},"IsValid":true},"Sequence":0}}""";
        const string text = """{"Time":{"Value":{"Numerator":0,"Denominator":1,"IsValid":true},"IsValid":true},"Ordinal":3,"Kind":0,"Key":<KEY>,"Reason":null,"Assessment":{"Key":<KEY>,"Coverage":0,"Disposition":0,"Duration":{"Value":{"Numerator":8,"Denominator":1,"IsValid":true},"IsValid":true},"Reasons":["SYNTHETIC_OPEN"],"Provenance":["SYNTHETIC_POLICY"]},"OldFacing":null,"NewFacing":null,"OldAction":null,"NewAction":null,"Provenance":["SYNTHETIC_POLICY"]}""";
        Assert.AreEqual(text.Replace("<KEY>", key), JsonSerializer.Serialize(step));
    }
}
