# SWU 上傳更新 實作計畫

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在 CatToolbox 的 RiserBot 頁新增「韌體更新」分頁：選一個 `.swu` 檔，上傳到 Pi 的 swupdate 網頁伺服器，並即時顯示上傳與安裝進度。

**Architecture:** `CatToolBox.Riserbot` 新增 `SwUpdateClient`（HTTP multipart 串流上傳到 `/upload`，同時連 `/ws` 收進度），風格仿 `PiWeatherClient`：不丟例外，回傳結果列舉。App 層新增 `SwUpdateViewModel` 與 `SwUpdateView`，掛成 `RiserbotPageViewModel` 的第五個分頁。不動 `AgentClient` 與 `external/contracts`（agent 通道單則訊息上限 4096 bytes，傳不了檔案）。

**Tech Stack:** .NET 10、WPF、CommunityToolkit.Mvvm、`HttpClient`、`ClientWebSocket`、xUnit。不新增 NuGet 套件。

**Spec:** 無獨立 spec，需求來源是 2026-12-19 對話：「照方案 A 規劃」＝直接呼叫 swupdate 內建 web server。決策與假設見下方「Global Constraints」。

## Global Constraints

- 遵守 `agent.md`：建置 0 warning；UI 字串一律走 `Strings.zh-TW.xaml` 與 `Strings.en.xaml` 兩份，不寫死；文件中英兩份同一個 change 內更新；Core 不參考 HTTP／WPF。
- 分層：設定屬於 `Core`（`RiserbotSettings`）；HTTP／WebSocket 在 `CatToolBox.Riserbot`；ViewModel、對話框在 `CatToolBox.App`。
- swupdate 官方文件（IPC 頁的「API to the integrated Webserver」、`mongoose_interface.c` 原始碼）確認的遠端 API；IPC 頁其餘的 Unix socket／`progress_msg` 只能在裝置本機用，**不使用**：
  - 預設埠 **8080**。`POST /upload`：`multipart/form-data`，官方範例 `curl -F file=@update_file.swu http://host:8080/upload`；表單必須帶檔名，否則 400。**POST 的 200（本文 `Ok, <filename> - <N> bytes.`）是資料交給安裝器就回，不是安裝完成**；其他錯誤 400／408／500。
  - WebSocket：任何帶 `Sec-WebSocket-Key` 的請求都會升級，不檢查路徑，用 `/ws`。文字訊息的所有值都是**字串**：`{"type":"status","status":"SUCCESS|FAILURE|START|RUN|DONE…"}`、`{"type":"step","number":"7","step":"2","name":"rootfs.ext4.gz","percent":"18"}`（number＝總步驟數）、`{"type":"message","level":"3","text":"…"}`（level 為 RFC 5424，3＝錯誤、6＝資訊）、`{"type":"info","source":"<文字>"}`（文字放在 `source` 鍵，是官方的怪癖）、`{"type":"source","source":"WEBSERVER"}`。status 在每次 FAILURE 都會送。
  - `POST /restart`（裝置需設定 post-update 指令）：201 `Device will reboot now.`。本計畫不做。
  - 認證：可選的 **Digest**（`--auth-domain`、`--global-auth-file`）；未通過回 401。`/upload` 另檢查 `Origin` 與 `Host` 一致，沒有 Origin 標頭（`HttpClient`、`ClientWebSocket` 預設都不送）會通過。第一版不支援 Digest：遇到 401 回 `Rejected` 並提示「裝置需要帳密」。
