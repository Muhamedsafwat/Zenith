# ZENITH Mouse-to-MIDI Bridge

**Turn two ordinary physical mice into independent, high-resolution VirtualDJ jog wheels.**

ZENITH is a Windows desktop app that reads individual USB / Bluetooth mice through the Windows **Raw Input** API and converts their real movement into relative MIDI for DJ software. Each mouse is tracked by its Raw Input **device path**, never by cursor position, so two mice can control two decks at the same time even though Windows shows only one pointer.

> **Status:** Phase 1 — complete and runnable. The app builds, launches, captures per-device raw input, calibrates counts-per-revolution, and emits standard MIDI CC / Pitch Bend. VirtualDJ mapping itself is always done inside VirtualDJ; ZENITH does not install or modify mappings.

---

## Highlights

- **Two independent jog profiles** (Left / Deck A and Right / Deck B).
- **Per-device Raw Input** — physical mice are distinguished by device interface path, not cursor movement.
- **No polling loop** — Raw Input is event-driven on a dedicated background message thread. The UI samples counters at 20 Hz.
- **Real raw-count calibration** — measure 90°, 180°, 360° or a custom angle, with live counts, progress, validity warnings, manual override, reset/redo and persistence.
- **Full response shaping per jog** — axis (X / Y / combined), direction invert, sensitivity, output gain, dead zone, smoothing, acceleration and linear/soft/sharp response curve.
- **Standard MIDI output via WinMM** — no proprietary SDK and no NuGet dependencies. Works with loopMIDI, rtpMIDI and other Windows MIDI drivers.
- **Relative CC encodings** — binary offset, two's complement, signed magnitude and configurable custom encoding. Fast movement is split into multiple messages and **never silently dropped**.
- **14-bit Pitch Bend mode** with optional spring return to centre.
- **Diagnostics** — raw X/Y, accumulated movement, estimated degrees / RPM, report rate, MIDI message rate, in-bridge latency, circular jog animation, MIDI traffic monitor and application log.
- **Robust lifecycle** — device connect/disconnect notifications, missing device / missing MIDI port handling, corrupt-profile recovery with backup, and MIDI send failure handling.
- **Profiles as JSON** — automatic persistence to `%APPDATA%\ZENITH\profiles.json`, plus import/export for backup and sharing.

---

## Requirements

