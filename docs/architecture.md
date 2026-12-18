# 架構

> English: [architecture.en.md](architecture.en.md)

## 1. 分層

```mermaid
flowchart LR
    Win[CatToolBox.App<br/>WPF 外殼，Windows] --> Shared[CatToolBox.App.Shared<br/>ViewModels / 排程 / 終端機 / 字串]
    Mac[CatToolBox.Mac<br/>Avalonia 外殼，macOS] --> Shared
    Win --> RW[CatToolBox.Riserbot.Windows]
    Mac --> RM[CatToolBox.Riserbot.Mac]
    RW & RM --> R[CatToolBox.Riserbot<br/>Agent 連線 / 日曆推送 / 天氣]
    Shared --> R
    Shared --> Infra[CatToolBox.Infrastructure<br/>EF Core / JSON 儲存 / HTTP / 秘密]
    R --> Core[CatToolBox.Core<br/>實體 / 介面 / 商業規則]
    Infra --> Core
```

| 專案 | 目標框架 | 職責 | 不可以做 |
|---|---|---|---|
| `Core` | net10.0 | 待辦服務；`Apify/`：關鍵字比對、貼文解析、通知範本、`ApifyCheckService`；終端機與日曆的規則 | 參考 UI 框架／EF／HTTP 實作 |
| `Infrastructure` | net10.0 | EF Core、Migration、設定、路徑、秘密（`ISecretProtector`）；`Apify/`：`ApifyClient`、`ApifySettingsStore`、`PostStore`；終端機連線；日曆來源 | 參考 UI 框架 |
| `Riserbot` | net10.0 | RiserBot 的 Agent 連線、日曆推送、天氣（第 8 節） | 放作業系統專屬的程式碼 |
| `Riserbot.Windows`／`Riserbot.Mac` | net10.0-windows／net10.0 | 依作業系統取得這台電腦的感測值、音量、電源與啟動 App | 其他事 |
| `App.Shared` | net10.0 | ViewModels、`Apify/`（排程、協調、通知、紀錄）、終端機連線工作階段、`AppMenu`、`Translator` 與字串檔、`AppServices`（兩個外殼共用的那一半組合根） | 參考 WPF 或 Avalonia；放商業規則 |
| `App` | net10.0-windows | Windows 外殼：WPF 畫面、系統匣、Jump List、通知、對話框、`AppHost` | 放 ViewModel 能放的東西 |
| `Mac` | net10.0 | macOS 外殼：Avalonia 畫面、選單列項目、Dock 選單、通知、對話框、`MacHost` | 同上 |

兩個工具彼此獨立，只共用外殼（視窗、系統匣或選單列、通知、語系、設定位置）。兩個外殼共用所有 ViewModel 與字串；外殼只加畫面，作業系統的部分經過這些介面：`IAppShell`（顯示、切換頁面、開終端機視窗、結束）、`IUiDispatcher`（排入 UI 執行緒、UI 計時器）、`IToastService`、`IHostKeyPrompt`／`ISshLoginPrompt`、RiserBot 的 `ISystemSampler`／`IPcControl`／`IAppLauncher`，以及「關於」頁列出的外殼自己用的套件。

## 2. 主要類別（貼文提醒）

| 類別 | 唯一職責 |
|---|---|
| `ApifyCheckService` | 一次檢查：抓資料、去重、比對、存清單 |
| `ApifyCoordinator` | 跑一次檢查並回報狀態、紀錄、通知（按鈕、系統匣、排程共用） |
| `ApifyScheduler` | 依間隔計時；改間隔就重排；缺必填不啟動 |
| `ApifyNotifier` | 把檢查結果變成最多一則通知 |
| `ActivityLog` | 把貼文提醒做了什麼寫進 App log |
| `LogFeed` / `LogViewModel` | Serilog sink，保留最近 500 行 / 側邊欄「紀錄」頁（整個 App 的 log） |
| `UrlOpener` / `FolderOpener` | 只開 http/https 網址 / 開 Apify 資料夾 |
| `MatchesViewModel` | 「貼文提醒」頁 |
| `ApifySettingsViewModel` / `SettingsPageViewModel` | 貼文提醒的設定（改了就存） / 把它和全域設定放在同一頁 |
| `SettingCard` / `SettingExpander` | 仿 Windows 設定的卡片列 / 可展開的卡片列 |

