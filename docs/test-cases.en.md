# Test Case Plan (M1–M3)

> 繁體中文：[test-cases.md](test-cases.md)
>
> This document is written **before** implementation (TDD). Test method names start with the case ID (e.g. `TC_CORE_TODO_01_...`) so you can go from case → test and from test → requirement. The status table is updated once implementation is done.

## Conventions

- ID format: `TC-<layer>-<module>-<number>`.
- Layers: `CORE` (CatToolBox.Core.Tests), `INF` (CatToolBox.Infrastructure.Tests), `APP` (CatToolBox.App.Tests), `SMOKE` (`--smoke` end-to-end), `MAN` (manual).
- Every test uses temp directories and SQLite in-memory; **never** the user's real `Documents\CatToolBox`.
- Time always comes from an injected `TimeProvider` (`FakeTimeProvider`).

---

## 1. Core — TodoService (M1)

| ID | Scenario | Expected |
|---|---|---|
| TC-CORE-TODO-01 | Create a todo with a valid title | Saved; defaults Priority=Normal, Status=Todo; CreatedAt=UpdatedAt=now |
| TC-CORE-TODO-02 | Empty or whitespace title | Throws `CatToolBoxValidationException`, nothing written |
| TC-CORE-TODO-03 | Title with surrounding spaces / longer than 200 chars | Trimmed; over 200 chars rejected |
| TC-CORE-TODO-04 | Update a todo | UpdatedAt = now; CreatedAt unchanged |
| TC-CORE-TODO-05 | Mark done / reopen | Done sets Status=Done and CompletedAt=now; reopening clears CompletedAt |
| TC-CORE-TODO-06 | Delete (soft) and restore | After delete: hidden from the default list, visible in Trash; after restore: back in the list |
| TC-CORE-TODO-07 | Manual entry with message source LINE and a note | `MessageSourceId` and `Note` stored as-is |
| TC-CORE-TODO-08 | Update / delete / complete an unknown Id | Throws `CatToolBoxNotFoundException` |

## 2. Core — CategoryService (M1)

| ID | Scenario | Expected |
|---|---|---|
| TC-CORE-CAT-01 | Add a category | Saved, SortOrder placed last |
| TC-CORE-CAT-02 | Blank name or duplicate of an existing one (case-insensitive) | Rejected |
| TC-CORE-CAT-03 | Rename to another category's name | Rejected; keeping its own name is allowed |
| TC-CORE-CAT-04 | Colour is not `#RRGGBB` | Rejected |

## 5. Infrastructure — database (M1–M2)

