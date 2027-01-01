# ZENITH layout design

[Project overview](../README.md) | [Software](../software/README.md) | **Layout design**

How the controller's front was designed: the complete design, the 3D-printed
buttons, and the faceplate to cut. The faceplate is 480 x 286 mm.

## 1. Hi-fi design

The complete controller, with the position, label and colour of every control.
The jog wheels are 120 mm CDs, printed to match the design.

<p align="center"><img src="Hi%20Fi%20design%203D%20-%20printed%20CD.jpg" alt="3D view of the complete controller with printed CDs as jog wheels" width="900"></p>

- **Each deck:** jog wheel, effect controls, loop buttons, tempo fader, three pad
  mode buttons, eight pads, CUE and PLAY.
- **Centre:** LOAD buttons, BROWSE, equalizer and filter knobs, HEADPHONE, volume
  faders, headphone buttons, SHIFT and the crossfader.

The [list of controls](../software/README.md#controls) says what each one does in
the app. STEMS has a place here but isn't used by the app yet.

## 2. Buttons

The button caps are 3D printed in two colours. The lettering and edges are solid
layers, level with the face.

<p align="center"><img src="3D%20print/Preview.png" alt="3D view of all the button caps" width="700"></p>

Select a button's name to open its 3D model. STL files have no colours, so the
lettering doesn't show there. The coloured models are in [3D print/OBJ](3D%20print/OBJ).

| Button | Length (mm) | Width (mm) | Quantity |
| --- | --- | --- | --- |
| [ON](3D%20print/STL/ON.stl) | 18 | 18 | 4 |
| [LOAD](3D%20print/STL/LOAD.stl) | 13 | 29 | 2 |
| [HOT CUES](3D%20print/STL/HOT%20CUES.stl) | 13 | 30 | 2 |
| [LOOP](3D%20print/STL/LOOP.stl) | 13 | 30 | 2 |
| [STEMS](3D%20print/STL/STEMS.stl) | 13 | 30 | 2 |
| [IN](3D%20print/STL/IN.stl) | 12 | 18 | 2 |
| [OUT](3D%20print/STL/OUT.stl) | 12 | 18 | 2 |
| PAD [1](3D%20print/STL/PAD%201.stl) [2](3D%20print/STL/PAD%202.stl) [3](3D%20print/STL/PAD%203.stl) [4](3D%20print/STL/PAD%204.stl) [5](3D%20print/STL/PAD%205.stl) [6](3D%20print/STL/PAD%206.stl) [7](3D%20print/STL/PAD%207.stl) [8](3D%20print/STL/PAD%208.stl) | 22 | 22 | 16 (2 of each) |
| [SHIFT](3D%20print/STL/SHIFT.stl) | 13 | 29 | 1 |
| [HEADPHONES](3D%20print/STL/HEADPHONES.stl) | 12.1 | 14.2 | 2 |

To print them, use the files in [3D print/3MF](3D%20print/3MF). They are already
face down, with the body and the lettering as separate parts, one for each colour.

## 3. Faceplate

For the faceplate, every control is reduced to the hole it needs. Labels, colours and knob
sizes disappear, and only the cut-outs remain (white).

<p align="center"><img src="Laser%20cut/Faceplate.png" alt="Faceplate with only the cut-outs, shown in white" width="900"></p>

| Cut-out         | Size       | Count | Used for                                                                  |
| --------------- | ---------- | ----- | ------------------------------------------------------------------------- |
| Square          | 12 x 12 mm | 35    | Pads, pad modes, LOAD, loop, effect ON and headphone buttons, SHIFT        |
| Round           | 8 mm       | 16    | Knobs, and the SELECT and BROWSE encoders                                 |
| Round           | 16 mm      | 4     | CUE and PLAY                                                              |
| Round           | 5 mm       | 2     | Centres of the jog wheels                                                 |
| Slot            | 2 x 60 mm  | 4     | Volume and tempo faders                                                   |
| Slot            | 2 x 45 mm  | 1     | Crossfader                                                                |

## 4. Cutting file

[Faceplate 48x28.6cm.dxf](Laser%20cut/Faceplate%2048x28.6cm.dxf) holds the same cut-outs as
vector shapes at full size, in millimetres. The outline is on the `BORDER` layer
and the holes are on `CUTOUTS`.

Before cutting, check that the imported drawing measures 480 x 286 mm, and test
the hole sizes with your real parts on a piece of scrap.
