# Pi Pulse

Pi Pulse is a Windows tray panel for Pi coding-agent sessions. It shows **Ready**, **Working**, or **Ask** for each
interactive main session (terminal or RPC), including sessions in a Hyper-V guest and WSL. Headless runs, including
subagents, do not appear. Sessions waiting for input appear first. Reply in the original Pi client; Pi Pulse cannot
send answers or focus a terminal.

![Pi Pulse panel showing an Ask session above a Working session](docs/panel.png)

## Install on one Windows PC

1. Download [PiPulse-win-x64.zip](https://github.com/olsh/pi-pulse/releases/download/v0.9.1/PiPulse-win-x64.zip),
   extract it, and run **PiPulse.exe**. Keep the files together; the package is self-contained and doesn't require a
   separate .NET installation. Closing the panel hides it. Click the tray icon to reopen it, or right-click and choose
   **Exit** to stop the receiver.
2. With Pi 1.8.x, install one copy of the reporter. If switching from an older release or a local checkout, remove the
   old reporter with `pi remove <source>` (use the source shown by `pi list`). Then run
   `pi install git:github.com/olsh/pi-pulse@v0.9.1`.
   For development, use `pi install .` from a checkout instead.
3. Create `~/.pi/agent/extensions/pi-pulse.json` (under your custom Pi agent directory if you use one):

   ```json
   {
     "url": "http://127.0.0.1:47832",
     "label": "Windows host"
   }
   ```

4. Start Pi or run `/reload` in an open Pi session. **Always on top** is enabled by default. To change it,
   right-click the tray icon and select **Always on top**. Pi Pulse remembers your tray settings, panel position, and
   manual panel size after a restart.

**Auto-fit panel** is on by default. Pi Pulse widens for one-line titles and grows or shrinks to fit the session list.
If the list exceeds the monitor's usable height, it scrolls; titles too wide for the monitor are shortened with an
ellipsis (hover to read the full title). Turn off **Auto-fit panel** in the tray menu to resize by hand and wrap titles.

A **Ready** badge shows how long Pi Pulse has seen the session idle, for example **Ready · 3m**. The timer starts over
when the session returns from Working, Ask, or a disconnect. Restarting the desktop app also resets the timer.

Pi Pulse uses Pi's existing session name (including names from `pi-convo-title` and `/name`).
The session's working directory name appears below the title, without its parent path. An unnamed session shows the
directory name just once. The subtitle requires desktop and reporter v0.4.0 or later. After updating the reporter,
run `/reload` in open Pi sessions, including those in a guest or WSL. **Ask** requires
[`@eko24ive/pi-ask`](https://github.com/eko24ive/pi-ask) 1.1.0 or newer. Only an open question from pi-ask temporarily
overrides Ready or Working. Settings and other extensions’ dialogs do not trigger Ask. When a new Ask is announced,
Pi Pulse shows the panel without stealing keyboard focus. You can turn this off in the tray menu under
**Show panel when input is needed**; Pi Pulse remembers your choice. If you hide the panel, the same Ask won't reopen it.

Pi Pulse also submits one Windows notification per Ask; Windows notification settings and Do Not Disturb can suppress
it. Reports are best effort, so an Ask may appear in the session list without an alert if the receiver cannot be reached
when it is first announced.

### Tray icon status

- **Solid amber with a large dark `!`:** At least one session needs input. This takes priority over Working, even if
  notifications are suppressed.
- **Pulsing blue:** At least one session is working and none needs input. When Windows animation effects are off, the
  blue icon stays steady.
- **Steady gray:** No session is working or waiting for input, including when none are connected.

Hover over the icon to read the current status.

### Start with Windows

Turn on **Start with Windows** in the tray menu to launch Pi Pulse when you sign in. It's off by default. At sign-in,
the receiver starts and the tray icon appears without opening the panel. Click the tray icon to open the panel.
Starting `PiPulse.exe` manually when it isn't already running still opens the panel. If you move the app, turn the
setting off and back on from its new location. Turn it off before deleting the app. Windows can also disable registered
startup apps in **Settings → Apps → Startup**.

Startup uses the Windows sign-in environment. If your receiver needs custom settings, set them for your Windows user
rather than only in the PowerShell window you normally launch from. Don't put tokens or certificate passwords in the
startup command.

### Global hotkey

Right-click the tray icon and enable **Toggle panel with Ctrl+Alt+Shift+F8**. The shortcut is off by default. Once
enabled, it hides a visible panel or brings back a hidden or minimized one. Pi Pulse remembers the setting. If Windows
says the shortcut is unavailable, free it in the other app, then turn the setting off if checked and enable it again.

To use a programmable USB keypad, assign the whole chord as a single keypress, not a sequence of separate keystrokes. Pi
Pulse uses the same shortcut whether it comes from the keypad or a regular keyboard.

### Keypad status lights

For a compatible `1189:8890` USB keypad, close `MINI KeyBoard` and enable **Keypad status lights** in the tray menu.
This setting is off by default and persists across restarts. Connect just one compatible keypad at a time.

- **Purple (mode 1):** At least one session needs input, even if another is Working. The keypad briefly blinks before
  settling to purple.
- **Rainbow (mode 2):** At least one session is Working and none needs input.
- **Off (mode 0):** No session is working or waiting for input, including when none are connected.

Pi Pulse changes the live mode only; no keypad settings or key bindings are saved. Turning off the feature or exiting
Pi Pulse clears the lights if it can. Reconnect the keypad to restore its saved lighting.

### Configuration

In the global `extensions/pi-pulse.json`, `url` is the receiver origin (no endpoint path): loopback HTTP, opt-in LAN
HTTP by private IPv4 address, or authenticated HTTPS. `label` is optional and defaults to `Local`. The reporter does not
send updates without a valid settings file. If upgrading from the environment-based reporter, move `PI_PULSE_URL` and
`PI_PULSE_LABEL` into `url` and `label`; the reporter no longer reads those variables. Keep tokens out of the JSON file.

| Environment variable     | Where   | Meaning                                                                                                                       |
|--------------------------|---------|-------------------------------------------------------------------------------------------------------------------------------|
| `PI_PULSE_TOKEN`         | Both    | Optional for host-only loopback, required for HTTPS. Not used for LAN HTTP. 32–256 printable ASCII characters without spaces. |
| `PI_PULSE_PORT`          | Desktop | Listener port; defaults to `47832`. Update all reporter URLs if changed.                                                      |
| `PI_PULSE_HTTP_ADDRESS`  | Desktop | Adds HTTP on a specific private IPv4 address assigned to the host. Use instead of guest HTTPS settings.                       |
| `PI_PULSE_HTTPS_ADDRESS` | Desktop | A specific private IPv4 address assigned to the Windows host's guest-facing interface. Adds HTTPS on this address.            |
| `PI_PULSE_CERT_PATH`     | Desktop | Path to a PFX containing the TLS certificate and private key.                                                                 |
| `PI_PULSE_CERT_PASSWORD` | Desktop | PFX password, if required.                                                                                                    |

## Hyper-V guest and nested WSL

The default listener is **IPv4 loopback only**. For guest reports, choose either plain HTTP on a trusted private network
or authenticated HTTPS. Do not port-forward to the internet.

### Plain HTTP on a trusted LAN

LAN HTTP requires Pi Pulse `v0.2.0` or newer on both ends. It needs no certificate or token. Session metadata is
unencrypted, and any client that can reach the port can submit reports. Only use this on a trusted network. The
reporter ignores `PI_PULSE_TOKEN` for LAN HTTP URLs so credentials are not sent in cleartext.

1. On the host, exit the tray app. From the directory containing the updated `PiPulse.exe`, run in PowerShell:

   ```powershell
   $env:PI_PULSE_HTTP_ADDRESS = '<host-private-ip>'
   Start-Process .\PiPulse.exe
   ```

   Use the host's IPv4 address on the guest-facing network, not the guest IP. Leave `PI_PULSE_HTTPS_ADDRESS`,
   `PI_PULSE_CERT_PATH`, `PI_PULSE_CERT_PASSWORD`, and `PI_PULSE_TOKEN` unset for token-free HTTP.
2. If Windows Firewall blocks the guest, add an inbound rule from an elevated PowerShell, scoped to the guest IP:

   ```powershell
   New-NetFirewallRule -DisplayName 'Pi Pulse guest HTTP' -Direction Inbound -Action Allow `
     -Protocol TCP -LocalAddress '<host-private-ip>' -LocalPort 47832 -RemoteAddress '<guest-source-ip>'
   ```

3. In the guest, install the current reporter and set `~/.pi/agent/extensions/pi-pulse.json` to
   `{"url":"http://<host-private-ip>:47832","label":"Windows guest"}` using the numeric IPv4 address. Check that
   `curl.exe -i http://<host-private-ip>:47832/health` returns **204**, then start Pi (or run `/reload`). In WSL, use
   the distro's own reporter, settings and `curl`. The host reporter can keep using `http://127.0.0.1:47832`.

### Authenticated HTTPS

Keep certificates and secrets outside this repository. Leave `PI_PULSE_HTTP_ADDRESS` unset.

1. Choose the host's private, guest-reachable Hyper-V adapter IPv4 address. Choose a DNS name such as `<host-dns-name>`
   that both the Windows guest and its WSL distro resolve to that address. Alternatively, use the private IP in URLs and
   put that address in an **IP SAN** on the certificate. Do not use `localhost` from the guest or WSL: it is not the
   physical host.
2. Obtain a server-auth certificate from your private CA with the URL hostname (or IP) in its **Subject Alternative
   Name**. Export a password-protected PFX with the private key and any intermediate certificates. Distribute only the
   trusted CA certificate to clients, not the PFX. Verify the CA's fingerprint out of band before adding trust.
3. On the **physical host**, open PowerShell 7, exit the running tray app, and start it in the configured shell:

   ```powershell
   $env:PI_PULSE_HTTPS_ADDRESS = '<host-private-ip>'
   $env:PI_PULSE_CERT_PATH = 'C:\path\to\pi-pulse.pfx'
   $env:PI_PULSE_CERT_PASSWORD = Read-Host 'PFX password' -MaskInput
   $env:PI_PULSE_TOKEN = Read-Host 'Shared token' -MaskInput
   Start-Process .\PiPulse.exe
   ```

   Generate a strong random token, for example with
   `[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))` in a private PowerShell 7
   session. Transfer it securely to each reporter. The token also protects loopback posts when set; host reporters still
   use the loopback URL but must supply the token.
4. If Windows Firewall blocks the guest, add an inbound allow rule for **that private interface/IP, port, and the
   expected guest source IP(s)**, not all interfaces or all remote addresses. For example, from elevated PowerShell on
   the host:

   ```powershell
   New-NetFirewallRule -DisplayName 'Pi Pulse guest HTTPS' -Direction Inbound -Action Allow `
     -Protocol TCP -LocalAddress '<host-private-ip>' -LocalPort 47832 -RemoteAddress '<guest-source-ip>'
   ```

   Use the source address seen by the host. Nested WSL might appear as the Windows guest's address (NAT), or have its
   own route/source address. Hyper-V Default Switch addresses may change; verify the actual route after a reboot.

### Verify Windows guest

In the **guest**, install the verified CA certificate in an appropriate Windows Trusted Root Certification Authorities
store, unless it is already trusted. Install the reporter as above and create the guest's
`~/.pi/agent/extensions/pi-pulse.json` with `{"url":"https://<host-dns-name>:47832","label":"Windows guest"}`. Then run
in PowerShell 7:

```powershell
Test-NetConnection '<host-dns-name>' -Port 47832
curl.exe --fail --silent --show-error -w "%{http_code}`n" 'https://<host-dns-name>:47832/health'
$env:NODE_USE_SYSTEM_CA = '1'
node -e "fetch(process.argv[1]).then(r => { console.log(r.status); process.exitCode = r.status === 204 ? 0 : 1 }).catch(e => { console.error(e.cause ?? e); process.exitCode = 1 })" 'https://<host-dns-name>:47832/health'
$env:PI_PULSE_TOKEN = Read-Host 'Shared token' -MaskInput
pi
```

### Verify WSL inside the guest

Install the reporter **inside the WSL distro** as above. Create the distro's `~/.pi/agent/extensions/pi-pulse.json` with
`{"url":"https://<host-dns-name>:47832","label":"Guest WSL"}`. Use Linux `node` and `pi`, not their Windows
counterparts:

```bash
getent ahostsv4 '<host-dns-name>'
curl --fail --silent --show-error -w '%{http_code}\n' 'https://<host-dns-name>:47832/health'
export NODE_EXTRA_CA_CERTS=/path/to/verified-root-ca.pem  # Node needs to trust the same CA
node -e "fetch(process.argv[1]).then(r => { console.log(r.status); process.exitCode = r.status === 204 ? 0 : 1 }).catch(e => { console.error(e.cause ?? e); process.exitCode = 1 })" 'https://<host-dns-name>:47832/health'
read -rs -p 'Shared token: ' PI_PULSE_TOKEN; printf '\n'; export PI_PULSE_TOKEN
pi
```

For `curl`, install the CA in the distro's trust store or add `--cacert /path/to/verified-root-ca.pem` to that test. On
Windows you can use `NODE_EXTRA_CA_CERTS` with a verified local PEM file instead of `NODE_USE_SYSTEM_CA`. Node reads CA
settings when it starts. Neither test requires a token; `/health` returns **204** without any session data. Confirm that
the labeled row appears to verify authenticated reporting.

### Troubleshooting

- **Host: no row.** Try `curl.exe -i http://127.0.0.1:47832/health`. If that works, check `pi list` and
  `~/.pi/agent/extensions/pi-pulse.json`, then run `/reload`. If the desktop uses a shared token, the Pi process must
  have the same `PI_PULSE_TOKEN` at launch. Allow up to five seconds after starting or reconnecting.
- **Guest/WSL: timeout or refused.** Check resolution and route independently in each environment. The host has to
  listen on its guest-facing IP, not the guest IP. Check the exact firewall scope and source address. WSL can use a
  different route and resolver from Windows.
- **TLS fails.** Check expiry, certificate chain and hostname/IP SAN. If `curl` works but the Node check fails, fix
  Node's trust configuration. Don't disable certificate verification.
- **Health works but nothing appears.** `/health` does not check auth. If using a shared token, confirm the identical
  token is present in both process environments. For token-free LAN HTTP, leave it unset. HTTPS configuration does not
  make the local URL an HTTPS endpoint.
- **No Ask notification.** If the row never shows **Ask**, make sure `@eko24ive/pi-ask` 1.1.0 or newer is installed in
  the same Pi session and test with `ask_user`. Settings dialogs and shell prompts do not count. If the row shows
  **Ask** but no notification appears, check Windows notifications and Do Not Disturb.

## Development

On Windows with the .NET 11 SDK and Node.js 24:

```sh
dotnet build PiPulse.slnx -c Release
dotnet test PiPulse.slnx -c Release --no-build
npm ci --ignore-scripts
npm run check
npm test
```

The desktop hosts its receiver in the WPF process. Data stays in memory. The reporter sends a random process ID,
sequence and Ask counters, session title, directory basename, environment label, and status over HTTP(S); it never
sends prompt text, answers, transcripts, full paths, or saved session IDs. Use the extension only with a receiver you
control: titles and folder names are visible to that receiver.

Snapshots are sent on changes and every five seconds. Old or duplicate sequences cannot refresh a row. After 25 seconds
without a fresh snapshot the row shows **Disconnected** (not Ask); after 90 seconds it is hidden. A restarted receiver
repopulates from heartbeats without repeating already attempted notifications. A normal exit also ages out if no new
reports arrive. See [the smoke checklist](docs/testing.md) for hands-on validation.
