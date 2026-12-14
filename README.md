# Project Spider

Project Spider is an independent Windows compatibility project for the Thrustmaster Ferrari 458 Spider (USB VID/PID `044F:B671`).

The goal is to turn the wheel into a proper PC racing-wheel input device with independent steering, throttle, brake, and button inputs—not simply another Xbox gamepad emulator.

## Current development status

The current prototype reads raw USB/GIP input and includes a HIDMaestro wheel-output adapter. The descriptor, eight-byte report encoder, normal report submission, and neutral shutdown report have passed offline tests. The USB session cleanup path submits a neutral report whenever an output adapter is attached. Virtual controller creation and driver installation are deliberately not enabled yet.

**Not implemented yet:** creating the HIDMaestro virtual controller, verifying Windows DirectInput/Assetto Corsa recognition, calibration UI, profiles, installer, and production-ready plug-and-play behavior.

## Requirements for the first prototype

- Windows 10/11 x64
- .NET 10 SDK
- Fetch the official HIDMaestro 2.4.2 SDK assembly using `tools/HidMaestroDescriptorProbe/Fetch-HIDMaestro.ps1` before building
- The wheel bound to WinUSB
- Native libusb runtime is supplied by the `UsbDotNet.LibUsbNative` package and copied to build output automatically
- Close WheelBridge or any other application currently using the wheel before running Spider

Spider's current runtime does not create a virtual controller or install, replace, or modify device drivers. It only opens the already-configured wheel. The HIDMaestro output adapter is present but remains disconnected from a live controller until an explicit, separately reviewed creation path is added. Its neutral-report cleanup hook is therefore currently dormant; no virtual device is created. The native libusb runtime is distributed by its NuGet package with its LGPL license notice; see the package metadata and bundled `LICENSE.libusb`.

## Build and run

From the repository root:

```powershell
dotnet run --project src/ProjectSpider/ProjectSpider.csproj
```

Press Ctrl+C to stop.

## Architecture

- `src/ProjectSpider/GipProtocol.cs`: GIP commands and startup handshake.
- `src/ProjectSpider/WheelReport.cs`: independent parsing of wheel input frames.
- `src/ProjectSpider/Program.cs`: USB discovery, GIP session, diagnostic display, and gated output forwarding.
- `src/ProjectSpider/HidWheelReportEncoder.cs`: converts physical input into the eight-byte HID wheel report.
- `src/ProjectSpider/HidMaestroWheelOutput.cs`: submits encoded reports and a neutral all-controls-released report to an already-created HIDMaestro controller; it does not create, install, or dispose one.

The input layer is deliberately separate from output. The next engineering milestone is a wheel-oriented virtual output backend, beginning with a testable DirectInput-compatible path. A true custom HID/VHF driver remains a separate, more involved option.

## Protocol notes and attribution

The GIP report layout and startup sequence were independently implemented from publicly documented reverse-engineering findings for this device. Thanks to the WheelBridge project by SauceageTF for publishing useful protocol documentation: https://github.com/SauceageTF/458-Thrustmaster-Bridge

Project Spider does not copy WheelBridge's implementation. The original Xbox Wheel Compatibility source retained in this repository is also preserved with its existing license and attribution; it is reference material, not the new Spider input/output architecture.

## Safety and compatibility

The diagnostic app only targets USB device `044F:B671`. It does not enumerate or reconfigure unrelated USB devices, install drivers, or write firmware. Do not change the wheel's driver while testing this prototype.

## License

See [LICENSE](LICENSE) for the license and notices already present in this repository. Keep third-party notices with any source or dependency that is reused.