- 已確認（2026-12-19，使用者）：Pi 的 swupdate 以 **web server 模式**執行。實機映像 `Downloads\riserbot-os.swu` 約 123 MB（128,659,456 bytes），cpio 格式，含 `sw-description` 與 `rootfs.ext4.gz`，開頭 4 KB 內沒有 `sw-description.sig`，推測**未簽章**。手動驗證與大檔測試以此檔為準；不要在使用者同意前對實機上傳。
- 主機沿用 `RiserbotSettings.Host`，埠是新設定 `SwUpdatePort`（預設 8080）。swupdate 沒有 token 認證，所以**不送** RiserBot token。
- 上傳檔名固定送 `update.swu`（swupdate 不看檔名，避開中文路徑的 multipart 編碼問題）。
- 上傳用的 `HttpClient` 必須 `Timeout = Timeout.InfiniteTimeSpan`（不可共用 AppHost 裡 8 秒逾時的那個），且用串流送檔，不可整檔讀進記憶體。
- 開始前必須彈出確認視窗（顯示主機、檔名、大小），預設按鈕是「否」。
- 更新後重開機交給 swupdate／裝置自己處理（實機會在 SUCCESS 後自動重開機，成功訊息要告訴使用者「裝置正在重新啟動」）；本計畫**不**做重開機按鈕（之後想加，用 `POST /restart` 即可）。
- 同時只能有一次更新；安裝階段（上傳完成後）不可取消。

## Review Focus

1. 檔案很大（GB 級）：記憶體不可隨檔案大小成長；進度要持續更新。
2. 選到不存在、空檔、副檔名不是 `.swu` 的檔案：不上傳，顯示明確訊息。
3. 上傳中 Pi 斷線、關機或拒絕連線：回 `Unreachable`／`ConnectionLost`，不卡住 UI，按鈕恢復可再按。
4. 安裝結束時裝置重開機，WebSocket 沒收到終結訊息就斷線：不可誤報成功，要報「連線中斷，請確認裝置」。
5. 使用者連按兩次「開始」或在上傳中取消：只跑一次；取消會真的中止上傳並清掉進度。

---

### Task 0: 抓實機的 swupdate 通訊樣本（需要使用者的裝置；用來核對上面的文件）

**Files:**
- Create: `tests/CatToolBox.Riserbot.Tests/Fixtures/swupdate/ws-progress.txt`（WebSocket 收到的每一則訊息，一行一則，涵蓋一次成功與一次失敗）
- Create: `tests/CatToolBox.Riserbot.Tests/Fixtures/swupdate/upload-response.txt`（`POST /upload` 的狀態碼與回應本文）
- Create: `tests/CatToolBox.Riserbot.Tests/Fixtures/swupdate/README.md`（swupdate 版本、啟動參數 `-w "..."`、是否有帳密）

**Interfaces:**
- Produces: 之後 Task 2、3 的測試資料與「終結訊息長什麼樣」的事實。（成功序列已由使用者截圖提供，Step 1–4 剩失敗樣本與存檔。）

- [ ] **Step 1: 請使用者在瀏覽器開 `http://<pi>:8080`（swupdate 內建網頁），開 DevTools → Network，上傳一個正常的 `.swu`**

- [ ] **Step 2: 把 `/ws` 的 Messages 面板內容與 `/upload` 的 Response（狀態碼、本文）依上面三個檔案格式存檔**

- [ ] **Step 3: 再上傳一個會失敗的檔案（例如改壞過的 `.swu`），把失敗時的 `/ws` 訊息附在 `ws-progress.txt`，並在檔內用空白行分隔「成功」「失敗」兩段**

- [ ] **Step 4: 確認以下事實並寫進 `README.md`：成功的終結訊息實際是 `status` 的 `SUCCESS` 還是 `DONE`（或兩者先後）？失敗是否一定有 `status: FAILURE`？（Digest 認證：已由使用者的 DevTools 截圖確認**沒有啟用**，裝置 192.168.10.218:8080 的 `/upload` 一次就回 200，請求沒有 Authorization。）安裝完成後裝置是否自動重開機、WebSocket 會不會先斷線？（POST 立即回應已由文件確認，不必再查。）**

- [ ] **Step 5: Commit**

```bash
git add tests/CatToolBox.Riserbot.Tests/Fixtures/swupdate
git commit -m "test: swupdate wire samples from a real device"
```

