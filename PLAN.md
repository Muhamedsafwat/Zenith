# ZENITH DJ

## Technical Implementation Plan & Development Specification

**Project Type:** Open-source DJ Software Fork  
**Base Software:** Mixxx 2.5.6  
**Project Name:** ZENITH DJ  
**Primary Goal:** Integrate mouse-based jog wheel control directly into Mixxx, eliminate external MIDI bridging software, and gradually transform Mixxx into a customized DJ platform for the ZENITH hardware controller.

---

# 1. Project Overview

We are developing a customized DJ application called **ZENITH DJ**, based on the existing Mixxx open-source project.

The project combines three main components:

1. Mixxx DJ engine and existing functionality.
2. MouseMidiBridge functionality, integrated natively into Mixxx.
3. Native MIDI controller communication and customized hardware integration.

The final application must operate independently without requiring external mouse-to-MIDI applications or virtual MIDI routing software.

We will provide the following source code:

- Mixxx 2.5.6 complete source code.
- Zenith MouseMidiBridge source code (.NET 8 WPF application).
- Any additional MIDI-related source code or utilities supplied with the project.

The MouseMidiBridge source is currently located at:

`C:\Users\SZ\Desktop\Zenith\MouseMidiBridge`

Its solution is:

`ZenithMouseMidiBridge.sln`

With the following projects:

- `src/Zenith.Core`
- `src/Zenith.App`

**Important:** Treat the existing MouseMidiBridge implementation as a functional reference. Analyze its actual source code before implementing its functionality in Mixxx. Do not assume its behavior from this specification alone.

---

# 2. Core Development Philosophy

The following requirements are mandatory:

- Preserve the existing Mixxx DJ engine.
- Preserve existing Mixxx functionality.
- Do not rewrite Mixxx from scratch.
- Do not create a separate application for mouse input.
- Do not require LoopMIDI or other virtual MIDI ports.
- Do not introduce unnecessary external dependencies.
- Implement mouse input as a native Mixxx feature.
- Keep the architecture modular and maintainable.
- Support Windows and macOS.
- Avoid breaking compatibility with existing Mixxx MIDI controllers and mappings.

The project should be developed incrementally, with each major feature tested before moving to the next phase.

---

# 3. Phase One: Source Code Analysis

Before writing code, perform a comprehensive analysis of both repositories.

## 3.1 Analyze Mixxx

Identify:

- Mixxx application architecture.
- Main application initialization.
- Input handling architecture.
- Existing MIDI controller subsystem.
- Engine controls and signals.
- Jog wheel control implementation.
- Existing vinyl/scratch and pitch-bend functionality.
- Preferences and configuration architecture.
- Existing controller mapping system.
- Existing skin and GUI architecture.
- Cross-platform input handling abstractions.

Identify the best locations for integrating the new mouse input subsystem.

Do not modify core files until the architecture and integration points are documented.

## 3.2 Analyze MouseMidiBridge

Inspect the entire source code and document:

- Mouse movement capture mechanism.
- Device identification and selection.
- Movement accumulation and processing.
- Sensitivity and calibration calculations.
- Relative movement conversion.
- MIDI message generation.
- Binary Offset encoding.
- Held-button behavior.
- Left and right jog configuration.
- Existing UI settings and defaults.

Identify which functionality can be reused conceptually and which parts must be rewritten in C++ to fit Mixxx.

## 3.3 Analyze MIDI Components

Inspect any separately supplied MIDI port source code.

Determine whether it implements:

- MIDI device discovery.
- MIDI input/output communication.
- Virtual MIDI port creation.
- MIDI routing.

Compare its functionality against Mixxx's existing MIDI subsystem.

Do not create a duplicate MIDI subsystem if Mixxx already provides the required functionality.

Produce a short architecture report before beginning implementation.

---

# 4. Phase Two: Native Mouse Input Engine

This is the highest-priority development phase.

We want to eliminate the standalone MouseMidiBridge application entirely.

Implement a new modular component inside Mixxx.

Suggested conceptual architecture:

`MouseInputManager`

Responsibilities:

- Discover available mouse devices.
- Identify individual physical mice.
- Track device-specific movement.
- Allow independent mouse assignment to each Deck.
- Accumulate relative movement.
- Apply calibration.
- Apply sensitivity settings.
- Apply direction inversion.
- Deliver processed movement to the appropriate Deck.

Use platform-specific input backends behind a shared cross-platform interface.

### Windows

Investigate Windows Raw Input as the preferred mechanism for identifying individual physical mice and receiving their movement independently.

Requirements:

- Identify connected mice separately.
- Distinguish movement from different devices.
- Support device reconnection.
- Avoid relying exclusively on the normal system cursor position.

### macOS

Implement an equivalent native input backend.

Investigate suitable macOS HID APIs for device discovery and per-device relative movement.

Do not assume that the Windows implementation can simply be reused on macOS.

The application should have a common mouse-processing layer shared between both platforms.