| ID | Scenario | Expected |
|---|---|---|
| TC-INF-DB-01 | Migrate an empty database | All tables created |
| TC-INF-DB-02 | Existing database file with pending migrations | A backup is written to `backups\` before migrating |
| TC-INF-DB-03 | Initialiser seeding | An empty DB gets only the default categories; re-running does not duplicate |
| TC-INF-DB-04 | `DateTimeOffset` round trip | Identical (UTC); sorts correctly by time |
| TC-INF-DB-05 | Enum storage | Stored as strings (verified with raw SQL); **exception: `Priority` is an integer** so it sorts Urgent > High > Normal > Low |
| TC-INF-DB-06 | Soft-delete query filter | Hidden by default; visible in the Trash view |
| TC-INF-DB-12 | Database from 0.1.1 (three old migration ids); an older database | 0.1.1: backed up, opens with its data, no pending migrations; older: not baselined, history unchanged |
| TC-APP-START-01~03 | Startup succeeds; startup throws; the error message itself cannot be shown | Success shows nothing; failure shows the error and log path and exits with code 1; still exits if it cannot be shown |
| TC-INF-DB-08 | Unique category name; deleting a category | Related todos get `CategoryId = null` and are kept |

## 6. Infrastructure — queries (M1)

| ID | Scenario | Expected |
|---|---|---|
| TC-INF-QRY-01 | Views: Open / Done / All / Trash | Each returns only the matching todos |
| TC-INF-QRY-02 | Filter by priority and category | Correct results; category filter supports "uncategorised" |
| TC-INF-QRY-03 | Keyword search | Matches title, description, note (case-insensitive) |
| TC-INF-QRY-04 | Default ordering | Open first → priority high→low → due date soon→late (no due date last) → created newest first |
| TC-INF-QRY-05 | Combined filters | Only todos matching all conditions |

## 7. Infrastructure — settings and paths (M0–M3)

| ID | Scenario | Expected |
|---|---|---|
| TC-INF-SET-01 | Settings file missing | Defaults **and `settings.json` is created at once (with the defaults)**, so the user sees it in `Documents\CatToolBox` from the start |
| TC-INF-SET-02 | Save then reload | Values identical |
| TC-INF-SET-03 | Corrupt settings file | Falls back to defaults and copies the bad file to `settings.json.corrupt-*` |
| TC-INF-SET-04 | Out-of-range values | Toast seconds clamped to 2–60 |
| TC-INF-SET-05 | Update settings | Raises the `Changed` event |
| TC-INF-SET-07 | Saving settings | Written to a temp file then replaced atomically, the file holds every field; an unwritable folder does not throw (a warning is logged and the in-memory settings are kept) |
| TC-INF-PATH-01 | `CATTOOLBOX_ROOT` environment variable | Overrides the root when set (for smoke/test isolation) |

## 8. App — ViewModels (M1–M3)

### 8.1 TodoListViewModel

| ID | Scenario | Expected |
|---|---|---|
| TC-APP-TODO-01 | Quick-add with empty title | `AddCommand` cannot execute |
| TC-APP-TODO-02 | Quick-add succeeds | New item appears, input box cleared |
| TC-APP-TODO-03 | Search / view / priority / category filter changes | List reloads with the filter |
| TC-APP-TODO-04 | Toggle done | Status updated; the item leaves the "Open" view |
| TC-APP-TODO-05 | Delete | Removed from the list; "undo delete" available |
| TC-APP-TODO-06 | Select an item to edit, save | Changes persisted and reflected in the list |
| TC-APP-TODO-07 | Cancel while editing | Nothing written; edit fields reverted |
| TC-APP-TODO-08 | Clear the title and save | Nothing written; error message shown |
| TC-APP-TODO-09 | `TodoChanged` message received | Reloads automatically |
| TC-APP-TODO-10 | Restore an item from the Trash view | Item returns to the list |

### 8.3 CategoriesViewModel / SettingsViewModel / MainViewModel

| ID | Scenario | Expected |
|---|---|---|
| TC-APP-CAT-01 | Add, rename, delete a category | List matches service results; duplicate name shows an error |
| TC-APP-MAIN-01 | Navigation | `CurrentViewModel` follows the selected page |
| TC-APP-MAIN-02 | `NavigateRequest` received | Switches to the requested page |

## 9.1 Additions: language, settings, sidebar, icon (follow-up to M3)

Planned **before** implementation. Localisation uses WPF's built-in XAML `ResourceDictionary` files (`Strings.zh-TW.xaml`, `Strings.en.xaml`); XAML reads strings with `{l:Tr Key}` and switching language takes effect immediately.

| ID | Layer | Scenario | Expected |
|---|---|---|---|
| TC-CORE-ERR-01 | CORE | Validation / not-found exceptions | The exception carries a stable `Key` (e.g. `Err.TitleBlank`) and arguments; `Message` is an English fallback |
| TC-CORE-SET-01 | CORE | `AppSettings.Language` is an unsupported value such as `fr` | `Normalize()` returns the default language; `zh-TW` and `en` are kept |
| TC-INF-SET-06 | INF | Language is saved and reloaded; an old settings file has no Language field | Same value; the old file loads with the default language |
| TC-INF-DB-11 | INF | Initialise the database with the English language | Default category names are English; Chinese in Chinese; re-running neither duplicates nor renames |
| TC-APP-LOC-01 | APP | Key sets of the two language dictionaries | Identical (a key missing on either side fails) and no empty strings |
| TC-APP-LOC-02 | APP | Every `{l:Tr Key}` in XAML and every string key used in code | All exist in both dictionaries (source scan) |
| TC-APP-LOC-03 | APP | `Translator` lookups | A missing key returns the key itself (with arguments appended, to ease debugging); a key missing in the chosen language falls back to English; arguments are formatted; switching language raises change notifications for the indexer and `Option.Name` |
| TC-APP-LOC-04 | APP | A view model hits a validation error | `ErrorMessage` is the text translated for the current language; falls back to the exception's English message if there is no translation |
| TC-APP-LOC-05 | APP | The language is switched while the Todos page has an edit panel open with typed content | The panel stays open and neither the typed content nor the selection is cleared (regression: a language switch once reloaded the list and lost the edit) |

## 9.2 Additions: ModernWpf, auto-saved settings, colour wheel (follow-up 2 to M3)

Planned **before** implementation. The UI framework changes from WPFDarkTheme to **ModernWpf 0.9.6** (NuGet `ModernWpfUI`); the earlier custom sidebar and settings page are replaced by the library's built-in controls: `NavigationView` (with its built-in Settings item), `CommandBar`, `ToggleSwitch`, `NumberBox`, `ControlHelper.Header`. ModernWpf 0.9.6 has **no** ColorPicker, so category colours use our own `ColorWheel` (hue/saturation wheel + brightness slider).

| ID | Layer | Scenario | Expected |
|---|---|---|---|
| TC-APP-SET-01 | APP | Change any setting | Written to `settings.json` **at once**, no button needed; out-of-range values are corrected and shown corrected |
| TC-APP-SET-04 | APP | Switch language / change other settings | The language applies and is saved at once; changing other settings never wipes the language, and vice versa |
| TC-APP-SET-06 | APP | While the settings screen loads | Loading itself neither writes the file nor switches the language; only a real user change saves |
| TC-APP-COLOR-01 | APP | `ColorMath`: HSV ↔ RGB | Round trip within 1/255; known values (pure red / green / blue / white / black) are right |
| TC-APP-COLOR-02 | APP | `ColorMath`: wheel position ↔ hue / saturation | Centre = saturation 0; rim = saturation 1; angle maps to hue; points outside the circle are clamped to the rim; round trip is consistent |
| TC-APP-COLOR-03 | APP | `#RRGGBB` parsing and formatting | Either case is accepted, output is always upper case; invalid strings (`red`, `#12345`) fail to parse and fall back to the previous colour without throwing |

