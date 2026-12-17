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

    /// <summary>Creates a report using the verified default wheel calibration.</summary>
    public static byte[] Encode(WheelReport report) =>
        Encode(report, WheelCalibration.Default);

    /// <summary>Creates a report using the supplied calibration.</summary>
    public static byte[] Encode(WheelReport report, WheelCalibration calibration)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(calibration);

        var buffer = new byte[ReportLength];
        Write(report, buffer, calibration);
        return buffer;
    }

    /// <summary>Writes a report using the verified default wheel calibration.</summary>
    public static void Write(WheelReport report, Span<byte> destination) =>
        Write(report, destination, WheelCalibration.Default);

    /// <summary>Writes a report using the supplied calibration.</summary>
    public static void Write(
        WheelReport report,
        Span<byte> destination,
        WheelCalibration calibration)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(calibration);

        if (destination.Length < ReportLength)
        {
            throw new ArgumentException(
                $"The HID report buffer must be at least {ReportLength} bytes.",
                nameof(destination));
        }

        var steering = ScaleSteering(report.SteeringRaw, calibration);
        var throttle = ScalePedal(
            report.ThrottleRaw,
            calibration.ThrottleMinimum,
            calibration.ThrottleMaximum,
            calibration.ThrottleDeadzone,
            calibration.ThrottleCurve);
        var brake = ScaleUnsignedPedal(
            report.BrakeRaw,
            calibration.BrakeMinimum,
            calibration.BrakeMaximum,
            calibration.BrakeDeadzone,
            calibration.BrakeCurve);

        BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(0, 2), steering);
        BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(2, 2), throttle);
        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(4, 2), brake);

        destination[6] = EncodeButtons(report);
        destination[7] = EncodeHat(report);
    }

    private static short ScaleSteering(ushort raw, WheelCalibration calibration)
    {
        var clamped = Math.Clamp(
            (int)raw,
            (int)calibration.SteeringMinimum,
            (int)calibration.SteeringMaximum);

        var normalized = clamped <= calibration.SteeringCenter
            ? (clamped - calibration.SteeringCenter) /
              (double)(calibration.SteeringCenter - calibration.SteeringMinimum)
            : (clamped - calibration.SteeringCenter) /
              (double)(calibration.SteeringMaximum - calibration.SteeringCenter);

        var magnitude = Math.Abs(normalized);
        if (magnitude <= calibration.SteeringDeadzone)
            return 0;

        if (calibration.SteeringDeadzone > 0)
            magnitude = (magnitude - calibration.SteeringDeadzone) /
                        (1.0 - calibration.SteeringDeadzone);

        magnitude = Math.Clamp(magnitude * calibration.SteeringSensitivity, 0.0, 1.0);
        magnitude = Math.Pow(magnitude, calibration.SteeringResponseCurve);
        normalized = Math.CopySign(magnitude, normalized);
        if (calibration.InvertSteering)
            normalized = -normalized;

        var scale = normalized < 0 ? 32768.0 : 32767.0;
        return (short)Math.Clamp(
            (int)Math.Round(normalized * scale, MidpointRounding.AwayFromZero),
            short.MinValue,
            short.MaxValue);
    }

    private static short ScalePedal(
        ushort raw, ushort minimum, ushort maximum, double deadzone, double curve)
    {
        var unsigned = ScaleUnsignedPedal(raw, minimum, maximum, deadzone, curve);
        return (short)((int)unsigned - 32768);
    }

    private static ushort ScaleUnsignedPedal(
        ushort raw, ushort minimum, ushort maximum, double deadzone = 0, double curve = 1)
    {
        var clamped = Math.Clamp((int)raw, (int)minimum, (int)maximum);
        var range = (double)(maximum - minimum);
        var normalized = (clamped - minimum) / range;

        if (normalized <= deadzone)
            normalized = 0;
        else if (deadzone > 0)
            normalized = (normalized - deadzone) / (1.0 - deadzone);

        normalized = Math.Pow(Math.Clamp(normalized, 0.0, 1.0), curve);
        return (ushort)Math.Clamp(
            (int)Math.Round(normalized * ushort.MaxValue, MidpointRounding.AwayFromZero),
            0, ushort.MaxValue);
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
