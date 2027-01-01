(Showcase Video soon)
# OVR Space Control
<div align="center">
    <img src="screenshot-main.png" width="500px">
</div>

⚠️Disclaimer⚠️: This app was created with the help of Claude. 
If you don't like vibe coded programs, don't use it. Please report any bugs you find, and feel free to suggest new features.
<br/>
<br/>
<br/>
This project started with a simple idea: creating a playspace teleporter that I could use in VRChat. However, it quickly grew into something much bigger!<br>
any issues? contact me on [Discord](https://discord.com/users/687223692664504350)<br>

Here are the features currently available:

> **Note:** In VRChat, Full-Body Tracking (FBT) is recommended for most features.<br>
> Use GoGo Loco's lock position feature to go through walls with your body.

---
### Gimmicks

- Australian Mode <br>
  You set the ceiling height and then when you activate it from the wrist menu it will turn you upside down and you will fall to the ceiling.
  - Ceiling height
  - Gravity
  - Flip time
  - Gravity delay
  - Invert left/right
- Spiderman Mode <br>
  Lets you place up to 4 walls. You activate it from the wrist menu and start on the floor (you can also place the walls while it is on). Touch a wall, or press Next wall on the wrist menu, and gravity will adjust to that wall. In VRChat it works best when you lock your avatar with GoGo Loco.
  - Place Walls
  - Ceiling height
  - Flip time
  - Gravity delay
  - Wall walk (adjusts stick direction)
  - Lock Sticks
  - Walk speed
- Rubber Band <br>
  Anchors you where you are when you turn it on. Drag yourself away with Action, let go and the band pulls you back, with a swing past the anchor if you like. Reset sets a new anchor.
  - Springiness
  - Band strength
  - Movement resistance
  - Rotation resistance
  - Gravity
  - Floor collision
  - Drag multiplier
  - Acceleration strength
  - 3D mode (dragging also turns you, like 3D Space Drag)
  - Return rotation (off: the band does not turn you back)
- Direct Walk <br>
  Lets you walk/turn just in the playspace. You can, for example, freely move in the SteamVR environment. When you lock your avatar in VRChat with GoGo Loco, you can just walk through walls.
  - Walk speed
  - Turn speed
  - Lock sticks
- Idle Bobbing 
  - Bobbing intensity (now 1 to 1000 cm)
  - Bobbing time (now 0.1 to 100 seconds)
- Smooth Reset <br>
  Flies you back to where you started, like a plane coming in to land, and turns you around on the way. Works in Space Drag, 3D Space Drag, Flight Mode and with Rubber Band on, not while another gimmick is on.
  - Override Reset button (the Reset button on your controller flies you back too)
  - Return speed
  - Acceleration
  - Turn smoothness
  - Max flight time
- Reset Offset <br>
  Reset and Smooth Reset bring you to a set height instead of the floor. Save up to 4 offsets and pick one with the Offset button on the wrist menu.
  - Offset 1 to 4 (a number below 0 puts you under your start)
  - Advanced: X, Height, Z, Yaw, Pitch and Roll for every offset
  - Offset from center or headset
- Snap Roll <br>
  Rotates you by 45° or 90° per press of a wrist menu button. Works in every mode, but not while a gimmick is on. Two +90° presses forward turn you upside down.
  - Direction (Forward / back, Sideways or Turn)
  - Direction from center or headset
  - Rotation point (Headset, Right/Left Controller or a tracker)
  - Offset down (roll around your waist or your feet)
  - Rotation smooth/instant
  - Roll time
  - Delay <br>
- Freeze **[new]** <br>
  Keeps your headset at the same spot. Walking in your real room does not move you in VR. Crouching and jumping still work, and you can look around.
  - Freeze height (also pins your height, so you can sit and stay standing in VR)
  - Freeze trackers (holds your trackers' place too)
- Swing **[new]** <br>
  Hangs you under a fixed point straight above your head, like a swing. A 3D rope shows it. Each Boost press gives one push. Hold Reset to brake with your feet.
  - Pivot height
  - Boost strength
  - Brake strength
  - Direction from (Headset or Center)
  - Kick to push (with foot trackers, kick forward while you swing forward)<br>


### Space Drag

Offers a wide range of customization options, more than most other apps.

- Drag Multiplier
- Acceleration Strength
- Lock Height
- Gravity
- Movement Resistance (set to below `100%` to keep moving after releasing the drag key)
- Use Rotation
- Floor Bounce
- Floor Offset
- Ceiling Bounce
- Ceiling Height
- Place Walls (to bounce off)
- Edit Walls (point at a wall and press Boost to remove it, or add a new one)
- Show Boundaries (displays walls, ceiling, and floor)

### 3D Space Drag

In my opinion, this is one of the most fun features!
It allows you to move and rotate freely in 3D space. The rotation anchor is your controller, making it possible to float around as if you were in space with zero gravity.
This feature requires the optional SteamVR driver, which can be installed from the Settings tab.<br>

- Drag Multiplier
- Acceleration Strength
- Gravity
- Movement Resistance (set to below `100%` to keep moving after releasing the drag key)
- Rotation Resistance
- Floor Bounce
- Floor Offset
- Ceiling Bounce
- Ceiling Height
- Place Walls (to bounce off)
- Edit Walls (point at a wall and press Boost to remove it, or add a new one)
- Show Boundaries (displays walls, ceiling, and floor)



### Flight Mode<br>
Lets you fly around in two movement types.<br>

- Speed 
- Top speed
- Added accel.
- Gravity
- Movement resistance
- Rotation smoothing
- Fly direction (Right/Left Controller or Headset)
- Direct flight
- Controller pitch offset
- Controller Yaw offset
- 3D Flight
- Boost Speed <br>
  

### Teleport

Allows you to teleport to a selected location using a visible pointer.
Space Turn is enabled by default. This ensures that when teleporting over long distances, turning your body won't cause you to be reset outside of the world's boundaries.<br>
- Turn speed (Space Turn)
- Space Turn on/off
- Movement type teleport/smooth
    - Travel time

### Circle Teleport

Automatically teleports you around a circular path while always keeping you facing the center.
Available settings:

- Radius
- Points
- Interval
- Point Order (Sequential or Random)
- Movement type teleport/smooth
    - Travel time

### Sweep Teleport

Allows you to teleport across an area in a line or grid pattern. You can sweep horizontally, vertically, or in both directions.
Available settings:

- Width
- Rows
- Points per Row
- Row Gap
- Interval
- Point Order (Sequential or Random)
- Row Direction
- Movement type teleport/smooth
    - Travel time

### Custom Pattern
Create your own custom teleportation patterns to suit your needs. <br>
Now saves rotation yaw and roll correctly. <br>
- Record pattern
- Use Space Drag, 3D Space Drag or No drag
- Lock drag height
- Save rotation
- Save height<br>

**When you have created a custom pattern, you have the following options:**
- Rename Pattern
- Delete Pattern
- Interval (ms)
- Repeat pattern
- Point order
- Teleport or Smooth Transition
- Edit points
    - Edit every saved point to your liking. If you add a time, it only applies when using Smooth Transition mode. A dash disables the value.<br>


### Settings

- Old settings files are converted to the new version automatically. The old file is kept as a copy.
- Debug option for troubleshooting. A crash is also written to `logs\crash.log` next to the exe.
- Install/uninstall Driver (Driver install is automatic now)
- Startup options
    - Start with SteamVR
    - Close to tray
    - Minimize to tray
    - Start minimized
- Wrist Menu settings
    - Wrist menu off/left/right controller
    - Wrist overlay Size (also scalable with controller)
    - Wrist overlay Transparency
    - Hide Wrist overlay at angle
    - Wrist overlay transparency on hover
    - Wrist overlay selected outline always visible
    - Wrist overlay button background on/off
    - Show time / Show coordinates: a thin bar above the wrist menu
    - Wrist menu layout Editor.
      - Complete control on what features you want to have and where.
      - Upright button: turns a tilt from 3D Space Drag or Flight back upright
      - Smooth reset, Offset, Rubber band and Roll (+45°, −45°, +90°, −90°) buttons, Freeze and Swing buttons
- VR display and controls
    - Show offset coordinates in app
    - Flight direction line off/length
    - Show play space center
    - Accent color. You can also set transparency for center and flight line.
      - Two colors: selected buttons fade from Color 1 to Color 2. You can type a hex code like `#FF8800`.
      - Animated: the colored patterns move slowly. Speed sets how fast.
      - Scale with distance: the center marker grows when you are far away.
    - Space Drag rotation pivot. Best is headset to reduce motion sickness. You can also choose VR trackers.

 

### Bugs
If you have any issues, let me know and I will try to fix them. I was only able to test with my Quest Pro over Virtual Desktop and Steam Link. I use Vive Ultimate trackers, but other trackers should also work.
I do not know if other headsets will have issues with 3D Space Drag.

# Confirmed Working 

### Headsets:
- **Quest Pro** with Virtual Desktop and Steam Link
- **Bigscreen Beyond**
- **Pico 4** with Virtual Desktop<br>

### Controllers:
- **Quest Pro Controllers**
- **Valve Knuckles**<br>

### Trackers:
- **Vive Ultimate**
- **Vive 3.0**<br>

### Other tools:
- **[AmplifiedFrames](https://github.com/hellcat-M18/AmplifiedFrames)** (since V1.6.1). Other tools that wrap the headset in the same way should also work.<br>

<br>


# Download

Get `OVR-Space-Control-Portable-win-x64.zip` from [Releases](https://github.com/StriK3FoRC3/OVR-Space-Control/releases) and extract it.

- Windows x64 and SteamVR are needed.
- Nothing else has to be installed: .NET is built into the exe.

**Updating:** close the app and SteamVR, then overwrite the old files with the new ones. Keep your `settings.json`, the app converts it by itself. Start SteamVR again so it loads the new driver. If you use a new folder instead, press **Settings > Repair driver** and restart SteamVR.

# Quick Start

OVR Space Control moves your SteamVR play space. Drag it, fly with it or teleport it, so you can go where your room does not reach.

### 1. Setup

1. Extract the ZIP. Keep the folder writable: settings are saved next to the exe.
2. Run `OVR Space Control.exe` **before you start SteamVR**. On its first start the app installs its SteamVR driver.
3. Start SteamVR. The driver loads and the app connects by itself.
4. **SteamVR connected** at the bottom of the panel means it worked.

Was SteamVR already running? Then restart SteamVR once so the driver loads.

The driver is needed for pitch and roll in 3D Space Drag, for Australian Mode, Spiderman Mode, Rubber Band, Snap Roll, Freeze and Swing. If it is missing, press **Settings > Repair driver** and restart SteamVR.

**Uninstall driver** removes it. The app will not install it again as long as the settings file is not deleted.

### 2. Controls

Three bindings run everything. The top right of the panel shows which button each one is.

| Binding | Default (Touch controllers) | What it does |
| --- | --- | --- |
| **Action** | Right stick click | Hold or press to use the current mode |
| **Reset** | Left stick click | Puts the play space back |
| **Boost** | Right trigger | Faster in Flight Mode |

- Change them with **Controller bindings** (bottom left).
- Use the panel on the desktop, or in VR: open the SteamVR dashboard and choose **OVR Space Control**.
- **Close the dashboard before you move.**

### 3. Modes (top tabs)

| Mode | How to use it |
| --- | --- |
| **Space Drag** | Hold Action and pull with your controller. Release to let go. |
| **3D Space Drag** | Like Space Drag, and rotating the controller turns, tilts or rolls the view. |
| **Flight Mode** | Hold Action to fly. Tilt left or right to turn. Aim up to climb, down to dive. Hold Boost to go faster. |
| **Teleport** | Hold Action, aim at the floor, release when the ring lights up. Red means you cannot jump there. |

- Each tab has an on/off button and a **Reset play space** button.
- The list on the left of the Teleport tab switches between **Single Teleport**, **Circle Teleport**, **Sweep Teleport** and **Custom Patterns** (record your own jumps).
- **Space Turn** (Teleport tab): after a teleport it turns you in your play space instead of in-game, so a reset does not put your play space into a wall. Press Action to teleport again, or Reset to give control back to the game.
- After you let go in a drag or flight mode you glide. **Gravity** and **Movement resistance** shape the glide.

### 4. Placing walls

Walls stop you in Space Drag and 3D Space Drag, and Spiderman Mode lets you stand on them. You can place up to 4.

1. Open the **Space Drag** or **3D Space Drag** tab and press **Place walls**. The same button is on the Spiderman page in **Gimmicks** and can be put on the wrist menu.
2. A laser and a wall preview appear. Aim at the floor where the wall should stand.
3. The wall stands upright on that spot. It is at a right angle to where your controller points, and it faces you.
4. Press **Action** to place it. Repeat for the next wall.
5. After the 4th wall, placing ends by itself.

Good to know:

- **Move while placing:** point away from the floor and hold Action. This drags you like Space Drag.
- **Fewer than 4 walls:** press **Reset** to finish early. Your walls stay. Reset does not reset the play space here.
- **Cancel** (the same button while placing) removes the walls you placed so far.
- **Boost** while placing takes away the last wall.
- **Edit walls** (the same button afterwards): point at a wall, it turns red, and press **Boost** to remove it. **Action** on the floor adds a wall. **Reset** finishes.
- **Remove walls** (the same button while editing) deletes all walls.
- **Show boundaries** draws grids on the walls.
- Walls are saved and are shared by Space Drag and Spiderman Mode.

### 5. Wrist menu

A small menu on your wrist. It switches modes without the dashboard.

1. Open **Settings > Wrist menu settings > Customize**.
2. Set **Wrist menu** to **Left controller** or **Right controller**.
3. Press **Edit layout** and drag items from the list onto the grid.
4. In VR, point at the menu with your other hand and pull the trigger.

- **Show time** and **Show coordinates** (same settings page) add a thin bar above the menu.
- **Upright** (add it in **Edit layout**) turns a tilt from 3D Space Drag or Flight back upright. Your view stays in place.
- **Smooth reset**, **Offset**, **Rubber band** and the four Roll buttons, and the **Freeze** and **Swing** buttons are not on the menu at first. Add them in **Edit layout** too.

### 6. Gimmicks

Gimmicks are special modes. **You turn them on and off only with their wrist menu button.** The Gimmicks tab only holds their settings.

| Gimmick | What it does |
| --- | --- |
| **Australian Mode** | Flips you upside down. Gravity then pulls you to the ceiling, where you stand. |
| **Spiderman Mode** | You start on the floor, also with no walls: place them while it is on. Walk into a wall or the ceiling, or press **Next wall**, to stand on it. |
| **Rubber Band** | Anchors you where you are. Hold Action to drag away, let go and the band pulls you back. If you are tilted, it turns you upright first. |
| **Direct Walk** | The left stick walks, the right stick turns. It moves your play space, so it works in every game. Action does nothing while it is on. |
| **Idle Bobbing** | Lets you float up and down slightly, just like people who can fly in cartoons and anime. Works with every mode and gimmick. |
| **Freeze** | Keeps your headset in the same spot, so walking in your room does not move you in VR. Crouching, jumping and looking around still work. Needs the SteamVR driver. |
| **Swing** | Hangs you under a fixed point above your head, like a swing. Each **Boost** press gives one push. Hold **Reset** to brake. **Kick to push** uses your foot trackers. Needs the SteamVR driver. |

- While a gimmick is on, it overrides the other movement features.
- Turning it off restores everything. Choosing a mode tab also ends it.

The Gimmicks tab also has three helpers. There is nothing to switch on, you just press their wrist menu button:

| Helper | What it does |
| --- | --- |
| **Smooth Reset** | Flies you back to your start. Press Reset again to land at once, or Action to stop where you are. It does not work in the teleport modes or while a gimmick other than Rubber Band is on. |
| **Reset Offset** | The **Offset** button picks one of your saved offsets. The next Reset or Smooth Reset brings you there. Picking one does not move you yet. It has no effect in Australian and Spiderman Mode. |
| **Snap Roll** | The **+45°**, **−45°**, **+90°** and **−90°** buttons rotate you. Presses add up. Reset or **Upright** puts you level again. They do not work while a gimmick is on. |

### Tips

- Press a number between **-** and **+** three times quickly to reset it to its default.
- Hold **+** or **-** to change a value faster.
- Press the logo to open the Info page with more help.
- In VRChat you can use GoGo Loco to lock your position. Then you can move through walls with your avatar (FBT required).
- Use only one play-space mover at a time.
- Games must follow SteamVR's standing tracking origin to move with you.
- 3D Space Drag and Flight Mode can cause motion sickness. Start slowly.

---

# Building from source

### Requirements

- Windows x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- For the SteamVR driver: Visual Studio with the **Desktop development with C++** workload and CMake

### Build

Run this from the repository folder. It builds the portable release (one exe with .NET built in) into `Build`:

```powershell
dotnet publish .\OVRSpaceControl.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o .\Build
```

For a small build that needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed, use this instead:

```powershell
dotnet publish .\OVRSpaceControl.csproj -c Release --no-self-contained -o .\Build
```

The project also builds the native SteamVR driver (`NativeDriver`) with CMake, runs its pose tests and copies `driver_OVRSpaceControl.dll` into `SteamVR\driver\bin\win64`.

To build only the app without the C++ toolchain, add `-p:SkipNativeDriver=true`. The app runs, but 3D Space Drag, Australian Mode, Spiderman Mode, Rubber Band, Snap Roll, Freeze and Swing need the driver.

**After changing the driver, restart SteamVR** so it loads the new DLL.

To build the driver by hand, use an x64 Visual Studio Developer Command Prompt:

```bat
cmake -S NativeDriver -B "%TEMP%\OVRSpaceControlNative" -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build "%TEMP%\OVRSpaceControlNative"
"%TEMP%\OVRSpaceControlNative\pose_tests.exe"
if not exist "SteamVR\driver\bin\win64" mkdir "SteamVR\driver\bin\win64"
copy /Y "%TEMP%\OVRSpaceControlNative\driver_OVRSpaceControl.dll" "SteamVR\driver\bin\win64\"
```

### Self-test and previews

The tests are built into the app:

```powershell
$report = Join-Path $env:TEMP 'ovr-space-control-test.txt'
Start-Process '.\Build\OVR Space Control.exe' -ArgumentList @('--self-test', ('"' + $report + '"')) -Wait
Get-Content -LiteralPath $report
```

- `--self-test <file>` checks movement math, boundaries, gimmicks, settings and panel hit areas. The file ends with "checks passed" when all is fine.
- `--preview-ui <folder>` renders the desktop, dashboard and wrist menu screens to PNG without SteamVR.
- `--probe <file>` checks SteamVR, action setup and calibration without moving you. Close the app first.
- `--bench-ui <file>` times how fast the moving patterns are drawn, offline. It does not use SteamVR or your settings.

### Project layout

| Folder | What is in it |
| --- | --- |
| `src/App` | Program entry, settings, logging, Info page texts |
| `src/MainWindow` | App window, tray, per-frame logic, modes and gimmicks |
| `src/UI` | Panel drawing, layout, hit testing, wrist menu |
| `src/Core` | Play-space math and patterns (no OpenVR) |
| `src/OpenVR` | OpenVR interop, overlays, driver channel |
| `src/SelfTests` | Built-in self-tests and UI previews |
| `NativeDriver` | C++ SteamVR driver and its pose tests |
| `SteamVR` | Driver manifest, default bindings, icons |

[CODEMAP.md](CODEMAP.md) lists every source file with a one-line description.

# Developer note: SteamVR dashboard rendering

The VR dashboard used to flash during value changes and sometimes showed the previous click's value. This combination fixed it in the headset:

1. **Redraw when the pointer moves.** Read SteamVR mouse-move events with button events, draw the cursor and hover highlight into the frame, and coalesce input into one redraw per tick.
2. **Alternate two shared Direct3D 11 textures.** Write the full BGRA frame to the back texture, wait on a `D3D11_QUERY_EVENT`, then submit with `IVROverlay::SetOverlayTexture`. `SetOverlayRaw` stays as a fallback.
3. **Submit changed frames only.** Skip frames identical to the last submission.

See `src/UI/DashboardTexture.cs`, `src/OpenVR/OpenVr.Dashboard.cs` and `src/UI/InterfaceStyle.cs`.

# License

OVR Space Control is released under the [PolyForm Noncommercial License 1.0.0](LICENSE.txt).

Third-party code: [MinHook](NativeDriver/vendor/minhook/LICENSE.txt) (BSD 2-Clause) and the [OpenVR](NativeDriver/vendor/openvr/LICENSE) driver header (BSD 3-Clause).

# References

- https://github.com/ValveSoftware/openvr/blob/master/headers/openvr_capi.h
- https://github.com/ValveSoftware/openvr/wiki/SteamVR-Input
- https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayTexture
