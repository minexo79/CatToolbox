# Architecture

> 中文：[architecture.md](architecture.md)

## 1. Layers

```mermaid
flowchart LR
    App[CatToolBox.App<br/>WPF / view models / scheduling / notifications] --> Infra[CatToolBox.Infrastructure<br/>EF Core / JSON stores / HTTP]
    App --> Core[CatToolBox.Core<br/>entities / interfaces / business rules]
    Infra --> Core
```

| Project | Does | Must not |
|---|---|---|
| `Core` | Todo services; `Apify/`: keyword matching, post parsing, notification templates, `ApifyCheckService` | reference WPF, EF or HTTP implementations |
| `Infrastructure` | EF Core, migrations, settings, paths; `Apify/`: `ApifyClient`, `ApifySettingsStore`, `PostStore` | reference WPF |
| `App` | view models, views, `Apify/` (scheduler, coordinator, notifier, activity log), tray, composition root | hold business rules |

The tools are independent of each other; they share only the shell (window, tray, notifications, language, data root).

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

Root `Documents\CatToolBox\` (`CATTOOLBOX_ROOT` overrides it, for tests only).

| Path | Content |
|---|---|
| `settings.json` | every setting: language, notification seconds, close to tray, todo layout; the `Apify` section holds post alerts |
| `data\cattoolbox.db`, `data\backups\` | todo database; automatic backup before migrations (10 kept) |
| `apify\store.json` | seen and matched posts |
| `terminals\known-hosts.json` | SSH host fingerprints the user confirmed |
| `secrets\apify-token` | token encrypted with DPAPI (CurrentUser) |
| `logs\` | app log (no token, no post text) |

Reading old files: unknown fields are ignored; a token that cannot be decrypted counts as not set (the file is kept); unreadable JSON is copied to `.corrupt-*` first and is never overwritten if it cannot be copied.

The migrations are `InitialCreate` and `RenameMessageSourceAndNote`, applied in order at start-up.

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
- Sidebar: Home, Todos (two tabs: the list, and Categories & sources), Photo organizer, Post alerts, RiserBot, Serial monitor, Text console, Meeting notes; at the bottom About, Settings and Log.
- The settings page follows Windows Settings: section headings and cards; long editors (keywords, notification text) sit in expandable cards. A new page needs an `AppPage`, view model, view, `DataTemplate` and `NavItem`.
- The settings page has seven tabs (`PivotTabControl`): General (with notifications), Terminals, Post alerts, RiserBot, Meeting notes, Photo organizer, Weather; a new setting goes into the matching tab, a new category gets its own. The selected tab is remembered while the app runs and is not saved. A tab strip that does not fit scrolls sideways instead of wrapping (all tabbed pages).
- The UI uses the in-house `src/CatToolBox.UI`: colours are `Ui.Brush.*` (always `DynamicResource`), `ThemeManager` switches theme and accent, `UiWindow` replaces the window frame. App-specific controls are in `Controls/`: `NavItem` (sidebar entry), `CommandButton` (tool bar button) and `NumberBox`; their looks are in `Controls/AppStyles.xaml`. The sidebar is a `ListBox` whose `SelectedValue` is bound to `MainViewModel.CurrentPage`.
- Tray menu: Open, New serial monitor window, New text console window, Check posts now, Exit. The taskbar icon (jump list) uses the same definition (`AppMenu`) without Open and Exit. Closing the window hides it to the tray by default and the schedule keeps running.
- Floating button (off by default): the tray menu, opened from a bookmark-shaped button on a screen edge (flat against the edge, round towards the screen) (`AppContextMenu` builds both). A move beyond the system drag distance is a drag and snaps to the nearest edge of the work area; anything less is a click. The place is kept as screen + edge + ratio (`Core/Desktop/FloatingPlacement`); it hides while a window covers that whole monitor (a maximized window with a title bar does not count).

## 8. RiserBot

`CatToolBox.Riserbot` (no WPF) holds `AgentClient` (WebSocket, handshake, backoff 0.5/1/2/5 s), `AgentController` (Pi commands, levels, launcher catalog), `RiserbotService` (lifecycle; settings change → close, then reopen), `TrafficFeed` (messages for the Log page) and the Windows implementation (`WinSystemSampler`, `WinPcControl`, `WinAppLauncher`). The App only has view models, views and wiring. Protocol: [`external/contracts/agent.schema.json`](../external/contracts/agent.schema.json) v1 (git submodule).

### Calendar and weather

The app owns the weather place (`AppSettings.Weather`): a change is saved locally, then sent to the Pi; what cannot be sent stays in `PendingKeys` until it connects; the first load takes over what the Pi already had. The home page asks `ForecastClient` (Open-Meteo) with the same settings.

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
| `DpapiSecretStore`, `CalendarCache` | Infrastructure | tokens, client secret and account names in `secrets\`; the `calendar\events.json` cache |
| `WireJson` | Riserbot | everything sent to riserbotd (WebSocket and HTTP) goes through it: raw UTF-8, no `\u` |
| `CalendarFrames`, `CalendarPusher` | Riserbot | frames cut by bytes, 100 ms apart, one batch per connection |
| `PiWeatherClient`, `GeocodingClient` | Riserbot | the `weather.*` part of `/api/config`; city search with Open-Meteo (Chinese names are tried as 台/臺 and with 市) |

### Firmware update (SWU)

```mermaid
flowchart LR
    V[SwUpdateViewModel] --> C[SwUpdateClient]
    V --> D[ISwUpdateDialogs<br/>pick, confirm]
    C -->|POST /upload<br/>streamed multipart| S[swupdate :8080]
    S -->|WebSocket /ws<br/>step · message · status| C
    C --> M[SwUpdateMessages.Parse]
