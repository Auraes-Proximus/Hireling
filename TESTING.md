# Hireling test checklist

Work through this top to bottom. It takes about an hour. Tick each line as you go. When something doesn't match "Expect", note the step number and send:
- a screenshot, and
- the Adventure log (click in it, press **Ctrl+A** then **Ctrl+C**, and paste it).

If Hireling ever shows "Something went wrong", also send `error.log` from Settings > **Open settings folder**.

**Before you start:** back up your settings. Go to Settings > Open settings folder and copy `config.json` somewhere safe. Also copy your `Documents\Dungeons and Dragons Online\ui\layouts` folder.

---

## A. First start (about 5 min)
1. [ ] Open Hireling.exe. **Expect:** a one-time "About Hireling" notice. Close Hireling and reopen it; the notice should not appear again.
2. [ ] Open Hireling a second time while it's already running. **Expect:** "Hireling is already running", and no second window.
3. [ ] Check the taskbar and title bar. **Expect:** the blue-flame lantern icon, and the banner reads "Gather your party · tools for DDO adventurers".
4. [ ] Click through every tab (Party, Accounts, UI Layouts, Settings, Help). **Expect:** nothing cut off or overlapping. Then make the window as small as it goes and check again.
5. [ ] Settings: is the DDO game folder filled in? If not, press Find. **Expect:** the folder that holds `dndclient64.exe`.

## B. Accounts and characters (about 10 min)
6. [ ] Accounts > add one account with the **wrong** password, then press **Check login**. **Expect:** a clear "wrong password"-type message, and no crash.
7. [ ] Fix the password and press Check login again. **Expect:** success, and the subscription list fills in.
8. [ ] Party > Add character for two characters on **different** accounts and one more on the **same** account as one of them.
9. [ ] Tick both characters on the same account. **Expect:** the first one unticks, and the log explains why.
10. [ ] Tick boxes: click each box 10 times quickly. **Expect:** each click flips it once, and nothing launches.
11. [ ] Close Hireling and reopen it. **Expect:** accounts, characters and ticks are all still there.

## C. Launching (about 15 min)
12. [ ] Double-click one character. **Expect:** the game starts, logs in and goes straight into that character. The window title reads "DDO - Name".
13. [ ] The Status column shows "● In game". Try to launch another character on that same account. **Expect:** it's refused.
14. [ ] Launch a party of two characters on different accounts. **Expect:** both log in, with the gap between them that Settings sets.
15. [ ] While a party is launching, press **Stop**. **Expect:** it stops after the current character, with no error box.
16. [ ] Set one character to **Windowed** with a window spot (say, Left half), and another to **Full-screen windowed**. Launch both. **Expect:** each opens in its mode and spot.
17. [ ] Move a window by hand, press **Remember window spots**, close the game and relaunch. **Expect:** it comes back where you left it.
18. [ ] Check your normal DDO settings (graphics, keys). **Expect:** unchanged when you use the official launcher afterwards.

## D. Switching windows (about 5 min)
19. [ ] With two games open, click into one and press **Ctrl+Tab**. **Expect:** the other game comes to the front. **Ctrl+Shift+Tab** goes back.
20. [ ] Press **Ctrl+Alt+1** and **Ctrl+Alt+2**. **Expect:** a jump to the first and second running character in your Party list.
21. [ ] Click into your web browser and press **Ctrl+Tab**. **Expect:** the browser switches tabs as normal. Hireling must not grab the key here.
22. [ ] Minimize one game, then Ctrl+Tab to it. **Expect:** it restores.

## E. Crashes and closing (about 5 min)
23. [ ] Log out of a game normally (exit to desktop). **Expect:** no "log back in?" question, and the log says "game closed ... (exit code 0x0)". **Tell me the exit code you see.**
24. [ ] Open Task Manager and **End task** on one game (this fakes a crash). **Expect:** "...closed unexpectedly. Log back in?". Answer Yes, and the character logs back in.
25. [ ] Press **Close all games**. **Expect:** every game closes and no "log back in?" question appears.

## F. Updating the game (about 5 min, more if there's a patch)
26. [ ] With no games open, press **Update game**. **Expect:** progress in the log, ending with "up to date" (or a finished patch). If Windows asks for admin permission, say yes.
27. [ ] Press it while a game is open. **Expect:** it refuses and asks you to close the games.

## G. Server lights (about 2 min)
28. [ ] Hover the light. **Expect:** a list of all servers and their state.
29. [ ] Click the light and pick a different server. **Expect:** the light switches to that server and remembers it after a restart.
30. [ ] Lamannia light: **expect** grey/closed unless a preview is running.

## H. UI Layouts (about 10 min)
31. [ ] Open the UI Layouts tab. **Expect:** your saved layouts are listed, and each says roughly what screen size it was made at.
32. [ ] Pick your usual layout, choose your monitor size, 6 hotbars, "Bottom centre, 2 columns". **Expect:** the preview shows the bars at the bottom centre.
33. [ ] Press **Save to DDO**. Start the game, paste the command (Ctrl+V) into chat and press Enter. **Expect:** the bars move to match the preview. **Note any bar that lands somewhere odd.**
34. [ ] Try a small size, like 1280x720 "Split around your character", and load it in a windowed game of that size.
35. [ ] Export a layout to your desktop, then Import it back. **Expect:** it appears in the list with a new name.

## I. Importing from DDO-ML (only if you still have its files)
36. [ ] Settings > Import from DDO-ML, and pick `ddo-ml.xml`. **Expect:** accounts and characters appear, plus a note on how many still need a password.

## J. Odd situations
37. [ ] Unplug your network (or turn off Wi-Fi) and launch. **Expect:** a clear error, no crash, and Hireling still usable.
38. [ ] Rename your DDO game folder for a moment (or point Settings at a wrong folder). **Expect:** a clear message.
39. [ ] Unplug a second monitor (if you have one) and launch a character whose window spot was on it. **Expect:** it still opens somewhere visible.

---

### Things that are known not to be tested yet
Everything here was built without a Windows PC to try it on, so you're the first real test. The riskiest parts are login (C), patching (F), crash detection (E23–24), the layout bars (H33) and DDO-ML passwords (I).
