# HoloHead

A talking hologram head for your desktop. HoloHead draws a glowing, contour-line head on a transparent, always-on-top, click-through overlay, and it moves its mouth and jaw to whatever audio your PC is playing. It was built for **VoiceAttack + Elite Dangerous** (a ship computer with a face), but it reacts to any sound that comes out of a Windows playback device, so it works with any text-to-speech, game or voice-pack.

- Windows only (WPF, .NET 8)
- No game injection, no overlay hooks: it is a normal transparent window, so use your game in **borderless / windowed** mode
- Click-through: it never steals mouse or keyboard input

## Features

- Head made of horizontal contour lines with a glowing rim, closed eyes, slim neck and sloping shoulders
- **Rigged heads** (blendshape mouth): jaw, lips, cheeks move as one surface
  - loudness opens the jaw
  - dull sounds ("oo") round the lips, bright sounds ("ee") spread them (estimated from the audio, this is not a real lip-sync)
- A rigged head (blendshape mouth) plus an OBJ head with a hand-made jaw; more rigged heads can be added as `.rig` files (see *Models and credits* below)
- Glowing eyes with their own colour and opacity
- Colour presets or free wireframe / glow colour, opacity, glow, line density, line style (contour or grid)
- Head angle, sideways tilt, up/down nod, optional swivel, optional head nod while talking
- Optional bust, projector rings, scan line, flicker, blink
- Reacts to the **playback device you choose** (loopback capture), so it can follow only the audio of your voice pack if you route it to its own device
- System-tray icon, all settings in a window, saved to `%AppData%\HoloHead\settings.json`

## Requirements

- Windows 10 / 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build (or the .NET 8 Desktop Runtime if you use a published build)

## Build and run

```powershell
git clone https://github.com/Diablodeduivel/HoloHead
cd HoloHead
dotnet run -c Release
```

Or publish a standalone folder:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
publish\HoloHead.exe
```

The model files (`Head.rig`, `HeadFbx.rig`, `Head.obj`) are copied next to the exe automatically. If a model file is missing, the app falls back to the next available head.

## First start

1. A hologram appears, plus an icon in the system tray.
2. Press **Ctrl+Alt+T** (or tray menu, *Test speech*) to play fake speech and see the mouth move without any real audio.
3. Press **Ctrl+Alt+H** (*Move / resize*) to drag and resize the hologram. Press it again to lock it. While locked it is click-through.
4. Open **Settings...** from the tray menu:
   - **Audio device**: pick the playback device that plays the voice you want to follow. The default is the Windows default device.
   - **Sensitivity**: if the mouth barely moves or is always wide open, change this.

## Using it with VoiceAttack

HoloHead listens to a playback device, so there is nothing to wire up inside VoiceAttack except choosing where the voice plays.

**Simple setup:** leave the Windows default output as the device, set it in HoloHead to the same device. The head also reacts to game sound and music, so lower *Sensitivity*, or use the next setup.

**Clean setup (only the voice moves the head):**

1. Install a virtual audio cable (for example VB-CABLE).
2. In VoiceAttack: *Options > General > Text-To-Speech output device* (and the playback device of your *Play a sound* actions) = the cable input.
3. In HoloHead *Settings > Audio device* choose the cable device. You can also start HoloHead with `HoloHead.exe --device "CABLE Input"`.
4. To hear the voice yourself, in the Windows sound settings enable *Listen to this device* on the cable output, or route it to your headset.

You can start HoloHead from a VoiceAttack command with *Other > Windows functions > Start a program*.

## Hotkeys

| Keys | Action |
|---|---|
| Ctrl+Alt+H | Move / resize mode on and off |
| Ctrl+Alt+T | Test speech on and off |
| Ctrl+Alt+Q | Quit |

## Settings overview

| Setting | What it does |
|---|---|
| Colour preset, wireframe colour, glowing lines colour | Look of the lines |
| Opacity, Glow | Overall see-through amount and glow strength |
| Mesh detail | Density of the contour lines (Low / Medium / High) |
| Line style | Soft contour lines or grid |
| Rigged head model | Choose between the `.rig` heads next to the exe |
| Glowing eyes, eye colour, eye opacity | Eye shape on the rigged head with its own colour |
| Head angle | Fixed turn when swivel is off |
| Head tilt / nod | Fixed sideways tilt and up/down angle |
| Jaw movement, lip shape amount | How far the mouth opens and how strongly the lips change shape |
| Head nods while talking | Off = only mouth and jaw move |
| Swivel head | Slow turn and sway |
| Neck and shoulders, projector rings, scan line, flicker, blink | Extras |
| Use head model (Head.obj), rigged head, android mouth panel, lip shapes, panel lines | Switch between the head types and their extras |

The settings file lives in `%AppData%\HoloHead\settings.json`. Delete it to reset everything.

## How it works

- **Audio:** WASAPI loopback capture (NAudio). Loudness (RMS) drives the jaw, and a cheap spectral brightness estimate drives the lip shape.
- **Contour lines:** the model is cut by horizontal planes once at start. Every triangle that crosses a plane gives one segment, the segments are chained into polylines, thinned, shaded (Lambert + rim light, back faces dimmed) and drawn with WPF geometry.
- **Rigged heads (`.rig`):** a compact binary file with the skin mesh and a set of mouth blendshapes (ARKit style: `jawOpen`, `mouthFunnel`, `mouthPucker`, `mouthStretch*`, `mouthSmile*`, ...). The contour points are cut at rest and moved by the blended shape deltas every frame. The file also holds the eyelid line used for the glowing eyes. The mouth interior and the teeth were removed on export, so you only see the lips and a dark gap.
- **Overlay:** a borderless, transparent WPF window with `WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, topmost.

