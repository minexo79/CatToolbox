# Change History

> 繁體中文：[changelog.md](changelog.md)

Format: date, newest first. Add an entry for every milestone or significant decision (and update the Chinese version too).

## 2027-01-02 — In-house UI, themes, dashboard home

- `CatToolBox.UI` replaces AdonisUI; light/dark themes (light by default) and 24 accent colours (the icon's red by default); no title bar
- Home is a dashboard: weather, todos, alerts and RiserBot cards, two lists, four entry buttons, the cat in the corner
- Weather settings moved to Settings → Weather; what the RiserBot receives is unchanged
- Simplified Chinese added
- Photo organizer: large preview with filmstrip and shooting values, E to keep or un-keep
- RiserBot quick-launch cards can be dragged to reorder
- MeetingLab removed

## 2027-01-01 — Photo organizer: review rule and fixes

- **Behaviour change**: on confirmation, a burst with no tick now moves to `_待刪除` as a whole (it used to be left alone); photos outside a burst and videos still stay
- Fixed: pressing Cancel after a run could throw
- Fixed: a photo with a dot in its name could be split from its XMP when given a suffix
- Less stutter with many photos: the review loads off the UI thread, and listing staging no longer opens every file

## 2026-12-31 — Cleanup: Microsoft.Graph removed, duplicates merged

- The Outlook calendar is read with a plain `HttpClient` call to the Graph API; the `Microsoft.Graph` package is gone
- Fix: a `settings.json` that cannot be parsed and cannot be copied aside is no longer overwritten with the defaults
- The unused SSH secret storage (`SshSecretStore`) is gone; duplicated code in the pushers, terminal pages, token stores and meeting pages is merged
- The meeting list reads each file only up to its first sentence

## 2026-12-30 — Meeting notes with live summaries

- New Meetings page: Chinese/English speech is recognised live on this computer (sherpa-onnx + X-ASR); the microphone is "Me", the system sound "Others". Sentences are written to Markdown as they finish; stopping rewrites the file with the summary
- While recording, an LLM updates the summary (points, decisions, todos) at intervals: Gemini, Groq, OpenRouter, Ollama, OpenAI, Claude or a custom OpenAI-compatible endpoint; keys are DPAPI encrypted. Without a service, offline or over quota, the transcript is still saved
- Settings → Meetings downloads, cancels and deletes the model (about 134 MB, SHA-256 checked)
- Start/stop in the tray and floating button menus; while recording the tray tooltip says so and the floating button shows a red dot. Exiting, or closing the window when that ends the app, saves first
- Not done: re-transcribing afterwards, telling speakers apart, keeping the audio

## 2026-12-30 — Floating button

- A bookmark-shaped button (flat against the edge, round towards the screen) that stays on an edge of the screen and opens the same menu as the tray icon (same definition, same code); dragged and let go, it snaps to the nearest edge of the screen it is on. Off by default, switched on in Settings → General
- The place is stored in `settings.json` as screen, edge and ratio along the edge, so a changed resolution or taskbar keeps it visible; a screen that is gone means the primary one. It hides while a program is full screen on the same monitor

## 2026-12-29 — Photo organizer

- New "Photo Organizer" page and settings tab: photos and videos in the staging folder are archived by capture date to `yyMMdd\照片` / `影片`, RAW/JPG/XMP together, with undo
- Bursts are grouped by capture time and marked "Suggested" / "Possibly blurry"; all bursts are listed, you tick the photos to keep, and after confirmation they move to `_待刪除`, with undo. The app never deletes a file permanently
- Not in this version: AI models (no picture comparison), judging single photos as blurry, RAW decoding; the sharpness threshold has not been checked against real photos
- New database `data\photos.db`; new packages MetadataExtractor and OpenCvSharp4

## 2026-12-29 — Open a todo from the home page

- The lower part of the home page has two columns: Up next on the left, the 5 newest post alerts on the right (a click opens the post, or the Post alerts page when it has no address); a column with nothing in it shows a white cloud
- Every row of the "Up next" list on the home page can be clicked (or activated by keyboard): the todo page opens with that todo's details; its search and filters go back to the default so they cannot hide it

## 2026-12-29 — Settings page in tabs

- The settings page is split into four tabs, General, Terminals, Post alerts and RiserBot, looking like the tabs on the other pages; values, storage and save-at-once are unchanged
- On every page a tab strip that is too wide now scrolls sideways instead of wrapping

## 2026-12-22 — Todos pushed to the RiserBot

- While connected to the RiserBot, CatToolbox pushes the **open todos** (to do and in progress) to riserbotd in a new `todo.list` message: only title, priority, status and due time, at most 50, titles cut to 80 characters, already ordered by priority and due date; descriptions, notes, categories and sources are not sent. At most 4096 bytes a message, 100 ms apart, with the calendar's rules: the whole list replaces the old one, `last:true` makes it take effect, a reconnect resends from seq 0
- About 500 ms after a todo is added, edited, completed or deleted the list is read again (changes in a burst are merged); nothing is sent when what the Pi shows is unchanged (e.g. only a note was edited). An older riserbotd answering `bad_type` does not end the connection
- To do: riserbotd and the Pi UI must implement it and the contract must gain the message, see [riserbot-todo-frontend.md](riserbot-todo-frontend.md) (Chinese); there is no switch to turn the sending off yet

## 2026-12-22 — Calendar: CalDAV source (any number of accounts)

- The RiserBot calendar tab has a new "CalDAV" block: add **any number** of CalDAV accounts (Nextcloud, ownCloud, Synology, QNAP or any standard CalDAV server) by entering a name (optional), the server address, the user name and the password / app password, then "Add and test connection"; an account is saved only when the login works, and each one can be removed on its own. Read only: nothing is written back
- Different from the 2026-12-19 design: not "one account per kind". All CalDAV accounts sit under one source `caldav`, so `ICalendarSource` and the sync service are unchanged and the Pi only learns one new `source` value, `caldav`. When an account is added, every calendar under it that can hold events is found and synced (to change the choice, remove the account and add it again)
- Passwords are encrypted by `DpapiSecretStore` (one entry per account) and never reach `settings.json`, the log or an error message. Only https addresses without a user name or password are accepted; redirects are followed only within the same host so the password goes nowhere else; there is no option to skip certificate checks
- Fetching: one `REPORT calendar-query` per calendar (with the time range); recurring events are expanded here with Ical.Net (servers differ in their `expand` support, so it is not relied on); cancelled events and ones the user declined are left out. An account that fails keeps the events it last returned; a rejected password (401/403) marks only that account as needing a new login; only when every account fails does the round count as failed (the old data stays)
- Open: `calendar.schema.json` and `agent.schema.json` in `external/contracts` still allow only `google` and `outlook` for `source`, so riserbotd must add `caldav` before it can accept these events; the Notion source is not built yet

## 2026-12-19 — New-version notification

- 15 seconds after start-up and every 24 hours after that, GitHub is asked for the newest Release (`/releases/latest`: never a draft or a pre-release). If it is newer than the running version, one notification appears; clicking it opens that Release page in the default browser. A version is announced once (kept as `LastNotifiedUpdate` in `settings.json`)
- The settings page has "Check for new versions" (on by default); off sends no request at all. The About page has a "Check for updates" button that asks at once and offers "Download" when something newer exists; it ignores the switch and does not use up the notification
- The request carries only the fixed client name `CatToolBox`: no token, nothing about the user. The page address from the answer is opened only when it is `https://github.com/…`, otherwise the Releases page is. A check that cannot be made (offline, rate limited) is only logged; a tag that is not a version counts as failed, never as "up to date"

## 2026-12-19 — RiserBot: firmware update (SWU)

- The RiserBot page has a fifth tab, **Firmware update**: pick a `.swu` and install it through swupdate's web server on the Pi (`POST /upload`; progress and the result come from the websocket `/ws`). It shows an upload bar, an install bar and what the device reports, and the upload can be cancelled. A confirmation (default No) always comes first
- This channel is neither encrypted nor authenticated, and the RiserBot token is not sent. If swupdate has Digest authentication on, the tab reports "refused by the device (HTTP 401)"; it is not supported yet
- Success is swupdate's `status: SUCCESS`. The device then runs its post-update command and restarts, so the connection closing afterwards is not a failure; closing before it shows "result unknown"
- The settings page has a new "Update service port" (8080 by default), apart from the RiserBot port
- The file is streamed (never held in memory) through an `HttpClient` with no timeout. The file name sent is always `update.swu`; the multipart field and file names are quoted by hand because swupdate's parser was written for what browsers and curl send

## 2026-12-17 — Text console: multi-line progress output redraws in place

- Fix: progress output that moves the cursor up to redraw itself (`docker pull`, `docker compose up`) printed new lines on every update. The normal screen now supports cursor up / down (`ESC [ A/B/E/F`, within the last screenful) and erase below (`ESC [ J`)

## 2026-12-16 — Two installers

- Releases ship two installers: with the .NET runtime and without it (`-NoRuntime`). The portable zip is gone

## 2026-12-16 — 0.3.0: RiserBot: calendar sync, weather settings, tabs

- **Versions**: while connected, the RiserBot card on Home and the Status tab show the Pi's frontend and backend versions. The backend version comes from `hello.ack`; the frontend version comes from `ui.info` and shows "not reported" until riserbotd sends it
- The RiserBot page has four tabs: **Status, Quick launch, Calendar, Weather**. Quick launch is no longer its own sidebar entry (`AppPage.Launcher` is gone); the connection settings stay on the Settings page
- **Calendar**: connect Google and Outlook (read only); the next 7 days are merged and sent to the Pi as `calendar.events` (at most 100 events, ≤ 4096 bytes a message, 100 ms apart). Tokens and the client secret are DPAPI-encrypted in `secrets\` and never sent to the Pi; a source that fails keeps its previous events
- **Weather**: reads and writes riserbotd's `/api/config` (`weather.*`), with a city search through Open-Meteo Geocoding (no API key)
- Fix: JSON sent to riserbotd no longer escapes non-ASCII characters as `\uXXXX`. Before, a single Chinese name in the quick-launch list made the Pi reject the whole list

## 2026-12-16 — Predefined commands, console right-click menu, saved settings, several SSH devices on one IP

- The serial monitor has a **Predefined commands** panel: twelve buttons a page, a click sends, Shift+F1…F12 sends and Alt+Shift+F1…F12 copies to the send box; ten pages, saved in `terminals\predefine_commands.json` and shared by all windows
- Text in the text console can be selected with the mouse; right-click offers Copy, Paste, Select all and Clear screen. Ctrl+C copies while text is selected and still goes to the device otherwise. Rows of the serial monitor can be copied from their right-click menu
- Both tool bars have "New window" and "Save settings". Settings are written to `settings.json` only when saved; the monitor and the console are saved separately
- SSH: another device on an already trusted IP is no longer refused outright. A warning shows the new and the trusted fingerprints, and on Yes both are trusted. If answering takes longer than the handshake timeout, the connection is retried once

## 2026-12-16 — Tabbed todo page, message source and note

- "Categories & customer sources" is no longer a page of its own; it is the second tab of the **Todos** page (`TodoPageView` / `TodoPageViewModel`; `AppPage.Categories` is gone)
- The Todos and Log pages switch with pivot tabs (text + underline, `PivotTabControl`); page titles went from 28 to 20
- **Customer source** is now **Message source** and the **Customer** field is now **Note**. Migration `RenameMessageSourceAndNote` only renames the table and columns (`MessageSources`, `MessageSourceId`, `Note`), existing data is kept; the usual backup is taken before upgrading

## 2026-12-16 — Serial monitor in xTools style, text size, multiple windows

- The serial monitor shows data like xTools: one row per received packet, `[Rx 09:54:37] 50 4D 58`, with the direction and time coloured. Rows are no longer cut at line endings, so binary data is not split at `0A`
- The text size of the serial monitor and the text console is set on the Settings page, saved in `settings.json` and applied to open windows at once
- The taskbar icon and the tray icon both offer "New serial monitor window", "New text console window" and "Check posts now" on right-click (the tray also has Open and Exit); each window has its own connection and settings
- Terminal and serial connection and view settings are no longer saved; they start from the defaults every time (except the text sizes)
- The zh-TW name of the text console is now 終端機連線

## 2026-12-16 — 0.2.1: fix the app not opening after upgrading from 0.1.1

- 0.2.0 squashed three migrations into an `InitialCreate` with a new id, so a 0.1.1 database got `CREATE TABLE` again and startup failed. `DatabaseInitializer` now records `InitialCreate` as applied, after the backup and before migrating, for a database whose history contains `20261215034709_RemoveMail` (same schema, no data is touched)
- An exception during startup is no longer swallowed, leaving a process with no window: `StartupGuard` logs it, shows an error (with the log folder) and exits with code 1
- Version 0.2.1

## 2026-12-16 — Console: full-screen programs and more keys

- The Text console now runs **full-screen programs** (raspi-config / whiptail, htop, vim, less, nano …): when the device switches to the alternate screen the console becomes a fixed character grid with absolute cursor positioning, scroll regions, insert / delete line and character, erase, save / restore cursor, reverse video, hidden cursor and the DEC line-drawing set (boxes). Leaving the program brings the shell lines back. Wide (CJK) characters take one cell and the mouse is not reported
- The grid always fits the window: the page measures how many characters fit and tells the device (SSH window-change), so programs lay themselves out to the real size; an SSH shell starts with that size too
- More keys: modifiers on the arrow, Home / End, Insert / Delete, Page and F1–F12 keys (Shift / Alt / Ctrl, xterm style), Alt+letter / digit (Meta), Ctrl+Space, Ctrl+[ \\ ], "application cursor keys" mode (ESC O forms) as ncurses programs ask for it. Ctrl+Shift+C / V stay copy / paste, Alt+F4 still closes the window

## 2026-12-16 — Console: serial and SSH only, password asked every time

- The Text console now offers **Serial and SSH** only (TCP / UDP stay in the Serial monitor); an old TCP / UDP choice in `settings.json` falls back to Serial
- The SSH password (or key passphrase) is **asked in a popup on every connection**, used once and never kept. The password boxes and "Remember password" are gone from the page; the encrypted secret store is no longer used by the app
- The finer serial settings (data bits, parity, stop bits, flow control) moved behind a "…" button next to the baud rate

## 2026-12-16 — Serial monitor and text console

- Two new sidebar pages and a way in from Home. **Serial monitor** (serial / TCP / UDP) shows what is received and sent, with timestamps, a HEX view, a keyword filter, send as text or HEX, and save to a file. **Text console** (serial / TCP / UDP / SSH) works like a terminal: click the screen and type, every key goes straight to the device (Enter, Backspace, arrows, Ctrl+C … as terminal codes), and what the device sends back, including its own echo and ANSI colours, is drawn with a cursor. There is no separate input line. It is not a full-screen terminal (no vim / htop)
- Home gets two quick-launch cards (Serial monitor, Text console), styled like the cards on the Quick launch page
- Transport layer: `ITransport` in Core, `SerialTransport` (System.IO.Ports), `TcpTransport`, `UdpTransport`, `SshTransport` (SSH.NET) in Infrastructure; the App shares one `TransportSession` shape between the pages (background bytes are queued and moved to the UI every 50 ms)
- SSH: password or key file; the password / passphrase live in memory only, or encrypted with DPAPI (`secrets\ssh-*`) when "Remember" is on (off by default). The first host fingerprint must be confirmed and is stored in `terminals\known-hosts.json`; a changed fingerprint is refused with no bypass. Only host, port, user and outcome are logged
- The version number is unchanged by this entry

## 2026-12-16 — RiserBot joins CatToolBox

- CatToolBox now does what `riserbot-desktop` (C++/Qt) did: it connects to the Pi (`ws://host:8000/ws/agent`, protocol v1), reports this PC every second, and carries out the Pi's commands (volume, microphone, brightness, key combinations, power, quick launch)
- New project `CatToolBox.Riserbot` (client, command handling, Windows implementation; no WPF). Rules and settings in Core (`Core/Riserbot`), token (DPAPI, `secrets\riserbot-token`) and `riserbot\launcher.json` in Infrastructure
- PC state comes from the NuGet package **LibreHardwareMonitorLib** (CPU/GPU load, RAM, network, temperatures); temperatures need administrator rights, otherwise they are sent as `null`. Volume and microphone use NAudio, brightness DDC/CI
- Pages: "RiserBot" (state, this PC, live values) with the sub-page "Quick launch" (list, test, import of the old `launcher.json`); a RiserBot section in Settings; a "RiserBot messages" tab on the Log page (filterable, token masked, never written to the log file); a third status card on Home
- The connection is **off by default**: the channel is not encrypted and can shut the PC down. The Pi accepts one desktop at a time, so the old Qt app must not run at the same time

## 2026-12-15 — Trim unused code, single migration

- Treated as a new project: the `InitialCreate`, `CustomerSources` and `RemoveMail` migrations are replaced by one regenerated `InitialCreate`; the old-database upgrade tests (`MailRemovalMigrationTests`, `TC_INF_SRC_06`) are gone. The pre-migration backup stays for future upgrades
- Removed the unused `HexColorConverter` (and its two tests) and five unused strings (`Field.TodoTitle`, `Todos.MoreFieldsTip`, `Todos.CustomerTip`, `Src.NameTip`, `Settings.SecondsUnit`)
- Fixed doc comments in `Abstractions.cs` that sat on the wrong type

## 2026-12-15 — UI switched to AdonisUI

- The UI framework is now **AdonisUI 1.17.1** (NuGet `AdonisUI`, `AdonisUI.ClassicTheme`) in its dark scheme instead of ModernWpf; pages and features are unchanged
- Controls AdonisUI lacks are our own: the sidebar (`ListBox` + `NavItem`, bound straight to the current page), `CommandButton` and `NumberBox`. `FaIconExtension` is no longer needed and is gone
- Add / edit on the category page is now a small window of its own (was an in-window `ContentDialog`); it cannot be closed while saving
- The todo tool bar wraps when the window is narrow (it used to collapse into a "…" menu)

## 2026-12-15 — More cats

- Six cat breeds (orange, calico, white, tabby, tuxedo, black), each with happy / blank / sad pictures in `Assets/Cat/{breed}-{mood}.png` (transparent, 600 px high, with a toolbox beside the cat)
- New setting "Home cat" (`AppSettings.CatBreed`, default orange) in Settings; the home page follows it at once
- The sad backdrop is now deep grey instead of deep blue

## 2026-12-15 — Log page font

- The Log page uses Consolas (Microsoft JhengHei fills in the Chinese characters) with tighter row spacing

## 2026-12-15 — Home page

- New first page "Home" (now the start page): open-todo count, the first 5 open todos, and the number of caught post alerts
- A cat drawn in XAML whose face follows the open count (`CatMoodRule` in Core): 0-2 happy, 3-7 blank, 8+ sad

## 2026-12-15 — GitHub Actions

- New `.github/workflows/ci.yml` (same shape as TodoMe's): tests with a coverage gate, smoke, packaging; pushing a tag `vX.Y.Z` publishes a GitHub release

## 2026-12-15 — Installer script

- New `installer\`: `build-installer.ps1` publishes the app and packs it into a setup exe with NSIS
- Per-user install (no administrator rights); uninstalling removes only the installed files and keeps `Documents\CatToolBox\`

## 2026-12-15 — TodoMe and ApifyAlert merged into CatToolBox

- Copied and renamed from TodoMe; inbox and mail sync removed (migration `RemoveMail`, backed up first, todos kept)
- Post-alert settings live in `settings.json` (`Apify` section)
- ApifyAlert joins as "Post alerts": check logic in Core, storage and HTTP in Infrastructure, token moved to `secrets\`
- The log is its own sidebar page showing the whole app's log, post alerts included
- One settings page, laid out like Windows Settings (cards and expandable cards)
- Fixed two problems inherited from TodoMe: `NumberBox` arrows drawn as boxes; a failed notification raised an unhandled exception
- Fixed: a notification was invisible while the main window was minimised (its window is no longer owned by the main window; the app now ends with the main window)
- No AOT: WPF does not support it (`NETSDK1168`)

> What follows is TodoMe's history from before the merge, with names updated by the rename.

## 2026-11-10 — Document review and diagrams

- Compared the docs with the code and corrected what was out of date: the sidebar is a `NavigationView`, the settings page has no Save button and no cards, `SmokeRunner` runs 13 checks, and `SourceLabel` no longer exists (it is `CustomerSource`). Architecture, domain knowledge, test cases, `agent.md`, `VERIFY.md`, `plan.md` and the READMEs are updated in both languages
- Recorded late: the `CustomerSources` migration (`20261110035244`) was missing from the change history. It adds the `CustomerSources` table and `Todos.CustomerSourceId`, moves the old `SourceLabel` values into the default sources (fixed ids), and then drops the `SourceLabel` column
- New Mermaid diagrams: the App's internal components (`architecture` §1.1), the manual entry flow (§5.1), the Inbox and todo state diagrams (§5.2), and the database ER diagram (§6.1). The text flow diagram in `plan.md` §4 is now Mermaid; the original sketch is kept for comparison
- Test counts re-run with `dotnet test CatToolBox.slnx`: Core 55, Infrastructure 48, App 96, all passed, 0 skipped, no warning or error lines in the output. `VERIFY.md` and the test-case status table are updated (SMOKE 13 checks, MAN 17 items)
- Superseded test cases (TC-APP-SET-01 / 04, MAN-08 / 11) are now marked "superseded by §9.2 / MAN-14 / MAN-16" rather than deleted
- Not done: SMOKE was not re-run (needs a desktop); the MAN checklist is still to be confirmed by hand; the licence of `Hardcodet.NotifyIcon.Wpf` is not yet confirmed or recorded in the READMEs

## 2026-11-10 — Categories and customer sources on one page

- Aligned the Todo filter bar's Undo delete command with its search and filter controls
- The two sidebar items are now one, **Categories & sources** (`ClassificationView` / `ClassificationViewModel`, which just holds the two existing view models; `AppPage.Sources` is gone). Each list has a `CommandBar` (Add / Edit / Delete) instead of the edit panel on the right
- Add, Edit and a **double click on a row** open a small `ItemEditDialog` (ModernWpf `ContentDialog`: name, plus colour for categories). A rejected save (e.g. duplicate name) keeps the popup open and shows the error in it
- **Bug fixed — the highlight did not follow the selection on the category page**: ModernWpf's `DropDownButton` with a `Rectangle` as content kept the UI thread at 100% CPU, so the page stopped repainting (stale highlight, stale swatch). `ColorField` now uses a plain `Button` + `Popup`
- The todo ComboBoxes for category now start with a "(none)" entry (`CategoryCatalog.Options`), like customer sources, so a todo without a category no longer leaves the previous highlight in place
- Known, not caused by this change: SMOKE-09 reports the settings text "Display language" missing, because it is a `ControlHelper.Header` and the check only reads `TextBlock`s

## 2026-11-10 — UI switched to ModernWpf, toast via Notifications.Wpf

- The UI framework is now **ModernWpf 0.9.6** (NuGet `ModernWpfUI`); the vendored WPFDarkTheme sources (`Themes/`) are gone
- Custom sidebar → built-in `NavigationView` (Settings is its own item; `MainWindow` keeps it in sync with `CurrentPage` and relabels it on language change). Todo filter bar → built-in `CommandBar` (search box, three ComboBoxes, Undo delete). Settings page → `ToggleSwitch`, `NumberBox`, `ControlHelper.Header`, stock text styles; no Save button
- ModernWpf has no ColorPicker, so category colours use our own `ColorWheel` + `ColorField` (hue/saturation wheel, brightness slider, hex box; maths in `ColorMath`). `FaIcon` markup gives ModernWpf `Icon` properties a FontAwesome glyph
- **Settings were not saved**: only the language auto-saved, the other values needed a Save button, and `settings.json` did not exist until the first change. Now every change is saved at once (atomic temp-file replace) and the file is created at first start (SMOKE-12)
- Font: ModernWpf text styles fixed Segoe UI; `App.xaml` re-styles `TextBlock` and the named-style TextBlocks in the settings page set the font locally (SMOKE-08 passes again)
- The toast popup now uses **Notifications.Wpf.Core** (`NotificationsToast` behind `IToastWindow`); `ToastWindow`, `ToastPlacement` and their 3 unit tests are removed; SMOKE-05 checks that a toast was shown
- Tests: Core 47, Infrastructure 42, App 90; smoke run SMOKE PASS (01-13)

## 2026-11-10 — Demo features removed from the app

- As requested, **everything of the "demo Inbox" is removed from the app**: `DemoMessageSource`, `MessageSourceType.Demo`, the seeded demo source account, the Demo switch on the settings page (`SettingsViewModel` no longer depends on the account repository), the related strings, and the smoke run's fake-mail source
- The product now has **no mail source at all** (the company mailbox arrives in M4); each background sync round quietly reports 0 mails, so the Inbox gets nothing until then
- `DatabaseInitializer` deletes the demo account and fake mail left in old databases (todos made from them are kept)
- Fake sources for tests remain only in the Test projects (`ScriptedSource`, `TestDb.AddSourceAccountAsync`); the smoke run now writes one mail straight into the Inbox and then verifies triage and the notification

## 2026-11-10 — Language, sidebar, app icon

- **Follow-up (acceptance feedback)**: no icon in the title bar any more; the app mark at the top of the sidebar is gone (the icon still serves the exe / taskbar and the tray); **the settings page is now card based** (like Windows Settings: section titles, rounded cards, title and description on the left, dropdown / switch / number box on the right); **the Demo source is disabled by default** (no fake mail or notification; tests and smoke enable it explicitly)
- **Chinese / English UI**: texts live in WPF's built-in XAML `ResourceDictionary` files (`Localization/Strings.zh-TW.xaml`, `Strings.en.xaml`); XAML reads them with `{l:Tr Key}` and `Translator` switches language and notifies every binding, **live, no restart**. Texts produced in code (validation errors, sync status, tray, toast, dropdown options) use the same mechanism
- Core validation exceptions now carry a stable `Key` and arguments (English message as a fallback) that the UI translates into the current language
- `AppSettings.Language` (`zh-TW` / `en`, default follows the Windows language); the settings page has a **language switch** (applies and saves at once); the default categories and Demo source name are seeded in the language of the first start
- **The sync features of the settings page are hidden for now** (interval, Demo source, Sync now): `SettingsViewModel.ShowSyncSection = false`; background sync itself is unchanged, set it to true to show the block again
- **The sidebar is now a narrow icon rail**: app mark on top, icon above text, a left accent bar and light background on the selected item, an unread badge on the Inbox, Settings pinned at the bottom
- **App icon** is now FontAwesome's clipboard-check: the exe, the window title bar and the tray share `Assets/app.ico`, generated by `build/MakeAppIcon.cs` (re-runnable)
- Tests: Core 47, Infrastructure 41, App 62, smoke 10 items (new: language switch, icon and hidden sync block)
- Found and fixed: a language switch used to reload the todo list, discarding what was being edited (`TC-APP-LOC-05`)
- Found and fixed: `ToImageSource` needs an `Application` before it can load the font; PNG-compressed small ICO entries failed in `System.Drawing.Icon`, so small sizes are BMP and 256 is PNG

## 2026-11-10 — M1–M3

### M1 Todo core ✅
- Core: entities and enums (`TodoItem`, `Category`, …); `TodoService` (validation, timestamps, completion, soft delete), `CategoryService` (unique names, `#RRGGBB`)
- Infrastructure: `CatToolBoxDbContext` (UTC ticks, string enums, soft-delete filter), the `InitialCreate` migration, repositories, `DatabaseInitializer` (pre-migration backup, WAL, default category seed), `JsonSettingsService`
- App: todo list (search / view / priority / category filters, ordering), quick-add row (can tag LINE etc. and a customer), edit panel, Trash and undo delete, category management
- Query ordering: open first → priority → due date → creation time

### M2 Inbox and triage ✅
- `InboxMessage` (unique index de-duplicates), `InboxService` (triage / ignore in one transaction; a handled message cannot be handled again)
- Inbox screen: priority required, category / title / due date; `DemoMessageSource` as the fake source

### M3 Sync and notification ✅
- `SyncOrchestrator` (per account, idempotent writes, cursor advances only on success, failure back-off, single-round gate)
- `SyncCoordinator` + `SyncBackgroundService` (3 s startup delay → every N minutes)
- Top-right notification (`ToastWindow` / `ToastPresenter` / `ToastNotifier` / `ToastPlacement`), tray icon, close-to-tray, settings page
- `--smoke` end-to-end check (8 items), `CATTOOLBOX_ROOT` isolation
- App-wide font is **Microsoft JhengHei** (`AppFont`; 4 `FontFamily` setters in the theme's `Controls.xaml` point at the shared resource)

### Tests
- Test cases planned first ([test-cases.en.md](test-cases.en.md)), then implemented: Core 38, Infrastructure 36, App 44, smoke 8, all passing
- Shared `CatToolBox.TestSupport` (in-memory SQLite + real migrations)
- xUnit built-in assertions + NSubstitute (FluentAssertions 8+ is commercially licensed)

### Problems found and fixed
- If a toast was the only window, closing it made WPF quit the app → the main window is created (not shown) at startup (caught by smoke)
- `OverrideMetadata` on `FontFamily` threw `ArgumentException` at startup → resource + window inheritance instead
- EF Core SQL logging flooded the log → held at Warning and above
- After review: removed the unused `ICategoryRepository.GetAsync`, extracted `DateInput`, `WpfDispatcher` no longer throws after shutdown

### Plan changes
- `Priority` is stored as an integer (needed for ordering); other enums are strings
- Docs are bilingual; `agent.md` and `VERIFY.md` are English only
- App-side principle: one class, one job

## 2026-11-10 — M0 and planning

### M0 skeleton ✅
- `CatToolBox.slnx`, `CatToolBox.Core` / `Infrastructure` / `App` (WPF, net10.0-windows), `Infrastructure.Tests`
- WPFDarkTheme sources (MIT), `IAppPaths` / `AppPaths`, Generic Host + DI, Serilog, global UI exception handling

### Planning decisions
- Added the test strategy (plan.md §11)
- Mail source changed from Microsoft Graph to **IMAP (MailKit)**: the company mailbox is a non-M365 account on another domain
- **LINE integration removed**, replaced by manual entry; added `Origin`, `SourceLabel`, `CustomerName`
- Milestones adjusted: M4 = company mailbox (IMAP), M5 = polish and release
- First plan.md: tech choices, layered architecture, data model, flows, storage locations, milestones and risks

## Next
M4 company mailbox (IMAP) → M5 polish and release (single instance, start with Windows, installer). See [../plan.md](../plan.md) §12.

