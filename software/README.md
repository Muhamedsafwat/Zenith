# ZENITH DJ software

The ZENITH DJ app, based on [Mixxx] 2.7 (alpha). See the
[main README](../README.md) for what it does and how to set it up, and the
[technical design](../docs/ZENITH_ARCHITECTURE.md) for how it works.

## Building on macOS

You need Xcode's command line tools, CMake and Ninja (`brew install cmake ninja`),
and several gigabytes of free disk space. The first configure downloads Mixxx's
prebuilt libraries into `buildenv/`, about 1.3 GB (3.2 GB unpacked).

Run this from the root of the repository:

```sh
cd software
export BUILDENV_RELEASE=TRUE
source tools/macos_buildenv.sh setup
cmake -S . -B build -DCMAKE_BUILD_TYPE=RelWithDebInfo -DMACOS_BUNDLE=ON \
  -DCMAKE_TOOLCHAIN_FILE="$MIXXX_VCPKG_ROOT/scripts/buildsystems/vcpkg.cmake"
cmake --build build --target mixxx
codesign --force --deep -s - "build/ZENITH DJ.app"
open "build/ZENITH DJ.app"
```

Keep the app inside `build/`. It loads its skins and other resources from `res/`
in this folder and is not yet packaged to run elsewhere. This also means that
changes to the skin only need a restart of the app.

## Where things are

| Path                                       | Contents                                      |
| ------------------------------------------ | --------------------------------------------- |
| `src/input/mouse/`                         | Mouse capture, calibration and jog processing |
| `src/input/padmodecontrols.*`              | Pad mode controls                             |
| `src/preferences/dialog/dlgprefmousejog.*` | The Mouse Jog Wheels preferences page         |
| `src/test/mousejog_test.cpp`               | Tests for the above                           |
| `res/skins/ZENITH/`                        | The ZENITH skin                               |
| `res/controllers/`                         | Shared scripts for the controller mapping     |

Everything else comes from Mixxx.

## License

GNU General Public License, version 2 or later. See [LICENSE](LICENSE).

[Mixxx]: https://mixxx.org
