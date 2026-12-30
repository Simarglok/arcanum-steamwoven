using Arcanum.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class ControlSchemeSettingsTests
{
    [TestMethod]
    public void Without_a_choice_a_pad_in_hand_has_its_interface_and_no_other_device_ever_has_it()
    {
        Assert.AreEqual((ControlChoice.Gamepad, PromptStyle.Auto), (ControlSchemeSettings.Default.Choice, ControlSchemeSettings.Default.Prompts));
        foreach (var choice in Enum.GetValues<ControlChoice>())
            foreach (var device in Enum.GetValues<ActiveDevice>())
                Assert.AreEqual(choice == ControlChoice.Gamepad && device == ActiveDevice.Pad, new ControlSchemeSettings(choice).PlaysWith(device), $"{choice} {device}");
    }

    [TestMethod]
    public void OutOfRangeEnumValuesAreValidatedAway()
        => Assert.AreEqual(ControlSchemeSettings.Default, new ControlSchemeSettings((ControlChoice)9, (PromptStyle)9).Validated());
}
