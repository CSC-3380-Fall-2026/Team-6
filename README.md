# Wii Fishing : Team 6
# Members
- Project Manager: Kyle Bourgeois - kbour64
- Communications Lead: Julian Scott - juliansco214
- Git Master: Ford Carver-Dews - CancertheCodingCrab
- Design Lead: Emily Phan - mlephan
- Quality Assurance Tester: Gerald Maronge - jerrymaronge

# About Our Software
**Wii Fish is a 2D retro-styled arcade game built in Godot 4(.Net) that supports real Nintendo Wii Remote infrared pointer controls over Bluetooth alongside standard Keyboard and Mouse input.** The game was inspired by the classic wii game pack 'Wii Play' which featured simple mini-games meant to be quick to pick up and teach the usages of the Wii Remote. Play simple minigames while enjoying the Wii Remote's Infrared sensing camera that responds precisely to where you point at the screen!

There are **two** minigames featured within WiiFish:

- One is **'Gone Fishing'**, a minigame in which the player is faced with five ponds with progressively more difficult fish to catch. Try and beat each level to reach endless mode.

- The other is **'Flying Fish'**, a minigame where the player is barraged with a variety of fish that must be cut before they hit the water to obtain points. However, be careful! Some fish penalize one of your three lives upon cutting them.

Shoot for a high score!

## How to Play
Upon pairing of a Wii Remote while on the main menu, the user will be prompted to calibrate. Calibration is as simple as clicking the target with your IR Pointer until calibration is complete. 

- **Move Crosshair / Aim:** Point with the Wii Remote or move your mouse.
- **Select/Cast/Reel/Slice:** hit the A button on Wii Remote or hit left click on mouse. Flying Fish requires a held down input.
- **Toggle Wiimote:** F8 swaps between keyboard and Wii Remote functionality. The 'home' button does this on the Wii Remote. This is not necessary to use either peripheral, however.
- **Recenter Cursor:** Press R on Keyboard if any problem occurs in which you need to recenter the cursor.
- **Pause:** Pressing 'P' will open up the pause menu within a minigame. The Wiimote calibration screen can be accessed from here.
- **Quick Quit:** Pressing 'Esc' will prompt a leave confirmation prompt.

### GAME MODES: 
Gone Fishing: Aim at the pond and press A / Left Click to cast your line. Wait for a bite, then press A / Left Click to reel the fish in and earn points. Meet the score target before the level timer runs out to advance through levels, then survive as long as possible in Endless Mode, where difficulty increases until you run out of lives.

Flying Fish: Fish launch upward across the screen. Hold A / Left Click and swipe rapidly across valid fish to slice them and build combo streaks for bonus points. Avoid slicing red / do-not-cut hazard fish—hitting hazards or missing valid fish costs lives.

Fish Collection & High Scores: Track every species you have caught in the Fish Collection and view top scores and times for both modes on the High Scores screen.

## Debug 
Debug controls are disabled by default in both Editor and Release builds. These controls are intended for further development and grading purposes. Press F3 at any time to toggle Debug Mode on or off across all scenes:

High Score Screen:

- 1(key)/1(remote) - Adds random Gone Fishing score entry
- 2(key)/2(remote) - Adds random Flying Fish score entry

Gone Fishing Minigame:

- K(Key)/ '-' (remote) - Adds 50 points to level progression.

Flying Fish Minigame:

- K(Key) - Adds 50 points to score
- L(Key) - Ramps up difficulty
- C(Key) - Simulates fish cut
- X(Key) - Simulates hazard cut
- 3, 4, 5 (Key) - Simulates corresponding combo popup at the cursor.


