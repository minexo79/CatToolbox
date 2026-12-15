# 序列埠監看與文字主控台 設計

日期：2026-12-15　狀態：待確認

標示「（我的決定）」的項目是撰寫者代為決定的，可以直接推翻。

## 目的

在 CatToolBox 側邊欄新增兩個工具頁，讓使用者不必另開 PuTTY、序列埠監看程式，就能連線裝置、看資料、送指令：

- **序列埠監看**：偏「看」，長時間觀察收發資料。
- **文字主控台**：偏「互動」，輸入指令、看回應。

兩頁都能透過四種傳輸連線：**Serial、TCP、UDP、SSH**。（SSH 只出現在文字主控台，使用者決定。）

## 目標

- 兩頁共用同一套傳輸層，新增或更換傳輸不必改畫面。
- 傳輸層放在 `Core` 定義、`Infrastructure` 實作，測試可用假傳輸，不必接真裝置。
- 設定即改即存（沿用專案「沒有儲存鈕」規則）；最近的連線設定下次開啟時還在。
- SSH 密碼不出現在 log 與 `settings.json`；主機金鑰第一次連線要使用者確認。
- 中英文字串都有，語言切換不清掉畫面上的資料。

## 不做

- 不做完整 VT 終端機（不含滑鼠回報等少用模式；全螢幕程式見「文字主控台」一節）。
- TCP 只做用戶端，不做伺服器。
- SSH 不出現在序列埠監看頁，不做 SFTP、連接埠轉送、跳板機。
- 不做多分頁同時連多條線（每頁一條連線）。（我的決定）
- 不做腳本、巨集、自動回應。

## 反目標

- 收到大量資料時把介面拖到卡死。
- 把密碼、私鑰密語寫進 log、設定檔或例外訊息。
- 主機金鑰變了卻悄悄連上。

## 限制

- 專案規則：`Core` 不參考 WPF／EF／HTTP／序列埠／SSH 實作；程式碼 0 警告；UI 文字走兩份字串檔；路徑只從 `IAppPaths`；log 走 `ILogger`；字型為微軟正黑體，唯獨紀錄頁用 Consolas。
- 新增套件：`System.IO.Ports`、`SSH.NET`（只放在 `Infrastructure`）。
- 秘密只能由同一個 Windows 帳號解開（DPAPI），沿用 Apify Token 的作法。

## 做法比較

| 做法 | 取捨 | 結果 |
|---|---|---|
| **A 統一傳輸介面** | 多一層介面；測試簡單、兩頁不重複 | **採用（使用者選擇）** |
| B 每頁各自處理四種連線 | 少幾個檔案；連線邏輯兩頁重複 | 不採用 |
| C 引入現成終端機控制項 | 能跑全螢幕程式；多一個第三方相依，且用不到 | 不採用 |

## 設計

### 分層

| 專案 | 新增內容 |
|---|---|
| `Core` | `Terminals/ITransport`、`TransportOptions`（四種各一個 record）、`TransportState`、`LineBuffer`（位元組轉行、處理 `\r\n`、`\r`、`\n` 與不完整的 UTF-8 片段）、`HexFormatter`、`LogFilter`（關鍵字過濾） |
| `Infrastructure` | `Terminals/SerialTransport`、`TcpTransport`、`UdpTransport`、`SshTransport`、`TransportFactory`、`TerminalSettingsStore`、`SshSecretStore`、`KnownHostsStore` |
| `App` | `TransportSession`、`SerialMonitorViewModel`、`TextConsoleViewModel`、`SerialMonitorView`、`TextConsoleView`、`TerminalRow`（一列顯示資料）、`AppPage` 與導覽項目、字串 |

### ITransport

```
ITransport
  State                      Disconnected | Connecting | Connected | Failed
  Task ConnectAsync(ct)
  Task DisconnectAsync()
  Task SendAsync(byte[] data, ct)
  event DataReceived(ReadOnlyMemory<byte>)
  event StateChanged(TransportState, string? errorKey)
```