New manual items:

## Apify (post alerts)

Each test name describes its case:

- `Apify_a_blank_token_does_not_clear_the_stored_one`
- `Apify_a_change_is_saved_at_once_and_shows_the_corrected_value`
- `Apify_a_check_already_running_is_reported_as_busy`
- `Apify_a_second_run_while_checking_is_ignored`
- `Apify_alerts_and_the_log_have_their_own_pages`
- `Apify_an_unreadable_store_is_never_overwritten`
- `Apify_blank_template_uses_the_fallback_and_long_text_is_cut`
- `Apify_cancellation_is_not_swallowed`
- `Apify_changing_the_interval_reschedules`
- `Apify_clearing_the_list_empties_and_saves_it_but_keeps_seen_posts`
- `Apify_client_error_status_throws_with_the_api_message`
- `Apify_client_reads_dataset_items`
- `Apify_client_sends_bearer_and_filters_runs`
- `Apify_corrupt_store_is_copied_aside`
- `Apify_default_templates_follow_the_language_and_custom_ones_stay`
- `Apify_errors_become_outcomes`
- `Apify_failure_on_second_dataset_marks_nothing_seen`
- `Apify_failures_show_a_status`
- `Apify_first_check_is_flagged_and_records_everything`
- `Apify_first_sync_shows_one_summary_that_opens_the_page`
- `Apify_https_address_is_opened`
- `Apify_keyword_match`
- `Apify_launch_starts_the_schedule_and_checks_once_when_configured`
- `Apify_launch_without_auto_start_or_settings_does_not_check`
- `Apify_settings_are_saved_in_the_app_settings_file`
- `Apify_settings_survive_a_change_to_a_general_setting`
- `Apify_legacy_store_loads`
- `Apify_loading_the_screen_writes_nothing`
- `Apify_log_holds_neither_token_nor_post_text`
- `Apify_many_new_posts_list_up_to_five_accounts_and_open_the_page`
- `Apify_missing_field_stops_before_any_request`
- `Apify_missing_setting_is_named_in_the_status`
- `Apify_new_matches_appear_in_the_list`
- `Apify_newest_post_ends_up_on_top`
- `Apify_no_runs`
- `Apify_no_toast_when_off_or_nothing_new_but_the_test_toast_still_works`
- `Apify_one_new_post_uses_the_template_and_opens_the_post`
- `Apify_only_web_addresses_are_opened`
- `Apify_open_folder_opens_the_apify_folder`
- `Apify_scheduler_does_not_start_while_a_setting_is_missing`
- `Apify_scheduler_runs_every_interval_and_stops`
- `Apify_second_check_of_the_same_data_finds_nothing_new`
- `Apify_set_token_never_writes_plain_text`
- `Apify_settings_are_kept_inside_their_limits`
- `Apify_settings_are_part_of_the_settings_page`
- `Apify_short_code_is_the_id_and_builds_the_url`
- `Apify_store_saves_and_keeps_at_most_500_matches`
- `Apify_success_statuses`
- `Apify_switching_language_relabels_without_rebuilding_the_list`
- `Apify_template_placeholders_in_both_languages`
- `Apify_the_polling_button_starts_and_stops_the_schedule`
- `Apify_timestamp_formats`
- `Apify_undecryptable_token_reads_as_empty_and_file_is_kept`
- `Apify_unusable_items_are_skipped`
- `Apify_update_normalizes_persists_and_raises_changed`
- `Apify_wrong_field_types_do_not_throw`
- `Log_folder_button_opens_the_log_folder`
- `Log_keeps_500_lines`
- `Log_marks_errors_and_names_the_exception`
- `Log_page_shows_earlier_and_new_lines_of_the_whole_app_newest_first`

