# Build, Run and Debug

This guide covers everything needed to build ZENITH from source, run it, publish a portable build, and diagnose problems.

---

## 1. Prerequisites

| Tool | Version | Notes |
| --- | --- | --- |
| Windows | 10 or 11 | Raw Input and WinMM are built into Windows. |
| .NET SDK | 8.0 or newer | The projects target `net8.0-windows` and use WPF. |
| loopMIDI | latest | Only needed to route MIDI into VirtualDJ. |

Install the SDK with winget:

```powershell
winget install Microsoft.DotNet.SDK.8
```

Verify:

```powershell
dotnet --info
```

If `dotnet` is not on `PATH`, use the full path:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' --info
```

No Visual Studio installation is required — the .NET SDK and any editor are enough. Visual Studio 2022 (17.8+) with the **.NET desktop development** workload also works.

---

## 2. Build

From the repository root (the folder containing `ZenithMouseMidiBridge.sln`):

```powershell
# Debug
& 'C:\Program Files\dotnet\dotnet.exe' build .\ZenithMouseMidiBridge.sln -c Debug

# Release
& 'C:\Program Files\dotnet\dotnet.exe' build .\ZenithMouseMidiBridge.sln -c Release
```

Expected output ends with `Build succeeded.` and `0 Warning(s) / 0 Error(s)`.

Build outputs:

```
src\Zenith.App\bin\Debug\net8.0-windows\ZenithMouseMidiBridge.exe
src\Zenith.App\bin\Release\net8.0-windows\ZenithMouseMidiBridge.exe
src\Zenith.Core\bin\...\Zenith.Core.dll
```

> `Zenith.Core` has no WPF dependency. `Zenith.App` references it and produces the executable.

---

## 3. Run

```powershell
.\src\Zenith.App\bin\Release\net8.0-windows\ZenithMouseMidiBridge.exe
```

Or during development:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project .\src\Zenith.App\Zenith.App.csproj
```

The app starts with the **Dashboard** page. Raw Input starts automatically; the title bar shows `RAW INPUT · SYSTEM READY` and the `DEVICES` count.

To verify the input path without hardware MIDI, open **Diagnostics**, move a mouse, and watch **RAW COUNTS**, **INPUT REPORTS**, **LAST X/Y** and **TOTAL X/Y**. If those move, Raw Input is working.

---

## 4. Publish a portable build

### Framework-dependent (small, requires .NET 8 Desktop Runtime)

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' publish .\src\Zenith.App\Zenith.App.csproj `
  -c Release -r win-x64 --self-contained false `
  -o .\artifacts\publish
```

### Self-contained single file (no runtime install required)

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' publish .\src\Zenith.App\Zenith.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o .\artifacts\publish-selfcontained
```

The self-contained output is larger (WPF runtime included) but runs on a clean Windows machine. Distribute the whole publish folder, or just the single `.exe` when single-file publishing is used.

> ARM64 Windows: replace `-r win-x64` with `-r win-arm64`.

---

## 5. Debugging

### Visual Studio

1. Open `ZenithMouseMidiBridge.sln`.
2. Set **Zenith.App** as the startup project.
3. Press **F5**.

### Visual Studio Code

Use the C# Dev Kit / C# extension with a standard `launch.json` pointing at `src\Zenith.App\bin\Debug\net8.0-windows\ZenithMouseMidiBridge.exe`.

### Logs

| File | Written by | Contents |
| --- | --- | --- |
| `%APPDATA%\ZENITH\crash.log` | `App.xaml.cs` | Full exception text for unhandled dispatcher / domain exceptions. |
| `%APPDATA%\ZENITH\binding.log` | Debug builds only | WPF data-binding warnings (`PresentationTraceSources`). |
| In-app **Diagnostics → Application log** | `AppLog` | Startup, device connect/disconnect, MIDI port open/close, calibration and profile events. |
| In-app **Diagnostics → MIDI traffic** | `MidiOutputService.MessageSent` | Timestamp, port, hex message and description for every sent message. |

Open the profile folder from the sidebar footer (**Profile folder**) or:

```powershell
explorer "$env:APPDATA\ZENITH"
```

### Useful checks

- **No Raw Input events:** move a mouse while **Diagnostics** is open; if `RAW COUNTS` stays 0, check that the app is not running in a restricted session and that the mouse is a relative HID device (absolute tablets/touchscreens are filtered).
- **Binding warnings:** reproduce the page in a Debug build, then read `binding.log`. A clean run should leave it empty.
- **MIDI port missing:** install loopMIDI, create a port, press **Refresh ports** in **MIDI Setup**. Confirm the port appears in the app's output list.
- **Port opens but no sound/response:** ZENITH sends only CC or Pitch Bend messages. VirtualDJ must be listening to the same loopMIDI port and have a mapping for that channel/CC.

### Resetting state

To return to first-run defaults, close ZENITH and delete or rename:

```
%APPDATA%\ZENITH\profiles.json
```

On next launch the app recreates default Left/Right profiles. Invalid profile files are automatically backed up as `profiles.json.invalid-<timestamp>.json` before defaults are recreated.

---

## 6. Uninstall / clean

ZENITH is portable apart from its data folder:

1. Close the app.
2. Delete the build/publish folder.
3. Delete `%APPDATA%\ZENITH` to remove profiles and logs.

ZENITH does not write registry keys, install services or modify VirtualDJ.

---

## 7. Architecture notes for contributors

- `Zenith.Core/Input/RawInputService.cs` owns a hidden message-only window on its own STA thread and registers for `RIDEV_INPUTSINK | RIDEV_DEVNOTIFY`. `WM_INPUT` is parsed into `RawMouseEvent` records.
- `Zenith.App/ViewModels/MainViewModel.cs` routes events to `DeviceActivityStats`, an active `CalibrationEngine`, and matching `JogRuntime` instances.
- `JogWheelProcessor` performs dead zone, smoothing, degrees-per-revolution, response curve, acceleration and gain. It never encodes MIDI.
- `JogRuntime` owns MIDI encoding, the optional rate cap, residual carry, pitch-bend spring return and diagnostic counters.
- `RelativeMidiEncoder` splits large deltas into multiple 7-bit messages so fast spins are preserved.
- `MidiOutputService` lazily opens WinMM ports on first send, reports failures through `StatusChanged`, and closes ports on shutdown.
- UI refresh is a 20 Hz `DispatcherTimer` that only reads snapshots. Do not add input polling loops; extend the Raw Input event path instead.