> 如果之後 Task 2、3 內假設的訊息欄位與樣本不同，**以樣本為準**並同步修改該 Task 的測試。

---

### Task 1: 設定 `SwUpdatePort`

**Files:**
- Modify: `src/CatToolBox.Core/Riserbot/RiserbotSettings.cs`
- Test: `tests/CatToolBox.Core.Tests/`（找現有測 `RiserbotSettings.Normalize` 的檔案，沒有就新增 `RiserbotSettingsTests.cs`）
- Test: `tests/CatToolBox.Infrastructure.Tests/`（現有 RiserbotSettingsStore 的測試檔，加一個往返測試）

**Interfaces:**
- Produces: `RiserbotSettings.DefaultSwUpdatePort : int = 8080`；`RiserbotSettings.SwUpdatePort { get; init; }`；`Normalize()` 把它夾在 1–65535。

- [ ] **Step 1: 寫失敗的測試**
  - `Default_swupdate_port_is_8080`：`new RiserbotSettings().SwUpdatePort == 8080`
  - `Normalize_clamps_swupdate_port`：`SwUpdatePort = 0` → 1；`70000` → 65535
  - 往返：存檔再讀回 `SwUpdatePort = 9090` 仍是 9090；舊的 `settings.json` 沒有這個欄位時讀到 8080

- [ ] **Step 2: 執行確認失敗**

Run: `dotnet test tests/CatToolBox.Core.Tests --filter RiserbotSettings`
Expected: 編譯失敗（沒有 `SwUpdatePort`）

- [ ] **Step 3: 實作** `public int SwUpdatePort { get; init; } = DefaultSwUpdatePort;`，並在 `Normalize()` 的 `with` 加 `SwUpdatePort = Math.Clamp(SwUpdatePort, 1, 65535)`。

- [ ] **Step 4: 執行 Core 與 Infrastructure 測試**

Run: `dotnet test tests/CatToolBox.Core.Tests; dotnet test tests/CatToolBox.Infrastructure.Tests`
Expected: 全部通過

- [ ] **Step 5: Commit** `feat: SwUpdatePort setting`

---

### Task 2: 解析 swupdate 的進度訊息

**Files:**
- Create: `src/CatToolBox.Riserbot/SwUpdateMessages.cs`
- Test: `tests/CatToolBox.Riserbot.Tests/SwUpdateMessagesTests.cs`

**Interfaces:**
- Produces:
  - `public enum SwUpdateKind { Progress, Message, Success, Failure }`
  - `public sealed record SwUpdateEvent(SwUpdateKind Kind, int Percent, string Text)`（沒有百分比時 `Percent = -1`）
  - `public static class SwUpdateMessages { public static SwUpdateEvent? Parse(string json); }`：不是 JSON、不認得的 `type`、欄位型別錯誤都回 `null`，不丟例外。對應：`step`→`Progress`（`percent`、文字用 `name`，步驟 `step/number` 放進 Text 例如 `2/7 rootfs.ext4.gz`）；`message`→`Message`（`level` ≤ 3 另標為錯誤文字）；`info`→`Message`（讀 `source` 鍵）；`status` 的 `SUCCESS`→`Success`、`FAILURE`→`Failure`，其他 status（START、RUN、IDLE、`DONE`…）與 `source` 類型→`null`。**實機確認（2026-12-19 截圖）：成功時順序是 step（最後一步 percent 100）→ message「SWUPDATE successful !」→ `status: SUCCESS` → message「Running Post-update command」→ `status: DONE` → reboot 指令 → 連線斷開。`DONE` 只是後處理結束，不是結果。**

- [ ] **Step 1: 寫失敗的測試**，資料來自 Task 0 的樣本。至少：
  - `A_step_message_becomes_Progress_with_its_percent`
  - `A_text_message_becomes_Message`
  - `The_success_terminal_message_becomes_Success`、`The_failure_terminal_message_becomes_Failure`（用樣本裡真正的終結訊息）
  - `Garbage_and_unknown_types_give_null`：`"not json"`、`"{}"`、`"[1]"`、`{"type":"zzz"}`
  - `Percent_given_as_text_or_number_both_work`（swupdate 常把數字當字串送）
  - `Percent_is_clamped_to_0_100`

