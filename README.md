

(Showcase Video soon)
# OVR Space Control
<div align="center">
    <img src="Screenshot1.png" width="500px">
</div>

⚠️Disclaimer⚠️: This app was created with the help of Claude. 
If you don't like vibe coded programs, don't use it. Please report any bugs you find, and feel free to suggest new features.
<br/>
<br/>
<br/>
This project started with a simple idea: creating a playspace teleporter that I could use in VRChat. However, it quickly grew into something much bigger!

Here are the features currently available:

> **Note:** Full-Body Tracking (FBT) is required for most features.<br>
> Use GOGO LOCOs Lock Position Feature to go through Walls with your body

---

### Space Drag

Offers a wide range of customization options, more than most other apps.

- Drag Multiplier
- Acceleration Strength
- Lock Height
- Gravity
- Movement Resistance (set to below `100%` to keep moving after releasing the drag key)
- Enable Space Rotation
- Floor Bounce
- Floor Offset
- Ceiling Bounce
- Ceiling Height
- Place Walls (to bounce off)
- Show Boundaries (displays walls, ceiling, and floor)
- idle hover bobbing **[new]**
- bobbing intensity **[new]**<br>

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
- Show Boundaries (displays walls, ceiling, and floor)
- idle hover bobbing **[new]**
- bobbing intensity **[new]**<br>


### Flight Mode<br>
Lets you Fly around in two movement types.<br>

- Speed **[reworked]**
- Top speed
- Added accel. **[reworked]**
- Gravity
- Movement resistance
- Rotation smoothing
- Fly direction (Right/left Controller or Headset)
- Direct flight
- Controller pitch offset
- Controller Yaw offset
- idle hover bobbing
- bobbing intensity
- 3D Flight **[new]**
- Boost Speed **[new]**<br>
  

### Teleport

Allows you to teleport to a selected location using a visible pointer.
Space Turn is enabled by default. This ensures that when teleporting over long distances, turning your body won't cause you to be reset outside of the world's boundaries.<br>
- Space Turn multiplier
- Spaceturn on/off
- Movement type teleport/smooth
    - Travel time

### Circle Teleport

Automatically teleports you around a circular path while always keeping you facing the center.
Available settings:

- Radius
- Teleport Points
- Teleport Interval
- Point Order (Sequential or Random)
- Movement type teleport/smooth
    - Travel time

### Sweep Teleport

Allows you to teleport across an area in a line or grid pattern. You can sweep horizontally, vertically, or in both directions.
Available settings:

- Pattern Width
- Pattern Rows
- Teleport Points per Row
- Row Gap
- Teleport Interval
- Point Order (Sequential or Random)
- Row Direction
- Movement type teleport/smooth
    - Travel time

### Custom Pattern
Create your own custom teleportation patterns to suit your needs. <br>
Saves now rotation Yaw and Roll correctly <br>
- Record pattern
- Use space drag or 3D Space Drag
- Lock Space Drag height
- Save rotation
- Save height<br>

## When you created a custom pattern you have the following options<br>
- Rename Pattern
- Delete Pattern
- Interval (ms)
- Repeat pattern
- point order
- Teleport or Smooth Transition
- Edit points
    - Edit every saved point to your liking, if you add a time it only applies when using Smooth Transition mode. a dash disables the value.<br>



### Settings

- Debug option for troubleshooting.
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
    - Wrist overlay button background on/off **[new]**
    - Wrist menu layout Editor. 
      - complete control on what features you want to have and where. 
- VR display and controls
    - show offset coordinates
    - Flight direction line off/length
    - Play Space center Marker
    - Accent color, can also set transparency for center and flight line.
    - Space Drag rotation pivot. best is headset to reduce motion sickness. you can also choose VR trackers

 

### Bugs
if you have any issues let me know and i will try to fix them, i was only able to test with my quest pro over Virtual desktop and steam link, i use vive ultimate trackers but other trackers should also work.
i do not know if other headsets will have issues with 3D Space Drag

# Confirmed Working 

### Headsets:
**Quest Pro** with
- Virtual Desktop
- Steam link<br>

### Trackers:
**Vive Ultimate**

<br>

---

# Install and run

1. Download `OVR-Space-Control-Portable-win-x64.zip` from **Releases** and extract it to a folder you can write to.
2. Start SteamVR with your headset and controllers connected.
3. Open `OVR Space Control.exe`.