- 傳輸只搬位元組，不管編碼與換行；轉成文字的事在 `Core` 的 `LineBuffer`。
- 錯誤用 key 回報（`Terminal.Error.PortBusy` 之類），不帶本地化字串，延續專案規則。
- `DataReceived` 在背景執行緒觸發；`TransportSession` 負責整批轉到 UI 執行緒。

### 四種傳輸

| 傳輸 | 設定 | 行為 |
|---|---|---|
| Serial | COM 埠、鮑率、資料位元、同位、停止位元、流量控制 | 列出現有 COM 埠，可重新整理；埠被占用、裝置被拔掉回報錯誤並斷線 |
| TCP | 主機、埠、連線逾時 | 用戶端；對方關閉連線即回到 Disconnected |
| UDP | 本機接收埠、遠端主機、遠端埠 | 綁本機埠收；送往遠端位址；不需連線，但按「連線」才開始綁埠 |
| SSH | 主機、埠、使用者、密碼或金鑰檔（含密語）、終端機大小 | 開 `ShellStream`；見下方「SSH 安全」 |

### TransportSession（兩頁共用）

- 持有一個 `ITransport`、收發位元組統計、連線狀態、最近 N 行緩衝。
- 收到資料先放進佇列，UI 以固定間隔（約 50 ms）整批取出並加入畫面，避免每個封包都觸發一次更新。（我的決定）
- 畫面只保留最近 N 行（預設 10,000，可調）；超過就從舊的丟掉。「存檔」寫出的是完整資料流，不受 N 限制。
- 離開頁面不斷線；連線與緩衝由 `TransportSession` 持有，回到頁面時內容還在。（我的決定）

### 序列埠監看頁

```
[傳輸 ▼ Serial] [COM3 ▼ ⟳] [115200 ▼] [8N1 ▼]      [連線]
[文字|HEX] [時間戳記 ☑] [自動捲動 ☑] [過濾: ______] [清除] [存檔]
┌──────────────────────────────────────────────────┐
│ 12:00:01.234  RX  boot ok                        │
│ 12:00:02.010  TX  AT+VER                         │
└──────────────────────────────────────────────────┘
發送: [____________________] [文字|HEX] [換行 ▼] [送出]
狀態列：已連線　RX 1,234 B　TX 56 B
```

- 傳輸只有 Serial／TCP／UDP。
- 每列標示方向（RX／TX）與時間；HEX 模式為 16 位元組一列加 ASCII 欄。
- 過濾只影響顯示，不影響存檔。
- 暫停（取消自動捲動）時資料照收，只是不跟著捲。

### 文字主控台頁

```
[傳輸 ▼ SSH] [主機] [埠] [使用者] [密碼／金鑰]       [連線]
┌──────────────────────────────────────────────────┐
│ pi@raspberrypi:~ $ ls                            │
│ Documents  Downloads                             │
└──────────────────────────────────────────────────┘
```

- 傳輸有 Serial／TCP／UDP／SSH。
- **像終端機一樣**（使用者 2026-12-16 要求，取代原本的「輸入列＋指令歷史」）：沒有輸入列、傳送鈕與 Ctrl+C 鈕。點一下畫面就能打字，每個按鍵直接送給裝置：文字以 UTF-8 送出；Enter（SSH 為 `\r`，其他依選定的換行字元）、Backspace（`0x7F`）、Tab、Esc、方向鍵、Home／End、Ins／Del、PgUp／PgDn、F1–F12 以 ANSI 代碼送出；Ctrl+A–Z 送出控制字元（Ctrl+C = `0x03`）。Ctrl+V（或 Shift+Insert）貼上，換行轉成 Enter；Ctrl+Shift+C 複製整個畫面。
- 畫面由裝置回傳的**原始資料流**畫出，並有游標：處理 CR、LF、Backspace、Tab、SGR 顏色，以及清除行／畫面、游標左右、刪除字元等碼，讓遠端 shell 的回顯與行編輯正常。本機不回顯。
- 全螢幕程式（raspi-config、htop、vim 等；使用者 2026-12-16 要求）：裝置切到替代螢幕（`ESC[?1049h`）時，畫面變成與視窗相符的字元格線（絕對定位、捲動區域、插入／刪除行、反白、DEC 線條字元），並以 SSH window-change 通知裝置大小；離開時還原 shell 內容。不支援滑鼠回報，寬字元佔一格。
- 按鍵含 Shift／Alt／Ctrl 組合（xterm 格式）、Alt+字元（Meta）與「應用程式游標鍵」模式。
- 資訊列（連線、錯誤）以斜體紅色獨立成行。

