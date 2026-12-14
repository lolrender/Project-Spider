using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;
using ProjectSpider;

const int VendorId = 0x044F;
const int ProductId = 0xB671;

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

while (!cancellation.IsCancellationRequested)
{
    try
    {
        using var context = new UsbContext();
        var devices = context.List();

        try
        {
            var wheel = devices.FirstOrDefault(device =>
                device.VendorId == VendorId && device.ProductId == ProductId);

            if (wheel is null)
            {
                Console.Write("\rWaiting for Ferrari 458 Spider...");
                await Task.Delay(1000, cancellation.Token);
                continue;
            }

            Console.WriteLine("Wheel found. Opening USB interface...");

            if (!wheel.TryOpen())
            {
                Console.WriteLine("Could not open the wheel. Check that it is bound to WinUSB and no other app is using it.");
                await Task.Delay(2000, cancellation.Token);
                continue;
            }

            try
            {
                var interfaceNumber = wheel.Configs[0].Interfaces[0].Number;
                wheel.ClaimInterface(interfaceNumber);

                var reader = wheel.OpenEndpointReader(
                    ReadEndpointID.Ep01, 64, EndpointType.Interrupt);
                var writer = wheel.OpenEndpointWriter(
                    WriteEndpointID.Ep01, EndpointType.Interrupt);

                Console.WriteLine("Waiting for GIP announce or an existing input stream...");

                var firstPacket = new byte[64];
                var firstReadResult = reader.Read(firstPacket, 1500, out var firstPacketLength);

                if (firstReadResult != Error.Success)
                {
                    Console.WriteLine($"Initial USB read failed: {firstReadResult}; bytes received: {firstPacketLength}.");
                    await Task.Delay(1500, cancellation.Token);
                    continue;
                }

                WheelReport? firstReport = null;

                if (GipProtocol.IsAnnounce(firstPacket.AsSpan(0, Math.Clamp(firstPacketLength, 0, firstPacket.Length))))
                {
                    var deviceId = (byte)(firstPacket[1] & 0x0F);
                    Console.WriteLine($"GIP announce received (device ID {deviceId}). Sending startup handshake...");

                    var handshakeSucceeded = true;
                    foreach (var packet in GipProtocol.CreateStartupHandshake(deviceId))
                    {
                        var writeResult = writer.Write(packet, 500, out var written);
                        if (writeResult != Error.Success || written != packet.Length)
                        {
                            Console.WriteLine($"GIP handshake write failed: {writeResult}; bytes written: {written}.");
                            handshakeSucceeded = false;
                            break;
                        }
                    }

                    if (!handshakeSucceeded)
                    {
                        await Task.Delay(1500, cancellation.Token);
                        continue;
                    }

                    Console.WriteLine("Handshake sent. Waiting for input frames...");
                }
                else if (WheelReport.TryParse(
                    firstPacket.AsSpan(0, Math.Clamp(firstPacketLength, 0, firstPacket.Length)),
                    out firstReport))
                {
                    Console.WriteLine("Wheel is already streaming GIP input. Skipping the startup handshake.");
                }
                else
                {
                    Console.WriteLine($"Unexpected GIP packet ({firstPacketLength} bytes): {Convert.ToHexString(firstPacket.AsSpan(0, Math.Clamp(firstPacketLength, 0, firstPacket.Length)))}");
                    Console.WriteLine("Reconnecting in a moment...");
                    await Task.Delay(1500, cancellation.Token);
                    continue;
                }

                Console.WriteLine("Move the wheel and pedals.");
                var buffer = new byte[64];
                var lastPaint = DateTime.MinValue;

                if (firstReport is not null)
                {
                    controllerSession?.SetPhysicalWheelConnected(true);
                    controllerSession?.Submit(firstReport);
                    Render(firstReport);
                    lastPaint = DateTime.UtcNow;
                }

                while (!cancellation.IsCancellationRequested)
                {
                    var readResult = reader.Read(buffer, 500, out var bytesRead);

                    if (readResult == Error.NoDevice)
                    {
                        Console.WriteLine();
                        Console.WriteLine("Wheel disconnected.");
                        break;
                    }

                    if (readResult != Error.Success ||
                        !WheelReport.TryParse(buffer.AsSpan(0, Math.Clamp(bytesRead, 0, buffer.Length)), out var report))
                    {
                        continue;
                    }

                    // Forward every valid input frame to the output adapter.
                    // Diagnostic rendering is throttled separately below.
                    controllerSession?.SetPhysicalWheelConnected(true);
                    controllerSession?.Submit(report!);

                    if (DateTime.UtcNow - lastPaint < TimeSpan.FromMilliseconds(80))
                        continue;

                    lastPaint = DateTime.UtcNow;
                    Render(report!);
                }
            }
            finally
            {
                // Mark the physical wheel disconnected before closing USB. The session
                // sends one neutral report and ignores duplicate disconnects.
                try
                {
                    controllerSession?.SetPhysicalWheelConnected(false);
                }
                catch (Exception outputException)
                {
                    Console.WriteLine();
                    Console.WriteLine($"Could not neutralize the virtual wheel: {outputException.Message}");
                }
                finally
                {
                    wheel.Close();
                }
            }
        }
        finally
        {
            (devices as IDisposable)?.Dispose();
        }
    }
    catch (OperationCanceledException)
    {
        break;
    }
    catch (Exception exception)
    {
        Console.WriteLine();
        Console.WriteLine($"USB session error: {exception.Message}");
        Console.WriteLine("Retrying in two seconds...");
        try
        {
            await Task.Delay(2000, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            break;
        }
    }
}

Console.WriteLine();
Console.WriteLine("Project Spider stopped.");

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
