# CatToolBox

English | [繁體中文](README.zh-TW.md)

A little Windows tray toolbox: it began as a to-do list, then everything else I wanted moved in.
Your data stays on your own computer (`Documents\CatToolBox\`).

## Features

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="Home"><br>
      <strong>Home</strong><br>Current weather, open to-dos, caught posts, RiserBot status, quick entries, and a cat that tells you how you are doing.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/todos.png" alt="To-dos"><br>
      <strong>To-dos</strong><br>Categories, message sources, priorities and due dates, as cards or a table.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/photos.png" alt="Photo organizer"><br>
      <strong>Photo organizer</strong><br>Files photos by capture date and reviews bursts like a photo editor: E keeps, ← → move, nothing is permanently deleted.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/meeting.png" alt="Meeting notes"><br>
      <strong>Meeting notes</strong><br>Live Chinese/English speech recognition on your PC, optional LLM summary, saved as Markdown.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/serial-monitor.png" alt="Serial monitor"><br>
      <strong>Serial monitor</strong><br>Serial, TCP and UDP with timestamps, HEX, filter, predefined commands and saving.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/text-console.png" alt="Text console"><br>
      <strong>Text console</strong><br>Serial and SSH terminal with full-screen programs and colours.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/apify.png" alt="Post alerts"><br>
      <strong>Post alerts</strong><br>Reads your Apify scraper results and notifies you when a post holds your keywords.
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/settings.png" alt="Themes"><br>
      <strong>Themes</strong><br>Light or dark, 24 accent colours, and English, 繁體中文 or 简体中文, switched instantly.
    </td>
  </tr>
</table>

Also: a [RiserBot](https://github.com/minexo79) companion (PC status, quick-launch cards you can drag to reorder, Google / Outlook / CalDAV calendars, firmware update), weather from [Open-Meteo](https://open-meteo.com/), a floating button and tray menu.

> Screenshots use made-up demo data.

## Install

Download the installer from [Releases](https://github.com/minexo79/CatToolbox/releases). It installs per user, no administrator rights needed.
`-NoRuntime` builds are smaller and need the .NET 10 Desktop Runtime (x64).

## Setup notes

| Feature | Before first use |
|---|---|
| Post alerts | Settings → Post alerts: Apify token, Task or Actor ID, at least one keyword. |
| Photo organizer | Settings → Photo Organizer: a staging and an output folder. Drop photos in, press Start, then review the bursts. Unticked shots move to `_待刪除` after you confirm. Bursts are grouped by capture time only. |
| Meeting notes | Settings → Meetings: download the model (about 134 MB); pick an LLM service if you want summaries (the transcript is then sent to it). Headphones recommended. |
| Weather | Settings → Weather: search a city. No account needed (free tier is non-commercial). |
| RiserBot | Settings → RiserBot: enable, host and token. The connection and firmware update are not encrypted: trusted networks only. |
| Google Calendar | Create a desktop OAuth client with the Calendar API enabled, **publish** the consent screen, paste Client ID and Secret in RiserBot → Calendar. |
| Outlook | Register an app in Microsoft Entra (personal accounts, redirect `http://localhost`, `Calendars.Read`), paste the client ID. |

## Build

Windows 10/11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build CatToolBox.slnx
```

```powershell
dotnet test CatToolBox.slnx
```

```powershell
dotnet run --project src/CatToolBox.App
```

Installer (needs [NSIS 3](https://nsis.sourceforge.io/)): `.\installer\build-installer.ps1`. Pushing a `vX.Y.Z` tag publishes a release.

Built with .NET 10 WPF, CommunityToolkit.Mvvm, the in-house `CatToolBox.UI` library, EF Core + SQLite, SSH.NET, sherpa-onnx and OpenCvSharp; tokens are encrypted with DPAPI.

More (docs are in Traditional Chinese): [architecture](docs/architecture.md), [changelog](docs/changelog.md), [contributor rules](agent.md), [verification](VERIFY.md).

## Credits

- Cat illustration: Paris @ Muse

## Star history

[![Star History Chart](https://api.star-history.com/svg?repos=minexo79/CatToolbox&type=Date)](https://star-history.com/#minexo79/CatToolbox&Date)