The app is fully portable: .NET is built into the exe, so nothing needs to be installed. Settings, custom patterns and the play-space recovery file are stored next to the executable, so they travel with the folder. The optional SteamVR driver (needed for 3D Space Drag) is registered with SteamVR from the **Settings** tab.

You can also open **OVR Space Control** from the SteamVR dashboard while the app is running. Use **Controller bindings** to change the controls in SteamVR.

### Default controls

- **Teleport:** hold **R3** (right stick click) and point at the floor. Release when the laser points to a purple ring. Red means an invalid aim.
- **Reset play space:** press **L3** (left stick click) or use **Reset play space**. Closing the app also clears the temporary offset; your saved room calibration is never changed.
- **Space Turn:** with Space Turn on in Teleport mode, the right stick turns your play space around your headset. SteamVR's **Experimental overlay input overrides** (Developer settings) give the overlay priority.

# Building from source

### Requirements

- Windows x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- For the SteamVR driver: Visual Studio with the **Desktop development with C++** workload and CMake

### Build

Run from the source folder. This builds the portable release (one exe with .NET built in):

```powershell
dotnet publish .\OVRSpaceControl.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o .\Build
```

For a small build that needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed, use `dotnet publish .\OVRSpaceControl.csproj -c Release --no-self-contained -o .\Build` instead.

The project builds the native SteamVR driver (`NativeDriver`) with CMake, runs its pose tests and copies `driver_OVRSpaceControl.dll` into `SteamVR\driver\bin\win64`. To build only the app without the C++ toolchain, add `-p:SkipNativeDriver=true` (the app runs, but 3D Space Drag needs the driver).

To build the driver by hand from an x64 Visual Studio Developer Command Prompt:

~~~bat
cmake -S NativeDriver -B "%TEMP%\OVRSpaceControlNative" -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build "%TEMP%\OVRSpaceControlNative"
"%TEMP%\OVRSpaceControlNative\pose_tests.exe"
if not exist "SteamVR\driver\bin\win64" mkdir "SteamVR\driver\bin\win64"
copy /Y "%TEMP%\OVRSpaceControlNative\driver_OVRSpaceControl.dll" "SteamVR\driver\bin\win64\"
~~~

### Self-test and previews

```powershell
$report = Join-Path $env:TEMP 'ovr-space-control-test.txt'
Start-Process '.\Build\OVR Space Control.exe' -ArgumentList @('--self-test', ('"' + $report + '"')) -Wait
Get-Content -LiteralPath $report
```

- `--self-test <file>` checks movement math, boundaries, recovery data, settings and dashboard hit areas.
- `--preview-ui <folder>` renders the desktop, dashboard and wrist menu screens to PNG without SteamVR.
- `--probe <file>` checks SteamVR, action setup and calibration without moving you. Close the app first.

`CODEMAP.md` gives a short map of the source files.

# Developer note: SteamVR dashboard rendering

The VR dashboard used to flash during value changes and sometimes showed the previous click's value. This combination fixed it in-headset:

1. **Redraw when the pointer moves.** Read SteamVR mouse-move events with button events, draw the cursor and hover highlight into the frame, and coalesce input into one redraw per tick.
2. **Alternate two shared Direct3D 11 textures.** Write the full BGRA frame to the back texture, wait on a `D3D11_QUERY_EVENT`, then submit with `IVROverlay::SetOverlayTexture`. `SetOverlayRaw` stays as a fallback.
3. **Submit changed frames only.** Skip frames identical to the last submission.

See `DashboardTexture.cs`, `OpenVr.cs` and `InterfaceStyle.cs`.

# License

OVR Space Control is released under the [PolyForm Noncommercial License 1.0.0](LICENSE.txt).
Third-party code: [MinHook](NativeDriver/vendor/minhook/LICENSE.txt) (BSD 2-Clause) and the [OpenVR](NativeDriver/vendor/openvr/LICENSE) driver header (BSD 3-Clause).

# References

- https://github.com/ValveSoftware/openvr/blob/master/headers/openvr_capi.h
- https://github.com/ValveSoftware/openvr/wiki/SteamVR-Input
- https://github.com/ValveSoftware/openvr/wiki/IVROverlay::SetOverlayTexture
