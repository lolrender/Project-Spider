namespace ProjectSpider;

/// <summary>
/// Owns the lifetime boundary between a physical wheel session and an
/// already-created HIDMaestro context. It deliberately does not create a
/// controller or install a driver.
/// </summary>
public sealed class HidMaestroControllerSession : IDisposable
{
    private readonly object _sync = new();
    private readonly HidMaestroWheelOutput _output;
    private readonly IDisposable _controllerOwner;
    private bool _physicalWheelConnected = true;
    private bool _disposed;

    /// <param name="output">Adapter for an already-created virtual controller.</param>
    /// <param name="controllerOwner">
    /// The owner of that controller, normally its HMContext. Disposing the
    /// context disposes every controller it owns.
    /// </param>
    public HidMaestroControllerSession(
        HidMaestroWheelOutput output,
        IDisposable controllerOwner,
        bool physicalWheelConnected = true)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _controllerOwner = controllerOwner ??
            throw new ArgumentNullException(nameof(controllerOwner));
        _physicalWheelConnected = physicalWheelConnected;
    }

    /// <summary>Forward one physical report while the wheel is connected.</summary>
    public void Submit(WheelReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        lock (_sync)
        {
            ThrowIfDisposed();
            if (!_physicalWheelConnected)
                return;

            _output.Submit(report);
        }
    }

    /// <summary>Updates calibration without recreating the virtual controller.</summary>
    public void UpdateCalibration(WheelCalibration calibration)
    {
        ArgumentNullException.ThrowIfNull(calibration);

        lock (_sync)
        {
            ThrowIfDisposed();
            _output.UpdateCalibration(calibration);
            if (_physicalWheelConnected)
                _output.SubmitNeutral();
        }
    }

    /// <summary>
    /// Updates physical connection state. A disconnect immediately sends
    /// one neutral report; repeated disconnect notifications do not spam it.
    /// A later reconnect resumes forwarding to the same virtual controller.
    /// </summary>
    public void SetPhysicalWheelConnected(bool connected)
    {
        lock (_sync)
        {
            ThrowIfDisposed();

            if (_physicalWheelConnected == connected)
                return;

            _physicalWheelConnected = connected;
            if (!connected)
                _output.SubmitNeutral();
        }
    }

    /// <summary>
    /// Releases all controls, then disposes the owner (normally HMContext),
    /// which removes the virtual controller and releases its SDK resources.
    /// Safe to call more than once.
    /// </summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            try
            {
                _output.SubmitNeutral();
            }
            finally
            {
                _controllerOwner.Dispose();
            }
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
