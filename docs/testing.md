# Manual smoke checklist

Use disposable Pi sessions and generic display labels. Start Pi Pulse, install
the reporter, and set the host receiver URL in `~/.pi/agent/extensions/pi-pulse.json`
for both sessions. Install `@eko24ive/pi-ask` 1.1.0 or newer for the session that will request input.
Use Pi 1.8.x.

1. Start both sessions. Check that two rows appear with project folder names,
   even if both folders are the same. Give a session a long title with `/name`.
   With **Auto-fit panel** on (the default), confirm that the title stays on
   one line and the panel widens without waiting for a heartbeat. Verify that
   the folder name (not its path) appears under the title and isn't repeated
   for an unnamed session. Check that the Ready timer counts up across
   heartbeats and a rename.
2. Hide the panel and open `/settings`, then `/ask-settings`, while Ready.
   Neither should change the tray icon, reopen the panel, or notify. Keep one
   agent busy (e.g. ask it to run a harmless wait command). In the other,
   have the agent call `ask_user` with two simple choices. Verify the
   Ask row sorts above Working and the tray icon switches from pulsing blue
   to a solid amber tile with a large dark `!` that is readable at normal
   tray size. Hover to check the **Input needed** tooltip. Leave Ask open for
   at least two heartbeats and check that Windows is notified only once (allow
   notifications on the test desktop).
3. Answer or dismiss in the original Pi terminal. Ask should clear immediately
   to Working if the agent is still running, then Ready once Pi settles.
   Check that the tray icon resumes pulsing if another session is still
   Working, then stays gray once all sessions are Ready. With a Working
   session, turn off Windows **Animation effects** and confirm the icon stays
   blue and steady; turn effects back on and confirm it pulses again.
   Confirm that the idle timer disappears on Ask or Working and starts over
   at Ready. Repeat with the other Ask exit path if possible.
4. Leave a new Ask open. Exit Pi Pulse using the tray menu and reopen it.
   Wait for reports: the two rows should reappear and the old Ask must not
   notify again.
5. Force-close the Pi process while it has an open Ask. After 25 seconds its
   row should say Disconnected, and after 90 seconds it should be gone. The
   other session should stay connected. Verify the tray icon no longer shows
   Attention for the disconnected Ask.
6. With auto-fit on, add and remove sessions. Check that the panel grows and
   shrinks without a scrollbar when all rows fit. Drag near the monitor's
   bottom-right corner and grow the list again; the panel should stay visible.
   With more rows than the screen can fit, check that the list scrolls and
   the header stays visible and aligned. On a small monitor, a title that
   cannot fit should ellipsize, not wrap. If available, drag between monitors
   with different work areas and scaling.
   Turn **Auto-fit panel** off in the tray and confirm you can resize from an
   edge and titles wrap again. Toggle it on and off and confirm the manual
   size is restored. Click × to hide the panel and reopen it via the tray;
   sessions should keep updating while hidden. Exit and restart Pi Pulse.
   The auto-fit setting and panel position should persist, as should the panel
   size in manual mode. Repeat in manual mode after snapping with Win+Left or
   Win+Right. If two monitors are available, check a placement that spans both,
   then disconnect one monitor and confirm the panel reopens on a visible screen.
7. Under a fresh Windows user, check that **Always on top** is checked in the
   tray menu and the panel stays above normal windows. Uncheck it and confirm
   other windows can cover the panel. Exit via the tray, restart, and confirm
   it is still unchecked. Re-enable it and confirm it stays checked after
   another restart.
8. Check that **Toggle panel with Ctrl+Alt+Shift+F8** is off by default. Enable
   it, put another app in the foreground, and press the shortcut: Pi Pulse
   should hide, then show on the next press. Check that the shortcut restores
   a minimized panel and toggles just once when held. Restart Pi Pulse and
   check that the shortcut still works. Disable it and verify the chord no
   longer toggles the panel. With another app registered for the same chord,
   check that Pi Pulse reports it unavailable and the tray still works.
9. With one `1189:8890` USB keypad connected and `MINI KeyBoard` closed, enable **Keypad status lights** in the tray.
   Check for purple when an Ask is the only active session and when another
   session is Working. Leave Ask open across heartbeats; the lights should not
   blink again. Clear Ask and check for rainbow if a session is still Working,
   then off once nobody is working or waiting for input. Unplug and reconnect
   during Ask and check that purple returns. While purple, disable the setting
   and verify the lights go off. Repeat after restart to confirm that the
   setting persists.
10. Check that **Show panel when input is needed** is on by default. Hide the
    panel, leave another app focused, and trigger a new Ask. The panel should
    reopen without taking keyboard focus. Hide it again and verify it stays
    hidden across heartbeats for the same Ask. Trigger a second Ask from
    another session while the first is still waiting; the panel should reopen
    even if the tray notification is delayed. Repeat with a minimized panel.
    Turn the option off and confirm a new Ask still notifies and changes the
    tray icon but leaves the panel hidden. Restart and check that the option
    remains off. Re-enable it and confirm a subsequent new Ask opens the panel.
11. If available, run a reporter in the Hyper-V Windows guest and another in
    its WSL distro. With LAN HTTP enabled and no token configured, check
    that the private-IP `/health` returns 204 and both labels appear. With
    guest HTTPS instead, check health using trusted TLS and verify the labels
    with the shared token. A guest-only success is not a nested WSL test.
12. From a permanent folder with spaces in its path, open Pi Pulse normally and check that the panel shows.
    On a fresh Windows user, **Start with Windows** should be unchecked. Enable it, exit Pi Pulse, and sign out and
    back in. Check that the tray icon appears, the panel stays hidden, and the receiver health endpoint returns 204.
    With the global hotkey enabled, press it to open the panel before clicking the tray icon. Disable startup and
    sign out and back in again; Pi Pulse should not launch.
13. In an interactive Pi session, launch a headless subagent that loads the Pi Pulse reporter. Keep it running for
    at least one heartbeat (five seconds). Check that the main session still updates and that no subagent row or
    Ask alert appears.