- [ ] **Step 2: 執行確認失敗**

Run: `dotnet test tests/CatToolBox.Riserbot.Tests --filter SwUpdateMessages`
Expected: 編譯失敗

- [ ] **Step 3: 實作** `Parse`，用 `JsonNode.Parse`；捕捉 `JsonException` 與 `InvalidOperationException`／`FormatException` 回 `null`。

- [ ] **Step 4: 執行測試** → 通過

- [ ] **Step 5: Commit** `feat: parse swupdate progress messages`

---

### Task 3: `SwUpdateClient`（串流上傳＋進度）

**Files:**
- Create: `src/CatToolBox.Riserbot/SwUpdateClient.cs`
- Create: `src/CatToolBox.Riserbot/ProgressFileContent.cs`（`internal sealed class ProgressFileContent : HttpContent`，包一個 `FileStream`，每寫一塊就回報已送出的 bytes）
- Create: `tests/CatToolBox.Riserbot.Tests/FakeSwUpdated.cs`（仿 `FakeRiserbotd`：`HttpListener` 綁 loopback 隨機埠，處理 `POST /upload` 與 WebSocket `/ws`，可設定「收到上傳後依序推送哪些 ws 訊息」「POST 回的狀態碼」「推完是否直接斷線」「收完上傳前先斷線」）
- Test: `tests/CatToolBox.Riserbot.Tests/SwUpdateClientTests.cs`

**Interfaces:**
- Consumes: `SwUpdateMessages.Parse`、`SwUpdateEvent`（Task 2）；`RiserbotSettings.Host`／`SwUpdatePort`（Task 1）。
- Produces:
  - `public enum SwUpdateOutcome { Success, Failed, Rejected, Unreachable, ConnectionLost, Cancelled }`
  - `public sealed record SwUpdateResult(SwUpdateOutcome Outcome, string Detail)`
  - `public sealed class SwUpdateClient(IRiserbotSettingsStore settings, HttpClient http)`
  - `public Task<SwUpdateResult> UploadAsync(string path, IProgress<double> uploadFraction, IProgress<SwUpdateEvent> events, CancellationToken ct)`：`uploadFraction` 為 0–1；永不丟例外（取消回 `Cancelled`）。

流程（實作者照此決定行為）：先連 `ws://host:port/ws`，連不上 → `Unreachable`；再 `POST /upload`（`MultipartFormDataContent`，欄位 `file`，檔名固定 `update.swu`）；POST 非 2xx → `Rejected`（Detail 帶狀態碼，401 另帶「需要帳密」）；POST 的 200 只代表資料已交給安裝器，所以 POST 成功後**繼續等** ws 的 `Success`／`Failure` 終結訊息（最久 10 分鐘，過了回 `ConnectionLost`，Detail 說明逾時）；ws 先斷線且沒終結訊息 → `ConnectionLost`；收到 `Failure` → `Failed`（Detail 為該訊息文字）。**收到 `Success` 就立即回 `Success`，不等 `DONE`**：實機在 SUCCESS 之後會跑 post-update 指令並重開機，WebSocket 隨即斷線，這不算 `ConnectionLost`。ws 的每則可解析訊息都轉給 `events`。

