# Project Spider architecture

## Product target

Expose the Ferrari 458 Spider to Windows games as a wheel-oriented device with independent steering, throttle, brake, and physical buttons. Xbox gamepad emulation is not the target architecture.

## Milestone 1: proven input path

The current diagnostic prototype:

1. Enumerates USB devices and selects only VID `044F`, PID `B671`.
2. Opens the already-configured WinUSB interface.
3. Accepts either a GIP Announce frame or an already-active GIP input stream.
4. Sends the startup requests only when an Announce frame is received.
5. Parses GIP Input frames into a transport-independent `WheelReport`.
6. Displays raw and normalized input values.

The prototype does not install or change drivers. Close other applications that may have the wheel interface open before testing.

## Boundaries

- USB transport is responsible only for connecting, reading, and writing GIP packets.
- GIP protocol code owns packet constants and handshake construction.
- Report parsing converts bytes into a typed physical input snapshot.
- Axis calibration and shaping will be a separate layer.
- Output backends will consume the same calibrated snapshot through a stable interface.

## Virtual output research: HIDMaestro

HIDMaestro is the leading candidate for the first virtual-device backend, pending a controlled proof of concept.

Reasons it fits the target:

- Its SDK supports custom HID descriptors and custom device profiles.
- Its axis model includes the HID Simulation Controls usages `Steering`, `Accelerator`, and `Brake`, which map directly to the physical controls Spider reads.
- Its documentation states that DirectInput sees its virtual devices and that it supports custom racing-wheel profiles.
- The SDK accepts normalized per-axis values and button state, allowing Spider's calibration layer to remain independent of the output backend.

Important constraints:

- The current HIDMaestro repository targets .NET 10; Spider currently targets .NET 8. Integration therefore requires a deliberate framework upgrade or a verified compatible SDK release.
- Its x64 backend uses a UMDF2 driver. First installation requires administrator permission and creates/trusts a local self-signed driver certificate.
- The project also documents a USB/IP backend, but that is not the default x64 path for an ordinary custom wheel profile.
- HIDMaestro's claims and sample code are not proof that our exact descriptor will be enumerated by Assetto Corsa as desired. We must test Windows enumeration and DirectInput axis visibility before treating the backend as validated.
- HIDMaestro is MIT-licensed; preserve its license and notices if we redistribute its code or binaries.

### Planned proof of concept

1. Build a standalone, non-installing descriptor/profile experiment using HIDMaestro's SDK and inspect the declared wheel axes.
2. Verify that the intended descriptor can express separate steering, accelerator, and brake axes plus the Ferrari wheel's buttons.
3. Review the driver installation behavior and exact release requirements before any machine-level action.
4. Only after explicit approval, install the backend on the test PC and verify it appears in Windows' game-controller tools and DirectInput.
5. Connect Spider's calibrated input snapshot to the virtual device and test in a game.

No driver installation, certificate changes, device replacement, or WheelBridge changes are authorized by this research step.

## Other options

- vJoy remains a fallback candidate, but its device model and axis mapping must be compared against the desired HID wheel presentation.
- A custom Windows Virtual HID Framework (VHF) driver remains a possible longer-term route. It requires a separately developed and signed kernel-mode driver and substantially more maintenance.

## Explicit non-goals

- No Xbox controller emulation as the primary output.
- No force-feedback claims. The Ferrari 458 Spider does not provide a force-feedback motor.
- No automatic driver replacement.
- No changes to the existing WheelBridge installation or its working configuration.