## 3. 啟動

```mermaid
flowchart TD
    A[App.OnStartup] --> B{--smoke?}
    B -- 否 --> C[Documents\CatToolBox]
    B -- 是 --> D[暫存資料夾 + 假 Apify]
    C --> E[AppHost.Build]
    D --> E
    E --> F[備份 → Migrate → 播種 → 載入待辦與設定]
    F --> G{--smoke?}
    G -- 是 --> H[SmokeRunner → 結束碼]
    G -- 否 --> I[系統匣 → 顯示主視窗]
    I --> J{必填齊全?}
    J -- 否 --> K[狀態列提示缺哪一項]
    J -- 是且開啟自動檢查 --> L[啟動排程並立即檢查一次]
```

macOS（`CatToolBox.Mac`，`App.OnFrameworkInitializationCompleted`）：同樣經過 `AppServices` 的步驟（資料根目錄 → log → `MacHost.Build` → 載入 → RiserBot／日曆 → 選單列項目、Dock 選單、App 選單 → 通知權限（只問一次）→ 主視窗（`--minimized` 時不顯示）→ 貼文提醒），一樣包在 `StartupGuard` 裡。`Program` 會先等到有一個螢幕醒著：所有螢幕都在睡眠時 Avalonia 無法啟動，App 會直接當掉。macOS 沒有 `--smoke`。

## 4. 檢查流程

```mermaid
sequenceDiagram
    participant S as Scheduler／按鈕／系統匣
    participant C as ApifyCoordinator
    participant V as ApifyCheckService
    participant A as Apify API
    participant P as PostStore
    participant N as ApifyNotifier
    S->>C: RunAsync
    C->>V: CheckAsync
    V->>A: 最近 N 次成功執行
    V->>A: 每個 dataset 的 items
    V->>P: 全部抓到後才標記看過、加入符合的貼文、存檔
    V-->>C: CheckResult
    C->>N: 有新符合且通知開啟
```

- 任一 dataset 抓取失敗：不標記任何貼文、不存檔，下一輪重試。
- 同時只跑一次；進行中再呼叫直接略過。
- 只有 `error`、沒有 ID、欄位型別不對的項目略過，不中斷整次檢查。
- 通知：第一次只跳彙總；之後一篇點擊開貼文，多篇點擊開「貼文提醒」頁。

## 5. 資料位置與升級