- [ ] **Step 1: 寫失敗的測試**
  - `Upload_posts_the_file_as_multipart_field_file_named_update_swu`（用 FakeSwUpdated 的收件紀錄比對欄位名、檔名、內容 bytes 相等）
  - `No_authorization_header_is_sent`（確認不洩漏 RiserBot token）
  - `Success_message_gives_Success_and_progress_events_are_forwarded_in_order`
  - `Socket_closing_right_after_Success_still_gives_Success`（fake 依實機序列：SUCCESS → DONE → 斷線）
  - `Failure_message_gives_Failed_with_its_text`
  - `Non_2xx_gives_Rejected_with_the_status_code`、`401_gives_Rejected_mentioning_credentials`
  - `A_200_from_upload_alone_is_not_Success`（POST 回 200 但 ws 還沒送終結訊息時，結果仍在等待）
  - `Nothing_listening_gives_Unreachable`
  - `Socket_closing_without_a_terminal_message_gives_ConnectionLost_not_Success`
  - `Cancel_during_upload_gives_Cancelled_and_stops_sending`（用一個送很慢的 fake 或大檔，取消後 fake 收到的 bytes 小於檔案大小）
  - `A_large_file_is_streamed_not_buffered`：產生 64 MB 暫存檔，上傳前後 `GC.GetTotalMemory(true)` 增加量小於 16 MB（手動驗證再用真的 123 MB `riserbot-os.swu` 看行程記憶體不隨之成長）
  - `Upload_fraction_reaches_1_and_never_decreases`
  - `Chinese_path_works`：檔案放在含中文的資料夾

- [ ] **Step 2: 執行確認失敗**

Run: `dotnet test tests/CatToolBox.Riserbot.Tests --filter SwUpdateClient`
Expected: 編譯失敗

- [ ] **Step 3: 實作 `ProgressFileContent`**：覆寫 `SerializeToStreamAsync`（每次寫 81920 bytes，寫完回報）與 `TryComputeLength`（回 `FileStream.Length`，讓 `Content-Length` 正確）。

- [ ] **Step 4: 實作 `SwUpdateClient.UploadAsync`**：照上面流程；ws 讀取用單獨的 task，結束時取消並關閉 socket；所有網路例外（`HttpRequestException`、`WebSocketException`、`IOException`）與使用者取消都轉成結果列舉，其他例外不吞。

- [ ] **Step 5: 執行測試** → 通過

- [ ] **Step 6: Commit** `feat: SwUpdateClient streams a .swu to swupdate`

---

### Task 4: `SwUpdateViewModel` 與對話框介面

**Files:**
- Create: `src/CatToolBox.App/Services/ISwUpdateDialogs.cs`（介面）與 `src/CatToolBox.App/Services/WpfSwUpdateDialogs.cs`（`OpenFileDialog` 加 AdonisUI `MessageBox`，仿 `MessageBoxHostKeyPrompt`，預設按鈕「否」）
- Create: `src/CatToolBox.App/ViewModels/Riserbot/SwUpdateViewModel.cs`
- Test: `tests/CatToolBox.App.Tests/SwUpdateViewModelTests.cs`

**Interfaces:**
- Consumes: `SwUpdateClient.UploadAsync`、`SwUpdateResult`、`SwUpdateEvent`（Task 3）；`IRiserbotSettingsStore`。
- Produces:
  - `public interface ISwUpdateDialogs { string? PickFile(); Task<bool> ConfirmAsync(string host, string fileName, long bytes); }`
  - `public sealed partial class SwUpdateViewModel : ObservableObject`，建構子 `(SwUpdateClient client, IRiserbotSettingsStore settings, ISwUpdateDialogs dialogs, Action<Action>? post = null)`；`post` 把背景執行緒的進度搬到 UI（正式用 `Application.Current.Dispatcher`，預設與測試用同步執行）。
  - 屬性：`FilePath`、`FileName`、`IsBusy`、`CanCancel`（上傳階段才為 true）、`UploadPercent`（0–100）、`InstallPercent`（0–100，`-1` 時隱藏）、`StatusText`、`Log`（`ObservableCollection<string>`，最多 200 行，超過丟最舊的）。
  - 命令：`BrowseCommand`、`StartCommand`、`CancelCommand`；`Task Pending`（測試用，同 `WeatherViewModel`）。
  - 狀態字串 key：`SwUpdate.State.Idle|NoFile|NotSwu|Empty|Uploading|Installing|Success|Failed|Rejected|Unreachable|ConnectionLost|Cancelled`；切換語言時 `StatusText` 重新取字串。

