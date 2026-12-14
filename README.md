# Project Spider

Project Spider is an independent Windows compatibility project for the Thrustmaster Ferrari 458 Spider (USB VID/PID `044F:B671`).

The goal is to turn the wheel into a proper PC racing-wheel input device with independent steering, throttle, brake, and button inputs—not simply another Xbox gamepad emulator.

## Current development status

The current prototype reads raw USB/GIP input and includes a HIDMaestro wheel-output adapter, a testable controller-lifecycle session, and an explicitly gated virtual-controller startup path. Offline tests cover the descriptor, eight-byte report encoder, report forwarding, disconnect neutralization, reconnect behavior, and orderly disposal.

**Not verified yet:** live virtual-controller creation on this machine, Windows DirectInput/Assetto Corsa recognition, calibration UI, profiles, installer, and production-ready plug-and-play behavior.

## Requirements for the first prototype

- Windows 10/11 x64
- .NET 10 SDK
- Fetch the official HIDMaestro 2.4.2 SDK assembly using `tools/HidMaestroDescriptorProbe/Fetch-HIDMaestro.ps1` before building
- The wheel bound to WinUSB
- Native libusb runtime is supplied by the `UsbDotNet.LibUsbNative` package and copied to build output automatically
- Close WheelBridge or any other application currently using the wheel before running Spider

Normal startup remains diagnostic-only and does not create a virtual controller or install drivers. To opt in, run with `--enable-virtual-wheel`; the app requires an elevated process and an exact interactive confirmation before it constructs `HMContext`, checks the backend, installs a missing backend driver, or creates the virtual device. UMDF2 installation can add the HIDMaestro signing certificate to Windows trusted stores and register its driver; USB/IP installation can add a USB/IP host controller and briefly re-enumerate USB devices. The development profile uses the reserved test identity `FFFF:0001` so it does not reuse the physical wheel's `044F:B671` identity; this identity is for local development only and must be replaced with a properly assigned VID/PID before release. `HidMaestroControllerSession` owns the context and controller lifecycle, sends a neutral report on disconnect and shutdown, and resumes forwarding after reconnect. The native libusb runtime is distributed by its NuGet package with its LGPL license notice; see the package metadata and bundled `LICENSE.libusb`.

## Build and run

From the repository root:

```powershell
dotnet run --project src/ProjectSpider/ProjectSpider.csproj

# Optional: explicitly enable the virtual wheel (requires Administrator)
dotnet run --project src/ProjectSpider/ProjectSpider.csproj -- --enable-virtual-wheel
```

Press Ctrl+C to stop.

## Architecture

- `src/ProjectSpider/GipProtocol.cs`: GIP commands and startup handshake.
- `src/ProjectSpider/WheelReport.cs`: independent parsing of wheel input frames.
- `src/ProjectSpider/Program.cs`: USB discovery, GIP session, diagnostic display, and opt-in gated output forwarding.
- `src/ProjectSpider/HidMaestroVirtualWheelFactory.cs`: development HID profile, administrator check, explicit confirmation, backend preflight, conditional driver installation, and virtual-controller creation.
- `src/ProjectSpider/HidWheelReportEncoder.cs`: converts physical input into the eight-byte HID wheel report.
- `src/ProjectSpider/HidMaestroWheelOutput.cs`: submits encoded reports and a neutral all-controls-released report to an already-created HIDMaestro controller; it does not create or install one.
- `src/ProjectSpider/HidMaestroControllerSession.cs`: serializes report forwarding, physical disconnect/reconnect transitions, neutralization, and owning-context disposal.

The input layer is deliberately separate from output. The next engineering milestone is a wheel-oriented virtual output backend, beginning with a testable DirectInput-compatible path. A true custom HID/VHF driver remains a separate, more involved option.

## Protocol notes and attribution

The GIP report layout and startup sequence were independently implemented from publicly documented reverse-engineering findings for this device. Thanks to the WheelBridge project by SauceageTF for publishing useful protocol documentation: https://github.com/SauceageTF/458-Thrustmaster-Bridge

Project Spider does not copy WheelBridge's implementation. The original Xbox Wheel Compatibility source retained in this repository is also preserved with its existing license and attribution; it is reference material, not the new Spider input/output architecture.

## Safety and compatibility

The diagnostic app only targets USB device `044F:B671`. It does not enumerate or reconfigure unrelated USB devices, install drivers, or write firmware. Do not change the wheel's driver while testing this prototype.

## License

See [LICENSE](LICENSE) for the license and notices already present in this repository. Keep third-party notices with any source or dependency that is reused.
