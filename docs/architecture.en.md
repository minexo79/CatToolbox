# Architecture

> 中文：[architecture.md](architecture.md)

## 1. Layers

```mermaid
flowchart LR
    Win[CatToolBox.App<br/>WPF shell, Windows] --> Shared[CatToolBox.App.Shared<br/>view models / scheduling / terminals / texts]
    Mac[CatToolBox.Mac<br/>Avalonia shell, macOS] --> Shared
    Win --> RW[CatToolBox.Riserbot.Windows]
    Mac --> RM[CatToolBox.Riserbot.Mac]
    RW & RM --> R[CatToolBox.Riserbot<br/>agent link / calendar push / weather]
    Shared --> R
    Shared --> Infra[CatToolBox.Infrastructure<br/>EF Core / JSON stores / HTTP / secrets]
    R --> Core[CatToolBox.Core<br/>entities / interfaces / business rules]
    Infra --> Core
```

| Project | Target | Does | Must not |
|---|---|---|---|
| `Core` | net10.0 | Todo services; `Apify/`: keyword matching, post parsing, notification templates, `ApifyCheckService`; terminal and calendar rules | reference a UI framework, EF or HTTP implementations |
| `Infrastructure` | net10.0 | EF Core, migrations, settings, paths, secrets (`ISecretProtector`); `Apify/`: `ApifyClient`, `ApifySettingsStore`, `PostStore`; the terminal links; the calendar sources | reference a UI framework |
| `Riserbot` | net10.0 | the RiserBot agent link, calendar push, weather (section 8) | hold OS-specific code |
| `Riserbot.Windows` / `Riserbot.Mac` | net10.0-windows / net10.0 | this PC's sensors, audio, power and app launching, per OS | anything else |
| `App.Shared` | net10.0 | view models, `Apify/` (scheduler, coordinator, notifier, activity log), terminal sessions, `AppMenu`, `Translator` and the string dictionaries, `AppServices` (the half of the composition root both shells share) | reference WPF or Avalonia; hold business rules |
| `App` | net10.0-windows | the Windows shell: WPF views, tray, jump list, toasts, dialogs, `AppHost` | hold what a view model can hold |
| `Mac` | net10.0 | the macOS shell: Avalonia views, menu bar item, Dock menu, notifications, dialogs, `MacHost` | the same |

The two tools are independent; they share only the shell (window, tray or menu bar, notifications, language, data root). The two shells share every view model and string; a shell adds only views and the OS through these seams: `IAppShell` (show, navigate, open a terminal window, exit), `IUiDispatcher` (post, UI timer), `IToastService`, `IHostKeyPrompt` / `ISshLoginPrompt`, the RiserBot `ISystemSampler` / `IPcControl` / `IAppLauncher`, and the shell's own packages for the About page.

## 2. Main classes (post alerts)

