# 架構

> English: [architecture.en.md](architecture.en.md)

## 1. 分層

```mermaid
flowchart LR
    App[CatToolBox.App<br/>WPF / ViewModels / 排程 / 通知] --> Infra[CatToolBox.Infrastructure<br/>EF Core / JSON 儲存 / HTTP]
    App --> Core[CatToolBox.Core<br/>實體 / 介面 / 商業規則]
    Infra --> Core
```

| 專案 | 職責 | 不可以做 |
|---|---|---|
| `Core` | 待辦服務；`Apify/`：關鍵字比對、貼文解析、通知範本、`ApifyCheckService` | 參考 WPF／EF／HTTP 實作 |
| `Infrastructure` | EF Core、Migration、設定、路徑；`Apify/`：`ApifyClient`、`ApifySettingsStore`、`PostStore` | 參考 WPF |
| `App` | ViewModels、Views、`Apify/`（排程、協調、通知、紀錄）、系統匣、組合根 | 放商業規則 |

各工具彼此獨立，只共用外殼（視窗、系統匣、通知、語系、設定位置）。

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

根目錄 `Documents\CatToolBox\`（環境變數 `CATTOOLBOX_ROOT` 可覆寫，僅供測試）。

| 路徑 | 內容 |
|---|---|
| `settings.json` | 所有設定：語言、通知秒數、關閉到系統匣、待辦顯示方式；`Apify` 區段是貼文提醒 |
| `data\cattoolbox.db`、`data\backups\` | 待辦資料庫；Migration 前自動備份（保留 10 份） |
| `apify\store.json` | 看過與符合的貼文 |
| `terminals\known-hosts.json` | 使用者確認過的 SSH 主機指紋 |
| `meetings\*.md` | 會議紀錄 |
| `models\` | 語音辨識模型（下載；可在設定頁刪除） |
| `secrets\llm-*` | DPAPI 加密的 LLM API Key（每個服務一個） |
| `secrets\apify-token` | DPAPI（CurrentUser）加密的 Token |
| `logs\` | App 紀錄（不含 Token 與貼文內容） |

讀舊檔：不認得的欄位忽略；解不開的 Token 視為未填（檔案保留）；讀不懂的 JSON 先另存 `.corrupt-*`，無法另存時不覆寫。

Migration 有 `InitialCreate` 與 `RenameMessageSourceAndNote`，啟動時依序套用。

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
- 側邊欄：首頁、待辦（內含「待辦清單」與「分類與訊息來源」兩個分頁）、照片整理、貼文提醒、RiserBot、序列埠監看、終端機連線、會議紀錄；下方是關於、設定、紀錄。
- 設定頁仿 Windows 設定：區段標題＋卡片；長內容（關鍵字、通知範本）收在可展開的卡片。新增一頁要加 `AppPage`、ViewModel、View、`DataTemplate`、`NavItem`。
- 設定頁分七個分頁（`PivotTabControl`）：一般（含提醒）、終端機、貼文提醒、RiserBot、會議紀錄、照片整理、天氣；新增設定要放進對應的分頁，新類別再加分頁。選取的分頁在程式執行期間記住，不寫入設定檔。分頁列放不下時橫向捲動，不換行（所有分頁頁面共用）。
- 介面用自製的 `src/CatToolBox.UI`：顏色是 `Ui.Brush.*`（一律 `DynamicResource`），`ThemeManager` 換亮暗與強調色，`UiWindow` 取代原本的視窗外框。App 專屬的小控制項在 `Controls/`：`NavItem`（側邊欄項目）、`CommandButton`（工具列按鈕）、`NumberBox`，外觀在 `Controls/AppStyles.xaml`。側邊欄是 `ListBox`，`SelectedValue` 直接綁 `MainViewModel.CurrentPage`。
- 系統匣選單：開啟、新增序列埠監看視窗、新增終端機連線視窗、立即檢查貼文、結束。工作列圖示（Jump List）是同一份定義（`AppMenu`）去掉「開啟」與「結束」。關閉視窗預設縮到系統匣，排程繼續。
- 懸浮按鈕（預設關閉）：螢幕邊緣的書籤形按鈕（貼邊側平、朝畫面側圓），開啟和系統匣相同的選單（兩者都由 `AppContextMenu` 產生）。移動超過系統拖曳距離算拖曳，放開後貼到工作區最近的一邊，否則算點擊。位置存成螢幕＋邊＋比例（`Core/Desktop/FloatingPlacement`）；有視窗蓋滿該螢幕時隱藏（有標題列的最大化視窗不算）。

## 8. RiserBot

`CatToolBox.Riserbot`（不依賴 WPF）有 `AgentClient`（WebSocket、握手、退避 0.5/1/2/5 秒）、`AgentController`（Pi 指令、levels、快速啟動清單）、`RiserbotService`（生命週期；設定變更先關閉再重連）、`TrafficFeed`（紀錄頁的訊息）與 Windows 實作（`WinSystemSampler`、`WinPcControl`、`WinAppLauncher`）。App 只有 view model、view 與組裝。協定：[`external/contracts/agent.schema.json`](../external/contracts/agent.schema.json) v1（git submodule）。

### 日曆與天氣

天氣地點由 App 保存（`AppSettings.Weather`）：改動先寫本機再送 Pi，送不到的鍵記在 `PendingKeys`，連上後補送；第一次載入時把 Pi 原有的設定接過來一次。首頁的現在天氣由 `ForecastClient`（Open-Meteo）依同一份設定查詢。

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
| `DpapiSecretStore`、`CalendarCache` | Infrastructure | `secrets\` 內的 token、client secret、帳號名稱；`calendar\events.json` 快取 |
| `WireJson` | Riserbot | 送給 riserbotd 的所有 JSON（WebSocket 與 HTTP）都經過它：原始 UTF-8、不含 `\u` |
| `CalendarFrames`、`CalendarPusher` | Riserbot | 依 bytes 切 frame、100 ms 間隔、一批只屬於一條連線 |
| `PiWeatherClient`、`GeocodingClient` | Riserbot | `/api/config` 的 `weather.*`；Open-Meteo 城市搜尋（中文會試台／臺與加「市」的寫法） |

### 韌體更新（SWU）

```mermaid
flowchart LR
    V[SwUpdateViewModel] --> C[SwUpdateClient]
    V --> D[ISwUpdateDialogs<br/>選檔、確認]
    C -->|POST /upload<br/>multipart 串流| S[swupdate :8080]
    S -->|WebSocket /ws<br/>step · message · status| C
    C --> M[SwUpdateMessages.Parse]
