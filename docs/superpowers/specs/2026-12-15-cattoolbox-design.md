# 貓貓工具箱 (CatToolBox) 設計

日期：2026-12-15　狀態：待確認

標示「（我的決定）」的項目是撰寫者代為決定的，可以直接推翻。

## 目的

把 TodoMe（待辦事項）與 ApifyAlert（VolunteerAlert 資料夾，Apify 貼文關鍵字提醒）合成一個 Windows App：一個視窗、一個系統匣圖示、一個資料夾。兩個工具彼此獨立，日後可以再加第三個。

## 目標

- 一個 .NET 10 + WPF App，名稱「貓貓工具箱 / CatToolBox」，沿用 TodoMe 的分層、MVVM、DI 與 ModernWpf 深色介面。
- 待辦是單純的待辦清單：收件匣與信箱抓取整套移除。
- Apify 貼文提醒是獨立的一頁，現有功能照舊。
- 既有待辦、分類、客戶來源、Apify Token、關鍵字與看過的貼文紀錄全部沿用。
- 保留繁中／英文即時切換。

## 不做

- 不把貼文轉成待辦。
- 不做安裝檔、CI、自動發佈。現有 CI 引用的 `build/` 腳本不在資料夾裡，無法沿用。
- 不保留 ApifyAlert 的多款主題切換。
- 通知不附貼文照片。
- 不新增功能（例如未讀徽章）。

## 限制

- 兩個原資料夾 `TodoMe/`、`VolunteerAlert/` 不修改。新專案放在 `CatToolBox/`。
- 目前沒有版本控制。
- 只能在同一個 Windows 帳號解開 Apify Token（DPAPI）。

## 做法比較

| 做法 | 取捨 | 結果 |
|---|---|---|
| 貼文進收件匣，可分流成待辦 | 兩個工具串得起來；收件匣要擴充 | 未採用 |
| **兩個獨立工具，收件匣刪除** | 改動單純，待辦回到單純清單 | **採用（使用者選擇）** |
| 啟動器開兩個舊程式 | 幾乎不用改；不算整合，兩套框架並存 | 不考慮 |

框架採用 TodoMe 的 .NET 10（使用者指定）。

## 結構

```
CatToolBox/
  CatToolBox.slnx
  src/CatToolBox.Core            待辦規則；Apify 的模型、解析、關鍵字比對、通知範本、檢查流程
  src/CatToolBox.Infrastructure  EF Core/SQLite、設定、路徑；Apify HTTP 客戶端、貼文紀錄、Token 加密
  src/CatToolBox.App             ViewModel、View、背景排程、通知、系統匣
  tests/                         沿用 TodoMe 的測試專案並改名
```

Apify 的程式在各層放進自己的 `Apify/` 資料夾，與待辦互不參考。Newtonsoft.Json 改用內建的 System.Text.Json；DPAPI 需加一個 Microsoft 的 `System.Security.Cryptography.ProtectedData` 套件。（我的決定）

## 畫面

側邊欄：

- **待辦**：維持現狀。
- **分類與來源**：維持現狀。
- **貼文提醒**（Apify，新增）：頁內三個分頁（我的決定）
  - 符合列表：立即檢查、開始／停止排程、清除清單、開啟貼文；下方顯示狀態、上次與下次檢查時間。
  - 設定：Token、來源類型與 ID、間隔（最少 5 分鐘）、檢查次數、關鍵字、排除字、啟動時自動檢查、通知開關與範本、測試通知、重置看過紀錄、開啟資料夾。改了就存，與 App 的設定頁一致，不再有儲存按鈕。
  - 紀錄：最近 500 行執行紀錄。
- **設定**（全域）：語言、通知停留秒數、關閉時縮到系統匣。

系統匣選單：開啟、立即檢查貼文、結束。圖示改成貓（FontAwesome）。（我的決定）

## 要移除的東西

