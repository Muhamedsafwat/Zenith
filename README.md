<p align="center"><img src="res/images/zenith_logo.svg" alt="ZENITH" width="320"></p>

# ZENITH DJ

ZENITH DJ is DJ software for the ZENITH two-deck controller. Its jog wheels are
two ordinary computer mice: the app reads each mouse separately and uses it to
nudge and scratch its own deck, with no MIDI bridge in between.

It is based on [Mixxx] 2.7 (alpha) and keeps Mixxx's audio engine, library,
effects and controller support. ZENITH DJ is an independent project and is not
affiliated with or endorsed by the Mixxx project.

## What it adds to Mixxx

- **Mouse jog wheels:** one mouse per deck, with its own calibration,
  sensitivity, response curve and direction.
- **The ZENITH skin:** two decks and a mixer, laid out to match the controller.
- **One control per knob and button:** SHIFT, BEAT and the pad modes have their
  own controls, so hardware can be mapped to them directly.

## Status

| Part                                   | State                                                    |
| -------------------------------------- | -------------------------------------------------------- |
| macOS (Apple Silicon)                  | Main platform. Builds and runs.                          |
| Mouse jog wheels                       | Working on macOS.                                        |
| Windows                                | Mouse code is written but has never been run on Windows. |
| Linux                                  | No mouse jog wheel support.                              |
| ZENITH controller (ESP32-S3, USB MIDI) | Planned. The hardware is still being built.              |
| Stems                                  | Not in the ZENITH skin yet.                              |

## Setting up the jog wheels

1. Connect both mice and open ZENITH DJ.
2. Allow it under **System Settings > Privacy & Security > Input Monitoring**,
   then restart the app. macOS may ask again after every new build. If the wheels
   stop responding, remove the old entry from the list and add the app again.
3. Open **Preferences > Mouse Jog Wheels** and assign a mouse to each deck.
4. Calibrate each wheel: press **Start**, turn it by the chosen angle, press
   **Finish**.

Turning a wheel nudges the track. **Hold SHIFT and turn a wheel to scratch.**
Only the deck you turn is affected. Without the controller, hold the on-screen
SHIFT button with a trackpad or a third mouse.

## Controls

These are the controls to use when mapping hardware. `N` is the deck number, 1 or 2.

| Control             | Function                                            | Mixxx control                                                |
| ------------------- | --------------------------------------------------- | ------------------------------------------------------------ |
| PLAY, CUE           | Play/pause, cue                                     | `[ChannelN],play`, `cue_default`                             |
| TEMPO               | Playback speed                                      | `[ChannelN],rate`                                            |
| LOOP IN, OUT, ON    | Set a loop, turn it on or off                       | `[ChannelN],loop_in`, `loop_out`, `reloop_toggle`            |
| HOT CUES, LOOP      | Choose what the pads do                             | `[ZenithPads],left_hotcues`, `left_loops` (deck 2: `right_`) |
| Pads, HOT CUES mode | Set or play hot cues 1-8                            | `[ChannelN],hotcue_X_activate`                               |
| Pads, LOOP mode     | Loop 1/4 to 32 beats                                | `[ChannelN],beatloop_X_toggle`                               |
| LOAD                | Load the selected track                             | `[ChannelN],LoadSelectedTrack`                               |
| HI, MID, LOW        | Equalizer                                           | `[EqualizerRack1_[ChannelN]_Effect1],parameter3`, `2`, `1`   |
| FILTER              | Filter                                              | `[QuickEffectRack1_[ChannelN]],super1`                       |
| VOLUME              | Channel volume                                      | `[ChannelN],volume`                                          |
| Headphone button    | Listen in the headphones                            | `[ChannelN],pfl`                                             |
| FX ON               | Effect on or off                                    | `[EffectRack1_EffectUnitN_Effect1],enabled`                  |
| DEPTH               | Effect dry/wet mix                                  | `[EffectRack1_EffectUnitN],mix`                              |
| BEAT                | Effect timing, or its main knob if it has no timing | `[EffectRack1_EffectUnitN_Effect1],beat`                     |
| SELECT              | Choose the effect                                   | `[EffectRack1_EffectUnitN_Effect1],effect_selector`          |
| BROWSE              | Scroll the library                                  | `[Library],MoveVertical`                                     |
| HEADPHONE           | Cue/master mix in the headphones                    | `[Master],headMix`                                           |
| Crossfader          | Fade between the decks                              | `[Master],crossfader`                                        |
| SHIFT               | Hold to scratch; pads delete hot cues               | `[ZenithJog],shift`                                          |

SHIFT + PLAY will turn on sync once the controller mapping exists. Until then,
use the SYNC button on screen.

## Building on macOS

You need Xcode's command line tools, CMake and Ninja (`brew install cmake ninja`),
and several gigabytes of free disk space. The first configure downloads Mixxx's
prebuilt libraries into `buildenv/`, about 1.3 GB (3.2 GB unpacked).

Run this from the root of the repository:

```sh
export BUILDENV_RELEASE=TRUE
source tools/macos_buildenv.sh setup
cmake -S . -B build -DCMAKE_BUILD_TYPE=RelWithDebInfo -DMACOS_BUNDLE=ON \
  -DCMAKE_TOOLCHAIN_FILE="$MIXXX_VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake"
cmake --build build --target mixxx
codesign --force --deep -s - "build/ZENITH DJ.app"
open "build/ZENITH DJ.app"
```

Keep the app inside `build/`. It loads its skins and other resources from `res/`
in this repository and is not yet packaged to run elsewhere. This also means that
changes to the skin only need a restart of the app.

## Where things are

| Path                                       | Contents                                                                                      |
| ------------------------------------------ | --------------------------------------------------------------------------------------------- |
| `src/input/mouse/`                         | Mouse capture, calibration and jog processing                                                 |
| `src/input/padmodecontrols.*`              | Pad mode controls                                                                             |
| `src/preferences/dialog/dlgprefmousejog.*` | The Mouse Jog Wheels preferences page                                                         |
| `src/test/mousejog_test.cpp`               | Tests for the above                                                                           |
| `res/skins/ZENITH/`                        | The ZENITH skin                                                                               |
| `docs/ZENITH_ARCHITECTURE.md`              | Technical design                                                                              |
| `MouseMidiBridge/`                         | The earlier Windows app that turned mice into MIDI for VirtualDJ. ZENITH DJ does not need it. |

Everything else comes from Mixxx.

## Help

The [Mixxx manual] covers everything ZENITH DJ shares with Mixxx, such as the
library, effects, sound setup and recording. Please don't report ZENITH DJ
problems to the Mixxx project. [CONTRIBUTING.md](CONTRIBUTING.md) is Mixxx's own
guide and describes contributing to Mixxx, though its code style notes apply here too.

## License and credits

ZENITH DJ is built on the work of the [Mixxx Development Team][Mixxx] and its
contributors. Like Mixxx, it is released under the GNU General Public License,
version 2 or later. See [LICENSE](LICENSE) for the full text and the notes on
bundled components. Mixxx is a registered trademark of Mixxx e.V.

[Mixxx]: https://mixxx.org
[Mixxx manual]: https://manual.mixxx.org/