```

| 類別 | 專案 | 職責 |
|---|---|---|
| `SwUpdateMessages` | Riserbot | 把 swupdate 的 WebSocket JSON（值全是字串）解析成 `SwUpdateEvent`；`status SUCCESS／FAILURE` 才是結果，`DONE` 不是 |
| `SwUpdateClient`、`ProgressFileContent` | Riserbot | 先連 `/ws`，再串流 `POST /upload`，等結果；不丟例外，回 `SwUpdateOutcome`（Success、Failed、Rejected、Unreachable、ConnectionLost、Cancelled） |
| `SwUpdateViewModel`、`ISwUpdateDialogs` | App | 驗檔（存在、`.swu`、非空）→ 確認 → 上傳；進度經 `IUiDispatcher` 回到 UI；只有上傳階段可取消 |

為什麼不走 agent 通道：它是 JSON 文字協定，單則上限 4096 bytes，傳不了映像檔。`SUCCESS` 之後裝置會重新啟動並斷線，所以收到 `SUCCESS` 就結束，不等連線關閉。通道沒有加密也沒有認證，設定頁的「更新服務埠」（預設 8080）與 RiserBot 埠分開。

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
```

| 類別 | 層 | 職責 |
|---|---|---|
| `ITransport`、`TransportOptions`、`TerminalSettings` | Core | 契約（事件在背景執行緒，失敗以帶 `Terminal.Error.*` key 的 `StateChanged` 表示）、選項與正規化後的設定 |
| `LineBuffer`、`HexFormatter`、`LogFilter`、`AnsiParser`、`HostKeyPolicy` | Core | 純函式：跨封包的 UTF-8 斷行、HEX 傾印與解析、過濾、ANSI 分詞、主機金鑰判斷 |
| `SerialTransport`、`TcpTransport`、`UdpTransport`、`SshTransport`、`TransportFactory` | Infrastructure | 四種連線；序列埠另有監看拔除的看門狗 |
| `KnownHostsStore`、`PredefinedCommandStore` | Infrastructure | `terminals\known-hosts.json`；`terminals\predefine_commands.json`（序列埠監看的常用封包） |
| `TransportSession`、`SessionPump` | App | 每頁一個：背景位元組先排隊，每 50 毫秒搬到 UI（`Rows`、`History`、原始 `Data`） |
| `SerialMonitorViewModel`、`TextConsoleViewModel`、`TransportSettingsViewModel` | App | 兩個頁面與共用的傳輸表單；每個頁面／視窗各有一份 `TransientSettings`，按「儲存設定」才寫回 `settings.json` |
| `KeyEncoder`、`ConsoleDocument` | App | 按鍵（含 Shift／Alt／Ctrl）→ 終端機代碼；主控台畫面：shell 的行，或給 raspi-config、vim 這類程式用的全螢幕格線（游標定位、捲動區域、顏色、線條字元） |

