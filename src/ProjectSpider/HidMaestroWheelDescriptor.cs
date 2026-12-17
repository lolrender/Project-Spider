using HIDMaestro;

namespace ProjectSpider;

/// <summary>
/// Defines the shared HID descriptor for the working Ferrari 458 virtual wheel.
/// Both runtime creation and the offline descriptor probe use this builder so
/// their axis usages and logical ranges cannot drift apart.
/// </summary>
public static class HidMaestroWheelDescriptor
{
    public static HidDescriptorBuilder Create()
    {
        return new HidDescriptorBuilder()
            .Joystick()
            // X is centered steering. Z and Rz are the independently tested
            // accelerator and brake usages. Keep these logical ranges aligned
            // with the report encoder and the working Windows input mapping.
            .AddAxis(
                HMAxis.X,
                bits: 16,
                logicalMin: -32768,
                logicalMax: 32767)
            .AddAxis(
                HMAxis.Z,
                bits: 16,
                logicalMin: -32768,
                logicalMax: 32767)
            .AddAxis(
                HMAxis.Rz,
                bits: 16,
                logicalMin: 0,
                logicalMax: ushort.MaxValue)
            .AddButtons(8)
            .AddHat(8);
    }
}
