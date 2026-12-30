# Hireling

A multi-account launcher for Dungeons & Dragons Online (Windows), in the spirit of the old DDO-ML.

## What it does

- Saves any number of DDO accounts (passwords encrypted with your Windows login).
- Logs straight into a named character, or stops at character select if you leave the name blank.
- **Party tab:** tick the characters you want and press **Launch party**. Double-click a character (or right-click > Play just this character) to play just that one. While it's working, the button turns into **Stop**.
- One character per account: ticking a second character on the same account unticks the first, and an account that's already in game is refused. The Status column shows who is in game.
- **Saved parties:** tick characters → *Save ticked as party...*.
- **Per character:** server, window title, **window mode** (windowed with an optional size, fullscreen windowed, fullscreen), **window spot** (fill a monitor, half, quarter, or an exact remembered spot), and game folder (e.g. Lamannia).
- **Remember window spots:** launch your party, drag the windows where you want them, press *Remember window spots*. Next time each window opens in the same place.
- **Switching games:** Ctrl+Tab jumps to the next game window, Ctrl+Shift+Tab to the previous one, and Ctrl+Alt+1 to 9 jumps straight to a game (in Party list order). Change the key in Settings. Hireling has to stay open (minimized is fine).
- **After a crash:** if a game closes with an error, Hireling offers to log that character back in (Settings > When a game closes: offer, do it automatically, offer on every close, or do nothing). "Close all games" never triggers it.
- **UI Layouts tab:** pick one of your saved DDO UI layouts, a screen or window size, how many hotbars and how to arrange them; the preview shows the result. *Save to DDO* writes it into your DDO layouts folder and copies `/ui layout load <name>` so you can paste it in game. Import/Export share layouts with friends.
- **New, edit and delete layouts:** *New layout...* asks how many hotbars (up to 21) and chat windows (up to 8), then opens the **ghost view**: a see-through copy of the layout over your game (or a screenshot) where you drag, resize, line up and snap everything, then save it to DDO. Deleting asks first and goes to the Recycle Bin; editing keeps a `.layout.bak`.
- **Timers tab:** pick a raid (type part of its name to jump to it) and Hireling counts down the 2 day 18 hour raid lockout per character, with a pop-up when it's done.
- **Log raid:** after a raid, one press (Timers tab, tray menu, or a key you choose in Settings) starts the timer for everyone who was there and adds the run to your raid history. *Next unlocks* shows who can raid now and who comes off timer when; *Copy for Discord* turns that into a message with times in each reader's own time zone.
- **Find raids** (optional, off by default): suggests raids to log, from the fan site DDO Audit and/or the list you get by typing `/quest` in game. You tick the ones that are right. Turn either on under Settings > Finding raids.
- **Search, tags and notes:** tag characters (e.g. "raid", "farm"), keep notes on each, and search the Party list by name, tag, note, account or server (Ctrl+F). `server:thrane`, `account:`, `name:`, `tag:` and `note:` look in one place only. Each server has its own color, and a dot shows which characters share an account. The arrow buttons change the order.
- **Window setups:** keep several window arrangements (e.g. two monitors, laptop), switch between them under the Party list or from the tray, and move games that are already open.
- **Login hiccups:** if DDO's servers time out or answer with an error, Hireling tries again up to three times (after 2, 5 and 10 seconds). A wrong password is never retried.
- **Backups:** the last 10 copies of your settings are kept automatically, and the newest is offered if the settings file is ever damaged. Settings > Your data also has export (without passwords by default), import and restore.
- **Bonus days:** a pill in the header shows when a DDO bonus event (from the official launcher news feed) is running and until when.
- **Color themes:** seven looks under Settings > Appearance, including a light one. Lantern (charcoal, gold and crimson) is the default.
- **System tray:** minimize (and optionally close) to the lantern by the clock; right-click it to launch a party, see the server or close games.
- **Update Hireling** (button at the top right): gets the newest version from this GitHub page, checks it, installs it and restarts, keeping your settings. Hireling also looks by itself when it starts and lights the button up when there's a new version; you can turn that off under Settings > Tray and updates.
- **Help tab:** short how-to for everything.
- **Copy diagnostics** (Help tab): copies a report to paste into a bug report: versions, settings, the last error and the end of the Adventure log. Login names, character names, folders, passwords and ids are taken out, and Hireling doesn't send it anywhere. Read it over before you post it.
- **Server light** (top right): green = online, amber = queue/busy, red = offline, grey = closed. Hover for every server. Click it to choose which server it shows, turn the Lamannia light on or off, or check now.
- **Lamannia light:** a second light next to it for the preview server. It's grey (closed) most of the time, between previews. Click to re-check.
- **Ticking:** click the tick box at the left edge of a row; one click = one toggle. Clicking elsewhere on the row only highlights it.
- **Update game:** runs DDO's own patcher with progress. Optional "update before launching".
- **Settings > Import from DDO-ML...:** pick your old `ddo-ml.xml`; accounts, characters, window names and multi-account shortcuts (as saved parties) come across. DDO-ML's encrypted passwords are decrypted when its `ddo-ml.ini` sits next to the xml.
- Only the current servers are listed (the retired "[Old]" worlds are hidden).

