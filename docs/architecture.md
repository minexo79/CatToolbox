# 架構

## 1. 分層

```mermaid
flowchart LR
    App[CatToolBox.App<br/>WPF / ViewModels / 排程 / 通知] --> Infra[Infrastructure<br/>EF Core / JSON / HTTP / 硬體]
    App --> Core[Core<br/>實體 / 介面 / 商業規則]
    App --> Rb[Riserbot<br/>Pi 用戶端]
    App --> UI[UI<br/>控制項與主題]
    Infra --> Core
    Rb --> Core
```

`Core` 不參考 WPF／EF／HTTP 實作；`Infrastructure` 不參考 WPF；`App` 不放商業規則。各工具彼此獨立，只共用外殼（視窗、系統匣、通知、語系、設定位置）。

## 2. 啟動與資料

```mermaid
flowchart LR
    A[OnStartup] --> B{--smoke?}
    B -- 是 --> C[暫存資料夾＋假 Apify] --> D
    B -- 否 --> D[建 Host → 備份 → Migrate → 播種 → 載入]
    D --> E{--smoke?}
    E -- 是 --> F[SmokeRunner]
    E -- 否 --> G[系統匣與主視窗] --> H[必填齊全且自動檢查：啟動排程]
```

啟動：建 Host → 備份 → Migrate → 播種 → 載入 → 系統匣與主視窗（必填齊全且開啟自動檢查才啟動貼文排程）。`--smoke` 改用暫存資料夾與假 Apify。