根目錄：Windows 是 `Documents\CatToolBox\`，macOS 是 `~/Library/Application Support/CatToolBox/`（macOS 的「文件」常會同步到 iCloud）；環境變數 `CATTOOLBOX_ROOT` 可覆寫，僅供測試。macOS 上根目錄與 `secrets/` 只有擁有者能讀（0700）。

| 路徑 | 內容 |
|---|---|
| `settings.json` | 所有設定：語言、通知秒數、關閉到系統匣、待辦顯示方式；`Apify` 區段是貼文提醒 |
| `data\cattoolbox.db`、`data\backups\` | 待辦資料庫；Migration 前自動備份（保留 10 份） |
| `apify\store.json` | 看過與符合的貼文 |
| `terminals\known-hosts.json` | 使用者確認過的 SSH 主機指紋 |
| `secrets\apify-token` | 用 `ISecretProtector` 加密的 Token：Windows 是 DPAPI（CurrentUser）；macOS 是 AES-256-GCM，金鑰是隨機產生、存在登入鑰匙圈的項目（服務 `CatToolBox`、帳號 `secrets-key`，第一次用到時建立） |
| `logs\` | App 紀錄（不含 Token 與貼文內容） |

讀舊檔：不認得的欄位忽略；解不開的 Token 視為未填（檔案保留）；讀不懂的 JSON 先另存 `.corrupt-*`，無法另存時不覆寫。

Migration 只有一個 `InitialCreate`；視為全新專案，不處理舊資料庫的升級。

## 6. 資料庫關聯圖

```mermaid
erDiagram
    Categories |o--o{ Todos : "刪除時 SET NULL"
    MessageSources |o--o{ Todos : "刪除時 SET NULL"
    Todos {
        TEXT Id PK
        TEXT Title "必填 最多 200 字"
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
        INTEGER IsDeleted "軟刪除"
    }
    Categories {
        TEXT Id PK
        TEXT Name "唯一 NOCASE"
        TEXT ColorHex
        INTEGER SortOrder
        INTEGER IsDefault
    }
    MessageSources {
        TEXT Id PK
        TEXT Name "唯一 NOCASE"
        INTEGER SortOrder
        INTEGER IsDefault
    }
```

實際結構以 Migration 與 `CatToolBoxDbContextModelSnapshot` 為準。

## 7. 語系與外殼

- 字串在 `Localization/Strings.zh-TW.xaml`、`Strings.en.xaml`；XAML 用 `{l:Tr Key}`，程式用 `Translator.Instance.Get`。切換語言即時生效，不重建清單。
- 側邊欄：待辦（內含「待辦清單」與「分類與訊息來源」兩個分頁）、貼文提醒、紀錄、設定（內建）。
- 設定頁仿 Windows 設定：區段標題＋卡片；長內容（關鍵字、通知範本）收在可展開的卡片。新增一頁要加 `AppPage`、ViewModel、View、`DataTemplate`、`NavItem`。
- 介面用 AdonisUI 深色主題。它沒有的小控制項在 `Controls/`：`NavItem`（側邊欄項目）、`CommandButton`（工具列按鈕）、`NumberBox`，外觀在 `Controls/AppStyles.xaml`。側邊欄是 `ListBox`，`SelectedValue` 直接綁 `MainViewModel.CurrentPage`。
- 系統匣選單：開啟、新增序列埠監看視窗、新增終端機連線視窗、立即檢查貼文、結束。工作列圖示（Jump List）是同一份定義（`AppMenu`）去掉「開啟」與「結束」。關閉視窗預設縮到系統匣，排程繼續。

### macOS 外殼（`CatToolBox.Mac`，Avalonia 12）

- Windows 的工作列在 macOS 拆成兩個：**選單列項目**（右上角，等於系統匣）有 `AppMenu` 的全部項目，「結束」改成「結束 CatToolBox」，圖示是 template 圖，macOS 會依淺色／深色選單列自動換色；**Dock 圖示**的選單只有能用命令列參數執行的項目（等於 Jump List；「顯示」與「結束」由 Dock 自己加）。App 選單有「關於 CatToolBox」「設定…」（⌘,）「隱藏 CatToolBox」「隱藏其他」「顯示全部」「結束 CatToolBox」；由 `MacMenus` 自己建立，因為 Avalonia 內建的這些項目只有英文（沒有「服務」子選單：Avalonia 把標示它的旗標設成 internal）。三個選單在切換語言時都會立即換字（`MacMenus`）。
- App 套件宣告自己支援的語言（`CFBundleLocalizations`：en、zh-Hant）：macOS 會給 App 使用者偏好語言中第一個「套件有宣告」的語系，少了它，中文的 Mac 第一次開啟會變成英文。收到 SIGTERM（`kill`、更新程式）會結束 App：host 的 console lifetime 先停掉背景服務，`App` 接著關掉畫面。
- 關閉主視窗（紅色按鈕、⌘W）：「關閉視窗時保留在選單列」開啟時（同一個 `CloseToTray` 設定）只隱藏；關閉時結束 App，若還有終端機視窗，等最後一個關閉才結束。視窗隱藏時點 Dock 圖示會再顯示；⌘Q 與登出會結束（`MacShell`）。
- 頁面：每個 ViewModel 一個 Avalonia 畫面，依名稱對應（`ViewLocator`：`ViewModels.X.FooViewModel` → `Views.X.FooView`），所以這個外殼新增頁面不必另外註冊。`{l:Tr Key}`（`TrExtension`）切換語言即時生效。Fluent 主題，淺色／深色跟著系統。
- 通知：`libCatNotify.dylib`（`Native/CatNotify.swift`，UserNotifications；MSBuild 用 swiftc 編譯，arm64 + x86_64 通用）包在 `MacNotificationCenter` 與 `MacToast` 後面：可附圖片，點擊執行和 Windows 一樣的命令。橫幅顯示多久由 macOS 決定，所以「通知秒數」設定不適用。
- SSH 對話框 `MacHostKeyPrompt`／`MacSshLoginPrompt`；額外的終端機視窗 `MacTerminalWindows`；UI 執行緒 `AvaloniaDispatcher`。
- 打包：`installer/macos/build-app.sh`（self-contained publish → `CatToolBox.app` → 用 `app.svg` 產生圖示 → ad-hoc 或 Developer ID 簽章，hardened runtime 只加 `allow-jit` → 可選 DMG）。`Info.plist` 宣告 `NSLocalNetworkUsageDescription`（RiserBot，以及對區網裝置的 TCP／UDP）。

## 8. RiserBot

`CatToolBox.Riserbot`（不依賴 UI，也沒有作業系統專屬的程式碼）有 `AgentClient`（WebSocket、握手、退避 0.5/1/2/5 秒；keep-alive 逾時或送出失敗會結束這次連線並重新撥號）、`AgentController`（Pi 指令、levels、快速啟動清單）、`RiserbotService`（生命週期；設定變更先關閉再重連）、`TrafficFeed`（紀錄頁的訊息）。各作業系統的實作：`CatToolBox.Riserbot.Windows`（`WinSystemSampler`、`WinPcControl`、`WinAppLauncher`）與 `CatToolBox.Riserbot.Mac`（`MacSystemSampler`：Mach host statistics、IOGPU、`DriveInfo`、網路計數；`MacPcControl`：Core Audio 音量、靜音、麥克風；`MacAppLauncher`：用 `/usr/bin/open` 開 `.app`、PATH 裡的程式或 URI）。macOS 上會拒絕 Pi 送來的遠端按鍵與電源指令並寫 log（連線是未驗證的 `ws://`，而且送按鍵需要「輔助使用」權限；待人工審查）；溫度、CPU 時脈與螢幕亮度沒有公開 API，不回報。外殼只有 view model、view 與組裝。協定：[`external/contracts/agent.schema.json`](../external/contracts/agent.schema.json) v1（git submodule）。

### 日曆與天氣

```mermaid
flowchart LR
    G[GoogleCalendarSource] --> S[CalendarSyncService<br/>Core]
    O[OutlookCalendarSource] --> S
    T[CalendarScheduler<br/>每 N 分鐘] --> S
    S <--> C[(calendar\\events.json)]
    S -->|Changed| P[CalendarPusher]
    A[AgentClient] -->|Online| P
    P -->|calendar.events| A
    W[WeatherViewModel] -->|HTTP /api/config| Pi[riserbotd]
```

| 類別 | 專案 | 職責 |
|---|---|---|
| `CalendarRules`、`CalendarSyncService` | Core | 範圍、標題、合併；單一來源失敗沿用舊資料，全部失敗不更新 |
| `GoogleCalendarSource`、`OutlookCalendarSource` | Infrastructure | 登入與抓取；背景抓取不開瀏覽器，需要登入時回報 `NeedsLogin` |
| `FileSecretStore`、`GoogleTokenStore`、`CalendarCache` | Infrastructure | `secrets\` 內的 token、client secret、帳號名稱（經 `ISecretProtector` 加密）；`calendar\events.json` 快取。Outlook 的 MSAL token 快取在 macOS 存在鑰匙圈（`WithMacKeyChain`） |
| `WireJson` | Riserbot | 送給 riserbotd 的所有 JSON（WebSocket 與 HTTP）都經過它：原始 UTF-8、不含 `\u` |
| `CalendarFrames`、`CalendarPusher` | Riserbot | 依 bytes 切 frame、100 ms 間隔、一批只屬於一條連線 |
| `PiWeatherClient`、`GeocodingClient` | Riserbot | `/api/config` 的 `weather.*`；Open-Meteo 城市搜尋（中文會試台／臺與加「市」的寫法） |

## 9. 終端機（序列埠監看與終端機連線）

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

| 類別 | 層 | 職責 |
|---|---|---|
| `ITransport`、`TransportOptions`、`TerminalSettings` | Core | 契約（事件在背景執行緒，失敗以帶 `Terminal.Error.*` key 的 `StateChanged` 表示）、選項與正規化後的設定 |
| `LineBuffer`、`HexFormatter`、`LogFilter`、`AnsiParser`、`HostKeyPolicy` | Core | 純函式：跨封包的 UTF-8 斷行、HEX 傾印與解析、過濾、ANSI 分詞、主機金鑰判斷 |
| `SerialTransport`、`TcpTransport`、`UdpTransport`、`SshTransport`、`TransportFactory` | Infrastructure | 四種連線；序列埠另有監看拔除的看門狗。macOS 只列出 `/dev/cu.*`，並隱藏、拒絕 Mark／Space 同位檢查與 1.5 停止位元（`Terminal.Error.FramingUnsupported`），因為 .NET 在 Unix 上的序列埠驅動會默默改掉它們 |
| `KnownHostsStore`、`PredefinedCommandStore`、`SshSecretStore` | Infrastructure | `terminals\known-hosts.json`；`terminals\predefine_commands.json`（序列埠監看的常用封包）；加密的秘密 `secrets\ssh-*` |
| `TransportSession`、`SessionPump` | App.Shared | 每頁一個：背景位元組先排隊，每 50 毫秒搬到 UI（`Rows`、`History`、原始 `Data`）；送出或重新連線即使由連線在別的執行緒完成，之後的更新仍回到 UI 執行緒 |
| `SerialMonitorViewModel`、`TextConsoleViewModel`、`TransportSettingsViewModel` | App.Shared | 兩個頁面與共用的傳輸表單；每個頁面／視窗各有一份 `TransientSettings`，按「儲存設定」才寫回 `settings.json` |
| `KeyEncoder`、`ConsoleDocument` | App.Shared | 按鍵（`TerminalKey`，含 Shift／Alt／Ctrl；各外殼自己對應按鍵：`WpfKeys`、`AvaloniaKeys`）→ 終端機代碼；主控台畫面：shell 的行，或給 raspi-config、vim 這類程式用的全螢幕格線（游標定位、捲動區域、顏色、線條字元） |

終端機與序列埠的連線與檢視設定在每個視窗各自獨立，按「儲存設定」後寫入 `settings.json`，作為之後開啟時的初始值（監看與終端機各存各的）；兩個文字大小在設定頁調整。工具列「新視窗」或工作列圖示右鍵（`AppMenu`；macOS 是選單列項目或 Dock 選單）可再開獨立視窗（`TerminalWindows`、`MacTerminalWindows`），每個視窗有自己的連線。macOS 的終端機連線用 ⌘C／⌘V 複製貼上，Ctrl+C 一律送給裝置，Option 鍵留給鍵盤配置與輸入法（不當成 Alt／Meta 送出）。另外落地的資料是 `terminals\known-hosts.json`（`"host:port": "SHA256:… SHA256:…"`，同一位址可以信任多台裝置）。SSH 密碼／密語每次連線都由彈出視窗（`ISshLoginPrompt`）詢問，不會儲存。兩頁都經 `IPageStatus` 更新狀態列。
