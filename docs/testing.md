# Manual smoke checklist

Use disposable Pi sessions and generic display labels. Start Pi Pulse, install
the reporter, and set the host receiver URL in `~/.pi/agent/extensions/pi-pulse.json`
for both sessions. Install `pi-ask` for the session that will request input.
Use Pi 1.8.x.

1. Start both sessions. Check that two rows appear with project folder names,
   even if both folders are the same. Give a session a long title with `/name`.
   Confirm that the title wraps as you resize the panel and the row updates
   without waiting for a heartbeat. Verify that the folder name (not its path)
   appears under the new title and isn't repeated for an unnamed session.
2. Keep one agent busy (e.g. ask it to run a harmless wait command). In the
   other, have the agent call `ask_user` with two simple choices. Verify the
   Ask row sorts above Working. Leave Ask open for at least two heartbeats
   and check that Windows is notified only once (allow notifications on the
   test desktop).
3. Answer or dismiss in the original Pi terminal. Ask should clear immediately
   to Working if the agent is still running, then Ready once Pi settles.
   Repeat with the other exit path if possible.
4. Leave a new Ask open. Exit Pi Pulse using the tray menu and reopen it.
   Wait for reports: the two rows should reappear and the old Ask must not
   notify again.
5. Force-close the Pi process while it has an open Ask. After 25 seconds its
   row should say Disconnected, and after 90 seconds it should be gone. The
   other session should stay connected.
6. Check that the light panel has no title, pin checkbox, or receiver details.
   Drag it by the top strip and resize it from an edge. Click × to hide it,
   then reopen it via the tray. Sessions should keep updating while hidden.
   Exit and restart Pi Pulse. The panel should reopen at its last size and
   position. Repeat after snapping with Win+Left or Win+Right. If two
   monitors are available, check a placement that spans both, then disconnect
   one monitor and confirm the panel reopens on a visible screen.
   If enough sessions are connected to scroll, check that the column headers
   stay visible and aligned with the rows.
7. Under a fresh Windows user, check that **Always on top** is checked in the
   tray menu and the panel stays above normal windows. Uncheck it and confirm
   other windows can cover the panel. Exit via the tray, restart, and confirm
   it is still unchecked. Re-enable it and confirm it stays checked after
   another restart.
8. If available, run a reporter in the Hyper-V Windows guest and another in
   its WSL distro. With LAN HTTP enabled and no token configured, check
   that the private-IP `/health` returns 204 and both labels appear. With
   guest HTTPS instead, check health using trusted TLS and verify the labels
   with the shared token. A guest-only success is not a nested WSL test.