行為：`Start` 先驗檔（存在、副檔名 `.swu` 不分大小寫、長度 > 0，否則設對應狀態且不呼叫 client）→ `dialogs.ConfirmAsync`（否 → 回到 Idle，不上傳）→ `IsBusy = true` → 呼叫 client → 依結果設狀態與 `IsBusy = false`。`IsBusy` 時 `Start` 不可執行。

- [ ] **Step 1: 寫失敗的測試**（假的 `ISwUpdateDialogs`、用 `FakeSwUpdated` 的真 client，或抽 `Func` 假結果；沿用 `CalendarWeatherViewModelTests` 的暫存資料夾做法）
  - `Start_with_no_file_sets_NoFile_and_does_not_upload`
  - `A_txt_file_sets_NotSwu`；`An_empty_file_sets_Empty`；`Extension_check_ignores_case`（`.SWU` 通過）
  - `Declining_the_confirmation_uploads_nothing`
  - `Confirmation_shows_host_file_name_and_size`
  - `Success_sets_Success_and_clears_IsBusy`
  - `Each_failure_outcome_maps_to_its_state_key`（Failed、Rejected、Unreachable、ConnectionLost 四種）
  - `Start_is_not_executable_while_busy`；`Double_start_uploads_once`
  - `Cancel_is_only_available_while_uploading`：安裝階段 `CanCancel == false`
  - `Cancel_returns_to_Cancelled_and_allows_starting_again`
  - `Log_keeps_only_the_last_200_lines`
  - `Changing_language_changes_StatusText`

- [ ] **Step 2: 執行確認失敗**

Run: `dotnet test tests/CatToolBox.App.Tests --filter SwUpdateViewModel`
Expected: 編譯失敗

- [ ] **Step 3: 實作** 介面、WPF 實作與 ViewModel。`Percent` 用 `Math.Clamp`；`Progress` 事件先經 `post`；進入安裝階段的判斷：收到第一個 `SwUpdateKind.Progress` 或上傳比例到 1。

- [ ] **Step 4: 執行測試** → 通過

- [ ] **Step 5: Commit** `feat: SwUpdateViewModel`

---

### Task 5: 分頁、接線、設定畫面、字串

**Files:**
- Create: `src/CatToolBox.App/Views/Riserbot/SwUpdateView.xaml` 與 `.xaml.cs`
- Modify: `src/CatToolBox.App/ViewModels/Riserbot/RiserbotPageViewModel.cs`（建構子加 `SwUpdateViewModel swUpdate`，屬性 `SwUpdate`）
- Modify: `src/CatToolBox.App/Views/Riserbot/RiserbotPageView.xaml`（新增 `TabItem Header="{l:Tr Riserbot.Tab.SwUpdate}"`，內容 `<v:SwUpdateView DataContext="{Binding SwUpdate}"/>`）
- Modify: `src/CatToolBox.App/Startup/AppHost.cs`（註冊 `ISwUpdateDialogs`→`WpfSwUpdateDialogs`、`SwUpdateClient`（用 `Timeout = InfiniteTimeSpan` 的專用 `HttpClient`）、`SwUpdateViewModel`）
- Modify: `src/CatToolBox.App/ViewModels/Riserbot/RiserbotSettingsViewModel.cs`（`SwUpdatePort`，改了就存，仿 `Port`）與 RiserBot 連線設定那張卡片旁新增一個埠欄位（`grep -n "Port" src/CatToolBox.App/Views/Riserbot/RiserbotView.xaml` 找位置）
- Modify: `src/CatToolBox.App/Localization/Strings.zh-TW.xaml`、`Strings.en.xaml`（`Riserbot.Tab.SwUpdate`、`SwUpdate.*` 按鈕／標題／提示、`SwUpdate.State.*`、`SwUpdate.Confirm.Title|Message`、`Riserbot.Setting.SwUpdatePort`）
- Test: `tests/CatToolBox.App.Tests/SwUpdateViewModelTests.cs`（補）、`LocalizationTests.cs` 既有的兩語系 key 對齊測試應自動涵蓋新 key；`RiserbotViewModelTests.cs` 補埠設定測試

