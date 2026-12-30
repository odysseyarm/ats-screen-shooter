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

### Releases

The [Release workflow](.github/workflows/release.yml) tests the game and builds it for Windows and Linux on every pull request. To publish a version:

1. Set `bundleVersion` in `ProjectSettings/ProjectSettings.asset` and merge it to `main`.
2. Push the tag `v<bundleVersion>`, such as `v5.1.2`, on that commit. The workflow publishes both zip files as a GitHub release.
3. Update the entry of the game in Odyssey's [games list](https://github.com/odysseyarm/odyssey/blob/master/docs/development/releases.md), so that Odyssey Desktop offers the new version.

Unity signs in with the repository secrets `UNITY_EMAIL` and `UNITY_PASSWORD`. The account needs a password of its own, not a Google or Apple login, and two-factor authentication must be off. If a job was cancelled and the next one finds no free seat, release the old seat at [id.unity.com](https://id.unity.com).

### Linux graphics API

As of Unity 6000.7.1f1, the Linux Editor leaks memory on Vulkan. Start it with `-force-glcore` to use OpenGL instead. In Unity Hub, add this to the command line arguments of the project.

Linux builds of the game try OpenGL before Vulkan, because a Vulkan build quit by itself on a Linux desktop.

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
- `View/Eye`: the point True size draws from, and how it rests and glides.
- `View/OpenOnDisplay`: moves the window to the monitor named at launch.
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

The scene is drawn as seen through the real screen from the player's eye, taken to be 0.6 m behind the sights on the sight line. A target at 7 yd has the size of a real one at 7 yd from the sights. A qualification target nearer than the screen is held just behind it. Turning the gun to aim elsewhere leaves the view still. The view rests while the eye stays within 4 cm per meter to the screen, then glides after it. It moves only while the aim is on the screen or within half a screen of it, returns to the center 5 seconds after the aim leaves, and holds still in the middle for two or more trackers. The screen must be calibrated in Odyssey. With Odyssey Desktop 0.7.5 or older, the view and the tracers follow the tracker's own direction and ignore its zero.

### Zeroing

Zero moves a tracker's aim to the center of the screen and keeps its sight offset. A zero is lost when Odyssey Desktop closes unless it is saved with Save zero. Undo zero returns to the saved zero. With Odyssey Desktop 0.7.5 or older, Zero replaces the sight offset with the default one, and Undo zero removes the zero until Odyssey Desktop restarts.

### Screens

The game plays on one calibrated screen and treats a tracker aimed at another screen as not aimed at the screen. It takes the screen from the `--odyssey-screen <id>` argument (0 to 5). Without the argument it takes the screen chosen before or the only calibrated one, and asks the player when it has neither. It stays on a screen for as long as that screen is calibrated. The `--odyssey-display <name>` argument opens the window on the monitor with that connector name (Linux) or GDI device name (Windows).

## Development tips

- Input actions are defined in `Assets/Input Actions/AppControls.inputactions`.
- Scenes are configured in `ProjectSettings/EditorBuildSettings.asset`.
- The period key fires a test shot without hardware.
- `Assets/Tests` covers the projection, the coordinate conversions, the tracer path, the shot timing, the screen selection and the shot filtering. The "Run Unity tests" command runs them.
- The outdoor terrain, its textures and the sky are in `Assets/Terrain`. The textures and the sky are CC0 assets from Poly Haven.
- To test with simulated trackers, run a hub built with the `sim` feature with `--sim --no-discovery --temp-config`.
