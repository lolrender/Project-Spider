# Project Spider

Project Spider is an independent Windows compatibility project for the Thrustmaster Ferrari 458 Spider (USB VID/PID `044F:B671`).

The goal is to turn the wheel into a proper PC racing-wheel input device with independent steering, throttle, brake, and button inputs—not simply another Xbox gamepad emulator.

## Current development status

The first milestone is a raw-USB diagnostic application. It detects the wheel through WinUSB, completes the GIP startup handshake, and displays live input reports. This validates the hardware input path before any virtual output driver is introduced.

**Not implemented yet:** virtual DirectInput wheel output, calibration UI, profiles, installer, automatic driver setup, and a production-ready plug-and-play experience.

## Requirements for the first prototype

- Windows 10/11 x64
- .NET 8 SDK
- The wheel bound to WinUSB
- Native libusb runtime is supplied by the `UsbDotNet.LibUsbNative` package and copied to build output automatically
- Close WheelBridge or any other application currently using the wheel before running Spider

Spider's diagnostic prototype does not install, replace, or modify device drivers. It only opens the already-configured wheel. The native libusb runtime is distributed by its NuGet package with its LGPL license notice; see the package metadata and bundled `LICENSE.libusb`.

## Build and run

From the repository root:

```powershell
dotnet run --project src/ProjectSpider/ProjectSpider.csproj
```

Press Ctrl+C to stop.

## Architecture

- `src/ProjectSpider/GipProtocol.cs`: GIP commands and startup handshake.
- `src/ProjectSpider/WheelReport.cs`: independent parsing of wheel input frames.
- `src/ProjectSpider/Program.cs`: USB discovery, device session, and live diagnostic display.

The input layer is deliberately separate from output. The next engineering milestone is a wheel-oriented virtual output backend, beginning with a testable DirectInput-compatible path. A true custom HID/VHF driver remains a separate, more involved option.

## Protocol notes and attribution

The GIP report layout and startup sequence were independently implemented from publicly documented reverse-engineering findings for this device. Thanks to the WheelBridge project by SauceageTF for publishing useful protocol documentation: https://github.com/SauceageTF/458-Thrustmaster-Bridge

Project Spider does not copy WheelBridge's implementation. The original Xbox Wheel Compatibility source retained in this repository is also preserved with its existing license and attribution; it is reference material, not the new Spider input/output architecture.

## Safety and compatibility

The diagnostic app only targets USB device `044F:B671`. It does not enumerate or reconfigure unrelated USB devices, install drivers, or write firmware. Do not change the wheel's driver while testing this prototype.

## License

See [LICENSE](LICENSE) for the license and notices already present in this repository. Keep third-party notices with any source or dependency that is reused.
