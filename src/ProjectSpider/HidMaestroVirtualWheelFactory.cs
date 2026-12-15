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

    public static HidMaestroControllerSession? CreateAfterConsent()
    {
        if (!IsAdministrator())
        {
            throw new InvalidOperationException(
                "Virtual-wheel creation requires an elevated process. " +
                "No HIDMaestro context, driver API, or virtual device was created. " +
                "If you choose to proceed, reopen PowerShell as Administrator and run this command again.");
        }

        var profile = BuildProfile();
        var backend = HMContext.MachineBackend;

        Console.WriteLine();
        Console.WriteLine("VIRTUAL WHEEL SETUP");
        Console.WriteLine($"Backend: {backend}");
        Console.WriteLine($"Development identity: {DevelopmentVendorId:X4}:{DevelopmentProductId:X4}");
        Console.WriteLine("This is separate from the physical wheel identity 044F:B671.");
        Console.WriteLine();
        Console.WriteLine("If the required backend driver is missing, setup will install it machine-wide.");
        Console.WriteLine("UMDF2 installation can add the HIDMaestro signing certificate to Windows");
        Console.WriteLine("trusted certificate stores and register its driver. USB/IP setup can install");
        Console.WriteLine("a USB/IP host controller and briefly re-enumerate USB devices.");
        Console.WriteLine("This does not edit WheelBridge files or settings, but driver setup may");
        Console.WriteLine("briefly interrupt USB devices. Administrator permission is required.");
        Console.WriteLine();
        Console.Write($"Type exactly: {Confirmation}{Environment.NewLine}> ");

        if (!string.Equals(Console.ReadLine(), Confirmation, StringComparison.Ordinal))
        {
            Console.WriteLine("Cancelled. Continuing in input-diagnostic-only mode.");
            return null;
        }

        // HMContext starts SDK prewarm work in its constructor. Keep that
        // behind the explicit confirmation above, not on normal app startup.
        var context = new HMContext();
        try
        {
            var resolvedBackend = context.ResolveBackend(profile);
            Console.WriteLine($"Resolved backend: {resolvedBackend}");

            if (!context.IsDriverInstalled)
            {
                Console.WriteLine("Required backend driver is not installed. Installing after confirmation...");
                context.InstallDriver();
                Console.WriteLine("Driver installation completed.");
            }
            else
            {
                Console.WriteLine("Required backend driver is already installed.");
            }

            var controller = context.CreateController(
                profile,
                "project-spider-ferrari-458-development",
                resolvedBackend);

            var output = new HidMaestroWheelOutput(controller);
            output.SubmitNeutral();

            Console.WriteLine("Virtual wheel created. Waiting for physical wheel input.");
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
        var descriptor = new HidDescriptorBuilder()
            .Joystick()
            // Use X for centered steering and the Generic Desktop Slider
            // and Dial usages for the two independent unidirectional pedals.
            // DirectInput maps Slider and Dial to its two slider positions,
            // rather than treating them as centered Z/Rz rotation axes.
            .AddAxis(
                HMAxis.X,
                bits: 16,
                logicalMin: -32768,
                logicalMax: 32767)
            // HID Logical Maximum is a signed integer. A 16-bit value of
            // 0xFFFF is decoded as -1, not 65535, which gives Windows an
            // invalid 0..-1 range and causes the pedal axes to wrap at 50%.
            // Keep the 16-bit fields but use the largest positive signed
            // logical value so the descriptor declares a valid 0..32767 range.
            .AddAxis(
                HMAxis.Slider,
                bits: 16,
                logicalMin: 0,
                logicalMax: short.MaxValue)
            .AddAxis(
                HMAxis.Dial,
                bits: 16,
                logicalMin: 0,
                logicalMax: short.MaxValue)
            .AddButtons(8)
            .AddHat(8);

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
            .FromDescriptorBuilder(descriptor)
            .Build();
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
