using Arcanum.Presentation.Audio;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-DEV-3710: which busy voice may be taken when none is free.</summary>
[TestClass]
public sealed class AudioVoiceRulesTests
{
    [TestMethod]
    public void A_one_shot_within_its_length_and_the_margin_keeps_its_voice()
    {
        Assert.IsNull(AudioVoiceRules.Overdue(false, 0, 1.5));
        Assert.IsNull(AudioVoiceRules.Overdue(false, 1.5, 1.5));
        Assert.IsNull(AudioVoiceRules.Overdue(false, 1.5 + AudioVoiceRules.LatencySeconds / 2, 1.5));
    }

    [TestMethod]
    public void A_one_shot_past_its_end_is_overdue_by_the_time_past_it()
    {
        Assert.AreEqual(2, AudioVoiceRules.Overdue(false, 3.5 + AudioVoiceRules.LatencySeconds, 1.5)!.Value, 1e-9);
    }

    [TestMethod]
    public void A_loop_is_never_overdue() => Assert.IsNull(AudioVoiceRules.Overdue(true, 1000, 1.5));
}