| Component | Requirement |
| --- | --- |
| OS | Windows 10 / 11 (x64 or ARM64 running x64) |
| Runtime | [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (or the .NET 8 SDK to build) |
| MIDI driver | [loopMIDI](https://www.tobias-erichsen.de/software/loopmidi.html) (recommended) or another virtual MIDI cable |
| DJ software | VirtualDJ (any recent version) |
| Hardware | One or two USB / Bluetooth mice. A second mouse is required for true dual-deck control. |

No administrator rights are required. Raw Input does **not** need elevation.

---

## Quick start (build and run)

```powershell
# From the repository root
& 'C:\Program Files\dotnet\dotnet.exe' build .\ZenithMouseMidiBridge.sln -c Release

# Run the built app
.\src\Zenith.App\bin\Release\net8.0-windows\ZenithMouseMidiBridge.exe
```

If the .NET SDK is not installed yet:

```powershell
winget install Microsoft.DotNet.SDK.8
```

See [docs/BUILD_AND_RUN.md](docs/BUILD_AND_RUN.md) for publish, single-file, debugging and log locations.

---

## First-run setup

1. **Create a virtual MIDI port.** Install loopMIDI, create a port named `ZENITH`, and leave loopMIDI running. See [docs/LOOPMIDI_SETUP.md](docs/LOOPMIDI_SETUP.md).
2. **Assign the mice.** Open **Device Setup**, move each mouse and watch which card lights up, then assign one mouse to **Left Jog** and the other to **Right Jog**. Press **Save assignments**.
3. **Choose the MIDI output.** Open **MIDI Setup**, select the `ZENITH` loopMIDI port for both jogs. Keep left on **Channel 1 / CC 1** and right on **Channel 1 / CC 2** to start. Use **− TEST / + TEST** and confirm the Live MIDI Monitor shows messages.
4. **Calibrate.** Open **Calibration**, pick a jog, choose an angle (90° is quick, 360° is most stable), press **Start**, rotate the physical wheel steadily through the requested angle, press **Finish**, review the result, then **Apply**.
5. **Map in VirtualDJ.** Add the loopMIDI input as a controller and use VirtualDJ's MIDI learn to map each deck's CC to the jog / scratch action. See [docs/VIRTUALDJ_SETUP.md](docs/VIRTUALDJ_SETUP.md).
6. **Tune.** In **Jog Configuration**, start at sensitivity `1.00`, gain `1.00`, dead zone `0`, smoothing off, acceleration off, linear curve. Adjust only one control at a time.

> The title-bar **OUTPUT LIVE / OUTPUT PAUSED** button stops MIDI output without stopping raw input capture. This is useful while mapping or troubleshooting: the on-screen jog and raw counters keep working while the DJ software receives nothing.

---

## How it works

```
 Physical mouse A ─┐
                   ├─ Windows Raw Input (WM_INPUT, per device path)
 Physical mouse B ─┘
                          │
                          ▼
             RawInputService  (dedicated STA message thread)
                          │  RawMouseEvent { devicePath, dx, dy, timestamp }
                          ▼
             MainViewModel.OnRawInput  (lock-free counters)
                          │
        ┌─────────────────┼──────────────────┐
        ▼                 ▼                  ▼
  DeviceActivityStats  CalibrationEngine  JogRuntime (per jog)
  (diagnostics)        (raw counts)            │
                                               ▼
                                     JogWheelProcessor
                              dead zone → smoothing → degrees
                              → curve → acceleration → gain
                                               │
                                               ▼
                                     RelativeMidiEncoder
                              binary offset / two's complement /
                              signed magnitude / custom / pitch bend
                                               │
                                               ▼
                                     MidiOutputService (WinMM)
                                               │
                                               ▼
                                        loopMIDI → VirtualDJ
```

Key design rules:

- Input is matched to a jog **only** by exact `DevicePath`. Unknown or injected input with no device path is ignored.
- The Raw Input callback never touches WPF. It updates counters and the jog runtime; the UI reads snapshots on a `DispatcherTimer`.
- Calibration stores **raw counts per full revolution**, so later changes to MIDI sensitivity do not invalidate it.
- MIDI encoding happens after physical rotation and response shaping, keeping calibration, feel and output format independent.

---

## User interface

| Page | Purpose |
| --- | --- |
| **Dashboard** | Dual jog dials, live rotation, RPM, device and MIDI status, quick controls. |
| **Device Setup** | Assign a distinct mouse to each jog, see per-device raw counters and connection state. |
| **Calibration** | Measure counts per revolution with live progress and validity checks; apply or manually override. |
| **Jog Configuration** | Axis, direction, sensitivity, gain, dead zone, smoothing, acceleration, response curve and output rate cap. |
| **MIDI Setup** | Output port, channel, CC, relative encoding, custom encoding, pitch bend options, test pulses and live MIDI monitor. |
| **Diagnostics** | Raw counts, reports, rates, latency, totals, application log and MIDI traffic. |
| **VirtualDJ Guide** | In-app version-tolerant setup and mapping walkthrough. |

---

## Defaults

| Setting | Left Jog | Right Jog |
| --- | --- | --- |
| MIDI channel | 1 | 1 |
| CC number (CC mode) | 1 | 2 |
| Output mode | Relative CC | Relative CC |
| Relative encoding | Binary offset (centre 64) | Binary offset (centre 64) |
| Counts/revolution | 3600 (provisional until calibrated) | 3600 (provisional until calibrated) |
| Axis | X | X |
| Sensitivity / gain | 1.00 / 1.00 | 1.00 / 1.00 |
| Dead zone / smoothing / acceleration | 0 / 0 / 0 | 0 / 0 / 0 |
| Response curve | Linear | Linear |
| Output rate cap | Unlimited | Unlimited |

---

## Relative CC encodings

For a signed movement step `d` (split into chunks on large moves):

| Encoding | Positive | Negative | Notes |
| --- | --- | --- | --- |
| Binary offset | `64 + d` | `64 + d` | Most common relative format. `64` = no movement. |
| Two's complement | `d` | `128 + d` | Common on some controllers / DAWs. |
| Signed magnitude | `d` | `0x40 | abs(d)` | Sign bit plus magnitude. |
| Custom | `CustomPositiveBase + d` | `CustomNegativeBase + d` | Configure both bases and the maximum step. |

Pitch Bend mode sends a 14-bit value (`0..16383`, centre `8192`) and can spring back to centre at a configurable rate.

See [docs/PROFILE_FORMAT.md](docs/PROFILE_FORMAT.md) for the exact ranges and JSON schema.

---

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| No mice detected | Connect the mouse, press **Refresh**; wake Bluetooth mice with a click. |
| A mouse shows as offline after reconnecting | Windows can change the device path when a mouse moves to another USB port. Reassign it in **Device Setup**. |
| Both decks move together | Both jogs point at the same mouse. Assign a second mouse or accept mirrored control deliberately. |
| Raw counters move but MIDI does not | Select a MIDI output port, resume output, confirm the jog is **Enabled** and correctly calibrated, then use **Test**. |
| VirtualDJ receives no MIDI | Confirm loopMIDI is running, the port is visible in **MIDI Setup**, and no other app holds it exclusively. Refresh ports, then restart VirtualDJ if needed. |
| Jitter or overshoot | Lower sensitivity, add a small dead zone or smoothing. Re-check the calibration axis first. |
| Wrong direction | Enable **Invert rotation direction** for that jog only. |
| Corrupt profile file | ZENITH backs it up as `profiles.json.invalid-<timestamp>.json` and recreates defaults. Fix or re-import from the backup. |

Logs and profiles live under `%APPDATA%\ZENITH\`:

```
%APPDATA%\ZENITH\profiles.json          # active profiles
%APPDATA%\ZENITH\crash.log              # unhandled exception details (if any)
%APPDATA%\ZENITH\binding.log            # WPF binding trace (Debug builds)
```

---

## Project structure

```
ZenithMouseMidiBridge.sln
src/
  Zenith.Core/                 # Platform + domain logic, no WPF dependency
    Calibration/               # Raw-count calibration engine
    Configuration/             # JSON profile store, import/export, defaults
    Diagnostics/               # In-memory log + per-device activity counters
    Input/                     # Raw Input service, device enumeration, P/Invoke
    Midi/                      # WinMM output + relative encoder
    Models/                    # Profiles, MIDI settings, enums, raw event types
    Processing/                # Jog processor + runtime (encoding, rate cap, pitch bend)
  Zenith.App/                  # WPF UI (MVVM)
    ViewModels/                # Main, jog, device, calibration, page view models
    Views/                     # Dashboard, Devices, Calibration, Jog, MIDI, Diagnostics, Guide
    Controls/                  # Custom circular JogDial control
    Themes/                    # Dark DJ-hardware theme
docs/                          # Build, loopMIDI, VirtualDJ and profile guides
profiles/                      # Example starter profiles
```

---

## Known limitations

- Raw Input reports the **device**, not the physical wheel angle. Calibration is what maps mouse counts to a virtual revolution; a mouse with very low resolution or heavy internal smoothing may feel coarse.
- Absolute pointing devices (touchscreens, graphics tablets) are deliberately ignored — they do not provide the relative quadrature-like counts a jog needs. Precision touchpads vary; a real mouse is recommended.
- A device path is stable for the same USB port, but can change when a mouse is moved to a different port or re-paired. Reassign it in that case.
- Two mice that present the exact same Raw Input device path cannot be separated. This is rare for separate physical devices.
- Windows pointer acceleration / “enhance pointer precision” does not affect Raw Input counts, but the mouse's own firmware may still shape them.
- ZENITH emits MIDI; it does not emulate a HID jog wheel or modify VirtualDJ files.

---

## Documentation

- [Build, run and debug](docs/BUILD_AND_RUN.md)
- [loopMIDI setup](docs/LOOPMIDI_SETUP.md)
- [VirtualDJ setup and mapping](docs/VIRTUALDJ_SETUP.md)
- [Profile JSON format](docs/PROFILE_FORMAT.md)
- Example profiles: [`profiles/example-two-mice.json`](profiles/example-two-mice.json), [`profiles/example-single-mouse-mirror.json`](profiles/example-single-mouse-mirror.json)

---

## Version

`0.1.0` — Phase 1.