終端機與序列埠的連線與檢視設定在每個視窗各自獨立，按「儲存設定」後寫入 `settings.json`，作為之後開啟時的初始值（監看與終端機各存各的）；兩個文字大小在設定頁調整。工具列「新視窗」或工作列圖示右鍵（`AppMenu`）可再開獨立視窗（`TerminalWindows`），每個視窗有自己的連線。另外落地的資料是 `terminals\known-hosts.json`（`"host:port": "SHA256:… SHA256:…"`，同一位址可以信任多台裝置）。SSH 密碼／密語每次連線都由彈出視窗（`ISshLoginPrompt`）詢問，不會儲存。兩頁都經 `IPageStatus` 更新狀態列。

## 10. 新版本通知

| 類別 | 專案 | 職責 |
|---|---|---|
| `ReleaseVersion`、`UpdateCheckService`、`IReleaseSource` | Core | 版本比較（略過開頭 `v`、`+建置碼`、`-後綴`，數字比較）；問來源、判斷 `Available／UpToDate／Failed`，不丟例外 |
| `GitHubReleaseSource` | Infrastructure | `GET /repos/minexo79/CatToolbox/releases/latest`；404＝尚無 Release；頁面網址只接受 `https://github.com`，否則改 Releases 頁 |
| `UpdateNotifier`、`UpdateScheduler` | App | 設定開啟且有沒通知過的新版本 → 一則通知（點擊開頁面）；啟動後 15 秒、之後每 24 小時各查一次 |
| `AboutViewModel` | App | 關於頁的「檢查更新」與「前往下載」；不受開關影響 |

## 11. 會議紀錄

```
錄音執行緒（WASAPI 麥克風＋loopback）→ 佇列 → 單一辨識工作（每個聲源一個 stream）→ 定稿句 → 附加到 .md
                                        每 N 分鐘：上次摘要＋新句子 → LLM → 新摘要
停止：關聲源 → 清完佇列 → 最後一次摘要（最多 60 秒）→ 重寫 .md
```

| 類別 | 專案 | 職責 |
|---|---|---|
| `MeetingSession`、`MeetingSummarizer`、`MeetingDocument` | Core | 流程、滾動摘要、Markdown；只依賴介面 |
| `SpeechModelStore`、`SherpaRecognizerFactory`、`WasapiAudioSourceFactory`、`LlmClientFactory` | Infrastructure | 模型下載、辨識、錄音、LLM HTTP |
| `MeetingPageViewModel`、`MeetingSettingsViewModel`、`MeetingCommands`、`AppExit` | App | 頁面、設定分頁、選單、結束前存檔 |

sherpa-onnx 開不了含中文的路徑，載入模型時暫時把目前目錄切到模型資料夾；載入失敗要在用到前擋下，否則原生程式庫會直接結束行程。

## 12. 照片整理

設計見 [superpowers/specs/2026-12-29-photo-organizer-design.md](superpowers/specs/2026-12-29-photo-organizer-design.md)。

| 類別 | 專案 | 職責 |
|---|---|---|
| `PhotoUnitBuilder`、`ArchivePlanner`、`BurstGrouper` | Core | 同名檔組成單位、決定目的地與序號、依時間分組並評級 |
| `PhotoArchiveService`、`PhotoAnalysisService`、`PhotoRemovalService` | Core | 歸檔、分析、移到 `_待刪除` 與復原的流程 |
| `StagingScanner`、`MediaDateReader`、`MediaArchiver`、`SharpnessScorer`、`PhotoRepository` | Infrastructure | 掃描與匯入、拍攝時間、有紀錄的搬移、清晰度、`photos.db` |
| `PhotosViewModel`、`ReviewViewModel`、`PhotoSettingsViewModel` | App | 整理頁、連拍審核、設定分頁 |

搬移順序：先寫紀錄（Planned）→ 同磁碟直接改名；跨磁碟複製成 `.partial`、比對 SHA-256、改成正式檔名（Copied）→ 移除來源（Done）。一個單位任一檔失敗就把已搬的搬回。開啟程式時 `ResumeAsync` 收尾上次中斷的搬移。

資料庫 `data\photos.db`（獨立的 `PhotoDbContext`；改結構用 `dotnet tool run dotnet-ef migrations add <Name> -c PhotoDbContext -p src/CatToolBox.Infrastructure -s src/CatToolBox.Infrastructure -o Photos/Migrations`）。兩張表沒有關聯：

```mermaid
erDiagram
    Moves {
        INTEGER Id PK
        TEXT BatchId "一次整理／移除"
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
        TEXT ReviewBatch "確認過就有值"
    }
```
