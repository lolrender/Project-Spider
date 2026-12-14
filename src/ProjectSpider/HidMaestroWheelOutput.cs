using HIDMaestro;

namespace ProjectSpider;

/// <summary>
/// Receives one complete raw HID input report. The span is valid only for the
/// duration of the call; implementations must copy it if they need to retain it.
/// </summary>
public delegate void HidRawReportSubmitter(ReadOnlySpan<byte> report);

/// <summary>
/// Sends encoded Ferrari 458 Spider reports to an already-created
/// HIDMaestro controller. This adapter does not create, install, or dispose
/// the controller; its owner controls the controller lifecycle.
/// </summary>
public sealed class HidMaestroWheelOutput
{
    private static readonly WheelReport NeutralReport =
        new(WheelReport.SteeringCenter, 0, 0, 0, 0);

    private readonly HidRawReportSubmitter _submitRawReport;

    public HidMaestroWheelOutput(HMController controller)
        : this((controller ?? throw new ArgumentNullException(nameof(controller))).SubmitRawReport)
    {
    }

    /// <summary>
    /// Testable submission boundary. Production passes HMController.SubmitRawReport;
    /// offline tests can supply a sink without creating a virtual device.
    /// </summary>
    public HidMaestroWheelOutput(HidRawReportSubmitter submitRawReport)
    {
        _submitRawReport = submitRawReport ??
            throw new ArgumentNullException(nameof(submitRawReport));
    }

    /// <summary>
    /// Encodes one physical wheel report and submits its eight data bytes.
    /// The descriptor has no Report ID, so no ID byte is prepended.
    /// </summary>
    public void Submit(WheelReport report)
    {
        Span<byte> buffer = stackalloc byte[HidWheelReportEncoder.ReportLength];
        HidWheelReportEncoder.Write(report, buffer);
        _submitRawReport(buffer);
    }

    /// <summary>
    /// Releases every axis, button, and the hat switch. Call when the physical
    /// wheel disconnects or the input session is shutting down.
    /// </summary>
    public void SubmitNeutral() => Submit(NeutralReport);
}