## Platforms Tested on
**Windows 10 / Windows 11 (64-bit / x86_64)** — Primary supported platform (required for Windows Bluetooth HID Wii Remote support).
# Important Links
- Kanban Board: [GitHub Projects Board](https://github.com/orgs/CSC-3380-Fall-2026/projects/7)
- Designs: [Google Drive — Designs](https://drive.google.com/drive/folders/1Tsohw8CZUjne0JFfFUb-D6eNUAMIbkS6)
Styles Guide(s):
* [Microsoft C# Coding Conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions)
* [Microsoft C# Identifier Naming Rules](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names)
* [.NET Runtime Coding Style](https://github.com/dotnet/runtime/blob/main/docs/coding-guidelines/coding-style.md)
* [Godot C# Style Guide](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_style_guide.html)

# How to Run Dev and Test Environment

## Dependencies
- Godot Engine (.NET Edition): 4.7.2.stable.mono
- .NET SDK: .NET 8.0 SDK
- Git: 2.40+
- NuGet Package HidSharp: 2.6.4
- **Optional IDE:** **Visual Studio Code** (free) with the **C# Dev Kit** extension (free community license) for editing C# scripts.
- **Optional Hardware:** Nintendo Wii Remote ('RVL-CNT-01' or 'RVL-CNT-01-TR'), Windows Bluetooth adapter, and an IR sensor bar (anything with two IR light sources will function).
### Downloading Dependencies
1. **Git:** Download and install from [git-scm.com/downloads](https://git-scm.com/downloads).
2. **.NET SDK:** Download and install the **.NET SDK (x64)** from [dotnet.microsoft.com/en-us/download](https://dotnet.microsoft.com/en-us/download).
3. **Godot Engine (.NET Edition):** Download **Godot 4.7.2 — .NET** for Windows from [godotengine.org/download/windows](https://godotengine.org/download/windows/) and extract the archive to a local folder.
4. **HidSharp:** Copy and paste '.Net CLI' into terminal. This should be an optional manual step as this is already a package reference alongside .Net :  https://www.nuget.org/packages/hidsharp/

## Commands
Follow these steps after a fresh clone to build and run the project from source code on the `main` branch:

1. **Clone the repository and navigate to the Godot project folder:**
   ```sh
   git clone https://github.com/CSC-3380-Fall-2026/Team-6.git
   cd Team-6
   ```

2. **Restore NuGet packages (`HidSharp`) and verify the C# build:**
   ```sh
   dotnet build "Wii Fishing.csproj"
   ```
   *(Confirm the build succeeds with 0 errors.)*

3. **Open and run the project in Godot:**
   * Launch **Godot 4.7.2 (.NET)**.
   * Click **Import**, select `Team-6/project.godot`, and click **Import & Edit**.
   * Wait for Godot to finish importing assets.
   * Click the **Build** button (hammer icon in the top-right) or press **`Alt + B`**.
   * Press **`F5`** (or click the **Play** icon in the top-right) to run the game from `MainMenu.tscn`.

## How to Run the Exported Game
1. Go to the [GitHub Releases page](https://github.com/CSC-3380-Fall-2026/Team-6/releases) and open the **Assets** section of the latest release.
2. Download the Windows release `.zip` archive (e.g., `WiiFish-Windows.zip`).
3. Extract the entire `.zip` archive into a local folder.
   > **Important:** Keep `WiiFish.exe` and the `data_Wii Fishing_windows_x86_64` directory together in the same folder—moving `WiiFish.exe` alone will prevent the `.NET` runtime assemblies from loading and the game will fail to launch.
4. Double-click `WiiFish.exe` to launch the game in fullscreen mode. No separate Godot or .NET installation is required.

## Pairing a Wii Remote over Bluetooth (Windows 10 / 11)

The game has a built in script to handle wii remote connections. However, in the event that any issues occur in bluetooth handling, follow these steps for manual connection that WiiFish will respond to:

1. **Open the Device Pairing Wizard:**
   * Press **`Win + R`**, type `devicepairingwizard`, and press **Enter**.
   * *(Alternative path on Windows 11: Open **Settings → Bluetooth & devices → Devices**, scroll down to **More devices and printer settings**, and click **Add a device** at the top of the Control Panel window.)*
2. **Enter Pairing Mode:** Press and hold **`1` + `2`** simultaneously on the Wii Remote (or press the red **SYNC** button inside the battery cover) so the four blue LEDs flash.
3. **Select the Controller:** Wait for **`Nintendo RVL-CNT-01`** (or **`Nintendo RVL-CNT-01-TR`** for Wii Remote Plus) to appear in the wizard, select it, and click **Next**.
4. **Bypass the PIN Prompt:** When asked for a pairing code/PIN, **leave the field completely blank** and click **Next** while the controller's LEDs are still flashing.
5. **Finish:** Wait for Windows to finish setting up the device and click **Close** / **Finish**. The controller is now paired and ready for the game.

## Credits & Attribution
Background Music (educational / non-commercial coursework): River Master — The Angler's Dream

- Main Menu: "24 Professional Angler"
- Gone Fishing: "11 Exploring Upstream"
- Flying Fish: "22 Chasing The Big One", "23 Giant Golden Trevally Battle"

Sound Effects & Art: Custom team sprites and retro-processed sound effects created/adapted for CSC 3380.