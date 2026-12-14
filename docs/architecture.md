# Project Spider architecture

## Product target

Expose the Ferrari 458 Spider to Windows games as a wheel-oriented device with independent steering, throttle, brake, and physical buttons. Xbox gamepad emulation is not the target architecture.

## Milestone 1: proven input path

The current diagnostic prototype:

1. Enumerates USB devices and selects only VID `044F`, PID `B671`.
2. Opens the already-configured WinUSB interface.
3. Waits for the device's GIP Announce frame.
4. Sends Power Mode, LED Mode, and Serial Number requests.
5. Parses GIP Input frames into a transport-independent `WheelReport`.
6. Displays raw and normalized input values.

The prototype does not install or change drivers. Close other applications that may have the wheel interface open before testing.

## Boundaries

- USB transport is responsible only for connecting, reading, and writing GIP packets.
- GIP protocol code owns packet constants and handshake construction.
- Report parsing converts bytes into a typed physical input snapshot.
- Axis calibration and shaping will be a separate layer.
- Output backends will consume the same snapshot through a stable interface.

## Output direction

The first output experiment should be a virtual DirectInput-compatible device with independent steering, throttle, and brake axes. A vJoy backend is a candidate for that experiment, but it must be validated against current Windows versions and game behavior before becoming a dependency.

A custom Windows Virtual HID Framework (VHF) driver is the longer-term route for a more native HID presentation. It requires a separate signed kernel-mode driver and compatibility testing; it is not interchangeable with a user-mode virtual joystick.

## Explicit non-goals for the first milestone

- No Xbox controller emulation.
- No force-feedback claims. The Ferrari 458 Spider does not provide a force-feedback motor.
- No automatic driver replacement.
- No changes to the existing WheelBridge installation or its working configuration.
