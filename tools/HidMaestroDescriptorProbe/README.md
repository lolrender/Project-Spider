# HIDMaestro descriptor-only probe

This isolated .NET 10 console project checks whether HIDMaestro can describe the wheel layout Spider needs:

- 16-bit centered steering axis
- Independent 16-bit accelerator and brake axes
- Eight physical buttons
- An eight-direction hat switch for the D-pad

It builds an in-memory `HMProfile`, inspects the parsed descriptor, prints the descriptor bytes, and exits. The VID/PID are offline-only placeholders (`FFFF:FFFF`).

## Requirements

- Windows x64
- .NET 10 SDK
- PowerShell
- The official HIDMaestro 2.4.2 release assembly

## Prepare the SDK

From the repository root:

```powershell
.	oolsHidMaestroDescriptorProbeFetch-HIDMaestro.ps1
```

The script downloads the official release ZIP and copies only `HIDMaestro.Core.dll` into the ignored local `vendor` directory. The DLL is not committed to this repository.

## Build and run

```powershell
dotnet run --project .	oolsHidMaestroDescriptorProbeHidMaestroDescriptorProbe.csproj -c Release
```

A passing result confirms only that the SDK can build and parse this descriptor. It does **not** prove Windows enumeration, DirectInput behavior, or Assetto Corsa compatibility.

## Safety boundary

This probe does not construct `HMContext`, call `CreateController`, call `InstallDriver`, or call any other driver deployment API. It does not create a virtual device or modify the machine's drivers, certificates, USB bindings, or WheelBridge installation.
