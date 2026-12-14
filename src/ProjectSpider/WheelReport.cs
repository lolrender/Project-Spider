using System.Buffers.Binary;

namespace ProjectSpider;

/// <summary>A decoded physical input report from the Ferrari 458 Spider.</summary>
public sealed record WheelReport(
    ushort SteeringRaw,
    ushort ThrottleRaw,
    ushort BrakeRaw,
    byte ButtonBitsA,
    byte ButtonBitsB)
{
    public const int MinimumPacketLength = 12;
    public const ushort SteeringCenter = 0x8000;
    public const ushort PedalMaximum = 0x03FF;

    public double SteeringCentered =>
        Math.Clamp((SteeringRaw - (double)SteeringCenter) / SteeringCenter, -1.0, 1.0);

    public double ThrottlePercent =>
        Math.Clamp(ThrottleRaw / (double)PedalMaximum, 0.0, 1.0) * 100.0;

    public double BrakePercent =>
        Math.Clamp(BrakeRaw / (double)PedalMaximum, 0.0, 1.0) * 100.0;

    public bool Start => (ButtonBitsA & 0x04) != 0;
    public bool Back => (ButtonBitsA & 0x08) != 0;
    public bool A => (ButtonBitsA & 0x10) != 0;
    public bool B => (ButtonBitsA & 0x20) != 0;
    public bool X => (ButtonBitsA & 0x40) != 0;
    public bool Y => (ButtonBitsA & 0x80) != 0;

    public bool Up => (ButtonBitsB & 0x01) != 0;
    public bool Down => (ButtonBitsB & 0x02) != 0;
    public bool Left => (ButtonBitsB & 0x04) != 0;
    public bool Right => (ButtonBitsB & 0x08) != 0;
    public bool LeftPaddle => (ButtonBitsB & 0x10) != 0;
    public bool RightPaddle => (ButtonBitsB & 0x20) != 0;

    public static bool TryParse(ReadOnlySpan<byte> packet, out WheelReport? report)
    {
        report = null;

        if (packet.Length < MinimumPacketLength || packet[0] != GipProtocol.Input)
            return false;

        report = new WheelReport(
            BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(6, 2)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(8, 2)),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(10, 2)),
            packet[4],
            packet[5]);

        return true;
    }
}
