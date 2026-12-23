# ATS Screen Shooter

ATS Screen Shooter is a shooting range simulator for Odyssey trackers. It has an indoor and an outdoor range, with qualification and reactive targets.

## Common Development Commands

### Unity Editor Operations

Run these commands from the project folder. `Unity` stands for the Editor executable of the version in `ProjectSettings/ProjectVersion.txt`.

```bash
# Open the project
Unity -projectPath .

# Build for Windows standalone
Unity -batchmode -nographics -quit -projectPath . -buildWindows64Player Builds/ATS.exe

# Run Unity tests
Unity -batchmode -nographics -runTests -projectPath . -testResults results.xml -testPlatform EditMode
```

### Linux Editor graphics API

As of Unity 6000.7.1f1, the Linux Editor leaks memory on Vulkan. Start it with `-force-glcore` to use OpenGL instead. In Unity Hub, add this to the command line arguments of the project.

### Visual Studio Project Management
```bash
# Regenerate Visual Studio solution files (if .csproj files are missing)
Unity -batchmode -quit -projectPath . -executeMethod UnityEditor.SyncVS.SyncSolution
```

### Version Control
```bash
# Git LFS is used for binary assets (images, models, audio)
git lfs pull

# Check LFS tracked files
git lfs ls-files
```

## Architecture Overview

### Scripts

Scripts are in `Assets/Scripts`, grouped by what they are about:

- `Hub/HubConnection`: connects to the Odyssey hub, reconnects when it stops, and raises its events on the main thread.
- `Hub/OdysseySpace`: pure conversions from Odyssey's coordinates to Unity's.
- `Shooters/Shooters` and `Shooters/Shooter`: every connected tracker, its aim, its position and its crosshair.
- `Shooters/BulletHoles`: casts a ray for each `Shooters/Shot` and marks what it hits.
- `Shooters/Tracers`: draws the flight of each shot.
- `Shooters/Flashlights`: gives every tracker its own light at night.
- `View/WindowCamera` and `View/ScreenWindow`: the camera, and the off-axis projection behind True size.
- `Range/`: the outdoor targets, target modes and day or night lighting.
- `UI/RangeHud`: all on-screen controls. Each button and its key run the same command.

### Data flow

1. **Tracking**: `HubConnection.Tracked` updates a `Shooter`. `WindowCamera`, `Flashlights` and the crosshairs read it each frame.
2. **Shots**: `HubConnection.Fired` finds the tracking event at the time of the shot in the `TrackingHistory`. `Shooters.Fired` passes the `Shot` to `BulletHoles`, which finds what it hits and starts its tracer.
3. **Controls**: `RangeHud` runs a command, then redraws its state from the objects that own it.

### Shooter colors

`Shooters` gives every tracker the color of its slot. The crosshair, the bullet holes, the tracers and the number in the tracker list use it.

### Tracers

In True size, a tracer starts below and behind the sights, taken from the `AimPose` of the shot. In the normal view it starts below the picture, on the side where the shooter stands. It bends onto the line that scored, passes the real screen at the aimpoint and then follows that line to what the shot hit.

### True size

The camera moves to where the sight line of the first tracker that sees the screen starts, and the scene is drawn as seen through the real screen. A target at 7 yd has the size of a real one at 7 yd. The screen must be calibrated in Odyssey.

## Development tips

- Input actions are defined in `Assets/Input Actions/AppControls.inputactions`.
- Scenes are configured in `ProjectSettings/EditorBuildSettings.asset`.
- The period key fires a test shot without hardware.
- `Assets/Tests` covers the projection, the coordinate conversions, the tracer path and the shot timing. The "Run Unity tests" command runs them.
- The outdoor terrain, its textures and the sky are in `Assets/Terrain`. The textures and the sky are CC0 assets from Poly Haven.
- To test with simulated trackers, run a hub built with the `sim` feature with `--sim --no-discovery --temp-config`.
