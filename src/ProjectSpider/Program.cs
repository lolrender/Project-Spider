using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;
using ProjectSpider;

const int VendorId = 0x044F;
const int ProductId = 0xB671;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

Console.WriteLine("Project Spider — USB input diagnostic");
Console.WriteLine("Ferrari 458 Spider (044F:B671)");
Console.WriteLine("This prototype reads input only. Press Ctrl+C to exit.");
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

                Console.WriteLine("Waiting for GIP announce...");

                var announce = new byte[64];
                var announceResult = reader.Read(announce, 1500, out var announceLength);

                if (announceResult != Error.Success ||
                    !GipProtocol.IsAnnounce(announce.AsSpan(0, Math.Clamp(announceLength, 0, announce.Length))))
                {
                    Console.WriteLine($"USB read result: {announceResult}; bytes received: {announceLength}.");
                    if (announceLength > 0)
                    {
                        var receivedLength = Math.Clamp(announceLength, 0, announce.Length);
                        Console.WriteLine($"USB data: {Convert.ToHexString(announce.AsSpan(0, receivedLength))}");
                    }

                    Console.WriteLine("No valid GIP announce received. Reconnecting in a moment...");
                    await Task.Delay(1500, cancellation.Token);
                    continue;
                }

                var deviceId = (byte)(announce[1] & 0x0F);
                Console.WriteLine($"GIP announce received (device ID {deviceId}). Sending startup handshake...");

                var handshakeSucceeded = true;
                foreach (var packet in GipProtocol.CreateStartupHandshake(deviceId))
                {
                    var writeResult = writer.Write(packet, 500, out var written);
                    if (writeResult != Error.Success || written != packet.Length)
                    {
                        Console.WriteLine($"GIP handshake write failed: {writeResult}.");
                        handshakeSucceeded = false;
                        break;
                    }
                }

                if (!handshakeSucceeded)
                {
                    await Task.Delay(1500, cancellation.Token);
                    continue;
                }

                Console.WriteLine("Handshake sent. Move the wheel and pedals.");
                Console.WriteLine("Waiting for input frames...");

                var buffer = new byte[64];
                var lastPaint = DateTime.UtcNow;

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
                        !WheelReport.TryParse(buffer.AsSpan(0, Math.Max(0, bytesRead)), out var report))
                    {
                        continue;
                    }

                    if (DateTime.UtcNow - lastPaint < TimeSpan.FromMilliseconds(80))
                        continue;

                    lastPaint = DateTime.UtcNow;
                    Render(report!);
                }
            }
            finally
            {
                wheel.Close();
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