根目錄 `Documents\CatToolBox\`（`CATTOOLBOX_ROOT` 可覆寫，僅供測試）：

| 路徑 | 內容 |
|---|---|
| `settings.json` | 所有設定（`Apify` 區段是貼文提醒） |
| `data\` | `cattoolbox.db`、`photos.db`、`backups\`（Migration 前自動備份，保留 10 份） |
| `secrets\` | DPAPI（CurrentUser）加密的 Token、API Key、日曆帳號；換電腦或帳號後要重填 |
| `apify\store.json` | 看過與符合的貼文 |
| `calendar\events.json`、`riserbot\launcher.json` | 日曆快取、快速啟動清單 |
| `terminals\` | `known-hosts.json`、`predefine_commands.json` |
| `meetings\*.md`、`models\` | 會議紀錄、語音模型 |
| `logs\` | App 紀錄（不含 Token 與貼文內容） |

寫檔一律暫存檔後取代。讀不懂的 JSON 另存 `.corrupt-*`，無法另存就不覆寫。

資料庫關聯圖（實際結構以 Migration snapshot 為準；`photos.db` 的兩表無關聯）：

```mermaid
erDiagram
    Categories |o--o{ Todos : "刪除時 SET NULL"
    MessageSources |o--o{ Todos : "刪除時 SET NULL"
    Todos {
        TEXT Id PK
        TEXT Title
        TEXT Description
        INTEGER Priority "0 Low 到 3 Urgent"
        TEXT Status "Todo InProgress Done Archived"
        TEXT CategoryId FK
        TEXT MessageSourceId FK
        TEXT Note
        INTEGER DueDate "UTC ticks"
        INTEGER CreatedAt
        INTEGER UpdatedAt
        INTEGER CompletedAt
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

```mermaid
erDiagram
    Moves {
        INTEGER Id PK
        TEXT BatchId "一次整理或移除"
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
        TEXT ReviewBatch
    }
```

## 3. 外殼

- 字串在 `Localization/Strings.{zh-TW,zh-CN,en}.xaml`；XAML 用 `{l:Tr Key}`，程式用 `Translator`。切換語言即時生效，**不重建清單**（否則使用者輸入中的內容會被清掉）。
- UI 用 `src/CatToolBox.UI`：顏色是 `Ui.Brush.*`（一律 `DynamicResource`），`ThemeManager` 換亮暗與強調色。App 專屬控制項在 `Controls/`。
- 新增頁面：`AppPage`、ViewModel、View、`DataTemplate`、`NavItem`、字串。新設定放進設定頁對應的分頁。
- 系統匣、工作列 Jump List、懸浮按鈕共用同一份選單定義（`AppMenu`／`AppContextMenu`）。關閉視窗預設縮到系統匣。

## 4. 貼文提醒

```mermaid
sequenceDiagram
    participant S as 排程／按鈕／系統匣
    participant C as ApifyCoordinator
    participant V as ApifyCheckService
    participant A as Apify API
    participant P as PostStore
    participant N as ApifyNotifier
    S->>C: RunAsync
    C->>V: CheckAsync
    V->>A: 最近 N 次成功執行與其 dataset
    V->>P: 全部抓到後才標記看過、存檔
    V-->>C: CheckResult
    C->>N: 有新符合且通知開啟
```

- 取最近 N 次成功執行（關機期間的結果才補得回來）。**全部抓完才記錄「看過」**，任一失敗就不存檔，下輪重試。
- 同時只跑一次；壞掉的項目略過。第一次只跳彙總通知。
- 網址是外部資料，只開絕對的 http/https。

## 5. RiserBot

`CatToolBox.Riserbot`：`AgentClient`（WebSocket、重連退避）、`AgentController`（Pi 指令）、`RiserbotService`（生命週期）、各種 Pusher。協定：[`external/contracts`](../external/contracts/agent.schema.json)（git submodule）。

```mermaid
flowchart LR
    G[Google／Outlook／CalDAV] --> S[CalendarSyncService]
    T[CalendarScheduler] --> S
    S <--> C[(calendar/events.json)]
    S -->|Changed| P[CalendarPusher]
    P -->|calendar.events| A[AgentClient]
    TD[TodoPusher] -->|todo.list| A
    MD[MediaPusher] -->|media.now、media.art| A
    A <-->|WebSocket| Pi[riserbotd]
    W[天氣設定] -->|HTTP /api/config| Pi
    F[SwUpdateViewModel] --> U[SwUpdateClient]
    U -->|POST /upload、WS /ws| SW[swupdate :8080]
```

- 連線預設關閉：通道未加密，且能遠端關機。送給 riserbotd 的 JSON 都經 `WireJson`（不跳脫非 ASCII，否則 Pi 拒收）。
- 日曆：Google／Outlook／CalDAV → `CalendarSyncService`（單一來源失敗沿用舊資料）→ `CalendarPusher`。背景抓取不開瀏覽器，需登入時回報。CalDAV 只收 https、轉址限同主機、密碼不進記錄。
- 代辦：只推未完成的（最多 50 筆，只含標題、優先度、狀態、到期時間），整份取代。
- 正在播放：換歌、播放／暫停、封面改變或停止時推送，Pi 可回送上一首／暫停／下一首。代辦與曲目沒有關閉推送的開關。
- 天氣：地點由 App 保存，送不到 Pi 的鍵連上後補送；首頁天氣來自 Open-Meteo。
- 韌體更新：直接打 swupdate（`POST /upload`＋WebSocket `/ws`），因 agent 通道單則僅 4096 bytes。以 `status SUCCESS／FAILURE` 為準（`DONE` 不算）；無加密無認證。

## 6. 終端機

```mermaid
flowchart LR
    V1[序列埠監看] --> S[TransportSession<br/>每頁一個]
    V2[終端機連線] --> S
    S --> F[ITransportFactory]
    F --> T1[Serial]
    F --> T2[TCP]
    F --> T3[UDP]
    F --> T4[SSH]
    T4 --> K[(known-hosts.json)]
```

兩頁（序列埠監看、終端機連線）各經 `TransportSession` → `ITransport`（Serial／TCP／UDP／SSH；終端機連線只有 Serial 與 SSH）。背景資料先排隊，每 50 ms 搬到 UI。解析（`LineBuffer`、`AnsiParser`、`HexFormatter`）是 Core 純函式；畫面在 `ConsoleDocument`。

每個視窗的連線與設定各自獨立，按「儲存設定」才寫入。SSH 密碼每次詢問、不儲存；主機指紋首次與改變時都要使用者確認。

## 7. 新版本通知

`UpdateScheduler`（啟動 15 秒後、每 24 小時）查 GitHub `releases/latest`，同一版只通知一次，只開 `https://github.com` 網址，失敗只記紀錄。

## 8. 會議紀錄

```mermaid
flowchart LR
    M[麥克風＋loopback] --> Q[佇列] --> R[單一辨識工作] --> D[(.md)]
    R --> L[定時：上次摘要＋新句子] --> LLM --> D
    X[停止] --> E[關聲源 → 清佇列 → 最後摘要] --> D
```

麥克風＋loopback → 佇列 → 單一辨識工作 → 逐句寫入 `.md`；定時用「上次摘要＋新句子」請 LLM 更新摘要；停止時重寫檔案。流程在 Core（`MeetingSession`），辨識、錄音、LLM 在 Infrastructure。

sherpa-onnx 開不了含中文的路徑，載入時暫時切換目前目錄；載入失敗要先擋下，否則行程直接結束。

## 9. 照片整理

Core 決定分組與目的地，Infrastructure 掃描、搬移、評清晰度。不永久刪除任何檔案。

```mermaid
flowchart LR
    P[Planned<br/>先寫紀錄] --> Q{同磁碟?}
    Q -- 是 --> R[直接改名] --> D[Done]
    Q -- 否 --> C[複製 .partial<br/>比對 SHA-256 後改名] --> CP[Copied] --> RM[移除來源] --> D
```

- 搬移：先寫紀錄（Planned）→ 同磁碟改名；跨磁碟複製 `.partial`、比對 SHA-256、改名（Copied）→ 移除來源（Done）。一個單位任一檔失敗就整個搬回；啟動時 `ResumeAsync` 收尾。
- MTS／M2TS 用檔案建立時間；MP4／MOV 時間視為 UTC（部分相機寫當地時間，未驗證）。
- OpenCV 讀不了中文路徑：`File.ReadAllBytes`＋`Cv2.ImDecode`。清晰度取最清晰 10% 區塊，只在同組內比較。

## 10. 踩過的坑

- WPF 不支援 AOT／裁剪；ImplicitUsings 不含 `System.IO`。
- 關閉最後一個視窗會結束程式，所以啟動時先建立（不顯示）主視窗。
- `FontFamily` 不能用 `OverrideMetadata` 改預設；圖示字元用 `IconBlock`，否則被 `TextBlock` 樣式蓋成方框（TC-SMOKE-08）。
- 排程與 `IMessenger` 事件可能在背景執行緒，一律經 `IUiDispatcher` 更新 UI。
- SQLite：`DateTimeOffset` 存 UTC ticks；Enum 存字串，**`Priority` 存整數**（排序用）；用 `IDbContextFactory`；放在 OneDrive 同步資料夾可能損毀。