| Class | Single job |
|---|---|
| `ApifyCheckService` | One check: fetch, de-duplicate, match, store |
| `ApifyCoordinator` | Runs a check and reports status, log and notification (button, tray and scheduler share it) |
| `ApifyScheduler` | Times the checks; reschedules on a new interval; does not start while a required field is missing |
| `ApifyNotifier` | Turns a result into at most one notification |
| `ActivityLog` | Writes what the post alerts did into the app log |
| `LogFeed` / `LogViewModel` | Serilog sink keeping the last 500 lines / the Log page in the sidebar (the whole app's log) |
| `UrlOpener` / `FolderOpener` | Opens http/https only / opens the Apify folder |
| `MatchesViewModel` | The Post alerts page |
| `ApifySettingsViewModel` / `SettingsPageViewModel` | Post-alert settings (saved on change) / puts them on one page with the app settings |
| `SettingCard` / `SettingExpander` | A Windows-Settings style card row / an expandable one |

## 3. Startup

```mermaid
flowchart TD
    A[App.OnStartup] --> B{--smoke?}
    B -- no --> C[Documents\CatToolBox]
    B -- yes --> D[temp folder + fake Apify]
    C --> E[AppHost.Build]
    D --> E
    E --> F[backup → migrate → seed → load todos and settings]
    F --> G{--smoke?}
    G -- yes --> H[SmokeRunner → exit code]
    G -- no --> I[tray → show main window]
    I --> J{required fields filled?}
    J -- no --> K[status says what is missing]
    J -- yes, auto check on --> L[start scheduler and check once]
```

macOS (`CatToolBox.Mac`, `App.OnFrameworkInitializationCompleted`): the same steps through `AppServices` (data root → logging → `MacHost.Build` → load → RiserBot / calendar → menu bar item, Dock menu and app menu → notification permission, asked once → main window, not with `--minimized` → post alerts), inside the same `StartupGuard`. `Program` first waits until a display is awake: with every display asleep Avalonia cannot start and the app would crash. There is no `--smoke` on macOS.

## 4. A check

```mermaid
sequenceDiagram
    participant S as Scheduler / button / tray
    participant C as ApifyCoordinator
    participant V as ApifyCheckService
    participant A as Apify API
    participant P as PostStore
    participant N as ApifyNotifier
    S->>C: RunAsync
    C->>V: CheckAsync
    V->>A: last N successful runs
    V->>A: items of each dataset
    V->>P: only after all fetched: mark seen, add matches, save
    V-->>C: CheckResult
    C->>N: new matches and notifications on
```

- If any dataset fetch fails, nothing is marked seen and nothing is saved; the next round retries.
- One check at a time; a second call is ignored.
- Items with only `error`, no ID or wrong field types are skipped without aborting the check.
- Notifications: the first check shows one summary; later a single post opens the post on click, several open the Post alerts page.

## 5. Data locations and upgrade

Root `Documents\CatToolBox\` on Windows, `~/Library/Application Support/CatToolBox/` on macOS (Documents there is often synced to iCloud); `CATTOOLBOX_ROOT` overrides it, for tests only. On macOS the root and `secrets/` are readable by the owner only (0700).

| Path | Content |
|---|---|
| `settings.json` | every setting: language, notification seconds, close to tray, todo layout; the `Apify` section holds post alerts |
| `data\cattoolbox.db`, `data\backups\` | todo database; automatic backup before migrations (10 kept) |
| `apify\store.json` | seen and matched posts |
| `terminals\known-hosts.json` | SSH host fingerprints the user confirmed |
| `secrets\apify-token` | token encrypted with `ISecretProtector`: DPAPI (CurrentUser) on Windows; on macOS AES-256-GCM with a random key kept in the login Keychain (service `CatToolBox`, account `secrets-key`, created on first use) |
| `logs\` | app log (no token, no post text) |

Reading old files: unknown fields are ignored; a token that cannot be decrypted counts as not set (the file is kept); unreadable JSON is copied to `.corrupt-*` first and is never overwritten if it cannot be copied.

There is a single migration, `InitialCreate`; this is treated as a new project with no older databases to upgrade.

## 6. ER diagram

```mermaid
erDiagram
    Categories |o--o{ Todos : "SET NULL on delete"
    MessageSources |o--o{ Todos : "SET NULL on delete"
    Todos {
        TEXT Id PK
        TEXT Title "required, max 200"
        TEXT Description
        INTEGER Priority "0 Low 1 Normal 2 High 3 Urgent"
        TEXT Status "Todo InProgress Done Archived"
        TEXT CategoryId FK
        TEXT MessageSourceId FK
        TEXT Note
        INTEGER DueDate "UTC ticks"
        INTEGER CreatedAt "UTC ticks"
        INTEGER UpdatedAt "UTC ticks"
        INTEGER CompletedAt "UTC ticks"
        INTEGER IsDeleted "soft delete"
    }
    Categories {
        TEXT Id PK
        TEXT Name "unique NOCASE"
        TEXT ColorHex
        INTEGER SortOrder
        INTEGER IsDefault
    }
    MessageSources {
        TEXT Id PK
        TEXT Name "unique NOCASE"
        INTEGER SortOrder
        INTEGER IsDefault
    }
```

The migrations and `CatToolBoxDbContextModelSnapshot` are authoritative.

## 7. Language and shell

- Texts live in `Localization/Strings.zh-TW.xaml` and `Strings.en.xaml`; XAML uses `{l:Tr Key}`, code `Translator.Instance.Get`. Switching is live and never rebuilds lists.
- Sidebar: Todos (two tabs: the list, and Categories & sources), Post alerts, Log, Settings (built in).
- The settings page follows Windows Settings: section headings and cards; long editors (keywords, notification text) sit in expandable cards. A new page needs an `AppPage`, view model, view, `DataTemplate` and `NavItem`.
- The UI uses AdonisUI in its dark scheme. The small controls it lacks are in `Controls/`: `NavItem` (sidebar entry), `CommandButton` (tool bar button) and `NumberBox`; their looks are in `Controls/AppStyles.xaml`. The sidebar is a `ListBox` whose `SelectedValue` is bound to `MainViewModel.CurrentPage`.
- Tray menu: Open, New serial monitor window, New text console window, Check posts now, Exit. The taskbar icon (jump list) uses the same definition (`AppMenu`) without Open and Exit. Closing the window hides it to the tray by default and the schedule keeps running.

### macOS shell (`CatToolBox.Mac`, Avalonia 12)

- The Windows taskbar splits in two on macOS: the **menu bar item** (top right; the tray) with every `AppMenu` entry, Quit instead of Exit, and a template icon macOS recolours for light and dark menu bars; and the **Dock icon**, whose menu has the entries with a command-line switch (the jump list; the Dock adds Show and Quit). The app menu has About CatToolBox, Settings… (⌘,), Hide, Hide Others, Show All and Quit; `MacMenus` builds it because Avalonia's own entries are English only (there is no Services submenu: Avalonia keeps the flag for it internal). All three are relabelled when the language changes (`MacMenus`).
- The bundle declares its languages (`CFBundleLocalizations`: en, zh-Hant): macOS gives an app the locale of the first preferred language the bundle declares, so without it a Chinese Mac would start CatToolBox in English. SIGTERM (`kill`, an updater) quits the app: the host's console lifetime stops the services and `App` ends the UI with them.
- Closing the main window (red button, ⌘W) hides it to the menu bar when "Keep running in the menu bar" is on (the same `CloseToTray` setting), otherwise ends the app, after the last terminal window if any is open. Clicking the Dock icon shows the window again; ⌘Q and logging out quit (`MacShell`).
- Pages: one Avalonia view per view model, found by name (`ViewLocator`: `ViewModels.X.FooViewModel` → `Views.X.FooView`), so a new page needs no registration in this shell. `{l:Tr Key}` (`TrExtension`) relabels at once. Fluent theme, light or dark as the system is.
- Notifications: `libCatNotify.dylib` (`Native/CatNotify.swift`, UserNotifications; built by MSBuild with swiftc, universal arm64 + x86_64) behind `MacNotificationCenter` and `MacToast`: picture attachment, click → the same command as on Windows. macOS decides how long a banner stays, so the notification seconds setting does not apply.
- SSH dialogs `MacHostKeyPrompt` / `MacSshLoginPrompt`; extra terminal windows `MacTerminalWindows`; the UI thread `AvaloniaDispatcher`.
- Packaging: `installer/macos/build-app.sh` (self-contained publish → `CatToolBox.app` → icon from `app.svg` → ad-hoc or Developer ID signing with the hardened runtime and `allow-jit` only → optional DMG). `Info.plist` declares `NSLocalNetworkUsageDescription` (RiserBot and TCP/UDP to devices on the LAN).

## 8. RiserBot

`CatToolBox.Riserbot` (no UI, no OS code) holds `AgentClient` (WebSocket, handshake, backoff 0.5/1/2/5 s; a keep-alive timeout or a failed send ends the attempt and it dials again), `AgentController` (Pi commands, levels, launcher catalog), `RiserbotService` (lifecycle; settings change → close, then reopen) and `TrafficFeed` (messages for the Log page). Per OS: `CatToolBox.Riserbot.Windows` (`WinSystemSampler`, `WinPcControl`, `WinAppLauncher`) and `CatToolBox.Riserbot.Mac` (`MacSystemSampler`: Mach host statistics, IOGPU, `DriveInfo`, network counters; `MacPcControl`: Core Audio volume, mute and microphone; `MacAppLauncher`: `.app`, a program on PATH or a URI through `/usr/bin/open`). On macOS the Pi's remote keys and power commands are refused and logged (the link is an unauthenticated `ws://`, and injecting keys would need the Accessibility permission; pending human review); temperatures, CPU clock and brightness have no public API and are not reported. The shells only have view models, views and wiring. Protocol: [`external/contracts/agent.schema.json`](../external/contracts/agent.schema.json) v1 (git submodule).

### Calendar and weather

```mermaid
flowchart LR
    G[GoogleCalendarSource] --> S[CalendarSyncService<br/>Core]
    O[OutlookCalendarSource] --> S
    T[CalendarScheduler<br/>every N minutes] --> S
    S <--> C[(calendar\\events.json)]
    S -->|Changed| P[CalendarPusher]
    A[AgentClient] -->|Online| P
    P -->|calendar.events| A
    W[WeatherViewModel] -->|HTTP /api/config| Pi[riserbotd]
```

| Class | Project | Responsibility |
|---|---|---|
| `CalendarRules`, `CalendarSyncService` | Core | range, titles, merging; a failing source keeps its events, all sources failing changes nothing |
| `GoogleCalendarSource`, `OutlookCalendarSource` | Infrastructure | sign-in and fetching; a background fetch never opens a browser, it reports `NeedsLogin` |
| `FileSecretStore`, `GoogleTokenStore`, `CalendarCache` | Infrastructure | tokens, client secret and account names in `secrets\` (through `ISecretProtector`); the `calendar\events.json` cache. Outlook's MSAL token cache uses the Keychain on macOS (`WithMacKeyChain`) |
| `WireJson` | Riserbot | everything sent to riserbotd (WebSocket and HTTP) goes through it: raw UTF-8, no `\u` |
| `CalendarFrames`, `CalendarPusher` | Riserbot | frames cut by bytes, 100 ms apart, one batch per connection |
| `PiWeatherClient`, `GeocodingClient` | Riserbot | the `weather.*` part of `/api/config`; city search with Open-Meteo (Chinese names are tried as 台/臺 and with 市) |

## 9. Terminals (serial monitor and text console)

```mermaid
flowchart LR
    P1[SerialMonitorViewModel] --> S1[TransportSession]
    P2[TextConsoleViewModel] --> S2[TransportSession]
    S1 & S2 --> F[ITransportFactory]
    F --> T1[SerialTransport]
    F --> T2[TcpTransport]
    F --> T3[UdpTransport]
    F --> T4[SshTransport]
    T4 --> K[(known-hosts.json)]
    T4 --> X[(secrets\\ssh-*)]
```

| Class | Layer | Job |
|---|---|---|
| `ITransport`, `TransportOptions`, `TerminalSettings` | Core | the contract (events on a background thread, failures become `StateChanged` with a `Terminal.Error.*` key), options and normalised settings |
| `LineBuffer`, `HexFormatter`, `LogFilter`, `AnsiParser`, `HostKeyPolicy` | Core | pure helpers: UTF-8 line splitting across packets, HEX dump and parsing, filter, ANSI tokenising, host key decision |
| `SerialTransport`, `TcpTransport`, `UdpTransport`, `SshTransport`, `TransportFactory` | Infrastructure | the four links; the serial one also has a watchdog for unplugging. On macOS only `/dev/cu.*` ports are listed, and Mark/Space parity and 1.5 stop bits are hidden and refused (`Terminal.Error.FramingUnsupported`) because .NET's Unix serial driver silently changes them |
| `KnownHostsStore`, `PredefinedCommandStore`, `SshSecretStore` | Infrastructure | `terminals\known-hosts.json`; `terminals\predefine_commands.json` (the serial monitor's predefined commands); encrypted secrets `secrets\ssh-*` |
| `TransportSession`, `SessionPump` | App.Shared | one per page: queues bytes, a 50 ms pump moves them to the UI (`Rows`, `History`, raw `Data`); a send or reconnect resumes on the UI thread even when the link finishes it on another thread |
| `SerialMonitorViewModel`, `TextConsoleViewModel`, `TransportSettingsViewModel` | App.Shared | the pages and the shared transport form; each page / window has its own `TransientSettings`, written back to `settings.json` by "Save settings" |
| `KeyEncoder`, `ConsoleDocument` | App.Shared | keys (`TerminalKey` with Shift / Alt / Ctrl; each shell maps its own keys: `WpfKeys`, `AvaloniaKeys`) → terminal codes; the console screen: shell lines, or a full-screen grid for programs such as raspi-config and vim (cursor positioning, scroll regions, colours, line drawing) |

Terminal and serial connection and view settings are per window; "Save settings" writes them to `settings.json` as the starting values from then on (the monitor and the console are saved separately). The two text sizes are set on the Settings page. The "New window" button or the taskbar icon's right-click menu (`AppMenu`; on macOS the menu bar item or the Dock menu) opens more windows (`TerminalWindows`, `MacTerminalWindows`), each with its own connection. On macOS ⌘C / ⌘V copy and paste in the text console, Ctrl+C always goes to the device, and Option is left to the keyboard layout and input method (it is not sent as Alt / Meta). Also on disk: `terminals\known-hosts.json` (`"host:port": "SHA256:… SHA256:…"`, several devices can share an address). The SSH password / passphrase is asked for in a popup (`ISshLoginPrompt`) on every connect and is never stored. Both pages feed the status bar through `IPageStatus`.
