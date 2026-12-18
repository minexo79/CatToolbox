# CatToolBox (貓貓工具箱)

> 中文：[README.md](README.md)

A small toolbox that sits in the Windows tray, with all sorts of random features packed inside.<br>
It started out as just a way to organise my current todos. Then, on a whim, I figured I might as well
put everything I wanted to build in one place and turn it into something cool (?)

All data stays on your machine (`Documents\CatToolBox\`). The interface switches live between Traditional Chinese and English.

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
| UI | Dark theme, icons, Microsoft JhengHei | AdonisUI 1.17.1, AdonisUI.ClassicTheme 1.17.1, FontAwesome.Sharp 6.6.0 |
| Notifications / tray | Native Windows toast (WinRT) | Hardcodet.NotifyIcon.Wpf 2.0.1 |
| Data | EF Core + SQLite; Apify settings and posts as JSON; token encrypted with DPAPI | Microsoft.EntityFrameworkCore.Sqlite 10.0.14, System.Security.Cryptography.ProtectedData 10.0.14 |
| Serial / SSH | Serial, TCP, UDP and SSH links | System.IO.Ports 10.0.14, SSH.NET 2026.0.1 |
| RiserBot | PC stats, volume and brightness control | LibreHardwareMonitorLib 0.9.6, NAudio.Wasapi 2.2.1 |
| Log | Daily rolling, 30 days | Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0 |
| macOS shell (spike) | Avalonia (Fluent, light / dark as the system), menu bar item, UserNotifications through a Swift helper, secrets key in the Keychain | Avalonia 12.2.2, Avalonia.Desktop 12.2.2, Avalonia.Themes.Fluent 12.2.2, Microsoft.Identity.Client.Extensions.Msal 4.93.0 |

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

### macOS (spike, branch `spike/macos-avalonia`)

Needs macOS 14 or later, the .NET 10 SDK and the Xcode command line tools (`swiftc` builds the notification helper). `dotnet test CatToolBox.slnx` also tries the WPF tests, so name the projects that run on macOS:

```bash
for p in Core Infrastructure Riserbot Riserbot.Mac App.Shared Mac; do dotnet test tests/CatToolBox.$p.Tests; done
dotnet run --project src/CatToolBox.Mac
installer/macos/build-app.sh --dmg      # publish/macos/CatToolBox.app and the DMG
```

The app is ad-hoc signed unless you pass `--sign "Developer ID Application: …"`: other Macs refuse it, and macOS may ask for the notification and Keychain permissions again after each rebuild. Run it from `publish/macos` or `/Applications`. Data lives in `~/Library/Application Support/CatToolBox/`.

## Building the installer

Also needs [NSIS 3](https://nsis.sourceforge.io/).

```powershell
.\installer\build-installer.ps1
```

The installers are written to `publish\installer\`:

- `CatToolBox-Setup-<version>.exe`: .NET runtime included (the default)
- `CatToolBox-Setup-<version>-NoRuntime.exe`: without the runtime, built with `-FrameworkDependent`; smaller, but the PC needs the .NET 10 Desktop Runtime (x64)

The version comes from `Directory.Build.props`; override it with `-Version x.y.z`.

It installs to `%LOCALAPPDATA%\Programs\CatToolBox` without administrator rights. To upgrade, run the newer installer. Uninstalling leaves the data in `Documents\CatToolBox\` alone.

## CI and releases

[.github/workflows/ci.yml](.github/workflows/ci.yml): a push to `main` / `master` or a pull request runs the tests (warnings are errors, line coverage at least 65%) and the smoke test, and keeps both installers as a build artifact. A macOS job runs the tests that run there and keeps an ad-hoc signed DMG as a build artifact (not released).

To release, push a tag `vX.Y.Z`. The version comes from the tag, and the GitHub release gets both installers (with and without the runtime) and `SHA256SUMS.txt`.

## Using post alerts

1. Open Settings, go to the post-alert sections and fill in the Apify token, the Task or Actor ID and at least one keyword. Changes are saved at once.
2. On the Post alerts page press "Check now". The first check shows a single summary notification.
3. With "start checking automatically" on, later launches check on the configured interval. The tray menu also has "Check posts now".

A notification disappears after a few seconds; missed posts stay in the list (up to 500).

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

## Upgrading from the old apps

The first launch over an old database backs it up to `data\backups\` and then drops the inbox and mail tables. See [docs/architecture.en.md](docs/architecture.en.md) §5.

## Documentation

[docs/README.en.md](docs/README.en.md) is the map; contributor rules are in [agent.md](agent.md), verification in [VERIFY.md](VERIFY.md).

## Contributors

- Cats Vivid：Paris @ Muse