## Install

1. Put `Hireling.exe` anywhere (e.g. `C:\Games\Hireling\`).
   - The small build (~0.4 MB) needs Microsoft's free **.NET 10 Desktop Runtime**; Windows offers the download the first time if it's missing.
   - The standalone build (~50 MB) needs nothing installed.
2. Windows SmartScreen may warn because the exe isn't code-signed: *More info* → *Run anyway*.
3. **Settings:** check the DDO game folder (it tries to find it) and pick a default server.
4. **Accounts:** add each login. *Check login* confirms it and lists the account's DDO subscriptions.
5. **Party:** add characters, tick, launch.

## Command line

`Hireling.exe --party "Raid team" --exit` · `Hireling.exe --char Name [--char Other] --exit` · `Hireling.exe --update`

## Notes

- Window modes work through a per-character copy of your normal `UserPreferences.ini` (`Documents\Dungeons and Dragons Online\UserPreferences-<Name>.ini`) with only the window settings changed, so graphics, keymaps and UI layouts stay shared.
- Updating: close all game windows first. If DDO is under Program Files, Windows asks for administrator permission. The patcher is 32-bit, so Hireling runs it through a tiny helper (`ptchrun.exe`, source in `source/ptchrun.c`) unpacked into `%LOCALAPPDATA%\Hireling`.
- "Seconds between launches" (default 8) spaces logins so the login server doesn't throttle you.
- Settings live in `%APPDATA%\Hireling\config.json` (moved automatically from the old `DDOLauncher` folder). Put a `config.json` next to the exe for portable mode. Backups are in the `backups` folder beside it and the raid history in `raid-log.json`.
- An exported file contains login names and notes even without passwords. Importing one never changes where Hireling gets its own updates, and ignores folders that are not on your PC.

## Security: where your password goes

- Passwords are stored in `%APPDATA%\Hireling\config.json`, encrypted with Windows DPAPI tied to your Windows user. Copying the file to another PC or Windows user makes them unreadable. Login names are plain text.
- Anything running as *your* Windows user (including malware) could decrypt them, the same as browser-saved passwords.
- The password is only ever sent to Standing Stone Games' login server over HTTPS; Hireling refuses to send it, or the login ticket DDO gives back, to anything that isn't an `https://...ddo.com` address.
- An update to Hireling is only installed if it comes from GitHub and its SHA-256 fingerprint matches the one GitHub lists for the file. That catches damaged or swapped downloads; it can't help if someone gets into the GitHub account itself.
- No telemetry. Besides DDO's own servers (login, status pages, launcher news feed), the only other address is GitHub, to check for a new Hireling release; you can turn that off in Settings.
- Sharing with friends: the exe contains none of your data, so you can hand it out; each friend's passwords stay on their PC. Because it isn't code-signed, share it only from one trusted place.

## Building from source

`source/` is a .NET 10 WinForms project:
`dotnet publish source -c Release -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`
(builds on Linux too). `source/build-ptchrun.sh` rebuilds the small patching helper `ptchrun.exe` from `ptchrun.c`. Protocol details were cross-checked against DDO-ML and OneLauncher; no code was copied from either.

## Legal

Hireling is a free, unofficial fan-made tool. It is not made, endorsed or supported by Standing Stone Games or Daybreak Game Company. Dungeons & Dragons Online and DDO are trademarks of their respective owners; Dungeons & Dragons is a trademark of Wizards of the Coast.

Hireling only does what the official launcher does (logs in, picks a server, starts and patches the game) plus things outside the game (window placement, hotkeys, UI layout files). It does not read or change the game while it runs.

It is provided as is, without any warranty. Use it at your own risk; you are responsible for following DDO's Terms of Service and Code of Conduct.

Created by Tempus of Shadowdale.