## UI Library controls

- `TC_APP_NUMBER_BOX_01_Commit_takes_clamps_or_restores_the_typed_text`
- `TC_APP_NUMBER_BOX_02_Arrows_start_from_the_typed_text_and_stop_at_the_limits`


## Terminals (TC-TERM)

| ID | Check | Tests |
|---|---|---|
| TC-TERM-01 | Line splitting: LF / CRLF / CR, CRLF or a multi-byte character cut between packets, 1 MB without a newline | `LineBufferTests`, `TransportSessionTests.Large_burst_without_newline_arrives_as_bounded_rows` |
| TC-TERM-02 | HEX dump and HEX input parsing (invalid input is refused) | `HexFormatterTests`, `SerialMonitorViewModelTests.Send_as_hex_*` |
| TC-TERM-03 | Keyword filter hides rows, history keeps them | `LogFilterTests`, `SerialMonitorViewModelTests.Filter_hides_*` |
| TC-TERM-04 | ANSI tokenising: colours, cut sequences, control and window-title sequences | `AnsiParserTests` |
| TC-TERM-05 | Console screen: CR / LF / BS / TAB, erase, cursor moves, wrapping, buffer limit, cursor | `ConsoleDocumentTests` |
| TC-TERM-18 | Multi-line progress output: cursor up to redraw, down, previous / next line, erase below, never above the last screenful | `ConsoleDocumentTests.Cursor_up_*`, `Cursor_down_*`, `Erase_below_*` |
| TC-TERM-06 | Keys become terminal codes; Enter over SSH is CR; text keys are left to text input | `KeyEncoderTests`, `TextConsoleViewModelTests` |
| TC-TERM-07 | Paste turns line breaks into Enter; nothing is sent while disconnected | `TextConsoleViewModelTests.Paste_*`, `Nothing_is_sent_*` |
| TC-TERM-08 | Session: rows only after Flush, trimming, history, failure, reconnect, dispose, save | `TransportSessionTests` |
| TC-TERM-09 | TCP / UDP: send, receive, server close, refused, timeout, cancel, port in use | `TcpTransportTests`, `UdpTransportTests` |
| TC-TERM-10 | Serial: missing port fails cleanly, natural port order | `SerialTransportTests` |
| TC-TERM-11 | SSH host key: trusted accepted, different asks with a warning (yes trusts it as well), unknown asks | `SshHostKeyTests`, `HostKeyPolicyTests`, `KnownHostsStoreTests` |
| TC-TERM-12 | SSH password: asked on every connect, cancel connects nothing, never in settings or the log | `SshLogTests`, `TextConsoleViewModelTests.Ssh_*` |
| TC-TERM-13 | Settings: independent per window, written only by Save settings with monitor and console kept apart, text sizes follow the settings file | `TransientSettingsTests`, `TransportSettingsViewModelTests`, `TerminalSettingsTests`, TC-SMOKE-17 |
| TC-TERM-14 | Home quick-launch opens the page | `HomeViewModelTests`, TC-SMOKE-11 |
| TC-TERM-15 | Full-screen mode: alternate screen, absolute positions, scroll regions, insert / delete lines, erase, save / restore cursor, reverse video, hidden cursor, line-drawing set, resize | `ConsoleDocumentTests` (full-screen), `AnsiParserTests`, `TextConsoleViewModelTests.Resizing_*` |
| TC-TERM-16 | Key combinations: modified arrows / F-keys, Alt+char, Ctrl+punctuation, application cursor mode | `KeyEncoderTests`, `TextConsoleViewModelTests.Arrow_keys_*` |
| TC-TERM-17 | Predefined commands: ten fixed pages, editing and HEX validation, function keys, saved in `predefine_commands.json`; right-click copy and console text selection | `PredefinedCommandStoreTests`, `PredefinedCommandsViewModelTests`, `ConsoleDocumentTests`, TC-SMOKE-17 |

