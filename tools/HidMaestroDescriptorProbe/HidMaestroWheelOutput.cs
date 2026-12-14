using HIDMaestro;

namespace ProjectSpider;

/// <summary>
/// Sends encoded Ferrari 458 Spider reports to an already-created
/// HIDMaestro controller. This adapter does not create, install, or dispose
/// the controller; its owner controls the controller lifecycle.
/// </summary>
public sealed class HidMaestroWheelOutput
{
    private readonly HMController _controller;

    public HidMaestroWheelOutput(HMController controller)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
    }

    /// <summary>
    /// Encodes one physical wheel report and submits its eight data bytes.
    /// The descriptor has no Report ID, so no ID byte is prepended.
    /// </summary>
    public void Submit(WheelReport report)
    {
        Span<byte> buffer = stackalloc byte[HidWheelReportEncoder.ReportLength];
        HidWheelReportEncoder.Write(report, buffer);
        _controller.SubmitRawReport(buffer);
    }
}