### SSH 安全

- 密碼與金鑰密語用 DPAPI（CurrentUser）加密存於 `secrets\ssh-<主機識別>`；`settings.json` 只存主機、埠、使用者、驗證方式、金鑰檔路徑。勾選「記住密碼」才存，預設不存。（我的決定）
- 主機金鑰指紋存 `terminals\known-hosts.json`。第一次連線顯示指紋（SHA256）讓使用者按「信任」才繼續；之後比對，不一致就拒絕連線並顯示警告，不提供一鍵略過。
- log 只記主機、埠、使用者與結果，不記密碼、密語與收發內容。

### 設定與資料位置

| 路徑 | 內容 |
|---|---|
| `settings.json` 的 `Terminals` 區段 | 各傳輸最近一次的設定、顯示選項（時間戳記、HEX、換行、緩衝行數） |
| `terminals\known-hosts.json` | 已信任的 SSH 主機指紋 |
| `secrets\ssh-*` | DPAPI 加密的 SSH 密碼／密語 |

讀舊檔規則沿用：不認得的欄位忽略，讀不懂的 JSON 先另存 `.corrupt-*`。

### 主頁面跳轉

- 主頁（`HomeView`）在兩張統計卡片的**右方**放「快速前往」，與統計卡片同一列、同高：2×2 四顆按鈕，點一下就跳到該頁：待辦、貼文提醒、序列埠監看、文字主控台。（涵蓋四個工具頁、按鈕只放圖示與名稱、說明放提示文字，是我的決定）
- 跳轉沿用現有的 `NavigateRequest(AppPage)` 訊息（通知點擊已在用），由 `MainWindow` 切換頁面並同步側邊欄選取項目；`HomeViewModel` 只送訊息，不認得其他頁。
- 按鈕有圖示與名稱，滑過顯示一句說明；可用鍵盤 Tab／Enter 操作。
- 卡片文字走字串檔（`Home.Go.*`），中英都有。
- 冒煙測試：逐一點擊卡片，確認 `CurrentPage` 變成對應頁面。

### 失敗行為

- 連線失敗、被對方關閉、裝置被拔掉：狀態變 Failed／Disconnected，顯示錯誤，寫 log，畫面既有資料保留。
- 重新連線需使用者按「連線」，不自動重連。（我的決定）
- 送出時未連線：按鈕停用。
- 離開 App 或關閉頁面時：關閉所有連線並釋放埠。

## 測試

- `Core`：`LineBuffer`（跨封包的行、UTF-8 被切斷、各種換行）、`HexFormatter`、`LogFilter`、ANSI 解析。
- `Infrastructure`：`TcpTransport`／`UdpTransport` 用本機 loopback 測；`SerialTransport` 與 `SshTransport` 用介面層級的假資料測狀態轉換；`SshSecretStore` 與 `KnownHostsStore` 測加解密與不一致時拒絕。
- `App`：ViewModel 用假傳輸測連線、斷線、錯誤、過濾、緩衝上限、整批更新。
- 冒煙測試：兩頁都能開啟，字型符合規則（`TC-SMOKE-08`）。
- 測試案例編號加到 `docs/test-cases.md` 與 `.en.md`。

## 文件

同一個變更內更新：`docs/architecture.md`／`.en.md`（新類別與資料位置）、`docs/test-cases`、`docs/changelog`、`README`（功能列表）；`VERIFY.md` 若有逐頁檢查項目也補上。

## 交給實作者決定

- 傳輸層命名細節與檔案切分。
- 更新間隔（50 ms）與預設緩衝行數（10,000）若實測不順可調整。
- 圖示選用哪個 FontAwesome 圖案。
