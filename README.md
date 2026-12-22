# KiCadRender
![Build](https://github.com/TobiasNetzer/KiCadRender/actions/workflows/dotnet.yml/badge.svg)
![License](https://img.shields.io/github/license/TobiasNetzer/KiCadRender)
![GitHub release](https://img.shields.io/github/v/release/TobiasNetzer/KiCadRender)

![KiCadRender with an isometric render of a KiCad demo board](docs/Screenshot.png)

KiCadRender is a desktop app for rendering KiCad boards to images. It is a front end for `kicad-cli pcb render`: set up
the camera, lighting and image size, check the result in a live preview and export it as PNG or JPEG.
Built with **Avalonia UI** and **.NET**, it runs on Windows, Linux and macOS.

## Features

- **Live preview** that updates as you change settings
- **Camera**: side, rotation, pan, zoom and perspective
- **Image**: exact output size in pixels, quality, transparent or opaque background, floor with shadows
- **Board colours** from KiCad's plot settings, the PCB editor, a 3D viewer appearance preset or the board stackup
- **Custom lighting** for top, bottom, sides and camera
- **Presets**: three built in, save your own
- **Batch export** of standard views (top, bottom, front, back, left, right, isometric) in one go
- **Command line**: copy the matching `kicad-cli` command, e.g. for a script or CI

## Requirements

- [KiCad](https://www.kicad.org/download/) 9 or later. KiCadRender finds `kicad-cli` in the default install
  locations and on `PATH`; otherwise choose it under **KiCad CLI** in the app.
- [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0). The Windows installer offers to open
  the download page if it is missing.

## Installation

Download the latest version from [Releases](https://github.com/TobiasNetzer/KiCadRender/releases):

| File | |
| --- | --- |
| `KiCadRender-setup-<version>.exe` | Windows installer |
| `KiCadRender-win-<version>.zip` | Windows, portable: unzip and run `KiCadRender.exe` |
| `KiCadRender-linux-<version>.tar.gz` | Linux: unpack and run `./KiCadRender` |

The installer is not code-signed, so Windows SmartScreen may warn about an unknown publisher. Click **More info** and
then **Run anyway**.

On Linux, a KiCad installed through Flatpak is not found automatically. Install KiCad from your distribution or the
KiCad PPA instead.

## Usage

1. Open a `.kicad_pcb` file with **Open board…**, by dropping it on the window, or on the command line:
   `KiCadRender path/to/board.kicad_pcb`.
2. Pick a preset or adjust the settings; the preview follows.
3. Click **Export image…**, or select views under **Batch export** and click **Export selected views…**.

Settings and presets are stored in `%AppData%\KiCadRender` on Windows and `~/.config/KiCadRender` on Linux.

## Building

```
dotnet build KiCadRender.slnx
dotnet run --project src/KiCadRender
```

Most tests render a KiCad demo board with the real `kicad-cli`, so KiCad with its demo projects must be installed:

```
dotnet test KiCadRender.slnx
```

To run only the tests that do not need KiCad, as CI does, add `--filter "Category!=RequiresKiCad"`.