## RiserBot calendar and weather

Automated: `WireJsonTests` (escaping), `CalendarTests` (Core rules and sync), `CalendarPushTests` (frames and pushing, incl. reconnect and interleaved heartbeats), `CalendarInfrastructureTests` (mapping, DPAPI, cache), `WeatherClientTests` and `CalendarWeatherViewModelTests` (states and request bodies).

Manual (needs real accounts and a Pi; not covered by the automated tests):

- [ ] Google sign-in; today's event count is right (with one recurring and one all-day event)
- [ ] The same for Outlook
- [ ] Close and reopen the app: no new sign-in is needed
- [ ] No token, secret or event title in `settings.json` or `logs\`
- [ ] Add a quick-launch entry with a Chinese name: it shows on the Pi
- [ ] Search for 臺中 and pick a result: city and coordinates change in the Pi's Settings > Weather

## RiserBot firmware update (TC-SWU)

Automated: `SwUpdateMessagesTests` (parsing; `DONE` is not a result, percent as text or number, garbage), `SwUpdateClientTests` (against a fake swupdate server: multipart field and file name, no Authorization, event order, a close after SUCCESS is still success, FAILURE, HTTP 400/401/500, nothing listening, missing file, a close without a result = connection lost, a bare 200 is not success, cancel, a 96 MB file streams without growing memory, progress never goes back, a Chinese path), `SwUpdateViewModelTests` (file checks, confirmation, one message per outcome, cancel only while uploading, a double start uploads once, log capped at 200 lines), `RiserbotViewModelTests` (the update port survives other edits).

Manual (needs a real device):

- [ ] Pick a `.swu` → the confirmation shows host, file name and size; No sends nothing
- [ ] Yes: the upload bar reaches 100%, the install bar follows what the device reports, swupdate's messages fill the log, and "Update complete. The device is restarting." shows at the end
- [ ] Cancel half way through the upload: shows cancelled and can be started again; during the install the cancel button is disabled
- [ ] Cut the device's network half way through: shows cannot reach / connection lost, and the buttons work again
- [ ] A wrong update port on the settings page: cannot reach; back to 8080 recovers
- [ ] Switch language: the status text changes at once

## New-version notification (TC-UPD)

Automated: `UpdateCheckTests` (version parsing and comparison, `Available / UpToDate / Failed`, a tag that is not a version fails), `GitHubReleaseSourceTests` (parsing, 404, error statuses, an answer that is not a release, a non-https or non-github.com address falls back to the Releases page, no Authorization), `UpdateNotifierTests` (one announcement per version, also after a restart; a later version is announced; off sends no request; a failed check says nothing and is retried), `UpdateSchedulerTests` (after 15 s, then every 24 h), `AboutUpdateTests`, `SettingsViewModelTests` (the switch is saved and keeps the announced version).

Manual (needs the network and a Release newer than the running version):

- [ ] About 15 seconds after start-up a "new version" notification appears; clicking it opens that Release page in the default browser
- [ ] Restart: the same version is not announced again
- [ ] Switch "Check for new versions" off and restart: no notification; "Check for updates" on the About page still works
- [ ] About page "Check for updates": a newer version shows its number and "Download"; up to date shows "You have the latest version."; offline shows that it could not check

## Floating button (TC-FLOAT)

Automated: `FloatingPlacementTests` (snap, place, drag threshold, full screen, stored values), `AppContextMenuTests`, `SettingsViewModelTests` (off by default, position kept).

Manual:

- [ ] Drag to each of the four edges: it snaps, no menu opens; after a restart it is in the same place
- [ ] Left and right click open the menu; every entry works; a click elsewhere closes it
- [ ] Not on the taskbar or in Alt+Tab; hides for a full-screen program on its monitor and comes back
- [ ] Drag to a second monitor, then unplug it: the button moves to the primary one

## Meeting notes (TC-MEET)

Automatic: `MeetingDocumentTests`, `MeetingSummarizerTests`, `MeetingSessionTests`, `LlmClientTests`, `SpeechModelStoreTests`, `SherpaRecognizerTests`, `Meeting*ViewModelTests`, `MeetingCommandTests`.

Manual:

- [ ] Download the model on the settings page; after cancelling midway it can be downloaded again
- [ ] A real meeting: both the microphone and the system sound are written down, mixed Chinese/English is readable
- [ ] 30 minutes or more: memory and text delay do not keep growing
- [ ] With at least one real LLM service: test connection, periodic summary, the saved file has the summary
- [ ] Unplug the headset / microphone while recording: it says so and keeps recording the other side
- [ ] Start/stop from the tray and floating button menus; red dot and tooltip; "Exit" while recording saves first

## Photo organizer (TC-PHOTO)

Automated tests are in `tests/**/Photos/`; end to end is TC-SMOKE-22.

## Smoke (`--smoke`)

| ID | Check |
|---|---|
| TC-SMOKE-01 | Start in an isolated root, migrate, seed |
| TC-SMOKE-02 | Todo create → done → delete → restore |
| TC-SMOKE-03 | Fill test token/ID/keyword and check: 1 match, 1 notification |
| TC-SMOKE-04 | Check again: no new match, no new notification |
| TC-SMOKE-05 | Token file exists and `apify\*.json` does not hold the token |
| TC-SMOKE-06 | PNG of every page (settings tab by tab in parts, cards expanded), in dark and light |
| TC-SMOKE-07 | Log holds no token and no post text |
| TC-SMOKE-08 | All text in Microsoft JhengHei, icon glyphs in an icon font |
| TC-SMOKE-09 | zh-TW/zh-CN/en switch, no raw keys |
| TC-SMOKE-10 | No icon in title bar or sidebar |
| TC-SMOKE-11 | 11 sidebar items stay in sync with the page; deselecting selects the current page again; the four Home entry buttons open their pages |
| TC-SMOKE-12 | A settings change is in `settings.json` at once |
| TC-SMOKE-13 | Colour wheel renders and picks |
| TC-SMOKE-14 | Nothing is logged as an error |
| TC-SMOKE-15 | A notification is on screen while the main window is hidden or minimised; the app ends with the main window |
| TC-SMOKE-16 | A full-screen program (a whiptail-style box) fills a grid that fits the window, with the box drawn |
| TC-SMOKE-17 | Extra serial monitor / text console windows: they open, keep their own connection settings unsaved, the text size is saved, a larger text size gives fewer columns, and closing the main window leaves them open |
| TC-SMOKE-18 | Settings tabs: seven of them, one line when narrow, a typed value is saved when another tab is clicked |
| TC-SMOKE-19 | Clicking an Up next row on the home page opens that todo's details on the todo page |
| TC-SMOKE-20 | The home page lists the caught post beside the todos |
| TC-SMOKE-21 | A meeting with a fake microphone: start, one sentence, stop, the file has it; the floating button's red dot is written to a PNG |
| TC-SMOKE-22 | Photo organizer end to end: two bursts (five generated JPGs) and a RAW archived by date, listed in a virtualized list, the large view at full size and dragged, one ticked to keep and the other moved to `_待刪除`, both steps undone |

## Manual

- [ ] Top-right notification appears, disappears after a few seconds, click opens the post or the page
- [ ] Close hides to tray; tray Open / Check posts now / Exit work
- [ ] Language switch relabels sidebar, pages and tray menu at once
- [ ] Multiple monitors and 125/150/200 % scaling
- [ ] "Check now" against the real Apify
- [ ] Main window and dialogs: drag the title bar, double-click to maximise, snap to edges, maximised window does not cover the task bar
- [ ] Add / edit popup on the category page: Enter saves, Esc cancels, a duplicate name keeps it open with an error
- [ ] Number boxes: out-of-range input, text that is not a number, the arrows

- [ ] Photo organizer: staging on a USB stick, output on the PC, kill the app while archiving; after a restart every file is there and no `.partial` is left
- [ ] Photo organizer: with copies of your own photos try archiving, burst grouping, the sharpness marks, removal and both undos
- [ ] Photo organizer: drop files and folders on the page; click a thumbnail to enlarge, click again for real size
