# ZENITH layout design

[Project overview](../README.md) | [Software](../software/README.md) | **Layout design**

How the controller's front was designed, from the full-colour design to the file
used to cut the faceplate. The faceplate is 480 x 286 mm.

## 1. Hi-fi design

The first step sets the position, size, label and colour of every control. The
image is drawn at 10 pixels per millimetre (4800 x 2860 px), so positions can be
measured from it directly.

<p align="center"><img src="Hi%20Fi%20design.png" alt="Hi-fi design of the controller with all controls, labels and colours" width="900"></p>

- **Each deck:** jog wheel, effect controls, loop buttons, tempo fader, three pad
  mode buttons, eight pads, CUE and PLAY.
- **Centre:** LOAD buttons, BROWSE, equalizer and filter knobs, HEADPHONE, volume
  faders, headphone buttons, SHIFT and the crossfader.

The [list of controls](../software/README.md#controls) says what each one does in
the app. STEMS has a place here but isn't used by the app yet.

## 2. Faceplate

Next, every control is reduced to the hole it needs. Labels, colours and knob
sizes disappear, and only the cut-outs remain (white).

<p align="center"><img src="Faceplate.png" alt="Faceplate with only the cut-outs, shown in white" width="900"></p>

| Cut-out         | Size       | Count | Used for                                                                  |
| --------------- | ---------- | ----- | ------------------------------------------------------------------------- |
| Square          | 12 x 12 mm | 35    | Pads, pad modes, LOAD, loop, effect ON and headphone buttons, SHIFT        |
| Round           | 8 mm       | 16    | Knobs, and the SELECT and BROWSE encoders                                 |
| Round           | 16 mm      | 4     | CUE and PLAY                                                              |
| Round           | 5 mm       | 2     | Centres of the jog wheels                                                 |
| Slot            | 2 x 60 mm  | 4     | Volume and tempo faders                                                   |
| Slot            | 2 x 45 mm  | 1     | Crossfader                                                                |

## 3. Cutting file

[Faceplate 48x28.6cm.dxf](Faceplate%2048x28.6cm.dxf) holds the same cut-outs as
vector shapes at full size, in millimetres. The outline is on the `BORDER` layer
and the holes are on `CUTOUTS`.

Before cutting, check that the imported drawing measures 480 x 286 mm, and test
the hole sizes with your real parts on a piece of scrap.
