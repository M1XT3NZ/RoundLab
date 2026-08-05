# RoundLab

RoundLab is a desktop viewer for Counter-Strike 2 demos. Drop in a `.dem`, pick
a round, and scrub through it on the map without uploading the match anywhere.

The app is built for reviewing the details of a round: player movement, utility,
kills, bomb events, economy, and the timing between them. You can follow a
player, add notes to the timeline, and export the result when you are done.

## Getting started

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
The app runs on macOS, Windows, and Linux. From the repository root:

```bash
dotnet restore
dotnet run --project RoundLab.Desktop
```

To build everything without starting the app:

```bash
dotnet build
```

## How it works

Import a demo with the file picker or drag it onto the window. RoundLab parses
the file in the background and adds it to the local library. Imports are checked
by SHA-256 hash, so opening the same demo twice does not create a second copy.

From the match viewer you can:

- move between rounds and events
- play at speeds from 0.25× to 8×
- filter and follow players
- inspect kills, damage, grenades, and bomb events
- optionally try the experimental player POV
- add timestamped annotations
- export a `.roundlab` package or a PNG of the map

RoundLab does not alter the original demo.

## Player POV (work in progress)

POV is an experimental extra and is not needed for the main review workflow.
The tactical map contains the useful round information and is the view to use
for normal analysis. POV is still under development, so expect incomplete and
inaccurate geometry.

The current view is a reconstruction made from demo positions, view angles, and
the calibrated radar image. It can give a rough sense of player orientation,
but it is not the map rendered by the game and should not be relied on for exact
sight lines.

`PovWorldMesh` turns the radar into a lightweight scene. The radar becomes the
floor, while alpha boundaries and strong image edges are sampled into simple
wall geometry. When radar pixels are unavailable, the renderer uses a plain map
perimeter instead. This keeps playback fast and portable, with the trade-off
that fine map geometry will not be exact.

## Controls

| Input | Action |
| --- | --- |
| <kbd>Space</kbd> | Play or pause |
| <kbd>Left</kbd> / <kbd>Right</kbd> | Seek backward or forward |
| <kbd>Shift</kbd> + <kbd>Left</kbd> / <kbd>Right</kbd> | Previous or next event |
| <kbd>Up</kbd> / <kbd>Down</kbd> | Previous or next round |
| <kbd>1</kbd>–<kbd>6</kbd> | Playback speed from 0.25× to 8× |
| Mouse wheel | Zoom the tactical map |
| <kbd>F</kbd> | Fit the map to the window |

## Maps

RoundLab includes radar images, map icons, and overview calibration data for the
competitive map pool. Maps with stacked play areas—Nuke, Vertigo, and Train—also
include their lower radar.

You can add another radar from the **Calibration** page. Calibration maps image
coordinates to world coordinates so that player positions line up correctly.

The bundled map files come from
[MurkyYT/cs2-map-icons](https://github.com/MurkyYT/cs2-map-icons). The game assets
belong to Valve Corporation.

## Local files

Processed matches and settings live in the platform's local application-data
directory, inside a `RoundLab` folder. This includes the SQLite library,
processed match JSON, compressed position data, map definitions, and logs.

Demo files are not committed to this repository. For the optional parser
integration test, put a demo at:

```text
RoundLab.Tests/TestData/sample.dem
```

## Tests

```bash
dotnet test
```

Most tests run with included fixtures. The parser integration test only runs
when `sample.dem` is present.

## Releases

Releases are built by GitHub Actions. Push a semantic-version tag to run the
tests, build the desktop app for each supported platform, and create a GitHub
release with generated notes and checksums:

```bash
git tag v0.1.0
git push origin v0.1.0
```

The release contains archives for Windows x64, Linux x64, macOS Intel, and
macOS Apple Silicon. These are framework-dependent builds, so the
[.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) must be
installed. Keeping the runtime out of the archives makes the downloads much
smaller.

## Repository layout

```text
RoundLab.Desktop/        Avalonia UI, tactical map, timeline, and POV renderer
RoundLab.Application/    Import, playback, analysis, recording, and export
RoundLab.Domain/         Shared match models, map types, and enums
RoundLab.Infrastructure/ SQLite persistence, storage, settings, and map files
RoundLab.DemoParser/     CS2 demo parser adapter
RoundLab.Tests/          Unit tests and optional demo integration test
```
