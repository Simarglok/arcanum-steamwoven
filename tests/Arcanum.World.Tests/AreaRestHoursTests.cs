using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>The hours a rest takes, against the end tests of its steps.</summary>
[TestClass]
public sealed class AreaRestHoursTests
{
    [TestMethod]
    public void The_hours_told_are_the_steps_the_rest_takes()
    {
        for (var hour = 0; hour < 24; hour++)
            for (var button = 0; button < AreaRestRules.ButtonCount(wait: true); button++)
            {
                var code = AreaRestRules.CodeOf(button, wait: true)!.Value;
                var (steps, at) = (1, code);
                while (AreaRestRules.AfterStep(at, (hour + steps) % 24, false, false) == AreaRestEnd.Continue) { at = AreaRestRules.NextCode(at); Assert.IsLessThanOrEqualTo(24, ++steps); }
                Assert.AreEqual(steps, AreaRestRules.HoursOf(code, hour), $"code {code} from the hour {hour}");
            }
        Assert.IsNull(AreaRestRules.HoursOf(AreaRestRules.UntilHealed, 12));
    }
}
