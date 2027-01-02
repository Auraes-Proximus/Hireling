# Hireling

**A free launcher for playing Dungeons & Dragons Online on several accounts.** Tick your characters, press one button, and each one logs in and opens in its own spot on your screen.

### [Download Hireling for Windows](https://github.com/Auraes-Proximus/Hireling/releases/latest)

![Hireling's Party tab: a list of characters, with every raid timer of the selected one beside it](docs/images/party.png)

<sub>The characters and accounts in these pictures are made up.</sub>

## Highlights

- **Launch the whole party at once.** Passwords are saved encrypted, and each game goes straight to the right character.
- **Every window in its place.** Fill a monitor, a half, a quarter, or the exact spot you dragged it to. Ctrl+Tab hops between games.
- **Raid timers for everyone.** One press after a raid starts the timer for the whole party. Click a character to see all of theirs.
- **UI layouts that fit.** Fit a DDO layout to another screen size, or arrange it in a see-through view over your game.
- **Server lights and bonus days** in the sidebar.
- **Seven color themes**, including a light one.
- **Updates itself** from this page and keeps your settings.

It works outside the game: it never reads the game's memory or changes the game. See [Security](#security-where-your-password-goes).

![The Timers tab, listing every raid timer with the time left](docs/images/timers.png)

![Six of the seven color themes](docs/images/themes.png)

## Install

1. [Download `Hireling.exe`](https://github.com/Auraes-Proximus/Hireling/releases/latest) and put it anywhere, such as `C:\Games\Hireling\`.
2. Open it. If Windows says the .NET 10 Desktop Runtime is missing, accept its offer to download it (free, from Microsoft).
3. Windows may show a blue "Windows protected your PC" notice, because Hireling isn't code-signed. *More info* > *Run anyway* opens it.
4. **Settings > Game:** check the DDO game folder. Hireling tries to find it by itself.
5. **Accounts:** add each login. *Check login* confirms that it works.
6. **Party:** add your characters, tick the ones you want and press **Launch party**.

Coming from DDO-ML? **Settings > Your data > Import from DDO-ML** brings over accounts, characters and shortcuts.

## Everything it does

<details>
<summary><b>Party and launching</b></summary>

- Tick characters and press **Launch party**. Double-click a character to play just that one. While it's working, the button turns into **Stop**.
- One character per account: ticking a second character on the same account unticks the first, and an account that's already in game is refused.
- **Saved parties:** tick characters, then press the save button next to the party list at the top.
- **Details panel:** click a character to see all its raid timers (soonest first), tags, window spot and notes. The list shows the soonest timer, and a count such as "+2" when there are more. The round "i" button hides or shows the panel.
- **Search** (Ctrl+F) by name, tag, note, account or server. `server:thrane`, `account:`, `name:`, `tag:` and `note:` look in one place only. Each server has its own color, and a dot shows which characters share an account.
- Right-click a character, or use the **...** menu, to edit, remove or move it up and down.
- **Login hiccups:** if DDO's servers time out or answer with an error, Hireling tries again up to three times. A wrong password is never retried.
- **After a crash:** if a game closes with an error, Hireling offers to log that character back in. Change this under Settings > When a game closes.
- **Update game** runs DDO's own patcher. Optional: update before every launch.

</details>

<details>
<summary><b>Windows and hotkeys</b></summary>

- **Per character:** windowed, fullscreen windowed or fullscreen, and where the window goes.
- **Remember window spots** (Window setup menu): drag your games where you want them, press it, and they open there next time.
- **Window setups:** keep several arrangements, such as two monitors and laptop, and switch between them from the Party tab or the tray.
- **Switching games:** Ctrl+Tab for the next game, Ctrl+Shift+Tab for the previous one, Ctrl+Alt+1 to 9 for a certain one. Change the key in Settings. Hireling has to stay open (minimized is fine).

</details>

<details>
<summary><b>Raid timers and raid log</b></summary>

- **Log raid** (Timers tab, tray menu or your own hotkey) starts the 2 day 18 hour timer for everyone who was there and adds the run to your raid history.
- **Next unlocks** shows who can raid now and who is next. *Copy for Discord* turns that into a message with times in each reader's own time zone.
- **Find raids** (optional, off by default) suggests raids to log, from the fan site DDO Audit and/or the list you get by typing `/quest` in game. You tick the ones that are right.

</details>

<details>
<summary><b>UI layouts</b></summary>

- **Ready-made layouts:** seven complete layouts that need no saved one to start from. Pick a style and your screen size, then change the number of hotbars and chat windows and where they go.
- Or pick a saved DDO layout, a screen size, how many hotbars and how to arrange them; the preview shows the result. *Save to DDO* writes it to your layouts folder and copies the `/ui layout load` command.
- The **ghost view** is a see-through copy of the layout over your game, where you drag, resize and line up everything, and turn hotbars upright (R).
- Import and export layouts to share them. Deleting goes to the Recycle Bin, and editing keeps a `.layout.bak`.

</details>

<details>
<summary><b>Everything else</b></summary>

- **Server lights** (bottom left): green = online, amber = queue or busy, red = offline, grey = closed. Click one to choose the server or check now.
- **Bonus days:** lights up while a DDO bonus event is running, from the official launcher news.
- **Backups:** the last 10 copies of your settings are kept. Settings > Your data also has export (without passwords by default), import and restore.
- **System tray:** minimize to the lantern by the clock; right-click it to launch a party, log a raid or close games.
- **Adventure log:** folded into the bar at the bottom. Click it or press Ctrl+L. It opens by itself when something goes wrong.
- **Copy diagnostics** (Help tab): a report to paste into a bug report. Login names, character names, folders, passwords and ids are taken out, and Hireling doesn't send it anywhere. Read it over before you post it.
- **Command line:** `Hireling.exe --party "Raid team" --exit`, `Hireling.exe --char Name --exit`, `Hireling.exe --update`

</details>

## Something wrong?

Press **Copy diagnostics** on the Help tab, then [open an issue](https://github.com/Auraes-Proximus/Hireling/issues/new) and paste the report.

## Security: where your password goes

- Passwords are stored in `%APPDATA%\Hireling\config.json`, encrypted with Windows DPAPI tied to your Windows user. Copying the file to another PC or Windows user makes them unreadable. Login names are plain text.
- Anything running as *your* Windows user (including malware) could decrypt them, the same as browser-saved passwords.
- The password is only ever sent to Standing Stone Games' login server over HTTPS; Hireling refuses to send it, or the login ticket DDO gives back, to anything that isn't an `https://...ddo.com` address.
- An update to Hireling is only installed if it comes from GitHub and its SHA-256 fingerprint matches the one GitHub lists for the file. That catches damaged or swapped downloads; it can't help if someone gets into the GitHub account itself.
- No telemetry. Besides DDO's own servers (login, status pages, launcher news feed), the only other addresses are GitHub, to check for a new Hireling release (you can turn that off in Settings), and the fan site DDO Audit, only if you turn on Finding raids.
- Sharing with friends: the exe contains none of your data, so you can hand it out; each friend's passwords stay on their PC. Because it isn't code-signed, share it only from one trusted place.

## Good to know

- Window modes work through a per-character copy of your normal `UserPreferences.ini` (`Documents\Dungeons and Dragons Online\UserPreferences-<Name>.ini`) with only the window settings changed, so graphics, keymaps and UI layouts stay shared.
- Updating: close all game windows first. If DDO is under Program Files, Windows asks for administrator permission. The patcher is 32-bit, so Hireling runs it through a tiny helper (`ptchrun.exe`, source in `source/ptchrun.c`) unpacked into `%LOCALAPPDATA%\Hireling`.
- "Seconds between launches" (default 8, under Settings > Launching) spaces logins so the login server doesn't throttle you.
- Settings live in `%APPDATA%\Hireling\config.json` (moved automatically from the old `DDOLauncher` folder). Put a `config.json` next to the exe for portable mode. Backups are in the `backups` folder beside it and the raid history in `raid-log.json`.
- An exported file contains login names and notes even without passwords. Importing one never changes where Hireling gets its own updates, and ignores folders that are not on your PC.

## Building from source

[HOW-IT-WORKS.md](source/HOW-IT-WORKS.md) explains every file in plain English.

`source/` is a .NET 10 WinForms project:
`dotnet publish source -c Release -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`
(builds on Linux too). `source/build-ptchrun.sh` rebuilds the small patching helper `ptchrun.exe` from `ptchrun.c`. Protocol details were cross-checked against DDO-ML and OneLauncher; no code was copied from either.

## Legal

Hireling is a free, unofficial fan-made tool. It is not made, endorsed or supported by Standing Stone Games or Daybreak Game Company. Dungeons & Dragons Online and DDO are trademarks of their respective owners; Dungeons & Dragons is a trademark of Wizards of the Coast.

Hireling only does what the official launcher does (logs in, picks a server, starts and patches the game) plus things outside the game (window placement, hotkeys, UI layout files, timers and a raid log). It never reads the game's memory or changes the game. Optional extras that look at a picture of the game window are off unless you turn them on.

It is provided as is, without any warranty. Use it at your own risk; you are responsible for following DDO's Terms of Service and Code of Conduct.

Created by Tempus of Shadowdale.