**Interfaces:**
- Consumes: Task 4 的全部公開成員；Task 1 的 `SwUpdatePort`。

- [ ] **Step 1: 寫失敗的測試**
  - `Port_setting_persists_and_reaches_the_client`：改 `SwUpdatePort` 後 `settings.Current.SwUpdatePort` 更新，client 連的是新埠
  - 既有 `LocalizationTests` 先在只加 `en` key 時應失敗（確認 key 對齊檢查有效）

- [ ] **Step 2: 實作** View：選檔列（路徑文字框唯讀＋瀏覽鈕）、上傳進度條、安裝進度條（`InstallPercent < 0` 隱藏）、狀態文字、開始與取消按鈕、紀錄清單（Consolas，與 Log 頁一致）、風險提示文字（「此通道未加密也無認證，只在信任的網路使用」）。控制項樣式沿用 `WeatherView` 的 `SettingCard`。字串 zh-TW 用台灣用語。

- [ ] **Step 3: 建置與全部測試**

Run: `dotnet build CatToolBox.slnx -warnaserror; dotnet test CatToolBox.slnx`
Expected: 0 warning、0 failed

- [ ] **Step 4: 手動驗證**（`VERIFY.md` 要求）：`dotnet run --project src/CatToolBox.App`，到 RiserBot → 韌體更新分頁，對**實機**做一次成功更新與一次取消，截圖確認進度條、狀態、紀錄；切換語言確認文字改變；Pi 關機時按開始確認顯示「無法連線」。

- [ ] **Step 5: Commit** `feat: firmware update tab on the RiserBot page`

---

### Task 6: 文件

**Files:**
- Modify: `docs/architecture.md`、`docs/architecture.en.md`（第 8 節 RiserBot 加「SWU 更新」小節與類別表：`SwUpdateClient`、`SwUpdateMessages`、`SwUpdateViewModel`、`ISwUpdateDialogs`，說明為何不走 agent 通道）
- Modify: `docs/changelog.md`、`docs/changelog.en.md`（2026-12-19 條目）
- Modify: `docs/test-cases.md`、`docs/test-cases.en.md`（新增 `TC-SWU-01…`：對應 Task 2–4 的測試名稱；手動案例：實機成功、取消、Pi 關機、大檔）
- Modify: `README.md`、`README.en.md`（功能列表加一行，若有 RiserBot 功能清單）

- [ ] **Step 1: 更新以上八個檔案，中英內容一致**

- [ ] **Step 2: 對照 `VERIFY.md` 逐項確認**（0 warning、雙語、文件同步、App 每個類別單一職責）

- [ ] **Step 3: Commit** `docs: SWU update`

---

## Self-Review 紀錄

- **需求涵蓋：** 選檔／確認／上傳／進度／取消／錯誤（Task 3–5）、設定埠（Task 1、5）、文件（Task 6）。使用者還沒回答的問題（簽章、重開機）已寫成 Global Constraints 的預設：簽章由 Pi 驗證、重開機不做按鈕。
- **型別一致：** `SwUpdateEvent`、`SwUpdateResult`、`SwUpdateOutcome`、`UploadAsync` 簽章在 Task 2→3→4 一致。
- **Review Focus 對應：** 1→Task 3 `A_large_file_is_streamed_not_buffered`；2→Task 4 驗檔測試；3、4→Task 3 `Unreachable`／`ConnectionLost` 測試；5→Task 4 `Double_start`／`Cancel` 測試。
- **最大風險：** swupdate 的實際訊息格式與「POST 是否等安裝結束」，所以 Task 0 必須先做，Task 2、3 以樣本為準。