```

| Class | Project | Job |
|---|---|---|
| `SwUpdateMessages` | Riserbot | Parses swupdate's websocket JSON (every value is a string) into a `SwUpdateEvent`; the result is `status SUCCESS` or `FAILURE`, `DONE` is not one |
| `SwUpdateClient`, `ProgressFileContent` | Riserbot | Opens `/ws`, streams `POST /upload`, waits for the result; never throws, answers a `SwUpdateOutcome` (Success, Failed, Rejected, Unreachable, ConnectionLost, Cancelled) |
| `SwUpdateViewModel`, `ISwUpdateDialogs` | App | Checks the file (exists, `.swu`, not empty) → confirms → uploads; progress returns to the UI through `IUiDispatcher`; only the upload can be cancelled |

Why not the agent channel: it is a JSON text protocol with 4096 bytes per message, which cannot carry an image. After `SUCCESS` the device restarts and the socket closes, so `SUCCESS` ends the run without waiting for the close. The channel has no encryption or authentication; the "Update service port" (8080 by default) on the settings page is separate from the RiserBot port.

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
```

| Class | Layer | Job |
|---|---|---|
| `ITransport`, `TransportOptions`, `TerminalSettings` | Core | the contract (events on a background thread, failures become `StateChanged` with a `Terminal.Error.*` key), options and normalised settings |
| `LineBuffer`, `HexFormatter`, `LogFilter`, `AnsiParser`, `HostKeyPolicy` | Core | pure helpers: UTF-8 line splitting across packets, HEX dump and parsing, filter, ANSI tokenising, host key decision |
| `SerialTransport`, `TcpTransport`, `UdpTransport`, `SshTransport`, `TransportFactory` | Infrastructure | the four links; the serial one also has a watchdog for unplugging |
| `KnownHostsStore`, `PredefinedCommandStore` | Infrastructure | `terminals\known-hosts.json`; `terminals\predefine_commands.json` (the serial monitor's predefined commands) |
| `TransportSession`, `SessionPump` | App | one per page: queues bytes, a 50 ms pump moves them to the UI (`Rows`, `History`, raw `Data`) |
| `SerialMonitorViewModel`, `TextConsoleViewModel`, `TransportSettingsViewModel` | App | the pages and the shared transport form; each page / window has its own `TransientSettings`, written back to `settings.json` by "Save settings" |
| `KeyEncoder`, `ConsoleDocument` | App | keys (with Shift / Alt / Ctrl) → terminal codes; the console screen: shell lines, or a full-screen grid for programs such as raspi-config and vim (cursor positioning, scroll regions, colours, line drawing) |

Terminal and serial connection and view settings are per window; "Save settings" writes them to `settings.json` as the starting values from then on (the monitor and the console are saved separately). The two text sizes are set on the Settings page. The "New window" button or the taskbar icon's right-click menu (`AppMenu`) opens more windows (`TerminalWindows`), each with its own connection. Also on disk: `terminals\known-hosts.json` (`"host:port": "SHA256:… SHA256:…"`, several devices can share an address). The SSH password / passphrase is asked for in a popup (`ISshLoginPrompt`) on every connect and is never stored. Both pages feed the status bar through `IPageStatus`.

## 10. New-version notification

| Class | Project | Job |
|---|---|---|
| `ReleaseVersion`, `UpdateCheckService`, `IReleaseSource` | Core | Version comparison (the leading `v`, `+build` and `-suffix` are ignored; numbers, not text); asks the source and answers `Available / UpToDate / Failed`, never throws |
| `GitHubReleaseSource` | Infrastructure | `GET /repos/minexo79/CatToolbox/releases/latest`; 404 = no Release yet; a page address is accepted only on `https://github.com`, otherwise the Releases page is used |
| `UpdateNotifier`, `UpdateScheduler` | App | Setting on and a newer version not announced yet → one notification (click opens the page); checks 15 s after start-up and every 24 h |
| `AboutViewModel` | App | The About page's "Check for updates" and "Download"; ignores the switch |

## 11. Meeting notes

```
capture threads (WASAPI microphone + loopback) → queue → one recognition task (a stream per source) → finished sentence → appended to .md
                                        every N minutes: previous summary + new sentences → LLM → new summary
stop: sources off → drain the queue → last summary (60 s at most) → rewrite the .md
```

| Class | Project | Job |
|---|---|---|
| `MeetingSession`, `MeetingSummarizer`, `MeetingDocument` | Core | The flow, rolling summary and Markdown; depends on interfaces only |
| `SpeechModelStore`, `SherpaRecognizerFactory`, `WasapiAudioSourceFactory`, `LlmClientFactory` | Infrastructure | Model download, recognition, capture, LLM HTTP |
| `MeetingPageViewModel`, `MeetingSettingsViewModel`, `MeetingCommands`, `AppExit` | App | Page, settings tab, menu, save before exit |

Data: `meetings\*.md`, `models\`, `secrets\llm-*` (DPAPI) under `Documents\CatToolBox\`. sherpa-onnx cannot open a path containing Chinese, so the current directory is the model folder while it loads; a failed load is caught before first use, or the native library ends the process.

## 12. Photo organizer

Design (Chinese): [superpowers/specs/2026-12-29-photo-organizer-design.md](superpowers/specs/2026-12-29-photo-organizer-design.md).

| Class | Project | Responsibility |
|---|---|---|
| `PhotoUnitBuilder`, `ArchivePlanner`, `BurstGrouper` | Core | Same-name files form a unit; destination and suffix; grouping by time and grading |
| `PhotoArchiveService`, `PhotoAnalysisService`, `PhotoRemovalService` | Core | The flows: archive, analyse, move to `_待刪除` and undo |
| `StagingScanner`, `MediaDateReader`, `MediaArchiver`, `SharpnessScorer`, `PhotoRepository` | Infrastructure | Scan and import, capture time, journaled moves, sharpness, `photos.db` |
| `PhotosViewModel`, `ReviewViewModel`, `PhotoSettingsViewModel` | App | Organize page, burst review, settings tab |

A move: journal it (Planned) → rename on the same drive; across drives copy to `.partial`, compare SHA-256, rename to the real name (Copied) → remove the source (Done). If one file of a unit fails, the moved ones go back. At start-up `ResumeAsync` finishes moves that were interrupted.

Database `data\photos.db` (its own `PhotoDbContext`; schema changes: `dotnet tool run dotnet-ef migrations add <Name> -c PhotoDbContext -p src/CatToolBox.Infrastructure -s src/CatToolBox.Infrastructure -o Photos/Migrations`). The two tables are not related:

```mermaid
erDiagram
    Moves {
        INTEGER Id PK
        TEXT BatchId "one run or removal"
        INTEGER Kind "Archive Remove Undo"
        TEXT Source
        TEXT Destination
        INTEGER State "Planned Copied Done Undone"
    }
    Photos {
        TEXT Path PK
        INTEGER Length
        INTEGER ModifiedUtc
        INTEGER CapturedLocal
        INTEGER DateUncertain
        TEXT Camera
        REAL Sharpness
        INTEGER Unanalyzable
        INTEGER Mark "Keep Delete"
        TEXT ReviewBatch "set once confirmed"
    }
```
