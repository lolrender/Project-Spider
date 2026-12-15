using System.Buffers.Binary;

namespace ProjectSpider;

/// <summary>
/// Encodes a decoded Ferrari 458 Spider report into Project Spider's
/// eight-byte HIDMaestro joystick input report.
/// </summary>
public static class HidWheelReportEncoder
{
    public const int ReportLength = 8;
    public const byte NeutralHat = 8;

    // Button order in the HID report: A, B, X, Y, Start, Back,
    // left paddle, right paddle. The D-pad is represented by the hat switch.
    private const byte ButtonA = 1 << 0;
    private const byte ButtonB = 1 << 1;
    private const byte ButtonX = 1 << 2;
    private const byte ButtonY = 1 << 3;
    private const byte ButtonStart = 1 << 4;
    private const byte ButtonBack = 1 << 5;
    private const byte ButtonLeftPaddle = 1 << 6;
    private const byte ButtonRightPaddle = 1 << 7;

    /// <summary>Creates a new complete eight-byte HID input report.</summary>
    public static byte[] Encode(WheelReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var buffer = new byte[ReportLength];
        Write(report, buffer);
        return buffer;
    }

    /// <summary>Writes a complete report into a caller-provided buffer.</summary>
    public static void Write(WheelReport report, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (destination.Length < ReportLength)
        {
            throw new ArgumentException(
                $"The HID report buffer must be at least {ReportLength} bytes.",
                nameof(destination));
        }

        // The physical wheel is centered at 0x8000. Subtracting 32768
        // maps its full unsigned range exactly to signed 16-bit range.
        var steering = (short)((int)report.SteeringRaw - WheelReport.SteeringCenter);

        // HIDMaestro/Windows consumes these joystick axes as signed 16-bit
        // values. Map released pedals to Logical Minimum (-32768) and full
        // press to Logical Maximum (32767), rather than sending unsigned
        // values that wrap at the signed midpoint.
        var throttle = ScalePedal(report.ThrottleRaw);
        var brake = ScalePedal(report.BrakeRaw);

        BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(0, 2), steering);
        BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(2, 2), throttle);
        BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(4, 2), brake);

        destination[6] = EncodeButtons(report);
        destination[7] = EncodeHat(report);
    }

    private static short ScalePedal(ushort raw)
    {
        var clamped = Math.Min((uint)raw, (uint)WheelReport.PedalMaximum);
        var unsigned = (clamped * (uint)ushort.MaxValue + WheelReport.PedalMaximum / 2u) /
                       WheelReport.PedalMaximum;

        return (short)((int)unsigned - 32768);
    }

    private static byte EncodeButtons(WheelReport report)
    {
        byte buttons = 0;

        if (report.A) buttons |= ButtonA;
        if (report.B) buttons |= ButtonB;
        if (report.X) buttons |= ButtonX;
        if (report.Y) buttons |= ButtonY;
        if (report.Start) buttons |= ButtonStart;
        if (report.Back) buttons |= ButtonBack;
        if (report.LeftPaddle) buttons |= ButtonLeftPaddle;
        if (report.RightPaddle) buttons |= ButtonRightPaddle;

        return buttons;
    }

    private static byte EncodeHat(WheelReport report)
    {
        var up = report.Up;
        var down = report.Down;
        var left = report.Left;
        var right = report.Right;

        // Opposing directions are ambiguous; report the neutral position.
        if (up && down || left && right)
            return NeutralHat;

        if (up) return left ? (byte)7 : right ? (byte)1 : (byte)0;
        if (right) return down ? (byte)3 : (byte)2;
        if (down) return left ? (byte)5 : (byte)4;
        if (left) return 6;

        return NeutralHat;
    }
}
