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

Everything else (UI layouts, hotkeys, server lights) happens **outside** the game. Hireling never reads the game's memory or changes the game while it's running. One option, off by default, looks at a picture of the game window (see Find raids).

---

## The files, one by one

### Program.cs: the starting point
The first code that runs. It makes sure only one copy of Hireling is open, and catches unexpected errors: instead of vanishing, Hireling shows a message and writes the details to `error.log` next to your settings. It reads any command-line options (such as `--party "Raid team"`), loads your settings and opens the main window.

### Config.cs: your settings and saved data
Describes everything Hireling remembers: accounts, characters, parties, settings and which games are running. It saves all of it to `%APPDATA%\Hireling\config.json`, a readable text file.

**Passwords** are scrambled with **DPAPI**, a Windows feature that locks data to your Windows login. Another person, or another PC, can't unscramble them, even with a copy of the file. That's the `Secret` part of this file.

### ConfigBackup.cs: backups, export and import
Before Hireling replaces your settings file it keeps a copy in the `backups` folder: at most one every four hours of use, plus one before every import, and only the newest 10. If the settings file is ever damaged, Hireling offers the newest good copy when it starts. Export writes your settings to a file, with the passwords blanked unless you ask to keep them. Import checks that the file really is Hireling settings, then replaces yours, but keeps passwords you already had, your own update address and folders that only make sense on your PC.

### Gls.cs: talking to DDO's servers
"GLS" is the name of DDO's login system. This file holds the exact messages the official launcher sends: get the server list, log in, check a server's status, take a number in the login queue.

Safety rule in this file: your password and login ticket are only ever sent to an address ending in `.ddo.com`, over an encrypted (HTTPS) connection. Anything else is refused.

### Launcher.cs: starting a character
Runs the five steps from "The big picture". It also:
- refuses to log in an account that's already in the game, since DDO would kick the first one off;
- makes a copy of your game settings for each character (`UserPreferences-Name.ini`), so one character can be windowed and another full-screen. Characters that share a name each get a bit of their own ID in the file name.

### Retry.cs: when DDO's servers hiccup
Decides whether a failed login step is worth trying again. Timeouts, dropped connections and "server busy" answers are, up to three times with a wait of 2, 5 and 10 seconds. A refused login (such as a wrong password) never is, and neither is anything Hireling doesn't recognise. If one character uses up all the tries, the rest of the party gets one try each.

### WindowTools.cs: finding and moving game windows
Uses Windows' own window functions to find the game window (Windows calls its type "Turbine Device Class"), rename it and move it. It also finds where DDO is installed and asks all game windows to close.

### Placement.cs: window spots
Works out where "left half of monitor 2" actually is in pixels, and draws the small monitor map in the character editor. A window that covers a whole monitor is always kept as fullscreen windowed, never as a window of that size, and Hireling doesn't resize a fullscreen game while it starts. Monitors are remembered by their place and size, because their numbers change when you add one.

### DisplayOutputs.cs: which monitor is which
Asks Windows' graphics system for the order the graphics card lists your monitors in, so Hireling can write the right monitor number into DDO's settings before it starts. A fullscreen game that is moved to a monitor of another size afterwards looks stretched, so Hireling never does that.

### Profiles.cs: window setups
Keeps several named sets of window spots. The one you're using is stored on the characters themselves; switching puts those away and brings out the others.

### Hotkeys.cs: Ctrl+Tab window switching
Watches which window is in front. While a DDO window is in front, it asks Windows to tell Hireling whenever Ctrl+Tab (or the key you chose) is pressed; as soon as another program is in front it lets the key go again, so your browser's Ctrl+Tab still works. When that happens it brings the next game window to the front, in Party list order.

### Patcher.cs and ptchrun.c: updating the game
DDO comes with its own patching code, `patchclient.dll`. That file is old 32-bit code, and Hireling is 64-bit, so the two can't talk directly. `ptchrun.c` is a tiny 32-bit go-between: Hireling runs it, it runs DDO's own patcher, and Hireling shows the progress. This is the same patch process the official launcher uses. If the game folder needs administrator rights, Windows asks for permission and the helper writes its progress to a temporary file that Hireling reads. `build-ptchrun.sh` rebuilds the helper.

### LayoutBuilder.cs: reading and building UI layouts
DDO saves UI layouts as small XML text files in `Documents\Dungeons and Dragons Online\ui\layouts`. Every window is stored as a position and size measured as a fraction of the screen (0.5 = halfway across).

Hotbars are always the same size in pixels, about 402 × 44, so Hireling can work out which screen size a layout was made for. It then:
- **fits** a layout to another screen size, keeping each window the same pixel size and on the same edge;
- **arranges** hotbars in the pattern you pick (bottom centre, split and so on);
- **turns** hotbars upright or flat, which DDO records in the bar's name in the file (loading a layout doesn't turn them in game, so Hireling tells you which ones to turn);
- **numbers** bars the way DDO shows them: the main bar is 1. Inside the file DDO counts from the bar after it, so bar 9 is called `UndockedShortcut8` there;
- **saves** the result as a new `.layout` file that DDO can load with `/ui layout load Name`.

### LayoutsPage.cs: the UI Layouts tab
The screen you see: your layouts list, the options and the preview drawing. It uses LayoutBuilder for the actual work.

### ReadyLayouts.cs and ReadyLayoutDialog.cs: ready-made layouts
ReadyLayouts builds a whole layout from a few choices (screen size, hotbars, chat windows, where things go), with no saved layout needed. It places one piece at a time, each in the free spot nearest to where it belongs, so nothing covers anything else; if something really doesn't fit, it says so. The styles are the list at the top of the file: to add one, copy a line and change its numbers. Bags, bank and the character sheet aren't in these layouts, so DDO should leave them where they are. ReadyLayoutDialog is the window with the preview.

