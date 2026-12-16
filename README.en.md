# CatToolBox (貓貓工具箱)

> 中文：[README.md](README.md)

A small toolbox that sits in the Windows tray. It started because customer messages were
scattered everywhere, social posts had to be checked by hand, and the dev board on the desk
needed yet another terminal program. One window instead of three.

All data stays on your machine (`Documents\CatToolBox\`). The interface switches live between Traditional Chinese and English.

## Key Features

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="Home"><br>
      <strong>Home</strong><br>Open todos, caught posts and what is next, at a glance, plus a cat who shows the joy, anger, sadness and delight for you.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/todos.png" alt="Todos"><br>
      <strong>Todos</strong><br>Customer messages and work items with category, message source, note, priority and due date.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/apify.png" alt="Post alerts"><br>
      <strong>Post alerts (Apify)</strong><br>Plug in your own Apify and get a Windows toast when a post matches.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/riserbot.png" alt="RiserBot"><br>
      <strong>RiserBot</strong><br>Connects to a Pi, reports this PC and runs volume, brightness and power commands.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/serial-monitor.png" alt="Serial monitor"><br>
      <strong>Serial monitor</strong><br>Serial, TCP and UDP with timestamps, HEX, filter and save.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/text-console.png" alt="Text console"><br>
      <strong>Text console</strong><br>A terminal you click and type in, over serial or SSH.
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

This writes `publish\installer\CatToolBox-Setup-<version>.exe`. The version comes from `Directory.Build.props`; override it with `-Version x.y.z`. The .NET runtime is bundled by default; `-FrameworkDependent` makes a smaller installer, but the PC then needs the .NET 10 Desktop Runtime.

It installs to `%LOCALAPPDATA%\Programs\CatToolBox` without administrator rights. To upgrade, run the newer installer. Uninstalling leaves the data in `Documents\CatToolBox\` alone.

## CI and releases

[.github/workflows/ci.yml](.github/workflows/ci.yml): a push to `main` / `master` or a pull request runs the tests (warnings are errors, line coverage at least 65%) and the smoke test, and keeps the installer as a build artifact.

To release, push a tag `vX.Y.Z`. The version comes from the tag, and the GitHub release gets the installer, a portable zip and `SHA256SUMS.txt`.

## Using post alerts

1. Open Settings, go to the post-alert sections and fill in the Apify token, the Task or Actor ID and at least one keyword. Changes are saved at once.
2. On the Post alerts page press "Check now". The first check shows a single summary notification.
3. With "start checking automatically" on, later launches check on the configured interval. The tray menu also has "Check posts now".

A notification disappears after a few seconds; missed posts stay in the list (up to 500).

## Upgrading from the old apps

The first launch over an old database backs it up to `data\backups\` and then drops the inbox and mail tables. See [docs/architecture.en.md](docs/architecture.en.md) §5.

## Documentation

[docs/README.en.md](docs/README.en.md) is the map; contributor rules are in [agent.md](agent.md), verification in [VERIFY.md](VERIFY.md).

## Contributors

- Cats Vivid：Paris @ Muse
