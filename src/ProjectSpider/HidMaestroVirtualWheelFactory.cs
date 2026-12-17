using System.Security.Principal;
using HIDMaestro;

namespace ProjectSpider;

/// <summary>
/// Creates the HIDMaestro virtual wheel only after an explicit, interactive
/// confirmation. The normal diagnostic startup never calls this factory.
/// </summary>
public static class HidMaestroVirtualWheelFactory
{
    private const string Confirmation =
        "CREATE VIRTUAL WHEEL AND ALLOW DRIVER INSTALL";

    // Reserved development identity. It deliberately does not reuse the
    // physical Thrustmaster VID/PID, avoiding a shared joy.cpl OEM-name key.
    // Replace this with a properly assigned identity before any public release.
    private const ushort DevelopmentVendorId = 0xFFFF;
    private const ushort DevelopmentProductId = 0x0001;

    /// <summary>Console-host entry point retained for the original diagnostic app.</summary>
    public static HidMaestroControllerSession? CreateAfterConsent(WheelCalibration? calibration = null)
    {
        return CreateAfterConsent(
            message =>
            {
                Console.WriteLine();
                Console.WriteLine(message);
                Console.Write($"Type exactly: {Confirmation}{Environment.NewLine}> ");
                return string.Equals(Console.ReadLine(), Confirmation, StringComparison.Ordinal);
            },
            Console.WriteLine,
            calibration);
    }

    /// <summary>
    /// Desktop-host entry point. The confirmation callback is invoked before
    /// HMContext construction, backend access, driver installation, or device creation.
    /// </summary>
    public static HidMaestroControllerSession? CreateAfterConsent(
        Func<string, bool> confirm,
        Action<string>? statusChanged = null,
        WheelCalibration? calibration = null)
    {
        ArgumentNullException.ThrowIfNull(confirm);

        if (!IsAdministrator())
        {
            throw new InvalidOperationException(
                "Virtual-wheel creation requires an elevated process. " +
                "Close Project Spider, reopen it as Administrator, and try again. " +
                "No HIDMaestro context, driver API, or virtual device was created.");
        }

        var confirmationMessage =
            "Project Spider is about to create its development virtual wheel.\\n\\n" +
            "Backend selection: automatic\\n" +
            $"Development identity: {DevelopmentVendorId:X4}:{DevelopmentProductId:X4}\\n" +
            "This is separate from the physical wheel identity 044F:B671.\n\n" +
            "If the required backend driver is missing, setup will install it machine-wide. " +
            "UMDF2 installation can add the HIDMaestro signing certificate to Windows trusted " +
            "certificate stores and register its driver. USB/IP setup can install a USB/IP host " +
            "controller and briefly re-enumerate USB devices. Driver setup may briefly interrupt " +
            "USB devices. Administrator permission is required.\n\n" +
            "Continue only if you understand and approve these system-level changes.";

        if (!confirm(confirmationMessage))
        {
            statusChanged?.Invoke("Virtual-wheel setup cancelled. No HIDMaestro context or device was created.");
            return null;
        }

        // Do not touch HIDMaestro or query the backend until the user has
        // approved the system-level setup above.
        var profile = BuildProfile();
        var backend = HMContext.MachineBackend;

        // HMContext starts SDK prewarm work in its constructor. Keep that
        // behind explicit confirmation, not on normal app startup.
        statusChanged?.Invoke($"Initializing HIDMaestro ({backend})...");
        var context = new HMContext();
        try
        {
            var resolvedBackend = context.ResolveBackend(profile);
            statusChanged?.Invoke($"Resolved backend: {resolvedBackend}");

            if (!context.IsDriverInstalled)
            {
                statusChanged?.Invoke("Required backend driver is missing. Installing...");
                context.InstallDriver();
                statusChanged?.Invoke("Driver installation completed.");
            }
            else
            {
                statusChanged?.Invoke("Required backend driver is already installed.");
            }

            statusChanged?.Invoke("Creating virtual wheel...");
            var controller = context.CreateController(
                profile,
                "project-spider-ferrari-458-development",
                resolvedBackend);

            var output = new HidMaestroWheelOutput(controller, calibration);
            output.SubmitNeutral();

            statusChanged?.Invoke("Virtual wheel created. Waiting for physical wheel input.");
            return new HidMaestroControllerSession(
                output,
                context,
                physicalWheelConnected: false);
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    private static HMProfile BuildProfile()
    {
        return new HMProfileBuilder()
            .Id("project-spider-ferrari-458-development")
            .Name("Project Spider Ferrari 458 (Development)")
            .Vendor("Project Spider")
            .Vid(DevelopmentVendorId)
            .Pid(DevelopmentProductId)
            .ProductString("Project Spider Virtual Wheel")
            .ManufacturerString("Project Spider")
            .Type("wheel")
            .Connection("usb")
            .FromDescriptorBuilder(HidMaestroWheelDescriptor.Create())
            .Build();
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
