// The Info page's text: one entry per topic of the list (the logo opens it). Names of buttons, tabs, bindings and settings are the ones the app shows.
// A topic longer than the page scrolls (see DashboardPanel.InfoScroll.cs); at most DashboardPanel.MaxInfoTopics topics fit the list.
// Wording rule: everyday words and short sentences, written for someone who has never used the app. Explain a term the first time it shows up.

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
            "OVR Space Control lets you move around in VR without walking. You can pull yourself along, fly or jump to another spot. So you can go to places your real room is too small for.",
            "How it works: the app moves your play space. That is the part of your real room you play in. When the app moves it, you move in the game.",
            "Start SteamVR first. The app finds it by itself. The bottom of the window then says \"SteamVR connected\". If SteamVR restarts, the app connects again.",
            "Pick a way to move with the tabs at the top: Space Drag, 3D Space Drag, Flight Mode or Teleport. Each tab has an on/off button and a Reset play space button that puts you back where you started.",
            "You move with three controller buttons called Action, Reset and Boost. The top right of the window shows which buttons they are (see Buttons, driver).",
            "You can use this window on your PC screen or in VR. In VR, open the SteamVR dashboard and choose OVR Space Control. Close the dashboard again before you move.",
            "Press the logo at the top left any time to open or close this help. It changes no setting."
        ]),
        new("Buttons, driver", "Controller buttons and driver",
        [
            "The app uses three controller buttons. Action starts the way of moving you picked; most of the time you hold it. Reset puts you back where you started (in Custom Patterns it saves a point). Boost makes you faster in Flight Mode.",
            "The top right of the window shows which button on your controller each one is. On Touch controllers they start as: Action = press the right stick, Reset = press the left stick, Boost = right trigger.",
            "To use other buttons, press Controller bindings at the bottom left. SteamVR then opens its button settings. This needs a SteamVR connection. In VR, that window opens on your PC screen.",
            "The driver is a small add-on for SteamVR. With it the app can tilt and roll your view. 3D Space Drag and Flight Mode use it, and Australian Mode does not work without it.",
            "The app installs the driver when you start it for the first time. If that did not work, press Repair driver in Settings. Uninstall driver removes it. After that the app does not install it again by itself, unless you delete the settings file."
        ]),
        new("Space Drag", "Space Drag",
        [
            "Space Drag lets you pull yourself through the world. Hold Action and pull with your hand, as if you grab the air and pull yourself along. Let go of Action to stop pulling.",
            "Drag multiplier sets how far one pull moves you. Acceleration strength moves you extra far when you pull fast.",
            "After you let go, you keep gliding. Gravity pulls you down. Movement resistance slows you down. Air brake strength sets how quickly a new grab stops the speed you still had.",
            "Floor bounce and Ceiling bounce make you bounce off the floor and the ceiling. Ceiling height (cm) sets how high the ceiling is. Lock height keeps you at the same height while you drag.",
            "Use rotation lets you turn: twist the controller while you hold Action. Space Drag rotation pivot in Settings picks the point you turn around.",
            "Place walls lets you put up to four walls that you bounce off (see Walls). Show boundaries shows the floor, the ceiling and the walls as grids. The floor grid shows in every tab. Keep active lets you drag in the teleport modes too: hold Action while you point away from the floor."
        ]),
        new("3D Space Drag", "3D Space Drag",
        [
            "Like Space Drag, but you can also tilt the world. Hold Action and pull with your hand to move. Turn your hand to turn, tilt or roll your view. Let go of Action to stop.",
            "The view turns around one point: the rotation pivot you pick in Settings. It can be the headset, a controller or a tracker.",
            "Drag multiplier and Acceleration strength work as in Space Drag. Rotation resistance sets how soon the turning stops after you let go. The padlock between Rotation resistance and Movement resistance links them: change one and the other changes too.",
            "Gravity, Air brake strength, Floor offset, Ceiling bounce and the other buttons work as in Space Drag.",
            "Warning: this mode can make you feel sick. Start slowly. If your view ends up crooked, press Reset play space to put everything back."
        ]),
        new("Walls", "Walls",
        [
            "Walls are borders that you put up yourself in VR. You bounce off them, so you stay inside an area. You can have up to four.",
            "Walls work in Space Drag and 3D Space Drag, also while you glide. Flight Mode and teleports go straight through them.",
            "A wall has no end: you cannot go around or over it. It stops your head, not your hands. Walls stay at the same place in the game, even after Reset play space.",
            "To place a wall:\n1. Press Place walls on the Space Drag or 3D Space Drag tab.\n2. Point the laser at the floor where the wall should stand. You see the wall before you set it. It stands straight across your laser and faces you.\n3. Press Action to set it.",
            "While you place walls, the button says Placing walls and you can do this:\nAction with the laser on the floor: set the next wall.\nAction with the laser off the floor: drag as usual.\nBoost: take away the last wall.\nReset: finish. The walls you set stay, so fewer than four is fine.\nThe fourth wall finishes by itself. Pressing the button again cancels and deletes the walls you just set.",
            "To change walls later, press Edit walls. Point at a wall and it turns red.\nBoost: remove the red wall.\nAction with the laser on the floor: add a wall.\nReset: finish.\nWhile you edit, the button says Remove walls. It deletes all walls.",
            "Turn on Show boundaries to see the walls as grids. The app remembers your walls when you close it. You can put the walls button on the wrist menu too: add Place walls in Edit layout. The Spiderman page also has it.",
            "With gimmicks: in Spiderman Mode you walk on these walls. While a gimmick is on, walls do not stop you. The walls rows on the pages can still edit or remove them. On the wrist, the walls button works only in Spiderman Mode. You can only set new walls with no gimmick on, or in Spiderman Mode."
        ]),
        new("Flight Mode", "Flight Mode",
        [
            "Hold Action to fly. Point up to climb and down to dive.",
            "To turn, tilt the controller to the left or right. You keep turning until you hold the controller the way you held it at the start. Then you fly straight again.",
            "Direct flight: you fly exactly where you point. Fly direction picks what you steer with: Headset, Left controller or Right controller. The controller pitch and yaw offsets correct the angle if straight ahead feels off. 3D Flight lets you turn freely in every direction while you fly, like in 3D Space Drag.",
            "Speed (m/s) is your normal flying speed. Top speed is the fastest you can get; Off means no limit. Added accel. makes you get faster bit by bit. Rotation smoothing makes turns softer.",
            "Hold Boost to fly faster. Boost speed (m/s) sets how much faster. Off turns Boost off.",
            "When you let go of Action, you glide on. Gravity pulls you down and Movement resistance slows you down. Idle Bobbing (Gimmicks tab or wrist menu) makes you float gently up and down while you glide.",
            "Warning: Flight Mode can make you feel sick. Start slowly."
        ]),
        new("Teleport", "Teleport",
        [
            "Teleport means you jump to another spot. Open the Teleport tab and pick a kind on the left: Single Teleport, Circle Teleport, Sweep Teleport or Custom Patterns.",
            "Single Teleport: hold Action and point at the floor. A ring shows where you will land. Let go when the ring lights up, and you jump there.",
            "Red means no. A red beam is a bad aim. A red ring is too close to your feet. A red beam without a ring means the laser found no floor.",
            "Space Turn: after a jump, your turn stick turns you on the spot through this app instead of through the game. That way a reset does not put your play space into a wall. Press Action to jump again, or Reset to give control back to the game. Turn speed sets how fast you turn.",
            "Movement: Teleport jumps at once. Smooth glides you there instead; Travel time (ms) sets how long the glide takes.",
            "Circle Teleport and Sweep Teleport keep jumping by themselves. Hold Action and point at the middle, then let go to start. Press Action to stop. Reset stops it and puts you back where you started.",
            "Circle Teleport jumps around a circle. Radius (m) is the size of the circle, Points is the number of spots and Interval (ms) is the time between two jumps.",
            "Sweep Teleport jumps along rows of spots. Width (m), Rows, Points per row and Row gap (m) set how big the area is and how many spots it has. Interval (ms) is the time between two jumps. Row direction is Horizontal, Vertical or Vertical + Horizontal.",
            "Point order: Sequential takes the spots one after another, Random mixes them. Smooth glides between the spots instead of jumping. Changes apply the next time you start a circle or sweep.",
            "Custom Patterns: make your own list of jump spots. Center your play space first. Type a name if you want one, then press Record.",
            "Press Reset at each spot to save it as a point. To get to the next spot, hold Action and drag. One button picks how you drag: Space Drag, 3D Space Drag or No drag. Lock drag height, Save rotation and Save height are extra options. Undo last point removes the last point.",
            "Press Finish recording to save. Your pattern then shows under Saved patterns on the left.",
            "To use a saved pattern, pick it on the left. Hold Action to aim, let go to start and press Action to stop. Reset stops it and puts you back where you started.",
            "Its buttons: Rename, Delete (asks first), Repeat, Sequential or Random, Interval (ms), Teleport or Smooth and Edit points. Edit points shows a table with every point. Press Save or Cancel when you are done."
        ]),
        new("Gimmicks", "Gimmicks",
        [
            "Gimmicks are fun extra modes. The Gimmicks tab only has their settings. You cannot turn a gimmick on there.",
            "You turn a gimmick on and off with its button on the wrist menu. Add that button first: Settings > Wrist menu settings > Customize > Edit layout.",
            "While a gimmick is on, it takes over. The other ways to move and their settings do not count, and their wrist buttons turn grey. When you turn it off, everything is as it was before. Picking a mode on a tab also turns the gimmick off.",
            "Australian Mode turns you upside down. Then you fall up to the ceiling and stand on it. Only normal Space Drag works in it.\nIts settings: Ceiling height (cm), Gravity, Flip time (ms) for how long the flip takes, Gravity delay (ms) for the wait before you fall, and Invert left/right, which swaps left and right on the thumbsticks.",
            "Spiderman Mode lets you walk on the walls you placed (see Walls). It starts on the floor, also with no walls: place them while it is on.\nTo get onto a wall, move your head close to it. The floor and the ceiling work the same way. Next wall on the wrist menu takes you to the next wall.\nYou can place and edit walls while it is on.",
            "Direct Walk lets you walk and turn with the thumbsticks. It moves your SteamVR play space.",
            "Rubber Band anchors you where you are when you turn it on. If you are tilted, it turns you upright first, about your head. Drag away with Action, let go and the band pulls you back to the anchor, with a swing past it if Springiness is up. Reset sets a new anchor.\nIts settings: Springiness (100 % swings on and on until you grab, unless a resistance slows it), Band strength (100 % is a strong band, 1 % a very soft one), Movement resistance (slows your movement), Rotation resistance (with 3D mode: slows your turn, 100 % stops it at once), Gravity, Floor collision (the floor does not bounce you, and you cannot drag or be pulled through it), Drag multiplier, Acceleration strength, 3D mode (the drag also turns you, like 3D Space Drag) and Return rotation (switch it off and the band does not turn you back: you keep spinning after you let go, and Rotation resistance slows the spin).\nWhile the SteamVR dashboard is open, the band waits and you stay where you are. It pulls you back when you close it. It needs the updated SteamVR driver.",
            "Freeze keeps your headset at the same spot. Walking in your real room does not move you. Crouching and jumping still work, and you can look around. Space Drag is off while Freeze is on. Freeze pauses while the SteamVR dashboard is open. Turn it off and you stay where you are. Reset takes everything back to the start, and Freeze stays on there. While Freeze is on, the other modes on the wrist menu are greyed out; turn Freeze off first.\nIts settings: Freeze height pins your height too, so you can sit down and stay standing in VR. Freeze trackers holds your trackers' place too. They still turn as you turn them. Their height is held only with Freeze height.\nWarning: SteamVR cannot see you walk while you are frozen. Its boundary may not warn you. It needs the updated SteamVR driver.",
            "Swing hangs you under a fixed point straight above your head, like on a swing. You swing toward where you look when you turn it on. With Direction from set to Center you swing along the play space's front and back instead. Each press of Boost gives one short push the way you are moving (at rest: forward). A push at the lowest point gives the most. Hold Reset to brake with your feet. It slows you near the low point until you rest at the start. Press Reset twice quickly to be back at the low point at once. The play space is not reset.\nWith Kick to push on, kicking your legs forward while you swing forward is one push (at rest too). Bringing your feet back does nothing. Boost does not push then. It needs foot trackers, best with the foot roles set in SteamVR (else the two lowest trackers are used). Best used sitting.\nIts settings: Pivot height (cm) above your real floor (a change puts you at rest), Boost strength (%), Brake strength (%) (0 = no braking) and Direction from. The Kick to push switch is there too.\nTurn it off with its wrist button: you slow down to the low point first (press again to stop at once). Action does nothing while you swing, and the SteamVR dashboard pauses the swing. It needs the updated SteamVR driver.",
            "Idle Bobbing lets you float gently up and down, just like people who can fly in cartoons and anime. Bobbing intensity goes from 1 to 1000 cm, Bobbing time from 0.1 to 100 seconds for one up and down. If you turn it off while you are high up, Reset brings you back down.",
            "Smooth Reset flies you back to where you started, like a plane coming in to land. It starts slowly, speeds up, turns you around on the way and touches down softly. Start it with the Smooth reset button on the wrist menu, or turn on Override Reset button so the Reset button on your controller does it.\nIts settings: Return speed (m/s) and Acceleration (m/s²) set the way back: how fast you fly and how soft the start and the landing are. Acceleration also stops a spin that is still running. Turn smoothness sets the turn: higher turns you slower and softer. The way and the turn end together, so a slow turn makes the whole flight longer. Max flight time (s), which makes a long trip speed up so it never takes longer than that (Off: always your set speed). Press Reset again to land at once. Press Action to stop where you are.\nIt works in Space Drag, 3D Space Drag and Flight Mode, and also with Rubber Band on (the band lets go and comes back at your start), not in the teleport modes or with the other gimmicks.",
            "Reset Offset makes Reset and Smooth Reset bring you to a set height above your start instead of the floor. Set up to four heights in cm on its page (0 = off, a number below 0 puts you that far under your start). The Offset button on the wrist menu picks one: each press goes to the next height, then to none. Picking moves nothing, the next Reset goes there. With gravity on you stay at that height, and a new Reset puts the floor back. It does nothing while Australian mode, Spiderman mode or Swing is on, and its wrist button turns grey.\nThe Advanced button on the page adds more numbers to each of the four offsets: X (right), Z (back), Yaw (turn left), Pitch (look up) and Roll (head tilts left). Pick the offset to edit with the 1 to 4 chips. They do not pick the offset for Reset. Offset from: Center counts from the middle of your play space, Headset from your head and the way you look at Reset. The numbers at the top of the panel always count from the play space center. All values 0 = that offset is off. With Advanced off, only the height counts. Pitch and Roll need the updated SteamVR driver.",
            "Snap Roll rotates you around your headset, a controller or a tracker. The wrist menu has four buttons: +45°, −45°, +90° and −90°. Each press turns you that far. Direction sets which way: Forward / back (+ rolls you forward, − backward), Sideways (+ rolls you to the right, − to the left) or Turn (+ turns you to the right, − to the left, with no tilt). It is not a gimmick: there is nothing to switch on, and it works in every mode. Presses add up: two +90° buttons in Forward / back turn you upside down. A press during a smooth roll joins it, so you keep moving without a stop, and the delay does not wait again. Add the buttons first: Settings > Wrist menu settings > Customize > Edit layout.\nIts settings: Direction, Direction from (Headset: rolls follow where you look; Center: rolls follow the play space's front, back, left and right; where you turn is still the Rotation point), Rotation point (the point that stays where it is), Offset down (cm) (how far below your headset that point sits: about 70 turns you around your waist, Floor turns you around your feet; only with the headset as Rotation point), Rotation (Smooth or Instant), Roll time (ms) for a smooth roll and Delay (ms): each press waits that long before its roll starts. A roll does not stop a glide or Idle Bobbing. Reset or the wrist Upright button puts you level again. The Roll buttons turn grey while a gimmick is on, and a roll needs the updated driver (restart SteamVR once after an update)."
        ]),
        new("Wrist menu", "Wrist menu",
        [
            "The wrist menu is a small menu on your arm, like a watch. With it you switch modes without opening the dashboard. Point at a button with your other hand and pull the trigger.",
            "It is off at first. To turn it on, open Settings > Wrist menu settings > Customize and set Wrist menu to Left controller or Right controller.",
            "To move it, open the SteamVR dashboard, point the laser at the menu and hold the trigger. To make it bigger or smaller, point at it and push the joystick right (bigger) or left (smaller).",
            "On the same page you can change how it looks: Size, Transparency, Hide at angle, Transparency when pointed at, Outline always visible and Button background. Show time and Show coordinates add a thin bar above the menu with the time and your position.",
            "Edit layout lets you choose its buttons. Set Columns and Rows, then drag things from the list onto the grid. Drop one between two cells to make a wide button. You can add modes, saved patterns and on/off switches.\nThe Upright button turns a tilt from 3D Space Drag or Flight back upright. Your view stays in place.\nThe Smooth reset button flies you back to where you started, also with Rubber Band on (see Gimmicks).\nThe Offset button picks a Reset Offset height: Reset and Smooth Reset then end at that height (see Gimmicks).\nThe Rubber band button turns Rubber Band on and off (see Gimmicks)."
        ]),
        new("Settings", "Settings",
        [
            "Start with SteamVR opens the app by itself when SteamVR starts (SteamVR must be connected to set this). Start minimized opens it small, without the window in your way.",
            "Close to tray and Minimize to tray keep the app running as a small icon next to the Windows clock. Double-click that icon to open the window again. Right-click it and choose Quit to close the app.",
            "Show offset coordinates in app, Flight direction line and Show play space center show or hide extra helpers. Space Drag rotation pivot picks what you turn around when you twist the controller: the headset, a controller or a tracker.",
            "Accent color sets the color of the app. It has two colors: selected buttons fade from Color 1 to Color 2. You can also click a color code (like #FF8800), type a new one and press Enter. In VR the SteamVR keyboard opens for that. Animated makes the selected buttons move slowly, and Speed (50% to 300%) sets how fast.",
            "Repair driver, Install driver and Uninstall driver take care of the SteamVR add-on (see Buttons, driver). Restart SteamVR after you use them.",
            "If something does not work: turn on Debug logging, do the thing that goes wrong again, then press Export logs. A zip file with the logs is saved to your Desktop. Personal info is removed from it.",
            "The app closes when you close SteamVR."
        ]),
        new("Tips", "Tips",
        [
            "To set a number back to its normal value, press the number itself (between - and +) three times quickly.",
            "Hold + or - to keep changing a number. The longer you hold, the faster it goes: twice as fast every 3 seconds.",
            "Lost? Reset play space on each mode tab, or the Reset button on your controller, puts you back where you started.",
            "The X, Y and Z numbers next to the title show how far you are from your starting point, in meters.",
            "Use only one app that moves your play space at a time. Some games do not move with you: a game must use SteamVR's standing position for this to work.",
            "In VRChat you can use GoGo Loco to lock your position. Then you can move through the game's walls with your avatar (needs full-body tracking)."
        ])
    ];
}
