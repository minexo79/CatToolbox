# CatToolBox (貓貓工具箱)

> 中文：[README.md](README.md)

A small toolbox that sits in the Windows tray, with all sorts of random features packed inside.<br>
It started out as just a way to organise my current todos. Then, on a whim, I figured I might as well
put everything I wanted to build in one place and turn it into something cool (?)

All data stays on your machine (`Documents\CatToolBox\`). The interface switches live between Traditional Chinese, Simplified Chinese or English, with light and dark themes and 24 accent colours.

## Key Features

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="Home"><br>
      <strong>Home</strong><br>Open todos, caught posts and what is next, plus a cat who shows the joy, anger, sadness and delight for you.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/todos.png" alt="Todos"><br>
      <strong>Todos</strong><br>Keep track of messages and todos, sort them into categories, tag the message source, and set a priority and due date.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/apify.png" alt="Post alerts"><br>
      <strong>Post alerts (Apify)</strong><br>Hooks into your Apify scraper results and notifies you when a post contains a keyword you care about.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/riserbot.png" alt="RiserBot"><br>
      <strong>RiserBot</strong><br>Connects to the RiserBot desktop unit and stays in sync with it.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/serial-monitor.png" alt="Serial monitor"><br>
      <strong>Serial monitor</strong><br>Serial, TCP and UDP with timestamps, HEX, filter and save.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/text-console.png" alt="Text console"><br>
      <strong>Text console</strong><br>Supports serial and SSH connections.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/calendar.png" alt="RiserBot calendar"><br>
      <strong>RiserBot calendar</strong><br>Connect Google Calendar and Outlook (read-only) and sync your events to RiserBot for display.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/weather.png" alt="RiserBot weather"><br>
      <strong>RiserBot weather</strong><br>Search for a city, pick the temperature unit and update interval, and set up the weather info to show on RiserBot.
    </td>
  </tr>
</table>

> Screenshots come from the `--smoke` end-to-end check (see [VERIFY.md](VERIFY.md)), so lists and screens are empty or hold test data.

## Stack

| Item | Technology | NuGet packages |
|---|---|---|
| Platform | .NET 10, WPF, MVVM | CommunityToolkit.Mvvm 8.4.2, Microsoft.Extensions.Hosting 10.0.14 |
| UI | Light/dark themes, accent colours, Microsoft JhengHei (YaHei for Simplified Chinese) | the in-house `CatToolBox.UI` WPF styles, FontAwesome.Sharp 6.6.0 |
| Notifications / tray | Native Windows toast (WinRT) | Hardcodet.NotifyIcon.Wpf 2.0.1 |
| Data | EF Core + SQLite; Apify settings and posts as JSON; token encrypted with DPAPI | Microsoft.EntityFrameworkCore.Sqlite 10.0.14, System.Security.Cryptography.ProtectedData 10.0.14 |
| Serial / SSH | Serial, TCP, UDP and SSH links | System.IO.Ports 10.0.14, SSH.NET 2026.0.1 |
| RiserBot | PC stats, volume and brightness control | LibreHardwareMonitorLib 0.9.6, NAudio.Wasapi 2.2.1 |
| Photo organizer | Capture time, sharpness | MetadataExtractor 2.10.0, OpenCvSharp4 4.14.0.20261127 |
| Log | Daily rolling, 30 days | Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0 |

## Build and run

Needs Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build CatToolBox.slnx
```

```powershell
dotnet test CatToolBox.slnx
```

```powershell
dotnet run --project src/CatToolBox.App
```

The end-to-end check (throw-away folder, fake Apify, no network, Documents untouched) is in [VERIFY.md](VERIFY.md).

## Building the installer

Also needs [NSIS 3](https://nsis.sourceforge.io/).

```powershell
.\installer\build-installer.ps1
```

The installers are written to `publish\installer\`:

- `CatToolBox-Setup-<version>.exe`: .NET runtime included (the default)
- `CatToolBox-Setup-<version>-NoRuntime.exe`: without the runtime, built with `-FrameworkDependent`; smaller, but the PC needs the .NET 10 Desktop Runtime (x64)

The version comes from `Directory.Build.props`; override it with `-Version x.y.z`.

It installs to `%LOCALAPPDATA%\Programs\CatToolBox` without administrator rights. To upgrade, run the newer installer; if CatToolBox is running, the installer offers to close it. Uninstalling leaves the data in `Documents\CatToolBox\` alone.

## CI and releases

[.github/workflows/ci.yml](.github/workflows/ci.yml): a push to `main` / `master` or a pull request runs the tests (warnings are errors, line coverage at least 65%) and the smoke test, and keeps both installers as a build artifact.

To release, push a tag `vX.Y.Z`. The version comes from the tag, and the GitHub release gets both installers (with and without the runtime) and `SHA256SUMS.txt`.

## Using post alerts

1. Open Settings, go to the post-alert sections and fill in the Apify token, the Task or Actor ID and at least one keyword. Changes are saved at once.
2. On the Post alerts page press "Check now". The first check shows a single summary notification.
3. With "start checking automatically" on, later launches check on the configured interval. The tray menu also has "Check posts now".

A notification disappears after a few seconds; missed posts stay in the list (up to 500).

## Using the photo organizer

1. In **Settings → Photo Organizer** choose a staging folder and an output folder (not the same, and neither inside the other).
2. Put photos and videos in the staging folder, or drop them on the Photo Organizer page (they are copied to staging; the originals stay), then press **Start**. Files move by capture date to `yyMMdd\照片` (photos) and `yyMMdd\影片` (videos); JPG, RAW and XMP of one name travel together.
3. Go through the bursts on the **Bursts** tab. Every burst shot is in the strip at the bottom, the suggested one first in its burst (click a thumbnail to see it large, click the picture for full size and drag to check the focus; E keeps it, ← → change the shot). **Tick the photos to keep**; every unticked one is to be removed, so **a burst with no tick moves as a whole**. Photos outside a burst and videos are left alone. **Keep suggested** in the toolbar does this in one go. Press **Move to _待刪除**, check the list and confirm; only then do they move to `_待刪除` ("to delete") in the output folder. **The app never deletes a file permanently**; empty that folder yourself.
4. Both steps can be undone (**Undo last run**, **Undo last removal**).

Limits: bursts are grouped by capture time only (same camera, 2 seconds between neighbours), pictures are not compared; the 40% "possibly blurry" threshold has not been checked against real photos; a file without a capture time is dated by its creation time (copying with Explorer makes that the day of the copy).

## Using the RiserBot calendar and weather

Enable the RiserBot connection on the **Settings** page first (host and token), then open the Calendar or Weather tab of the **RiserBot** page.

**Google Calendar**

1. [Google Cloud Console](https://console.cloud.google.com/): create a project and enable the Google Calendar API
2. OAuth consent screen: External, and **publish it to production** (a sign-in made while it is in testing expires after 7 days)
3. Create an OAuth client of type "Desktop app" to get the client ID and client secret
4. Enter both on the Calendar tab, press Connect and finish the sign-in in the browser

**Outlook**

1. [Microsoft Entra](https://entra.microsoft.com/): register an application whose account types include personal Microsoft accounts
2. Add the "Mobile and desktop applications" platform with redirect URI `http://localhost`
3. Add the delegated permission `Calendars.Read`
4. Enter the Application (client) ID on the Calendar tab and press Connect

**Weather**

Search for a city on the Weather tab and pick a result. The search uses [Open-Meteo](https://open-meteo.com/): no account or API key (the free tier is for non-commercial use). The weather itself is fetched by riserbotd on the Pi, which has to use Open-Meteo too

## Using the RiserBot firmware update

Needs swupdate on the Pi running as a web server (port 8080 by default). Set the RiserBot host on the **Settings** page (the update service port defaults to 8080), then open the **Firmware update** tab on the **RiserBot** page, choose a `.swu` file, press "Start update" and confirm. The upload and the install each have a progress bar; the device restarts by itself when it is done. This channel is neither encrypted nor authenticated: use it only on a network you trust, and do not switch the device off while it installs.

## Meeting notes

1. Download the recognition model on **Settings → Meetings** (about 134 MB, kept in `Documents\CatToolBox\models\`).
2. For automatic summaries choose an LLM service (Gemini, Groq, OpenRouter, Ollama, OpenAI, Claude or your own OpenAI-compatible endpoint) and enter its API key and a model; with none, only the transcript is kept.
3. Press Start on the **Meetings** page, or start it from the tray (or floating button) menu; Stop saves a Markdown file in `Documents\CatToolBox\meetings\`.

The microphone is written down as "Me", what the computer plays as "Others"; headphones are recommended. Recognition runs on this computer; a cloud service receives the transcript. It uses org.k2fsa.sherpa.onnx 2.0.4, NAudio.Wasapi 2.2.1 and SharpZipLib 1.4.2.

## Upgrading from the old apps

The first launch over an old database backs it up to `data\backups\` and then drops the inbox and mail tables. See [docs/architecture.en.md](docs/architecture.en.md) §5.

## Documentation

[docs/README.en.md](docs/README.en.md) is the map; contributor rules are in [agent.md](agent.md), verification in [VERIFY.md](VERIFY.md).

## Contributors

- Cats Vivid：Paris @ Muse
