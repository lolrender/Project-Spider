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

HIDMaestro is the leading candidate for a virtual HID backend, pending a controlled proof of concept.

The current upstream release identified during research is v2.4.2. Relevant SDK capabilities:

- `HidDescriptorBuilder.Joystick()` starts a joystick HID application collection.
- `AddAxis(HMAxis.Steering, bits: 16, logicalMin: -32768, logicalMax: 32767)` can declare a centered steering axis.
- `AddAxis(HMAxis.Accelerator, bits: 16, logicalMin: 0, logicalMax: 65535)` and the equivalent `Brake` axis can declare independent pedal axes.
- `AddButtons(...)` declares physical buttons.
- `HMProfileBuilder.FromDescriptorBuilder(...)` derives the report descriptor and input report size together.
- `HMGamepadState.Axes` and `HMController.SubmitState` provide the runtime input path.
- HIDMaestro documents DirectInput visibility and custom racing-wheel profiles. This still needs to be independently verified with Spider's exact descriptor and Assetto Corsa.

The steering, accelerator, and brake usages are HID Simulation Controls usages, not the generic gamepad stick/trigger usages. That is closer to the identity we want Windows to see.

Important constraints:

- Current HIDMaestro requires .NET 10 for a normal framework-dependent app. Spider currently targets .NET 8, so integration needs a deliberate framework upgrade or a separate .NET 10 helper process.
- Its normal x64 backend uses a UMDF2 driver package. First installation requires administrator permission and creates/trusts a local self-signed signing certificate. This is a machine-level change.
- HIDMaestro also carries a USB/IP backend, but that is not the default x64 path for an ordinary custom wheel profile.
- A descriptor/profile can be constructed and validated without calling `InstallDriver()` or `CreateController()`. That is the first experiment; it must not install anything or alter device configuration.
- HIDMaestro is MIT-licensed. Preserve its license and third-party notices if we redistribute its code or binaries.

### Planned proof of concept

1. Create a separate descriptor-only probe using the current SDK. It must build the custom wheel profile and report its declared axes, buttons, and input report size without installing a driver or creating a virtual device.
2. Confirm the profile contains separate Steering, Accelerator, and Brake axes plus the physical button count.
3. Review framework/runtime requirements and the exact driver installation effects.
4. Only after explicit approval, install the backend on the test PC and verify Windows enumeration and DirectInput axis visibility.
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
