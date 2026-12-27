# How Hireling works, in plain English

Hireling is written in **C#**, a common Windows programming language, using **WinForms**, Microsoft's toolkit for ordinary desktop windows. The `source` folder holds every file it's built from. A `.cs` file is plain text: open it in Notepad, or install the free **Visual Studio Code** for colours and easier reading.

There is one more file, `ptchrun.c`, written in **C**. It's a tiny helper for updating the game (see "Updating the game" below).

Lines that start with `//` or `///` are notes to the reader. The computer ignores them.

---

## The big picture

When you press **Launch party**, Hireling does exactly what the official DDO launcher does, once for each character:

1. Asks DDO's servers where the login and game servers are.
2. Sends your username and password to DDO's login server, the same one the official launcher uses. It gets back a "ticket", a one-time pass.
3. Asks the chosen server whether it's up, and waits in the login queue if there is one.
4. Starts the game program (`dndclient64.exe`) and hands it that ticket. It also passes `-u CharacterName`, which tells the game to pick that character for you.
5. Finds the new game window, renames it ("DDO - Tempus") and moves it to its spot.

Everything else (UI layouts, hotkeys, server lights) happens **outside** the game. Hireling never reads the game's memory or changes the game while it's running. The one feature that presses a key in the game, Esc during load screens, is off unless you turn it on.

---

## The files, one by one

### Program.cs: the starting point
The first code that runs. It makes sure only one copy of Hireling is open, and catches unexpected errors: instead of vanishing, Hireling shows a message and writes the details to `error.log` next to your settings. It reads any command-line options (such as `--party "Raid team"`), loads your settings and opens the main window.

### Config.cs: your settings and saved data
Describes everything Hireling remembers: accounts, characters, parties, settings and which games are running. It saves all of it to `%APPDATA%\Hireling\config.json`, a readable text file.

**Passwords** are scrambled with **DPAPI**, a Windows feature that locks data to your Windows login. Another person, or another PC, can't unscramble them, even with a copy of the file. That's the `Secret` part of this file.

### Gls.cs: talking to DDO's servers
"GLS" is the name of DDO's login system. This file holds the exact messages the official launcher sends: get the server list, log in, check a server's status, take a number in the login queue.

Safety rule in this file: your password is only ever sent to an address ending in `.ddo.com`, over an encrypted (HTTPS) connection. Anything else is refused.

### Launcher.cs: starting a character
Runs the five steps from "The big picture". It also:
- refuses to log in an account that's already in the game, since DDO would kick the first one off;
- makes a copy of your game settings for each character (`UserPreferences-Name.ini`), so one character can be windowed and another full-screen.

### WindowTools.cs: finding and moving game windows
Uses Windows' own window functions to find the game window (Windows calls its type "Turbine Device Class"), rename it and move it. It also finds where DDO is installed and asks all game windows to close.

### Placement.cs: window spots
Works out where "left half of monitor 2" actually is in pixels, and draws the small monitor map in the character editor.

### Hotkeys.cs: Ctrl+Tab window switching
Watches which window is in front. While a DDO window is in front, it asks Windows to tell Hireling whenever Ctrl+Tab (or the key you chose) is pressed; as soon as another program is in front it lets the key go again, so your browser's Ctrl+Tab still works. When that happens it brings the next game window to the front, in Party list order.

### Patcher.cs and ptchrun.c: updating the game
DDO comes with its own patching code, `patchclient.dll`. That file is old 32-bit code, and Hireling is 64-bit, so the two can't talk directly. `ptchrun.c` is a tiny 32-bit go-between: Hireling runs it, it runs DDO's own patcher, and Hireling shows the progress. This is the same patch process the official launcher uses.

### LayoutBuilder.cs: reading and building UI layouts
DDO saves UI layouts as small XML text files in `Documents\Dungeons and Dragons Online\ui\layouts`. Every window is stored as a position and size measured as a fraction of the screen (0.5 = halfway across).

