using ProjectSpider;

// Virtual output is opt-in and requires an interactive, explicit confirmation.
// Normal startup remains input-diagnostic-only.
using var controllerSession = args.Contains("--enable-virtual-wheel", StringComparer.OrdinalIgnoreCase)
    ? HidMaestroVirtualWheelFactory.CreateAfterConsent()
    : null;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

Console.WriteLine("Project Spider — USB input diagnostic");
Console.WriteLine("Ferrari 458 Spider (044F:B671)");
Console.WriteLine(controllerSession is null
    ? "Input diagnostic only. Pass --enable-virtual-wheel to opt in to gated virtual output."
    : "Virtual wheel output is enabled. Press Ctrl+C to exit.");
Console.WriteLine();

var input = new Ferrari458UsbInputService();
var lastPaint = DateTime.MinValue;

input.StatusChanged += message =>
{
    Console.WriteLine();
    Console.WriteLine(message);
};

input.ConnectionChanged += connected =>
{
    try
    {
        controllerSession?.SetPhysicalWheelConnected(connected);
    }
    catch (Exception outputException)
    {
        Console.WriteLine();
        Console.WriteLine($"Could not update the virtual wheel connection state: {outputException.Message}");
    }
};

input.ReportReceived += report =>
{
    // Forward every valid input frame. Diagnostic rendering is throttled
    // independently so the reusable input service never depends on a console.
    try
    {
        controllerSession?.Submit(report);
    }
    catch (Exception outputException)
    {
        Console.WriteLine();
        Console.WriteLine($"Could not forward the wheel report: {outputException.Message}");
    }

    if (DateTime.UtcNow - lastPaint < TimeSpan.FromMilliseconds(80))
        return;

    lastPaint = DateTime.UtcNow;
    Render(report);
};

try
{
    await input.RunAsync(cancellation.Token);
}
finally
{
    Console.WriteLine();
    Console.WriteLine("Project Spider stopped.");
}

static void Render(WheelReport report)
{
    var buttons = new List<string>();
    if (report.A) buttons.Add("A");
    if (report.B) buttons.Add("B");
    if (report.X) buttons.Add("X");
    if (report.Y) buttons.Add("Y");
    if (report.Start) buttons.Add("START");
    if (report.Back) buttons.Add("BACK");
    if (report.Up) buttons.Add("UP");
    if (report.Down) buttons.Add("DOWN");
    if (report.Left) buttons.Add("LEFT");
    if (report.Right) buttons.Add("RIGHT");
    if (report.LeftPaddle) buttons.Add("LEFT PADDLE");
    if (report.RightPaddle) buttons.Add("RIGHT PADDLE");

    var buttonText = buttons.Count == 0 ? "none" : string.Join(", ", buttons);
    var steeringText = report.SteeringCentered.ToString("+0.000;-0.000;0.000");
    var line =
        $"STEER {report.SteeringRaw,5} ({steeringText})  " +
        $"THROTTLE {report.ThrottleRaw,4} ({report.ThrottlePercent,5:0.0}%)  " +
        $"BRAKE {report.BrakeRaw,4} ({report.BrakePercent,5:0.0}%)  " +
        $"BUTTONS [{buttonText}]";

    Console.Write("\r" + line.PadRight(150));
}
