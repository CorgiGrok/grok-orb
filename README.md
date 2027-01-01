# Grok Orb

Grok Orb is a small, always-on-top Windows desktop widget for Grok Bot. When one of your bots sends a message, the orb changes to that bot's color and shows a speech bubble with its name and message. The orb also glows in the latest bot's color while audio is playing. Click the bubble, or click the orb shortly after a message arrives, to open that bot's chat in the Grok Bot app.

The widget needs the companion **hub**, a Python web server that runs on your always-on Grok Bot computer. The hub reads that computer's Grok Bot chat index and sends prompts through a Grok Bot webhook routine.

This is an independent project, not an official Grok or xAI product. It relies on Grok Bot's internal chat index and `grokbot://` links, which may change in future versions of the app.

## Install in 3 steps

You do not need to edit JSON, use a command line, or install a compiler.

1. **Download the installer.** Open [Releases](https://github.com/CorgiGrok/grok-orb/releases), download `GrokOrbSetup.exe`, and run it. The installer does not need administrator rights. It can add a Start menu entry and, if you want, start the orb when you sign in to Windows.
2. **Paste the setup prompt to your Grok Bot.** Open [SETUP-WITH-GROK-BOT.md](SETUP-WITH-GROK-BOT.md), copy the prompt, and paste it into the Grok Bot that lives on your always-on computer. Approve the Tailscale login if the bot asks. The bot will reply with a hub address such as `https://your-hub.your-tailnet.ts.net`.
3. **Paste the address into the orb.** On the Windows PC, install [Tailscale](https://tailscale.com/download) and sign in to the same Tailscale account. Start Grok Orb, paste the hub address, click **Test**, then **Save**.

<ins>**The orb executable is unsigned, so Windows SmartScreen may show "More info", then "Run anyway".**</ins>

VirusTotal report for `GrokOrbSetup.exe`: [6033de7442977fc14c31d275575ac7ad88d7520e9348f7fb72c647660bd6877b](https://www.virustotal.com/gui/file/6033de7442977fc14c31d275575ac7ad88d7520e9348f7fb72c647660bd6877b).

To change the hub address later, right-click the orb and choose **Settings**.

## Roadmap

Free open-source code signing through SignPath Foundation is planned. See [Code signing policy](#code-signing-policy).

## What you need

| What | Details |
| --- | --- |
| Windows PC | A 64-bit Windows PC with .NET Framework 4.5 or newer and the Grok Bot desktop app installed, so `grokbot://` links work. |
| Always-on Grok Bot computer | The computer that already runs your Grok Bots. The hub stays there. It is not a Windows one-click install. |
| Tailscale | Installed and signed in on the Windows PC and the Grok Bot computer, so the orb can reach the hub over private HTTPS. |
| Optional voice | An xAI API key on the hub enables xAI text-to-speech. Otherwise the browser's built-in speech can read replies. |

If the hub and the orb run on the same computer, the orb can connect to `http://localhost:8787` and Tailscale is not required.

## Using the orb

- Left-drag the orb to move it.
- Right-click for the menu: audio source (Grok Bot only or all system audio), test animation, show or hide message bubbles, **Look**, **Settings**, reset position, and exit.
- **Look** switches between **Orb** and **Corgi Grok logo**. Both use the same animation, glow, bubbles, clicking, and dragging. Each launch starts with Orb.
- A bubble stays up for about 8 to 12 seconds, longer for longer messages. Messages that already exist when the orb starts don't pop up.
- The first time the orb starts, it asks for the hub address and loads bot names and colors from the hub. It saves that configuration to `%APPDATA%\GrokOrb\config.json`.

## Developer build and manual setup

The steps below are for people who want to build the orb or run the hub by hand.

### Requirements

All of these must be set up. The hub and the network connection must keep running whenever you use the orb.

| What | Details |
| --- | --- |
| Always-on hub machine | A Linux machine that stays on, with Python 3.9 or newer. The Grok Bot box works. No Python packages are required. The hub needs read access to the Grok Bot chat index, `search-index.db`. |
| Grok Bot webhook routine | Required for sending messages from the hub to your bots. Without it, the hub starts in read-only mode. |
| Windows PC | A 64-bit Windows PC with .NET Framework 4.5 or newer and the Grok Bot desktop app installed. The orb builds with the C# compiler included in Windows. |
| Private HTTPS connection | The Windows PC must be able to reach the hub over HTTPS. Recommended: Tailscale on both machines, with `tailscale serve` providing HTTPS. |
| Optional voice | An xAI API key enables xAI text-to-speech. |

### 1. Create the Grok Bot webhook routine

1. In Grok Bot, create a routine triggered by a webhook.
2. Tell that routine to handle JSON requests with three fields:

```json
{"action": "ask", "bot": "<bot id>", "message": "<text>"}
```

   - When `action` is `ask`, check that `bot` is one of your configured bot IDs, reject anything else, and deliver `message` to that bot.
   - When `action` is `ping`, do nothing except acknowledge the request.

3. Save the routine's HTTPS webhook URL and secret. Put them in the hub's `.env` file below. Do not paste the secret into chat or commit it.

The hub sends the secret in both `Authorization: Bearer <secret>` and `X-Automation-Key: <secret>` headers, and treats an HTTP 200 response as success.

### 2. Configure and start the hub

On a Grok Bot computer, `python3 hub/bootstrap.py --write-config --start` discovers bots from `agents/*/profile.json` and writes the hub files. To finish a manual setup:

```bash
cp hub/config.example.json hub/config.json
cp .env.example .env
chmod 600 .env hub/config.json
```

Edit both files:

1. In `hub/config.json`, replace the example bots with your own. Each bot needs its Grok Bot agent ID, a display name, and a `#RRGGBB` color. The agent ID is also the name of that bot's folder under the Grok Bot data folder's `agents/` directory.
2. Set `dataDir` to the folder containing `search-index.db`. On a Grok Bot box this is usually `/home/box/agent-data`.
3. In `.env`, set `GROK_HUB_WEBHOOK_URL` and `GROK_HUB_WEBHOOK_SECRET` to the values from step 1.
4. If you'll use Tailscale, set `GROK_HUB_ALLOWED_HOSTS` to your hub's tailnet hostname, for example `your-hub.your-tailnet.ts.net`.

Start the hub:

```bash
./hub/start.sh
```

On Windows, or without Bash, run `python hub/server.py`.

Open `http://127.0.0.1:8787/` on the hub machine and check that your bot cards appear. In another terminal on that machine:

```bash
curl http://127.0.0.1:8787/api/latest
python3 hub/server.py --ping
```

`/api/latest` returns `{}` until a configured bot has a message in the chat index. `--ping` tests the webhook connection. Restart the hub whenever you change its configuration.

Keep the hub running. For a quick background session you can use `tmux` or `screen`. For automatic restarts on Linux, create a systemd service that runs `python3 -B /path/to/grok-orb/hub/server.py` as your normal user.

### 3. Connect the Windows PC to the hub over HTTPS

**Recommended: Tailscale**

1. Install Tailscale on the hub machine and the Windows PC, and sign both into the same tailnet. Set Tailscale to run in the background and start automatically on both machines.
2. In the Tailscale admin console, enable MagicDNS and HTTPS certificates for your tailnet.
3. On the hub machine, run:

```bash
tailscale serve --bg --https=443 http://127.0.0.1:8787
```

   `--bg` keeps Serve running in the background. Change the port if you configured the hub to use a different one.

4. Run `tailscale serve status` to see your address. It looks like `https://your-hub.your-tailnet.ts.net`.
5. Add that hostname to `GROK_HUB_ALLOWED_HOSTS` in `.env` (or to `allowedHosts` in `hub/config.json`) and restart the hub.
6. On the Windows PC, open `https://your-hub.your-tailnet.ts.net/api/latest` in a browser to confirm the PC can reach the hub.

To stop serving later, run `tailscale serve reset` on the hub machine.

**Alternative: another HTTPS reverse proxy**, such as Caddy, nginx, or a Cloudflare Tunnel. Point the proxy to `http://127.0.0.1:8787`, use a certificate your Windows PC trusts, and forward the public hostname as the `Host` header. Add that hostname to the hub's allowed hosts. If the proxy adds authentication, the orb needs a way to reach `/api/latest` and `/api/bots`, because it does not send login credentials or custom headers.

> **Warning:** The hub has no built-in login. Anyone who can reach it can read your configured bots' chats and send prompts to them. **Do not expose the hub publicly without adding authentication in front of it.** Use Tailscale Serve, which is limited to your tailnet, rather than Tailscale Funnel, which exposes the service to the public internet.

### 4. Build the orb

Copy the `orb/` folder to your Windows PC, then run this in PowerShell from that folder:

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /platform:anycpu /optimize+ /out:GrokOrb.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /win32manifest:app.manifest /resource:corgi-logo.png,GrokOrb.corgi-logo.png /resource:corgi-halo.png,GrokOrb.corgi-halo.png GrokOrb.cs
```

Start `GrokOrb.exe`. If no configuration exists, the setup window asks for the hub address. You can still place a `config.json` next to `GrokOrb.exe` or in `%APPDATA%\GrokOrb\` if you prefer. Windows may show a SmartScreen warning because the executable is unsigned.

A GitHub Actions workflow on `windows-latest` builds `GrokOrb.exe` and `GrokOrbSetup.exe`. Pushing a tag such as `v1.0.0` publishes those files to a GitHub Release.

To start the orb when you sign in, check that option in the installer, or create a shortcut to `GrokOrb.exe` and place it in the folder opened by `shell:startup` (press Win+R).

## Configuration reference

### Orb

The orb reads `%APPDATA%\GrokOrb\config.json`. If that file doesn't exist, it reads `config.json` next to `GrokOrb.exe`. The file must be JSON, at most 64 KB. The setup window writes the AppData file for you.

| Field | Required | Description |
| --- | --- | --- |
| `hubUrl` | Yes | Base URL of the hub. The orb appends `/api/latest`; a URL already ending in `/api/latest` is used as-is. Setup also requests `/api/bots`. Must use HTTPS, except plain HTTP to `localhost`, `127.0.0.1`, or `[::1`]. |
| `bots` | Yes | Non-empty list of bots. |
| `bots[].id` | Yes | Grok Bot agent ID: 1–128 letters, digits, `-`, or `_`, starting with a letter or digit. |
| `bots[].name` | Yes | Name shown in the bubble, up to 100 characters. |
| `bots[].color` | Yes | Color in `#RRGGBB` format. |

The orb ignores extra fields, so it can also read a copy of the hub's `config.json`. A separate orb file avoids copying your private webhook URL to the Windows PC.

### Hub

The hub reads `hub/config.json` and `.env` in the repository root. Non-empty process environment variables override `.env`, and `.env` overrides `hub/config.json`. You can configure the hub entirely with environment variables.

| `hub/config.json` | Environment variable | Default | Description |
| --- | --- | --- | --- |
| — | `GROK_HUB_CONFIG` | `hub/config.json` | Path to another hub JSON config. A relative path is relative to the current directory. |
| `bots` | `GROK_HUB_BOTS` | Required | List of bots. The environment variable takes a JSON array on one line and replaces the whole list. |
| `webhook.url` | `GROK_HUB_WEBHOOK_URL` | Empty | HTTPS URL of the relay routine's webhook. HTTP is allowed only for localhost. |
| `webhook.secretEnv` | `GROK_HUB_WEBHOOK_SECRET_ENV` | `GROK_HUB_WEBHOOK_SECRET` | **Name** of the variable containing the webhook secret, not the secret itself. |
| — | `GROK_HUB_WEBHOOK_SECRET` | Empty | The webhook secret. Use a different variable if you changed `secretEnv`. |
| `dataDir` | `GROK_HUB_DATA_DIR` | Empty | Folder containing `search-index.db` and, optionally, `agents/<bot id>/attachments/`. If unset or missing, chats are empty. |
| `host` | `GROK_HUB_HOST` | `127.0.0.1` | Address to listen on. |
| `port` | `GROK_HUB_PORT` | `8787` | Port to listen on. |
| `allowedHosts` | `GROK_HUB_ALLOWED_HOSTS` | Empty | Additional hostnames the hub accepts, without scheme or port. In the environment, separate them with commas. `localhost`, `127.0.0.1`, and `::1` are always accepted. |
| `hubUrl` | — | — | Unused by the hub; included so the orb can read the same file. |
| — | `XAI_API_KEY` | Empty | Optional xAI API key for text-to-speech. |

A relative `dataDir` in JSON is relative to that JSON file. A relative `GROK_HUB_DATA_DIR` is relative to the repository root.

Each hub bot needs `id`, `name`, and `color`, as in the orb. Optional fields:

| Field | Default | Description |
| --- | --- | --- |
| `title` | Empty | Short title under the bot's name. |
| `role` | Empty | Description on the bot card. |
| `avatar` | Generated initial | Image in `hub/public/avatars/`, written as `avatars/my-bot.png`. Supported: png, jpg, jpeg, gif, webp. |
| `quick` | Three generic prompts | Quick-prompt buttons. Clicking one sends that prompt immediately. |
| `voice` | `eve` | xAI voice ID. |
| `speed` | `1.0` | xAI speech speed, 0.5–2.0. |
| `browserPitch` | `1.0` | Browser speech pitch, 0–2. |
| `browserRate` | `1.0` | Browser speech rate, 0.1–10. |

### Chat index

The hub opens `<dataDir>/search-index.db` in read-only mode and reads the `messages` and `media` tables; see `hub/chat.py` for the queries. Message images are matched within each bot's attachment folder. Installing Pillow is optional; if present, the hub can also match images by their dimensions.

### Hub endpoints

| Endpoint | Purpose |
| --- | --- |
| `GET /api/bots` | Display details for configured bots. The orb setup window uses this to fill names and colors. |
| `GET /api/status` | Whether the webhook is configured. |
| `GET /api/chat?bot=<id>&limit=50` | Recent messages for one bot. |
| `GET /api/latest` | Newest message from any configured bot, polled by the orb every 4 seconds. |
| `GET /api/media/<token>` | An image attached to a displayed chat message. |
| `POST /api/send` | Send a `bot` ID and `message` to that bot as JSON. |
| `POST /api/tts` | Synthesize speech for a `bot` ID and `text` as JSON. |
| `GET /api/tts/status` | Whether xAI text-to-speech is configured. |

## Security notes

- The orb runs as the current user (`asInvoker`). It needs no administrator rights and installs no services. The setup window writes `%APPDATA%\GrokOrb\config.json`. The installer can add a Start menu shortcut and an optional sign-in shortcut.
- The orb sends GET requests only to the configured hub. It requires HTTPS except on localhost, uses normal Windows certificate checks, does not follow redirects, and limits requests with a 6-second timeout and a 64 KB response cap.
- After setup, the orb opens `grokbot://app/v1/agent?id=<id>` links only for bot IDs saved in your own orb configuration. It ignores unknown bots and uses the names and colors from that saved configuration rather than live values from later hub polls. Bubble text is drawn as plain text.
- The hub listens on `127.0.0.1` by default, checks the request hostname, and rejects cross-origin POST requests. It has no login, so keep it on a private network or put authentication in front of it.
- The hub reads the chat index without changing it. Webhook and xAI secrets stay on the hub and are never sent to the browser or the orb. Keep `.env` private and out of version control.
- Failed sends are recorded in `hub/failed-sends.jsonl`, including the message text. Generated speech is cached in `hub/tts-cache/`. Both are ignored by git and can contain private content.
- When you use xAI text-to-speech, the text to be spoken is sent to xAI. Browser speech recognition may send audio to the browser vendor.

## Code signing policy

Free code signing provided by SignPath.io, certificate by SignPath Foundation. Signing is pending approval and is not live yet.

- Committers and reviewers: [Members](https://github.com/orgs/CorgiGrok/people)
- Approvers: [Owners](https://github.com/orgs/CorgiGrok/people?query=role%3Aowner)

Privacy policy: The Windows orb contacts only the hub address the user enters, and opens a `grokbot://` chat link only when the user clicks a configured bot. This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. The companion hub, when the operator configures it, sends prompts to the Grok Bot webhook and, if an xAI API key is set, sends text to xAI for speech.

## License

The code is released under the [MIT License](LICENSE). The bundled Orbitron and Rajdhani fonts are under the SIL Open Font License 1.1; see [hub/public/fonts/OFL.txt](hub/public/fonts/OFL.txt). The Corgi Grok logo and name identify the Corgi Grok brand; if you distribute a modified version, please don't present it as the official Corgi Grok release.

Grok and xAI are trademarks of their respective owners. This project is not affiliated with or endorsed by them.