Hotbars are always the same size in pixels, about 402 × 44, so Hireling can work out which screen size a layout was made for. It then:
- **fits** a layout to another screen size, keeping each window the same pixel size and on the same edge;
- **arranges** hotbars in the pattern you pick (bottom centre, split and so on);
- **saves** the result as a new `.layout` file that DDO can load with `/ui layout load Name`.

### LayoutsPage.cs: the UI Layouts tab
The screen you see: your layouts list, the options and the preview drawing. It uses LayoutBuilder for the actual work.

### DdoMlImport.cs: importing from DDO-ML
Reads the old DDO-ML launcher's settings file and copies your accounts, characters and shortcuts into Hireling. DDO-ML scrambled its passwords with a key kept in `ddo-ml.ini`, so this file unscrambles them with that key, then re-protects them the Hireling way.

### IniFile.cs: editing settings files
Changes a few lines in DDO's `UserPreferences.ini` (for example, windowed or full-screen) without touching the rest of the file.

### MainForm.cs: the main window
The largest file. It builds the tabs (Party, Accounts, UI Layouts, Settings, Help) and connects every button to the code above. It also runs the server lights and the crash watcher: when a game closes with an error, it offers to log that character back in.

### Dialogs.cs: pop-up windows
The "Add account" and "Edit character" windows.

### Theme.cs: the look
Colours, fonts, rounded buttons, the lantern logo (drawn in code, not an image), the tick boxes and the server lights.

### Updater.cs: update from the launcher
Checks the latest release on GitHub for a newer Hireling.exe, downloads it, renames the running copy to Hireling.exe.old, puts the new one in its place and restarts. **To turn it on, put your GitHub "owner/name" in `DefaultRepo` at the top of Updater.cs** (or in Settings > Tray and updates). Each release needs a tag like `v0.14.0` and the file `Hireling.exe` attached.

### MainForm.Extras.cs: timers, tray icon, updates
The Timers tab (countdowns you start yourself), the system tray icon and its menu, and the "new version" check.

### Preloader.cs: loading game files into memory
Reads DDO's `.dat` files once, at low disk priority. Windows keeps recently read files in spare memory, so when the game asks for them they come from there instead of the disk. It leaves a quarter of your memory (at least 4 GB) alone, and Windows takes the rest back whenever a program needs it. "Would it help?" times small scattered reads from your disk against the same reads from memory.

### LoadScreenDetector.cs and LoadScreenHelper.cs: load screens
Off unless you turn it on. A few times a second, the Helper takes a tiny 160 × 90 picture of the DDO window in front. The Detector learns which pixels stay put while the view moves (your hotbars), and calls it a load screen when most of those vanish along with the world behind them and the picture then stands still. The Helper then taps Esc, writes down how long the load took, or both. It checks the picture again before every tap, and only taps the DDO window you're playing.

### BonusFeed.cs and BonusPill.cs: bonus days
BonusFeed reads DDO's official launcher news feed (its address comes from DDO's own launcher settings, "URL.NewsFeed") and picks out bonus posts and their dates. A date with no time counts to the end of that day, US Eastern. BonusPill is the gold pill next to the server lights and its details pop-up.

### GhostView.cs: the ghost view
The see-through window from the UI Layouts tab. It shows your layout at in-game size, over a DDO window, a monitor or a screenshot, and lets you drag, resize and nudge each window and hotbar (with snapping and undo). It is just a normal window on top of the game: it never reads or changes the game, and saving writes an ordinary .layout file.

### DarkControls.cs: more of the look
The dark dropdowns, the status bar at the bottom, the gold line under the tabs, section cards and titles, keycaps on the Help page, the fold-away Adventure log header, the "No characters yet" messages, and the icons (from the icon font built into Windows). It also asks Windows for dark scrollbars.

### DDOLauncher.csproj: the build recipe
Tells the build tool what to make: the program's name (Hireling), version, icon and which files go in.

---

## Building it yourself (optional)

1. Install the **.NET 10 SDK** from Microsoft.
2. Open a Command Prompt in the `source` folder.
3. Type `dotnet build -c Release`. The program appears under `bin\Release`.

You don't need to do this to use Hireling. It's here so you, or anyone you share it with, can check exactly what it does.