收件匣頁面與未讀徽章、背景信箱同步與同步設定、`IMessageSource` 與相關儲存庫、`InboxService`、`SyncOrchestrator`、新信通知、相關字串、測試與文件段落。

資料庫以一個新的 EF migration 移除 `InboxMessages`、`SourceAccounts`、`SyncStates` 三張表，以及待辦的 `InboxMessageId`、`Origin` 欄位。套用前照現有機制自動備份。客戶來源清單裡的「Email」是手動標籤，保留。

## Apify 行為（照舊）

- 取最近 N 次成功執行的結果，以貼文 ID 去重，比對關鍵字與排除字，清單最多 500 筆。
- 第一次檢查只跳一則彙總通知。之後新貼文：一篇就點通知開貼文，多篇就點通知開「貼文提醒」頁。
- 同一時間只跑一次檢查。失敗時在狀態列與紀錄顯示原因，下一輪再試。
- Token 不寫進紀錄；紀錄不含貼文內容。
- 必填（Token、來源 ID、至少一個關鍵字）沒填齊時不啟動排程，狀態列提示缺哪一項。
- 文字欄位在離開欄位時才存檔；改了間隔就以新間隔重新排程。（我的決定）
- 通知範本仍是預設值時跟著語言切換，自訂內容不動。

通知改用 TodoMe 的右上角提醒。它停留幾秒就消失，不像 Windows 通知會留在通知中心；漏看的貼文仍在清單裡。

## 資料

`Documents\CatToolBox\`（測試時用 `CATTOOLBOX_ROOT` 指到別處）

| 路徑 | 內容 | 來源 |
|---|---|---|
| `settings.json` | 全域設定 | TodoMe |
| `data\cattoolbox.db` | 待辦資料庫 | TodoMe `todome.db` |
| `apify\settings.json` | Apify 設定 | ApifyAlert |
| `apify\store.json` | 看過與符合的貼文 | ApifyAlert |
| `apify\log.txt` | 舊紀錄，僅留存 | ApifyAlert |
| `logs\` | App 紀錄 | TodoMe |
| `secrets\` | 加密的 Token | 新 App 首次啟動時，從 Apify 設定移過來 |

**2026-12-15 已完成複製**（雜湊比對一致）。原資料夾保留；通知用的暫存圖片沒有複製。舊 App 在切換前若繼續使用，資料會分岔，所以交付前要再複製一次（手動一次性步驟，不寫進程式）。

讀舊檔的規則：

- 不認得的欄位忽略（`SyncIntervalMinutes`、`ToastEnabled`、`Theme`）。
- 語言與縮到系統匣以全域設定為準。
- Apify 來源類型是數字（0 = Task、1 = Actor）。
- 通知範本的 `{帳號}{關鍵字}{內文}` 與 `{account}{keyword}{content}` 都支援。
- Token 解不開時視為未填，請使用者重填。

## 文件

`CatToolBox/` 內放更新後的中英文 README、架構、測試案例、變更紀錄，以及 `agent.md`、`VERIFY.md`。初始規劃 `plan.md` 不帶過去。（我的決定）

## 驗收

- `dotnet build` 0 警告，`dotnet test` 全部通過。
- 新增測試：關鍵字比對、貼文解析、去重與首次檢查、舊 Apify 設定讀取與 Token 搬移、舊資料庫升級後待辦仍在。
- Smoke 檢查更新為新頁面，結果 `SMOKE PASS`。
- 用複製資料的副本啟動一次，確認待辦與 Apify 設定都在。
- 真實 Apify API 呼叫由使用者按「立即檢查」確認。

## 實作中的變更（使用者要求，取代「畫面」一節的對應內容）

- 紀錄不再是「貼文提醒」的分頁，改為側邊欄的「紀錄」頁，顯示整個 App 的 log（本次執行最近 500 行，舊的開紀錄資料夾看）。
- 貼文提醒的設定併入全域「設定」頁，版面仿 Windows 設定；「貼文提醒」頁只剩符合列表。
- 不做 AOT（WPF 不支援）。
