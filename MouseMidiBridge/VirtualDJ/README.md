# ZENITH + VirtualDJ

This folder contains a starter VirtualDJ device definition and mapper for the ZENITH Mouse-to-MIDI Bridge.

## Expected ZENITH MIDI settings

For the left jog:
- Output port: the loopMIDI port selected in ZENITH
- Message mode: CC Relative
- MIDI channel: 1
- CC number: 1
- Relative encoding: Binary Offset

For the right jog:
- MIDI channel: 1
- CC number: 2
- Relative encoding: Binary Offset

The ZENITH profile uses MIDI channel numbers 1–16. VirtualDJ's XML definitions use zero-based channel numbers, so ZENITH channel 1 is written as `channel="0"`.

Binary Offset uses 64 (0x40) as the neutral value. The device definition declares both CCs as `<jog>` controls, rather than sliders or generic encoders.

## Install on Windows

1. Close VirtualDJ completely.
2. Copy `Devices/ZenithLoopMIDI.xml` to:
   `%LOCALAPPDATA%\VirtualDJ\Devices\`
3. Copy `Mappers/ZenithLoopMIDI.xml` to:
   `%USERPROFILE%\Documents\VirtualDJ\Mappers\`
4. Start VirtualDJ.
5. Open Settings → Controllers and select the loopMIDI device. If VirtualDJ offers the ZENITH mapper, select it.
6. Test the left jog first. Keep the right jog disabled in ZENITH until the left deck responds correctly.

## Important device matching note

The device definition intentionally does not specify a MIDI driver name or hardware VID/PID. This lets VirtualDJ use it for an otherwise-unmatched MIDI input such as a loopMIDI virtual port. On a system with multiple unrecognized MIDI controllers, this broad match may also apply to those devices. If that happens, the definition should be narrowed by adding the exact MIDI input driver name shown by VirtualDJ.

## Calibration

The `<jog>` elements use VirtualDJ's default `full` value initially. This is a starting point for functional testing, not a final jog-speed calibration. Once VirtualDJ recognizes the signal as a jog, tune the jog response using actual movement and a measured full rotation.

The app must send relative CC messages on the same channel and CC numbers declared above. Do not use Pitch Bend mode with this definition.
