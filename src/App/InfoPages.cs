// The Info page's text: one entry per topic of the list (the logo opens it). Names of buttons, tabs, bindings and settings are the ones the app shows.
// A topic longer than the page scrolls (see DashboardPanel.InfoScroll.cs); at most DashboardPanel.MaxInfoTopics topics fit the list.

/// <summary><see cref="Title"/> is the list entry (short, one line), <see cref="Heading"/> the page title, <see cref="Paragraphs"/> the text.</summary>
internal sealed record InfoTopic(string Title, string Heading, string[] Paragraphs);

internal static class InfoPages
{
    /// <summary>True when no settings file exists yet: the very first start of the app, which opens on the Info page.</summary>
    public static bool IsFirstStart(string settingsPath) => !File.Exists(settingsPath);

    /// <summary>The built-in topics of the Info page. Only the self-tests and previews swap entries (and put them back).</summary>
    public static readonly List<InfoTopic> Topics =
    [
        new("Getting started", "Getting started",
        [
            "OVR Space Control moves your SteamVR play space. You can drag it, fly with it or teleport it, so you can go where your room does not reach.",
            "Start SteamVR first. The app connects by itself. \"SteamVR connected\" at the bottom shows it worked. If SteamVR restarts, the app reconnects.",
            "Pick a mode on the top tabs: Space Drag, 3D Space Drag, Flight Mode or Teleport. Each has an on/off button and a Reset play space button.",
            "Use the panel on the desktop, or in VR: open the SteamVR dashboard and choose OVR Space Control. Close the dashboard before you move with a mode.",
            "Press the logo any time to open or close this page. It changes no setting."
        ]),
        new("Driver, bindings", "Driver and bindings",
        [
            "The SteamVR driver adds pitch and roll to 3D Space Drag. Australian Mode needs it, and Flight Mode uses it.",
            "The app installs the SteamVR driver on its first start. Repair driver installs it again in case the install failed. Uninstall driver removes it, and the app won't install it again as long as the settings file isn't deleted.",
            "Three controller bindings run the modes. Action holds and starts the current mode. Reset puts the play space back (and records a point in Custom Patterns). Boost speeds up Flight Mode. The top right of the panel shows the button for each.",
            "Press Controller bindings (bottom left) to change them in SteamVR. It needs a SteamVR connection. In VR the bindings window opens on the desktop.",
            "On Touch controllers the defaults are right stick click for Action, left stick click for Reset and right trigger for Boost."
        ]),
        new("Space Drag", "Space Drag",
        [
            "Hold Action and pull with your controller. The play space moves with your hand. Release Action to let go.",
            "Drag multiplier sets how far a pull moves you. Acceleration strength adds extra movement to quick pulls. Gravity, Movement resistance and Air brake strength change how you glide after you let go.",
            "Floor bounce and Ceiling bounce make you bounce off them. Ceiling height (cm) sets the ceiling. Lock height keeps dragging level.",
            "Use rotation turns the play space when you twist the controller. Choose the pivot in Settings (Space Drag rotation pivot).",
            "Place walls: aim at the floor and press Action four times to set four walls that block you. Show boundaries draws grids for them. Keep active lets you also drag in the teleport modes: hold Action away from the floor."
        ]),
        new("3D Space Drag", "3D Space Drag",
        [
            "Hold Action to move and turn your play space. Rotate the controller to turn, tilt or roll the view around the rotation pivot (Settings). Release Action to let go.",
            "Drag multiplier and Acceleration strength work as in Space Drag. Rotation resistance slows the turning after you let go. The padlock next to it links it to Movement resistance so both change together.",
            "Gravity, Air brake strength, Floor offset, Ceiling bounce and the other buttons work as in Space Drag.",
            "Warning: 3D Space Drag can cause motion sickness. Start slowly. Press Reset play space to put everything back."
        ]),
        new("Flight Mode", "Flight Mode",
        [
            "Hold Action to fly. Tilt the controller left or right to keep turning and return it to the starting angle to fly straight. Aim up to climb and down to dive.",
            "Direct flight: fly where you point. Fly direction chooses what steers: Headset, Left controller or Right controller. The controller pitch and yaw offsets fine-tune the angle. 3D Flight lets you turn freely while flying like in 3D Space Drag.",
            "Speed (m/s) is your cruising speed. Top speed caps it; Off means no cap. Added accel. makes you speed up gradually. Rotation smoothing softens turns.",
            "Hold the Boost binding to go faster by Boost speed (m/s). Off turns Boost off.",
            "After you release Action you glide. Gravity and Movement resistance shape the glide. Idle hover bobbing makes you hover while you coast. Flight Mode can cause motion sickness."
        ]),
        new("Teleport", "Teleport",
        [
            "Open the Teleport tab. Single Teleport: hold Action and aim at the floor. Release when the ring lights up to jump there.",
            "A red beam means a bad aim. A red ring is too close to your feet. A red beam with no ring means the laser found no floor.",
            "Space Turn: after a teleport, it turns you in your play space instead of in-game, so a reset does not put your play space into a wall. Press Action to teleport again, or Reset to give control back to the game. Turn multiplier sets the speed.",
            "Movement: Teleport jumps at once. Smooth Transition glides there; Travel time (ms) sets how long."
        ]),
        new("Circle & Sweep", "Circle and Sweep Teleport",
        [
            "Both repeat jumps by themselves. Hold Action and aim at the center, then release to start. Press Action to stop. Reset stops it and restores your play space.",
            "Circle Teleport jumps around a circle. Radius (m), Points and Interval (ms) set its size, number of jumps and the time between them.",
            "Sweep Teleport jumps over rows of points. Width (m), Rows, Points per row, Row gap (m) and Interval (ms) shape it. Row direction is Horizontal, Vertical or Vertical + Horizontal.",
            "Point order is Sequential or Random. Smooth Transition glides between points instead of jumping.",
            "Settings apply when you start a new circle or sweep."
        ]),
        new("Custom Patterns", "Custom Patterns",
        [
            "Record your own jumps. Center your play space first. Type a name if you want one, then press Record.",
            "Press Reset at each spot to record a point. Hold Action to drag to the next spot with Space Drag, 3D Space Drag or No drag (press that button to change). Lock drag height, Save rotation and Save height are options. Undo last point removes the last one.",
            "Press Finish recording to save. The pattern appears under Saved patterns on the left.",
            "Select a saved pattern: hold Action to aim, release to start, press Action to stop. Reset stops it and restores your play space.",
            "Buttons: Rename, Delete (asks you to confirm), Repeat, Sequential or Random, Interval (ms), Teleport or Smooth Transition and Edit points. Edit points opens a table of every point; press Save or Cancel."
        ]),
        new("Gimmicks", "Gimmicks",
        [
            "A gimmick is a special mode. The Gimmicks tab only holds its settings. No button on it turns a gimmick on or off.",
            "Turn a gimmick on or off with its button on the wrist menu. Add the button in Settings > Wrist menu settings > Customize > Edit layout.",
            "While a gimmick is on, it overrides all other movement features and settings. Wrist feature toggles go grey. Turning it off restores everything as it was. Choosing a mode on a tab also ends it.",
            "Australian Mode flips you upside down around your headset. Then gravity pulls you to a ceiling, where you stand. Only plain Space Drag works.\nIts settings: Ceiling height (cm), Gravity, Flip time (ms), Gravity delay (ms) and Invert left/right, which swaps left and right on the thumbsticks.",
            "Spiderman Mode lets you walk on walls after you have placed them.\nTo use fewer than 4 walls, press Reset to confirm the walls you placed.",
            "Direct Walk lets you walk in the SteamVR play space.",
            "Idle Bobbing lets you float up and down slightly, just like people who can fly in cartoons and anime."
        ]),
        new("Wrist menu", "Wrist menu",
        [
            "A small menu on your wrist to switch modes without the dashboard. Point at it with your other hand and pull the trigger.",
            "It starts off. Open Settings > Wrist menu settings > Customize and set Wrist menu to Left controller or Right controller.",
            "To move it, open the SteamVR dashboard, point the laser at it and hold the trigger. To resize it, point at it and push the joystick right (bigger) or left (smaller).",
            "On that page you can also set Size, Transparency, Hide at angle, Visibility when pointed at, Outline always visible and Button background.",
            "Edit layout: set Columns and Rows, then drag items from the list onto the grid. Drop between two cells for a wide button. Items are modes, saved patterns and toggles."
        ]),
        new("Settings", "Settings",
        [
            "Start with SteamVR starts the app with SteamVR (SteamVR must be connected). Close to tray and Minimize to tray keep it running in the notification area. Double-click the tray icon to reopen it, or right-click it and choose Quit. Start minimized opens it to the taskbar or tray.",
            "Show offset coordinates, Flight direction line, Show play space center and Accent color change what you see. Space Drag rotation pivot chooses the headset, a controller or a tracker.",
            "Repair driver and Install driver or Uninstall driver manage the SteamVR driver. Restart SteamVR afterwards.",
            "Debug: turn on Debug logging, repeat the problem, then press Export logs. A zip with the logs is saved to your Desktop. Personal info is removed.",
            "The app closes when SteamVR exits."
        ]),
        new("Tips", "Tips",
        [
            "Press a stepper's number (between - and +) three times quickly to reset it to its default.",
            "Hold + or - to repeat. The longer you hold, the faster it goes: the speed doubles every 3 seconds.",
            "Reset play space on each mode tab, or the Reset binding, puts the play space back to its original position.",
            "The X, Y and Z values beside the title show how far you have moved from the start, in meters.",
            "Use one play-space mover at a time. Games must follow SteamVR's standing tracking origin to move with you.",
            "In VRChat you can use GoGo Loco to lock your position. Then you can move through walls with your avatar (FBT required)."
        ])
    ];
}
