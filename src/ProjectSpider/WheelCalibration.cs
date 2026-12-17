namespace ProjectSpider;

/// <summary>
/// Raw input ranges and steering deadzone used when encoding the physical wheel.
/// Defaults match the Ferrari 458 Spider values verified by the existing encoder.
/// </summary>
public sealed class WheelCalibration
{
    public static WheelCalibration Default { get; } = new();

    public ushort SteeringMinimum { get; }
    public ushort SteeringCenter { get; }
    public ushort SteeringMaximum { get; }
    public double SteeringDeadzone { get; }
    public ushort ThrottleMinimum { get; }
    public ushort ThrottleMaximum { get; }
    public ushort BrakeMinimum { get; }
    public ushort BrakeMaximum { get; }

    public WheelCalibration(
        ushort steeringMinimum = 0,
        ushort steeringCenter = WheelReport.SteeringCenter,
        ushort steeringMaximum = ushort.MaxValue,
        double steeringDeadzone = 0,
        ushort throttleMinimum = 0,
        ushort throttleMaximum = WheelReport.PedalMaximum,
        ushort brakeMinimum = 0,
        ushort brakeMaximum = WheelReport.PedalMaximum)
    {
        if (steeringMinimum >= steeringCenter || steeringCenter >= steeringMaximum)
            throw new ArgumentOutOfRangeException(
                nameof(steeringCenter),
                "Steering minimum must be below center, and center must be below maximum.");

        if (!double.IsFinite(steeringDeadzone) || steeringDeadzone < 0 || steeringDeadzone >= 1)
            throw new ArgumentOutOfRangeException(
                nameof(steeringDeadzone),
                "Steering deadzone must be finite and in the range [0, 1).");

        if (throttleMinimum >= throttleMaximum)
            throw new ArgumentOutOfRangeException(
                nameof(throttleMaximum),
                "Throttle minimum must be below throttle maximum.");

        if (brakeMinimum >= brakeMaximum)
            throw new ArgumentOutOfRangeException(
                nameof(brakeMaximum),
                "Brake minimum must be below brake maximum.");

        SteeringMinimum = steeringMinimum;
        SteeringCenter = steeringCenter;
        SteeringMaximum = steeringMaximum;
        SteeringDeadzone = steeringDeadzone;
        ThrottleMinimum = throttleMinimum;
        ThrottleMaximum = throttleMaximum;
        BrakeMinimum = brakeMinimum;
        BrakeMaximum = brakeMaximum;
    }
}
