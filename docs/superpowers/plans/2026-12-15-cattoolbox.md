# 貓貓工具箱 (CatToolBox) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 TodoMe 與 ApifyAlert 合成一個 .NET 10 WPF App「貓貓工具箱」，待辦移除信箱抓取，Apify 貼文提醒自成一頁。

**Architecture:** 先把 TodoMe 整份複製到 `CatToolBox/` 改名並確認測試照舊通過，再拿掉信箱功能，最後依 Core → Infrastructure → App 的順序把 Apify 功能移植進來。兩個工具只共用外殼（導覽、設定、通知、系統匣、路徑），彼此不參考。

**Tech Stack:** .NET 10、WPF、CommunityToolkit.Mvvm、ModernWpfUI、EF Core SQLite、Serilog、xUnit + NSubstitute。版本沿用 TodoMe 現有 csproj。

**Spec:** `docs/superpowers/specs/2026-12-15-cattoolbox-design.md`

## Global Constraints

- 只寫入 `E:\SkyeOthers\cattoolbox-dev\CatToolBox\`。`TodoMe/`、`VolunteerAlert/` 唯讀。
- 測試與 smoke 只用暫存資料夾或 `CATTOOLBOX_ROOT`，不碰 `Documents\CatToolBox`。
- 不用 git（沒有授權建立 repo）。每個 Task 以「build 0 警告 + test 全過」為檢查點，取代 commit。
- 新增的套件只有 `System.Security.Cryptography.ProtectedData`。
- 介面文字一律用字串鍵，`Strings.zh-TW.xaml` 與 `Strings.en.xaml` 鍵值一致。字型為微軟正黑體。
- Token 只存在 `secrets\`；紀錄不含 Token 與貼文內容。
- App 名稱：中文「貓貓工具箱」、英文「CatToolBox」。
- 指令都在 `CatToolBox\` 下執行。檢查點指令：`dotnet build CatToolBox.slnx`、`dotnet test CatToolBox.slnx`。

## Review Focus

1. 第二個 dataset 抓取失敗：前面抓到的貼文不可被記成「看過」（原程式會漏掉）。→ Task 3
2. 貼文網址不是 http/https（例如本機執行檔路徑）：不可開啟（原程式會直接執行）。→ Task 5
3. `store.json` 損毀：另存壞檔，不可默默清空後覆蓋。→ Task 4
4. Token 解不開：視為未填並提示重填，原加密檔不刪。→ Task 4
5. dataset 混入只有 error、沒有 ID 或欄位型別不對的項目：略過，不中斷整次檢查。→ Task 3

---

### Task 1: 複製 TodoMe 並改名

**Files:** Create `CatToolBox/**`（來源 `TodoMe/`）

**Interfaces（Produces）:** 命名空間 `CatToolBox.Core` / `.Infrastructure` / `.App`；`CatToolBoxDbContext`、`AddCatToolBox(IServiceCollection, IAppPaths)`、`CatToolBoxValidationException`、`CatToolBoxNotFoundException`。

- [ ] **Step 1:** 在 `TodoMe/` 執行 `dotnet test TodoMe.slnx`，記下各專案通過數作為基準（VERIFY.md 記載 Core 55、Infrastructure 48、App 96）。測試產生的 `bin/obj` 之外不得有改動。
- [ ] **Step 2:** `robocopy ..\TodoMe . /E /XD bin obj publish .vs /XF plan.md`（robocopy 結束碼 1–7 表示成功）。
- [ ] **Step 3:** 用暫存資料夾裡的腳本改名，區分大小寫、保留原檔編碼，排除 `docs/superpowers/`：檔案內容與檔名／資料夾名的 `TodoMe`→`CatToolBox`、`TODOME_ROOT`→`CATTOOLBOX_ROOT`、`todome`→`cattoolbox`。
- [ ] **Step 4:** `AppPaths.FolderName = "CatToolBox"`、資料庫檔 `data\cattoolbox.db`。視窗標題與系統匣提示改用新字串鍵 `App.Title`。
- [ ] **Step 5:** 檢查點。通過數與基準相同。`grep -ri todome src tests` 無結果。

### Task 2: 移除收件匣與信箱同步

**Files:**
- Delete：`Core/Services/{InboxService,SyncOrchestrator}.cs`；`App/{Background/SyncBackgroundService.cs, Services/SyncCoordinator.cs, Services/ToastNotifier.cs, ViewModels/InboxViewModel.cs, Views/InboxView.xaml(.cs)}`
- Delete tests：`InboxServiceTests.cs`、`SyncOrchestratorTests.cs`，以及其他測試檔中的信箱案例
- Modify：`Entities.cs`、`Enums.cs`、`Abstractions.cs`、`TodoService.cs`、`Repositories.cs`、`CatToolBoxDbContext.cs`、`DatabaseInitializer.cs`、`DependencyInjection.cs`、`AppHost.cs`、`AppMessages.cs`、`MainViewModel.cs`、`MainWindow.xaml`、`MainWindowController.cs`、`TrayService.cs`、`SettingsViewModel.cs`、`SettingsView.xaml`、兩個字串檔、`SmokeRunner.cs`、`TestDb.cs`、`AppFixture.cs`
- Create：migration `RemoveMail`
- Test：`tests/CatToolBox.Infrastructure.Tests/MailRemovalMigrationTests.cs`

**Interfaces（Produces）:**
- 移除 `InboxMessage`、`SourceAccount`、`SyncState`、`TodoOrigin`、`MessageSourceType`、`InboxStatus`、`IMessageSource` 與相關儲存庫／介面；`TodoItem` 不再有 `Origin`、`InboxMessageId`。
- `AppSettings`：只剩 `TodoLayout`、`Language`、`ToastSeconds`、`CloseToTray`。
- `AppPage { Todos, Categories, Settings }`
- `IToastService { void Show(string title, string message, Action onClick); }`，由 `NotificationsToast` 實作（秒數讀 `ToastSeconds`）；取代 `IToastWindow` 與 `ToastPresenter`。
- `MainWindowController.ShowPage(AppPage page)` 取代 `ShowInbox()`。

- [ ] **Step 1:** 寫失敗測試 `Upgrading_keeps_todos_and_drops_mail_tables`：用 `IMigrator.MigrateAsync("20261110035244_CustomerSources")` 建舊結構，以 SQL 塞一個分類、一筆一般待辦（有分類與客戶來源）、一筆軟刪除待辦；再 `MigrateAsync()`。斷言：`Todos.IgnoreQueryFilters().Count() == 2`、標題／分類／客戶來源不變、`sqlite_master` 沒有 `InboxMessages`、`SourceAccounts`、`SyncStates`。
- [ ] **Step 2:** `dotnet test tests/CatToolBox.Infrastructure.Tests --filter MailRemoval`，預期 FAIL（資料表還在）。
- [ ] **Step 3:** 刪除上列程式與引用，包含 `DatabaseInitializer` 清除 "Demo" 列的兩句 SQL。客戶來源「Email」與 `DefaultCustomerSources.EmailId` 保留。
- [ ] **Step 4:** `dotnet tool restore`，再 `dotnet tool run dotnet-ef migrations add RemoveMail -p src/CatToolBox.Infrastructure -s src/CatToolBox.Infrastructure -o Persistence/Migrations`。
- [ ] **Step 5:** Smoke 暫時移除 TC-SMOKE-03/04/05 與同步相關斷言（Task 7 補上新的）。
- [ ] **Step 6:** 檢查點。`grep -rniE "inbox|SyncOrchestrator|IMessageSource|TodoOrigin" src` 只剩舊 migration 檔。

### Task 3: Apify 核心邏輯

**Files:**
- Create `src/CatToolBox.Core/Apify/`：`ApifyModels.cs`、`ApifyAbstractions.cs`、`KeywordMatcher.cs`、`PostParser.cs`、`NotificationTemplate.cs`、`ApifyCheckService.cs`
- Test `tests/CatToolBox.Core.Tests/Apify/`
- 移植來源：`VolunteerAlert/{Models,Services}` 與 `MainViewModel.CheckNowAsync`

**Interfaces（Produces）:**

```csharp
enum ApifySourceKind { Task = 0, Actor = 1 }
sealed record ApifyPost { string Id; string Owner; string Caption; string? Url;
    DateTimeOffset? PostedAt; string? MatchedKeyword; DateTime FoundAt; }   // init 屬性
sealed record ApifySettings {                       // 預設值與 VolunteerAlert/Models/AppSettings.cs 相同
    ApifySourceKind SourceKind; string SourceId; int RunsToCheck; int PollIntervalMinutes;
    IReadOnlyList<string> Keywords, ExcludeKeywords; bool AutoStartPolling, NotificationsEnabled;
    string NotificationTitleTemplate, NotificationBodyTemplate;
    ApifySettings Normalize(); }                    // RunsToCheck 1–20，PollIntervalMinutes 最少 5
enum MissingField { None, Token, SourceId, Keyword }
interface IApifyClient {
    Task<IReadOnlyList<string>> GetDatasetIdsAsync(string token, ApifySourceKind kind, string sourceId, int limit, CancellationToken ct);
    Task<IReadOnlyList<JsonElement>> GetItemsAsync(string token, string datasetId, CancellationToken ct); }
class ApifyException(HttpStatusCode status, string? apiMessage) : Exception
interface IApifySettingsStore { ApifySettings Current; string Token; void Update(ApifySettings s); void SetToken(string token); event EventHandler? Changed; }
interface IPostStore { bool IsEmpty; IReadOnlyList<ApifyPost> Matches; bool MarkSeen(string id);
    void AddMatch(ApifyPost post); void ClearMatches(); void ClearSeen(); void Save(); }   // 上限 500
enum CheckOutcome { Done, NoRuns, Busy, Incomplete, ApiError, NetworkError, Timeout, Failed }
sealed record CheckResult(CheckOutcome Outcome, IReadOnlyList<ApifyPost> NewMatches, bool IsFirstSync,
    int Runs, int Total, int Fresh, MissingField Missing, Exception? Error);
class ApifyCheckService(IApifyClient, IApifySettingsStore, IPostStore, TimeProvider) {
    MissingField Validate();
    Task<CheckResult> CheckAsync(CancellationToken ct); }   // 不拋例外（取消除外）
KeywordMatcher(IEnumerable<string> keywords, IEnumerable<string> excludes).FindMatch(string text) : string?
static PostParser.FromApifyItem(JsonElement item) : ApifyPost?
static NotificationTemplate.Render(string? template, string fallback, string ownerDisplay, ApifyPost post) : string
```

- [ ] **Step 1:** 寫失敗測試（假的 client／store）：
  - `FindMatch`：不分大小寫命中回關鍵字；含排除字回 null；空字串回 null。
  - `FromApifyItem`：`shortCode` 當 ID；無網址時組 `https://www.instagram.com/p/{code}/`；只有 `error`、非物件、沒有任何 ID 回 null；`timestamp` 為 ISO 字串、秒、毫秒都能解析；`caption` 是物件時不丟例外。
  - `Render`：`{帳號}{關鍵字}{內文}` 與 `{account}{keyword}{content}` 同義；內文裡的 `{帳號}` 不再代換；空範本用 fallback；內文預覽 200 字。
  - `CheckAsync`：首次 `IsFirstSync == true`；第二次相同資料 `NewMatches` 為空；新貼文由舊到新加入，最新在最上；沒有 run 回 `NoRuns`；缺欄位回 `Incomplete` 且不呼叫 client；進行中再呼叫回 `Busy`。
  - `Failure_on_second_dataset_marks_nothing_seen`：第二個 `GetItemsAsync` 拋 `HttpRequestException` → `NetworkError`、`store.IsEmpty`、`Matches` 為空。
- [ ] **Step 2:** `dotnet test tests/CatToolBox.Core.Tests --filter Apify`，預期編譯失敗。
- [ ] **Step 3:** 實作。`CheckAsync` 先抓完所有 dataset，全部成功才 `MarkSeen`；以 `SemaphoreSlim` 防重入。
- [ ] **Step 4:** 檢查點。

### Task 4: Apify 儲存與 HTTP

**Files:**
- Create `src/CatToolBox.Infrastructure/Apify/`：`ApifyClient.cs`、`ApifySettingsStore.cs`、`PostStore.cs`
- Modify `IAppPaths`／`AppPaths`（加 `string ApifyDirectory` = `Root\apify`）、`DependencyInjection.cs`
- Infrastructure、TestSupport、Infrastructure.Tests 的 `TargetFramework` 改 `net10.0-windows`（DPAPI）
- Test `tests/CatToolBox.Infrastructure.Tests/Apify/`

**Interfaces:** Consumes Task 3 的介面。Produces `ApifyClient(HttpClient http)`、`ApifySettingsStore(IAppPaths, TimeProvider, ILogger<ApifySettingsStore>)`、`PostStore(IAppPaths, TimeProvider, ILogger<PostStore>)`。

檔案：`apify\settings.json`、`apify\store.json`（格式 `{"Seen":[],"Matches":[]}`）、`secrets\apify-token`（DPAPI CurrentUser、無 entropy、Base64，與舊版相同）。寫入一律暫存檔後取代；損毀另存 `<檔名>.corrupt-<yyyyMMddHHmmss>`，作法同 `JsonSettingsService`。

- [ ] **Step 1:** 寫失敗測試（`TempRoot`）：
  - `Legacy_settings_move_token_to_secrets`：放入舊格式 JSON（`EncryptedApifyToken` 由測試用 `ProtectedData.Protect` 產生、`SourceKind: 0`、`Theme`、`Language`、`MinimizeToTrayOnClose`）。斷言 `Token` 等於原文、`secrets\apify-token` 存在、重寫後的 `settings.json` 不含 `EncryptedApifyToken`、關鍵字不與預設清單混在一起。
  - `Undecryptable_token_reads_as_empty_and_file_is_kept`。
  - `SetToken_never_writes_plain_text`。
  - `Legacy_store_loads`：`Seen` 與含 `ImageUrl`、`FoundAt` 的 `Matches` 讀得回來。
  - `Corrupt_store_is_copied_aside`。
  - `Client_sends_bearer_and_filters_runs`（假 `HttpMessageHandler`）：路徑為 `actor-tasks/{id}/runs?desc=1&limit=3&status=SUCCEEDED`（Actor 用 `acts/`）、只回有 `defaultDatasetId` 的成功 run；items 路徑 `datasets/{id}/items?clean=true&format=json`；401 拋 `ApifyException` 帶 `error.message`。
- [ ] **Step 2:** 執行 `--filter Apify`，預期失敗。
- [ ] **Step 3:** 實作。`HttpClient` 基底 `https://api.apify.com/v2/`、逾時 60 秒，於 `DependencyInjection` 註冊。
- [ ] **Step 4:** 檢查點。

### Task 5: 排程與通知

**Files:**
- Create `src/CatToolBox.App/Apify/`：`ApifyScheduler.cs`、`ApifyCoordinator.cs`、`ApifyNotifier.cs`、`ActivityLog.cs`、`UrlOpener.cs`
- Test `tests/CatToolBox.App.Tests/Apify/`

**Interfaces:** Consumes `ApifyCheckService`、`IToastService`、`MainWindowController.ShowPage`。Produces：

```csharp
class ActivityLog { ObservableCollection<string> Lines; void Add(string line); }   // 最新在上，500 行，同時寫 Serilog
interface IUrlOpener { void Open(string? url); }                                  // 只開絕對 http/https
class ApifyNotifier(IToastService, IUrlOpener, IApifySettingsStore, Action showPage) { void Notify(CheckResult r); void SendTest(); }
class ApifyCoordinator { string Status; DateTimeOffset? LastCheck; Task RunAsync(CancellationToken ct = default); event EventHandler? Changed; }
class ApifyScheduler(ApifyCoordinator, IApifySettingsStore, TimeProvider) { bool IsRunning; DateTimeOffset? NextCheckAt; void Start(); void Stop(); event EventHandler? Changed; }
```

- [ ] **Step 1:** 寫失敗測試：
  - `UrlOpener` 對 `file:///c:/x.exe`、`C:\Windows\System32\calc.exe`、`javascript:alert(1)`、null 都不啟動程序（啟動動作以建構子注入的 `Action<string>` 替換）。
  - `Notify`：首次且有符合 → 一則彙總，點擊 `showPage`；一篇 → 套範本，點擊開該貼文；多篇 → 一則含篇數與最多 5 個不重複帳號，點擊 `showPage`；0 篇或通知關閉 → 不發。
  - `Scheduler`（`FakeTimeProvider`）：`Start` 後每個間隔跑一次；改間隔以新值重排；缺必填欄位時 `Start` 不啟動；`Stop` 後不再跑。
  - `Coordinator`：每種 `CheckOutcome` 有對應的本地化狀態字串；紀錄行不含 Token 與 Caption。
- [ ] **Step 2:** `dotnet test tests/CatToolBox.App.Tests --filter Apify`，預期失敗。
- [ ] **Step 3:** 實作。字串鍵用 `Apify.*`，中英文取自 `VolunteerAlert/Languages/*.xaml` 的對應 `Str.Status.*`、`Str.Log.*`、`Str.Error.*`、`Str.Notify.*`。預設通知範本依語言切換，自訂內容不動。
- [ ] **Step 4:** 檢查點。

### Task 6: 貼文提醒頁面與外殼整合

**Files:**
- Create `ViewModels/Apify/{ApifyPageViewModel,MatchesViewModel,ApifySettingsViewModel}.cs`、`Views/Apify/{ApifyView,MatchesView,ApifySettingsView,ActivityLogView}.xaml(.cs)`
- Modify `AppMessages.cs`、`MainViewModel.cs`、`MainWindow.xaml`、`AppHost.cs`、`App.xaml.cs`、`TrayService.cs`、兩個字串檔
- Test `tests/CatToolBox.App.Tests/Apify/ApifyViewModelTests.cs`

**Interfaces:** Consumes Task 3–5。Produces `AppPage { Todos, Categories, Apify, Settings }`。

畫面與行為照 spec「畫面」一節。字串 `Nav.Apify` = 「貼文提醒」／「Post alerts」，圖示 `{c:FaIcon Bullhorn}`。版面沿用 `SettingsView` 的控制項與樣式（無儲存按鈕）。`PasswordBox` 於 `LostFocus` 呼叫 `SaveToken(string)`，空白不覆蓋既有 Token，另顯示「已設定」。

- [ ] **Step 1:** 寫失敗測試：改任一設定立即 `Update` 且顯示夾限後的值（間隔 1 → 5）；關鍵字多行文字去空白與重複；`SaveToken("")` 不清掉 Token；清除清單後 `Matches` 為空並存檔；切換語言時狀態文字更新且清單不重建。
- [ ] **Step 2:** `--filter ApifyViewModel`，預期失敗。
- [ ] **Step 3:** 實作 ViewModel、View、導覽項目、DI 註冊。系統匣選單改為 開啟／立即檢查貼文／結束。啟動後若 `AutoStartPolling` 且欄位齊全：`scheduler.Start()` 並立即檢查一次（smoke 模式不做）。
- [ ] **Step 4:** 檢查點（含 `LocalizationTests`：兩邊鍵一致、引用的鍵都有）。

### Task 7: 圖示與 Smoke

**Files:** Create `build/MakeAppIcon.cs`；Modify `Assets/app.ico`、`Diagnostics/SmokeRunner.cs`、`AppHost.cs`；Create `Diagnostics/FakeApifyClient.cs`

- [ ] **Step 1:** 寫 `build/MakeAppIcon.cs`（file-based app，用 FontAwesome.Sharp 的 `IconChar.Cat` 輸出多尺寸 ico），`dotnet run build/MakeAppIcon.cs`，打開圖檔確認。
- [ ] **Step 2:** smoke 模式改註冊 `FakeApifyClient`（回傳固定一篇含關鍵字的貼文，不連網）。新增：
  - TC-SMOKE-03：填入測試 Token／ID／關鍵字後檢查一次，清單有 1 筆且有發通知。
  - TC-SMOKE-04：再檢查一次，新符合 0 筆。
  - TC-SMOKE-05：`secrets\apify-token` 存在，且 `apify\*.json` 不含測試 Token 原文。
  - TC-SMOKE-07 改查紀錄不含測試 Token 與貼文內文；09、11 改用新的側邊欄項目（選單 3 項）。
- [ ] **Step 3:** 依 VERIFY.md V2 執行 smoke。預期結束碼 0、最後一行 `SMOKE PASS`。逐張看 PNG（含貼文提醒頁）。

### Task 8: 文件、實機驗證、資料同步

**Files:** `CatToolBox/{README.md,README.en.md,agent.md,VERIFY.md}`、`CatToolBox/docs/*`；刪除 `.github/`（不做 CI）

- [ ] **Step 1:** 更新中英文文件：移除信箱／收件匣段落，加入貼文提醒頁、資料路徑表、Mermaid 架構與 ER 圖；changelog 加一筆；VERIFY.md 填本次實際通過數與日期。
- [ ] **Step 2:** 檢查點，並確認 `grep -rniE "TodoMe|IMAP|收件匣" CatToolBox` 只剩 changelog 歷史與舊資料說明。
- [ ] **Step 3:** 把 `Documents\CatToolBox` 複製到暫存資料夾，設 `CATTOOLBOX_ROOT` 指向副本啟動 App。確認：待辦筆數與舊 App 相同、`data\backups\` 有升級前備份、Apify 來源 ID 與關鍵字都在、Token 顯示已設定。啟動會自動檢查一次 Apify，只做讀取。確認後關閉自己啟動的 App。
- [ ] **Step 4:** 最後資料同步：請使用者關閉舊的 TodoMe 與 ApifyAlert（不代為關閉），確認 `Documents\CatToolBox\secrets` 不存在（新 App 沒在正式資料夾跑過），再依同一份對照表重新複製並比對雜湊。若 `secrets` 存在，停下來問使用者。