---

# 5. Phase Three: Jog Wheel Processing

Implement two independent virtual jog wheel inputs.

Each Deck must have its own configuration and processing state.

## 5.1 Device Assignment

Allow the user to select:

- Left Deck mouse.
- Right Deck mouse.

The two Decks should be capable of receiving movement from different physical mice.

Device assignments must remain independent.

## 5.2 Calibration

Implement a calibration system that allows different mice to produce consistent jog behavior.

The user should be able to calibrate each mouse independently.

Calibration should account for differences in:

- Mouse sensitivity.
- DPI.
- Movement reporting characteristics.
- Physical movement distance.

The goal is consistent control regardless of which mouse is connected.

## 5.3 Sensitivity

Provide an adjustable sensitivity setting for each Deck.

Sensitivity must be configurable independently.

## 5.4 Direction Inversion

Provide an Invert Direction option for each Deck.

## 5.5 Movement Processing

Movement should be accumulated and processed reliably.

Avoid losing movement events or introducing unnecessary latency.

Implement appropriate smoothing only if necessary. Do not introduce excessive smoothing that makes the jog wheel feel unresponsive.

---

# 6. Phase Four: Jog Operating Modes

The system must support two operating modes.

## Mode A: Normal Jog / Pitch Bend

When the jog touch button is NOT held:

- Mouse movement should control pitch bending / nudging.
- Forward movement should temporarily increase playback speed.
- Backward movement should temporarily decrease playback speed.
- Playback should return to its original speed when movement stops.
- The behavior should not permanently change the pitch fader value.

This mode is intended for normal track synchronization.

## Mode B: Touch / Scratch / Seek

When the jog touch button IS held:

- Mouse movement should control the track position.
- Forward and backward movement should move through the track.
- The behavior should emulate a touched jog wheel.
- Releasing the button should immediately return to normal jog mode.

The button must behave as a momentary control:

**Hold = Touch Mode Enabled.**

**Release = Normal Mode Restored.**

Do not implement this as a toggle.

The transition between modes must be smooth and predictable.

The system should use Mixxx's existing engine capabilities wherever possible rather than duplicating playback or scratching logic.

---

# 7. Phase Five: Native Configuration Interface

Add a new section inside Mixxx Preferences.

Suggested name:

**ZENITH Mouse Jog Configuration**

The interface should include:

### Left Deck

- Mouse device selection.
- Enable/Disable.
- Sensitivity.
- Calibration.
- Invert direction.
- Current movement indicator.
- Test area.

### Right Deck

- Mouse device selection.
- Enable/Disable.
- Sensitivity.
- Calibration.
- Invert direction.
- Current movement indicator.
- Test area.

### Calibration Interface

Provide a simple calibration workflow.

For example:

1. Move the selected mouse a controlled distance.
2. Record the accumulated movement.
3. Calculate a calibration coefficient.
4. Save the calibration.
5. Test the result using the jog input.

Calibration should persist after restarting the application.

All settings should be saved using Mixxx's existing configuration mechanisms.

---

# 8. Phase Six: Native MIDI Integration

ZENITH DJ must retain and use Mixxx's existing MIDI infrastructure.

The goal is to eliminate external MIDI routing software, not to replace Mixxx's MIDI functionality.

Requirements:

- Native MIDI device discovery.
- Native MIDI input.
- Native MIDI output.
- Existing Mixxx controller mappings.
- Support for custom ZENITH controller mappings.
- Compatibility with existing Mixxx MIDI scripts and mapping mechanisms where applicable.

The ZENITH hardware controller will communicate directly with the computer through USB MIDI.

The application must not require LoopMIDI.

Important hardware constraint:

The ZENITH controller uses an ESP32-S3 and requires native USB connectivity for USB MIDI.

Do not make assumptions that force the hardware to abandon its native USB MIDI interface.

---

# 9. Phase Seven: ZENITH GUI Customization

This phase begins after the mouse integration and MIDI functionality are stable.

We want the freedom to customize the Mixxx interface.

Initial requirements:

- Rebrand the application as ZENITH DJ.
- Replace Mixxx branding in the appropriate application areas.
- Create a customized default skin.
- Increase jog wheel visual size.
- Customize the Deck layout.
- Improve access to effects.
- Customize mixer controls.
- Make the interface suitable for the physical ZENITH controller.

The GUI must remain compatible with Mixxx's existing engine and control architecture.

Do not sacrifice existing DJ functionality for visual customization.

## Planned Controller Workflow

The hardware controller will have:

- Dedicated buttons for different functions.
- Rotary encoders for track/effect navigation.
- Potentiometers for EQ and volume.
- Dedicated effect activation buttons.
- Mouse-based jog wheel control.

We want the interface and hardware mapping to work together as one coherent system.

---

# 10. Phase Eight: Cross-Platform Support

The application must support:

- Windows.
- macOS.

Requirements:

- Shared mouse processing logic.
- Platform-specific device input backends.
- Native MIDI support.
- Persistent configuration.
- Consistent jog behavior across operating systems.

Do not implement a Windows-only architecture that would require rewriting the mouse subsystem later.

Linux compatibility should not be unnecessarily broken if the existing Mixxx architecture supports it.

---

# 11. Development Order

Follow this exact development order.

| Phase | Task                                  | Priority |
| ----- | ------------------------------------- | -------- |
| 1     | Analyze both source repositories      | Critical |
| 2     | Document integration architecture     | Critical |
| 3     | Implement mouse device discovery      | Critical |
| 4     | Implement mouse movement capture      | Critical |
| 5     | Implement Deck assignment             | Critical |
| 6     | Implement calibration and sensitivity | High     |
| 7     | Implement Normal Jog mode             | Critical |
| 8     | Implement Touch/Scratch mode          | Critical |
| 9     | Implement Preferences interface       | High     |
| 10    | Test Windows implementation           | Critical |
| 11    | Implement and test macOS backend      | High     |
| 12    | Verify native MIDI functionality      | Critical |
| 13    | Begin ZENITH GUI customization        | Later    |

---

# 12. Testing and Acceptance Criteria

Do not consider the implementation complete until the following tests pass.

### Mouse Tests

- Two physical mice can be detected independently.
- Each mouse can be assigned to a separate Deck.
- Movement from one mouse does not affect the other Deck.
- Disconnecting and reconnecting a mouse is handled correctly.
- Calibration produces consistent behavior.
- Sensitivity adjustment works.
- Direction inversion works.

### Jog Tests

- Normal mode produces pitch bending without permanently changing the pitch fader.
- Holding the touch button activates track-position control.
- Releasing the button immediately restores normal mode.
- Both Decks operate independently.
- No significant movement is lost during rapid mouse movement.

### MIDI Tests

- The ZENITH controller is detected directly by Mixxx.
- MIDI inputs work without LoopMIDI.
- Existing Mixxx MIDI mappings continue working.
- The application can use its native MIDI infrastructure.

### Platform Tests

- Windows implementation works.
- macOS implementation works.
- Configuration persists across application restarts.

---

# 13. Development and Repository Management

Create a separate ZENITH fork/repository.

Do not modify the original Mixxx repository.

Suggested repository structure:

- `src/` — Existing Mixxx source and integrated functionality.
- `src/input/mouse/` — Native mouse input subsystem, adapted to Mixxx's actual source organization.
- `src/preferences/` — Mouse configuration UI, following existing Mixxx conventions.
- `res/` — ZENITH branding and resources.
- `docs/` — Architecture and implementation documentation.
- `tests/` — New automated tests.

The exact directory structure must follow Mixxx's existing conventions rather than forcing an unrelated architecture into the project.

Maintain clean commits for each development phase.

Do not combine large unrelated modifications into one commit.

---

# 14. Instructions to the Coding Agent

You are responsible for implementing this project, not merely proposing an architecture.

However, do not immediately start modifying large portions of the source code.

First:

1. Inspect both supplied repositories.
2. Understand the existing MouseMidiBridge behavior.
3. Identify Mixxx's relevant internal APIs.
4. Produce an integration architecture document.
5. Identify technical risks and cross-platform constraints.
6. Propose the first implementation milestone.

After the architecture is approved, begin implementation incrementally.

For every milestone:

- Implement the feature.
- Build the application.
- Run relevant tests.
- Document the changes.
- Report modified files.
- Report any remaining issues.

Do not silently skip requirements.

Do not replace real functionality with placeholders or mock implementations.

Do not claim Windows/macOS support without actually testing the relevant implementation.

If an API or implementation detail is uncertain, investigate the actual source code and official documentation instead of guessing.

## LoopMIDI Elimination Requirement

LoopMIDI was previously used as a virtual MIDI port to route MIDI messages generated by the standalone MouseMidiBridge application into Mixxx.

In ZENITH DJ, this external routing mechanism must be completely eliminated.

Important requirements:

1. Mouse movement must NOT be converted into MIDI messages.
2. Mouse input must be processed directly inside Mixxx.
3. Mouse movement must control the appropriate Mixxx Deck through its internal engine controls.
4. No virtual MIDI device should be created for mouse input.
5. No LoopMIDI installation or configuration should be required.
6. Physical MIDI controllers must continue using Mixxx's existing native MIDI subsystem.
7. The ESP32-S3 ZENITH controller must connect directly through USB MIDI.

Do not attempt to recreate LoopMIDI functionality inside Mixxx. Its only purpose in the previous architecture was external MIDI routing, which is no longer necessary once mouse processing is integrated natively.

**Final objective:**

Deliver a working ZENITH DJ application that uses the Mixxx engine, has integrated mouse-based jog wheel control, supports the ZENITH USB MIDI controller natively, and can eventually evolve into a fully customized DJ software platform.