### DdoMlImport.cs: importing from DDO-ML
Reads the old DDO-ML launcher's settings file and copies your accounts, characters and shortcuts into Hireling. DDO-ML scrambled its passwords with a key kept in `ddo-ml.ini`, so this file unscrambles them with that key, then re-protects them the Hireling way.

### IniFile.cs: editing settings files
Changes a few lines in DDO's `UserPreferences.ini` (for example, windowed or full-screen) without touching the rest of the file.

### MainForm.cs: the main window
The largest file. It builds the pages (Party, Accounts, UI Layouts, Timers, Settings, Help) and connects every button to the code above. It also runs the server lights and the crash watcher: when a game closes with an error, it offers to log that character back in.

### MainForm.Shell.cs and Shell.cs: the frame around it
The sidebar, the Party tab's top and bottom rows, the "..." menu, and how everything makes room when the window gets narrow (the sidebar shrinks to icons, and less important columns step aside). It also folds and opens the Adventure log: problems open it by themselves. Shell.cs has the parts it's built from, including the details panel that lists every timer of the character you click.

### Dialogs.cs: pop-up windows
The "Add account" and "Edit character" windows. In "Edit character", the Window and Advanced parts start folded.

### Msg.cs: questions and notices
Hireling's own message box, so questions like "Remove this character?" match the theme. Start-up and crash messages still use the Windows one, which works even when Hireling itself is in trouble.

### Theme.cs: the look
Fonts, rounded buttons, the lantern logo (drawn in code, not an image), the tick boxes and the server lights. It also switches theme: `Theme.Use` swaps the colours and recolours every open window.

### Palette.cs and ThemePicker.cs: color themes
Palette.cs lists the themes, each one a set of colours; the first is the default. To add a theme, copy a block and change its colours and Id. ThemePicker.cs draws the little previews under Settings > Appearance.

### Updater.cs: update from the launcher
Checks the latest release on GitHub for a newer Hireling.exe and downloads it. Before installing, it works out the file's SHA-256 fingerprint and compares it with the one GitHub lists; if they differ, or the address isn't on github.com, nothing is installed. Then it renames the running copy to Hireling.exe.old, puts the new one in its place and restarts. Each release needs a tag like `v0.15.1` and the file `Hireling.exe` attached; GitHub makes the fingerprint by itself.

### MainForm.Extras.cs: timers, tray icon, updates
The Timers tab (countdowns you start yourself), the system tray icon and its menu, and the "new version" check.

### RaidLog.cs and MainForm.Raids.cs: the raid log
RaidLog holds the raid history (`raid-log.json`, next to your settings), works out who is off timer when, writes the Discord text, and has the small "Log raid" window. MainForm.Raids shows it all on the Timers tab. It only knows what you log.

### Find raids: RaidFinder.cs, DdoAudit.cs, QuestListReader.cs, WindowsOcr.cs, RaidNames.cs, MainForm.FindRaids.cs
Optional, and both halves are off until you turn them on in Settings. Nothing happens until you press Find raids, and only rows you tick are logged.
- **DdoAudit** asks the fan site ddoaudit.com which raids your characters left in the last 66 hours. It sends character and server names, nothing else.
- **QuestListReader** takes one picture of each game window Hireling started, wipes out everything except bright text, and reads the timers that typing `/quest` puts in the chat. It reads the picture twice; if the two readings disagree, the row says "check it". **WindowsOcr** is the text reader built into Windows, so the picture never leaves your PC. No game memory is read and no keys are pressed.
- **RaidNames** matches names that were read or spelled a little differently.

### RosterSearch.cs and Badges.cs: finding characters
RosterSearch decides which characters match the search box on the Party tab. Badges draws the coloured server names and account dots; the colours themselves are in Palette.cs (Groups).

### Diagnostics.cs and MainForm.Diagnostics.cs: Copy diagnostics
Builds the report on the Help tab. The **Redactor** takes out login names, character names, folders, passwords and ids. Of a path, only a file name it recognises is kept. It learns names whenever settings are saved or something is logged, so a name you've since changed is still caught. If you add a log message with a private name in it that isn't in the settings, teach the Redactor about it.

### MainForm.Setups.cs: window setups and settings files
The Window setup menu under the Party list, and the export, import and restore buttons in Settings.

### BonusFeed.cs and BonusPill.cs: bonus days
BonusFeed reads DDO's official launcher news feed (its address comes from DDO's own launcher settings, "URL.NewsFeed") and picks out bonus posts and their dates. A date with no time counts to the end of that day, US Eastern. BonusPill is the pill above the server lights in the sidebar and its details pop-up.

### GhostView.cs: the ghost view
The see-through window from the UI Layouts tab. It shows your layout at in-game size, over a DDO window, a monitor or a screenshot, and lets you drag, resize and nudge each window and hotbar (with snapping and undo). It is just a normal window on top of the game: it never reads or changes the game, and saving writes an ordinary .layout file.

### DarkControls.cs: more of the look
The dark dropdowns, the status bar at the bottom (with the Adventure log switch), section cards and titles, keycaps on the Help page, the Adventure log header, the "No characters yet" messages, and the icons (from the icon font built into Windows). It also asks Windows for dark scrollbars.

### DDOLauncher.csproj: the build recipe
Tells the build tool what to make: the program's name (Hireling), version, icon and which files go in.

---

## Building it yourself (optional)

1. Install the **.NET 10 SDK** from Microsoft.
2. Open a Command Prompt in the `source` folder.
3. Type `dotnet build -c Release`. The program appears under `bin\Release`.

You don't need to do this to use Hireling. It's here so you, or anyone you share it with, can check exactly what it does.