### `.rig` file format (little-endian)

```
"RIG1"
int32 nShapes, then nShapes x (int32 length, UTF-8 name)
part 0 (skin), part 1 (teeth, may be empty):
	int32 nVerts, int32 nTris
	float32 pos[nVerts*3], float32 normal[nVerts*3], int32 tri[nTris*3]
	per shape: float32 scale, int16 delta[nVerts*3]   (delta = int16 * scale)
optional: "EYE1" + 18 x float32   (left eye outer/centre/inner point, then right eye)
```

Units are hologram units: crown of the head at y = 1.0, +z is the front.

## Models and credits (read this before you fork or redistribute)

The **code** is MIT (see `LICENSE`). The **head models are not covered by that licence**, they keep the licence of their original authors:

| File | Source | Licence |
|---|---|---|
| `Head.obj` | "Female Head 1. Base Mesh" by SherE 3d ([@danshere](https://sketchfab.com/danshere)) on [Sketchfab](https://sketchfab.com/3d-models/female-head-1-base-mesh-cd8fc972663c428c9b09f095243eb005) | [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/): attribution required, **non-commercial only**. The file in this repo was **modified** (reduced mesh, converted for HoloHead). |
| `Head.rig` | Converted from the free sample head by FaceNinja (faceninja.net) | "Credit is appreciated, not required": *Sample head by FaceNinja (faceninja.net)*. Modified: mouth interior and teeth removed, eyes closed, units and shapes converted. |
| `HeadFbx.rig` | "Olivia - woman head with blendshapes" on [Sketchfab](https://sketchfab.com/3d-models/olivia-woman-head-with-blendshapes-7b7341275b4b4b29b4ca4b82d43b5a7a) | Attribution via the link, per the licence shown on that page. Modified: mouth interior and teeth removed, eyes closed, converted to `.rig`. |

Because `Head.obj` is CC BY-NC, **do not sell HoloHead, bundle it in a paid product or monetise it** (for example behind a paywall) together with that file. If you want a commercial use, replace the head with one you have the rights to.

Credit line to keep in forks:

> Head models: "Female Head 1. Base Mesh" by SherE 3d (CC BY-NC 4.0, modified), sample head by FaceNinja (faceninja.net), "Olivia - woman head with blendshapes" (Sketchfab, link above, modified).

The settings window only lists rigged heads that are actually present next to the exe, so you can delete a `.rig` file you do not want to use or distribute.

### Making your own `.rig` file

The conversion scripts used for the two rigs are not part of this repository yet. In short: take a rigged head with ARKit-style blendshapes (glTF or FBX), delete the mouth interior and teeth, move/scale it so that the crown is at y = 1.0 and the mouth is about 1.58 units below it, and write the file in the format above. Contributions that add a converter script are welcome.

## Known limitations

- Windows only, borderless/windowed games only (exclusive fullscreen hides the overlay)
- The lip movement follows loudness and sound colour, it is not phoneme lip-sync
- A wireframe has no hidden-surface removal, so the inside of the mouth is not drawn on purpose
- First start with a rigged head takes a second or two while the lines are cut

## Contributing

Issues and pull requests are welcome, especially: a `.rig` converter, a VoiceAttack plugin, more heads, and Linux/macOS ports.

## Licence

Code: MIT. Models: see *Models and credits*.
