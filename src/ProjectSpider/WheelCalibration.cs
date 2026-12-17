namespace ProjectSpider;

/// <summary>
/// Raw input ranges and response shaping used when encoding the physical wheel.
/// Defaults preserve the verified Ferrari 458 Spider input behavior.
/// </summary>
public sealed class WheelCalibration
{
    public static WheelCalibration Default { get; } = new();

    public ushort SteeringMinimum { get; }
    public ushort SteeringCenter { get; }
    public ushort SteeringMaximum { get; }
    public double SteeringDeadzone { get; }
    public double SteeringSensitivity { get; }
    public double SteeringResponseCurve { get; }
    public bool InvertSteering { get; }
    public ushort ThrottleMinimum { get; }
    public ushort ThrottleMaximum { get; }
    public double ThrottleDeadzone { get; }
    public double ThrottleCurve { get; }
    public ushort BrakeMinimum { get; }
    public ushort BrakeMaximum { get; }
    public double BrakeDeadzone { get; }
    public double BrakeCurve { get; }

    public WheelCalibration(
        ushort steeringMinimum = 0,
        ushort steeringCenter = WheelReport.SteeringCenter,
        ushort steeringMaximum = ushort.MaxValue,
        double steeringDeadzone = 0,
        ushort throttleMinimum = 0,
        ushort throttleMaximum = WheelReport.PedalMaximum,
        ushort brakeMinimum = 0,
        ushort brakeMaximum = WheelReport.PedalMaximum,
        double steeringSensitivity = 1,
        double steeringResponseCurve = 1,
        bool invertSteering = false,
        double throttleDeadzone = 0,
        double throttleCurve = 1,
        double brakeDeadzone = 0,
        double brakeCurve = 1)
    {
        ValidateUnitInterval(steeringDeadzone, nameof(steeringDeadzone), allowOne: false);
        ValidateUnitInterval(throttleDeadzone, nameof(throttleDeadzone), allowOne: false);
        ValidateUnitInterval(brakeDeadzone, nameof(brakeDeadzone), allowOne: false);
        ValidatePositive(steeringSensitivity, nameof(steeringSensitivity));
        ValidatePositive(steeringResponseCurve, nameof(steeringResponseCurve));
        ValidatePositive(throttleCurve, nameof(throttleCurve));
        ValidatePositive(brakeCurve, nameof(brakeCurve));

        if (steeringMinimum >= steeringCenter || steeringCenter >= steeringMaximum)
            throw new ArgumentOutOfRangeException(nameof(steeringCenter),
                "Steering minimum must be below center, and center must be below maximum.");
        if (throttleMinimum >= throttleMaximum)
            throw new ArgumentOutOfRangeException(nameof(throttleMaximum),
                "Throttle minimum must be below throttle maximum.");
        if (brakeMinimum >= brakeMaximum)
            throw new ArgumentOutOfRangeException(nameof(brakeMaximum),
                "Brake minimum must be below brake maximum.");

        SteeringMinimum = steeringMinimum;
        SteeringCenter = steeringCenter;
        SteeringMaximum = steeringMaximum;
        SteeringDeadzone = steeringDeadzone;
        SteeringSensitivity = steeringSensitivity;
        SteeringResponseCurve = steeringResponseCurve;
        InvertSteering = invertSteering;
        ThrottleMinimum = throttleMinimum;
        ThrottleMaximum = throttleMaximum;
        ThrottleDeadzone = throttleDeadzone;
        ThrottleCurve = throttleCurve;
        BrakeMinimum = brakeMinimum;
        BrakeMaximum = brakeMaximum;
        BrakeDeadzone = brakeDeadzone;
        BrakeCurve = brakeCurve;
    }

    private static void ValidateUnitInterval(double value, string name, bool allowOne)
    {
        if (!double.IsFinite(value) || value < 0 || (allowOne ? value > 1 : value >= 1))
            throw new ArgumentOutOfRangeException(name, "Value must be finite and in the range [0, 1).");
    }

    private static void ValidatePositive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0 || value > 5)
            throw new ArgumentOutOfRangeException(name, "Value must be finite and greater than 0, up to 5.");
    }
}
