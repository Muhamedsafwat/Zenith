# ZENITH DJ

**Overview** | [Software](software/README.md) | [Layout design](Layout%20design/README.md)

ZENITH DJ is a two-deck DJ controller with its own DJ software. The controller is
built on an ESP32-S3.

<p align="center"><img src="Layout%20design/Hi%20Fi%20design%203D%20-%20printed%20CD.jpg" alt="The controller: two jog wheels, eight pads per deck, and a mixer in the middle" width="800"></p>
<p align="center"><img src="docs/images/layout.png" alt="The ZENITH DJ app: two decks, a mixer and the track library" width="800"></p>

## The project

| Part            | What it is                                          | State                                   |
| --------------- | --------------------------------------------------- | --------------------------------------- |
| [Software]      | The DJ app, based on [Mixxx]                        | Runs on macOS and windows               |
| [Layout design] | The design, 3D-printed buttons and faceplate to cut | Designed, 480 x 286 mm                  |
| Firmware        | ESP32-S3 code that sends the controls over USB MIDI | Planned                                 |
| Electronics     | Schematics and wiring                               | In progress, not in this repository yet |

## How it fits together

- **Jog wheels:** each mouse plugs into the computer, and the app gives it to one deck.
- **Buttons, knobs and faders:** the ESP32-S3 will send them to the app as USB MIDI.
- **One control, one function:** every control on the faceplate has one matching
  control in the app. The [list of controls](software/README.md#controls) shows
  which is which.

## Where to start

- To run the app, [build it](software/README.md#building-on-macos) and
  [set up the jog wheels](software/README.md#setting-up-the-jog-wheels).
- To print the buttons and cut the faceplate, see [Layout design].
- The original [project plan](docs/PLAN.md) covers the software.

## License and credits

The software is built on [Mixxx] and released under the GNU General Public
License, version 2 or later. See [software/LICENSE](software/LICENSE). ZENITH DJ is
an independent project and is not affiliated with or endorsed by the Mixxx
project. Mixxx is a registered trademark of Mixxx e.V.

[Software]: software/README.md
[Layout design]: Layout%20design/README.md
[Mixxx]: https://mixxx.org
