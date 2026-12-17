using HIDMaestro;

namespace ProjectSpider;

/// <summary>
/// Receives one complete raw HID input report. The span is valid only for the
/// duration of the call; implementations must copy it if they need to retain it.
/// </summary>
public delegate void HidRawReportSubmitter(ReadOnlySpan<byte> report);

/// <summary>
/// Sends calibrated Ferrari 458 Spider reports to an already-created
/// HIDMaestro controller. This adapter does not create, install, or dispose
/// the controller; its owner controls the controller lifecycle.
/// </summary>
public sealed class HidMaestroWheelOutput
{
    private readonly HidRawReportSubmitter _submitRawReport;
    private WheelCalibration _calibration;
    private WheelReport _neutralReport;

    public HidMaestroWheelOutput(
        HMController controller,
        WheelCalibration? calibration = null)
        : this(
            (controller ?? throw new ArgumentNullException(nameof(controller))).SubmitRawReport,
            calibration)
    {
    }

    /// <summary>
    /// Testable submission boundary. Production passes HMController.SubmitRawReport;
    /// offline tests can supply a sink without creating a virtual device.
    /// </summary>
    public HidMaestroWheelOutput(
        HidRawReportSubmitter submitRawReport,
        WheelCalibration? calibration = null)
    {
        _submitRawReport = submitRawReport ??
            throw new ArgumentNullException(nameof(submitRawReport));
        _calibration = calibration ?? WheelCalibration.Default;
        _neutralReport = new WheelReport(
            _calibration.SteeringCenter,
            _calibration.ThrottleMinimum,
            _calibration.BrakeMinimum,
            0,
            0);
    }

    /// <summary>Replaces the active calibration used for subsequent reports.</summary>
    public void UpdateCalibration(WheelCalibration calibration)
    {
        ArgumentNullException.ThrowIfNull(calibration);
        _calibration = calibration;
        _neutralReport = new WheelReport(
            calibration.SteeringCenter,
            calibration.ThrottleMinimum,
            calibration.BrakeMinimum,
            0,
            0);
    }

    /// <summary>
    /// Encodes one physical wheel report with the selected calibration and
    /// submits its eight data bytes. The descriptor has no Report ID.
    /// </summary>
    public void Submit(WheelReport report)
    {
        Span<byte> buffer = stackalloc byte[HidWheelReportEncoder.ReportLength];
        HidWheelReportEncoder.Write(report, buffer, _calibration);
        _submitRawReport(buffer);
    }

    /// <summary>
    /// Releases every axis, button, and the hat switch using the calibrated
    /// center and pedal release values.
    /// </summary>
    public void SubmitNeutral() => Submit(_neutralReport);
}
