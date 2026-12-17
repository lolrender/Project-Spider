using LibUsbDotNet;
using LibUsbDotNet.LibUsb;
using LibUsbDotNet.Main;

namespace ProjectSpider;

/// <summary>
/// Owns discovery, connection, GIP startup, and input reading for the
/// Thrustmaster Ferrari 458 Spider. It has no console or virtual-output
/// dependency; hosts consume reports and connection/status notifications.
/// </summary>
public sealed class Ferrari458UsbInputService
{
    private const int VendorId = 0x044F;
    private const int ProductId = 0xB671;

    /// <summary>Raised for each valid physical wheel input report.</summary>
    public event Action<WheelReport>? ReportReceived;

    /// <summary>Raised when the physical wheel connection state changes.</summary>
    public event Action<bool>? ConnectionChanged;

    /// <summary>Human-readable lifecycle and diagnostic messages for the host.</summary>
    public event Action<string>? StatusChanged;

    /// <summary>
    /// Runs the reconnecting USB input loop until cancellation is requested.
    /// The caller owns cancellation and any output/controller session.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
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
                        NotifyStatus("Waiting for Ferrari 458 Spider...");
                        await Task.Delay(1000, cancellationToken);
                        continue;
                    }

                    NotifyStatus("Wheel found. Opening USB interface...");

                    if (!wheel.TryOpen())
                    {
                        NotifyStatus("Could not open the wheel. Check that it is bound to WinUSB and no other app is using it.");
                        await Task.Delay(2000, cancellationToken);
                        continue;
                    }

                    var connectionPublished = false;

                    try
                    {
                        var interfaceNumber = wheel.Configs[0].Interfaces[0].Number;
                        wheel.ClaimInterface(interfaceNumber);

                        var reader = wheel.OpenEndpointReader(
                            ReadEndpointID.Ep01, 64, EndpointType.Interrupt);
                        var writer = wheel.OpenEndpointWriter(
                            WriteEndpointID.Ep01, EndpointType.Interrupt);

                        NotifyStatus("Waiting for GIP announce or an existing input stream...");

                        var firstPacket = new byte[64];
                        var firstReadResult = reader.Read(firstPacket, 1500, out var firstPacketLength);

                        if (firstReadResult != Error.Success)
                        {
                            NotifyStatus($"Initial USB read failed: {firstReadResult}; bytes received: {firstPacketLength}.");
                            await Task.Delay(1500, cancellationToken);
                            continue;
                        }

                        WheelReport? firstReport = null;
                        if (GipProtocol.IsAnnounce(firstPacket.AsSpan(
                            0, Math.Clamp(firstPacketLength, 0, firstPacket.Length))))
                        {
                            var deviceId = (byte)(firstPacket[1] & 0x0F);
                            NotifyStatus($"GIP announce received (device ID {deviceId}). Sending startup handshake...");

                            var handshakeSucceeded = true;
                            foreach (var packet in GipProtocol.CreateStartupHandshake(deviceId))
                            {
                                var writeResult = writer.Write(packet, 500, out var written);
                                if (writeResult != Error.Success || written != packet.Length)
                                {
                                    NotifyStatus($"GIP handshake write failed: {writeResult}; bytes written: {written}.");
                                    handshakeSucceeded = false;
                                    break;
                                }
                            }

                            if (!handshakeSucceeded)
                            {
                                await Task.Delay(1500, cancellationToken);
                                continue;
                            }

                            NotifyStatus("Handshake sent. Waiting for input frames...");
                        }
                        else if (WheelReport.TryParse(
                            firstPacket.AsSpan(0, Math.Clamp(firstPacketLength, 0, firstPacket.Length)),
                            out firstReport))
                        {
                            NotifyStatus("Wheel is already streaming GIP input. Skipping the startup handshake.");
                        }
                        else
                        {
                            NotifyStatus(
                                $"Unexpected GIP packet ({firstPacketLength} bytes): " +
                                Convert.ToHexString(firstPacket.AsSpan(
                                    0, Math.Clamp(firstPacketLength, 0, firstPacket.Length))));
                            NotifyStatus("Reconnecting in a moment...");
                            await Task.Delay(1500, cancellationToken);
                            continue;
                        }

                        NotifyStatus("Move the wheel and pedals.");

                        if (firstReport is not null)
                            PublishReport(firstReport, ref connectionPublished);

                        var buffer = new byte[64];

                        while (!cancellationToken.IsCancellationRequested)
                        {
                            var readResult = reader.Read(buffer, 500, out var bytesRead);

                            if (readResult == Error.NoDevice)
                            {
                                NotifyStatus("Wheel disconnected.");
                                break;
                            }

                            if (readResult != Error.Success ||
                                !WheelReport.TryParse(
                                    buffer.AsSpan(0, Math.Clamp(bytesRead, 0, buffer.Length)),
                                    out var report))
                            {
                                continue;
                            }

                            PublishReport(report!, ref connectionPublished);
                        }
                    }
                    finally
                    {
                        // Notify the host before closing USB so it can neutralize
                        // any downstream virtual controller.
                        try
                        {
                            if (connectionPublished)
                            {
                                connectionPublished = false;
                                ConnectionChanged?.Invoke(false);
                            }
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
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                NotifyStatus($"USB session error: {exception.Message}");
                NotifyStatus("Retrying in two seconds...");
                try
                {
                    await Task.Delay(2000, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private void PublishReport(WheelReport report, ref bool connectionPublished)
    {
        if (!connectionPublished)
        {
            connectionPublished = true;
            ConnectionChanged?.Invoke(true);
        }

        ReportReceived?.Invoke(report);
    }

    private void NotifyStatus(string message) => StatusChanged?.Invoke(message);
}
