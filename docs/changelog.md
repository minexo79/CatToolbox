# 變更歷史

> English: [changelog.en.md](changelog.en.md)

格式：日期（新到舊）。每次里程碑或重大決策變更都要在此新增一筆（同時更新英文版）。

## 2027-01-02 — 自製 UI、主題、Dashboard 首頁

- 以 `CatToolBox.UI` 取代 AdonisUI；亮／暗主題（預設亮色）與 24 種強調色（預設圖示紅）；移除標題列
- 首頁改為 Dashboard：現在天氣、待辦、貼文、RiserBot 四張卡，兩個清單，四個功能入口，貓移到右下角
- 天氣設定搬到「設定 → 天氣」，上傳給 RiserBot 的內容不變
- 新增簡體中文
- 照片整理：大圖＋縮圖列＋拍攝資訊，按 E 保留／取消保留
- RiserBot 快速啟動卡片可拖曳排序
- 移除 MeetingLab

## 2027-01-01 — 照片整理：審核規則與修正

- **行為改變**：確認移除時，一張都沒勾的連拍組會整組移到 `_待刪除`（原本不受影響）；不在連拍組的照片與影片仍不動
- 修正：整理結束後按「取消」可能丟例外
- 修正：檔名含「.」的照片撞名改序號時，可能和同名 XMP 拆開
- 照片多時切到本頁、開審核清單較不卡：載入移出 UI 執行緒，列暫存區不再逐一開檔

## 2026-12-31 — 整理：移除 Microsoft.Graph、合併重複程式

- Outlook 行事曆改用 `HttpClient` 直接呼叫 Graph API，移除 `Microsoft.Graph` 套件
- 修正：`settings.json` 讀不懂又無法另存壞檔時，不再用預設值覆蓋
- 移除沒有使用的 SSH 密碼儲存（`SshSecretStore`）；推送、終端機頁面、Token 儲存與會議的重複程式合併
- 會議清單只讀到第一句逐字稿

## 2026-12-30 — 會議紀錄與即時總結

- 新增「會議紀錄」頁：本機即時辨識中英語音（sherpa-onnx + X-ASR），麥克風記為「我」、系統聲音記為「其他人」；逐句寫入 Markdown，停止後改寫成含摘要的完整版
- 錄製中定時用 LLM 更新摘要（重點、決議、待辦），支援 Gemini、Groq、OpenRouter、Ollama、OpenAI、Claude 與自訂 OpenAI 相容端點；Key 以 DPAPI 加密。沒設定、斷網或額度用完時，逐字稿與存檔照常
- 「設定 → 會議紀錄」可下載、取消、刪除模型（約 134 MB，SHA-256 驗證）
- 系統匣與懸浮按鈕選單加入開始／停止；錄製中系統匣提示顯示「錄製中」，懸浮按鈕出現紅點。結束程式或關閉視窗導致結束時，先存檔
- 會後重新辨識、多人語者分離、保存錄音不做

## 2026-12-30 — 螢幕懸浮按鈕

- 一個停在螢幕邊緣的書籤形按鈕（貼邊側平、朝畫面側圓），點開是和系統匣相同的選單（同一份定義、同一段程式）；拖曳放開後貼到所在螢幕最近的一邊。預設關閉，在「設定 → 一般」開啟
- 位置以螢幕、邊、沿邊比例存在 `settings.json`，解析度或工作列改變後仍看得到；原螢幕不在就移到主螢幕。同一螢幕有全螢幕程式時自動隱藏

## 2026-12-29 — 照片整理

- 新頁面「照片整理」與設定分頁：暫存區的照片、影片依拍攝日期歸檔到 `yyMMdd\照片`、`影片`，RAW／JPG／XMP 一起搬，可復原
- 連拍依拍攝時間分組，標「建議」與「疑似糊」；所有組排成清單、勾選要保留的照片，確認後移到 `_待刪除`，可復原。程式不永久刪除任何檔案
- 這一版不含 AI 模型（不比對畫面相似度）、單張模糊判斷、RAW 解碼；清晰度門檻尚未用實際照片驗證
- 新資料庫 `data\photos.db`；新套件 MetadataExtractor、OpenCvSharp4

## 2026-12-29 — 首頁代辦可點開

- 首頁下半部分成兩欄：左邊「接下來要做」，右邊最新 5 筆貼文通知（點一下開啟貼文，沒有網址則到貼文提醒頁）；哪一邊沒有內容，那一邊就顯示一朵白雲
- 首頁「接下來」清單的每一筆都可以點（也可用鍵盤），會切到待辦頁並開啟該筆的詳細資訊；待辦頁的搜尋與篩選會回到預設，避免該筆被藏起來

## 2026-12-29 — 設定頁改為分頁

- 設定頁分為「一般、終端機、貼文提醒、RiserBot」四個分頁，外觀與其他頁面的分頁一致；設定值、儲存位置與立即儲存的行為不變
- 所有頁面的分頁列在視窗太窄時改為橫向捲動，不再換行

## 2026-12-22 — 代辦推送到 RiserBot

- 連上 RiserBot 後，CatToolbox 會把**未完成的代辦**（待辦與進行中）用新訊息 `todo.list` 推給 riserbotd：只含標題、優先度、狀態、到期時間，最多 50 筆、標題 80 字，依優先度與到期日排好；描述、備註、分類、來源不送。每則 ≤ 4096 bytes、間隔 100 ms，與日曆同一套「整份取代、`last:true` 生效、重連從 seq 0 重送」規則
- 新增、編輯、完成、刪除代辦後約 500 ms 合併重讀；Pi 上看得到的內容沒變（例如只改備註）就不送。舊版 riserbotd 回 `bad_type` 時連線不中斷
- 待辦：riserbotd 與 Pi UI 需要實作並加入契約，做法見 [riserbot-todo-frontend.md](riserbot-todo-frontend.md)；目前沒有「是否送出代辦」的開關

## 2026-12-22 — 日曆：CalDAV 來源（可新增任意數量帳號）

- RiserBot 日曆分頁新增「CalDAV」區：可新增**任意數量**的 CalDAV 帳號（Nextcloud、ownCloud、Synology、QNAP 或其他標準 CalDAV 伺服器），填入名稱（選填）、伺服器網址、帳號、密碼 / App Password，按「新增並測試連線」，登入成功才會存下；每個帳號可個別移除。唯讀，不會寫回任何行程
- 與 2026-12-19 設計不同處：不是「一種來源一個帳號」，而是所有 CalDAV 帳號合併在同一個來源 `caldav` 之下，`ICalendarSource` 與同步服務不用改，推給 Pi 的 `source` 只多一個值 `caldav`。每個帳號新增時找出底下所有「可放行程」的日曆並全數同步（要改選擇請移除後重加）
- 密碼用 `DpapiSecretStore` 加密（每個帳號各一筆），不進 `settings.json`、記錄檔或錯誤訊息。網址只收 https 且不可夾帶帳號密碼；轉址只跟隨同一個主機，密碼不會送到別處；不提供略過憑證驗證
- 抓取：每個日曆發一次 `REPORT calendar-query`（帶時間範圍），重複行程用 Ical.Net 在本機展開（各家伺服器對 `expand` 支援不一，不依賴它）；剔除已取消與自己已拒絕的行程。單一帳號失敗沿用它上次的行程，密碼失效（401/403）只讓該帳號變成「需要重新登入」，全部帳號都失敗才當作這輪失敗（沿用舊資料）
- 待辦：`external/contracts` 的 `calendar.schema.json` 與 `agent.schema.json` 的 `source` 還只允許 `google`、`outlook`，riserbotd 端需加入 `caldav` 才收得下；Notion 來源尚未實作

## 2026-12-19 — 新版本通知

- 啟動 15 秒後與之後每 24 小時，向 GitHub 查詢最新的 Release（`/releases/latest`，不含草稿與預先發行）；比目前版本新就跳出一則通知，點擊用預設瀏覽器開啟該 Release 頁面下載。同一個版本只通知一次（記在 `settings.json` 的 `LastNotifiedUpdate`）
- 設定頁新增「自動檢查新版本」（預設開啟）；關閉後不會送出任何請求。關於頁新增「檢查更新」按鈕，立即查詢，有新版本時出現「前往下載」；手動查詢不受開關影響，也不會用掉通知
- 請求只帶固定的用戶端名稱 `CatToolBox`，沒有 token 或任何使用者資料。回應裡的頁面網址只在是 `https://github.com/…` 時才會開，否則改開 Releases 頁。查不到（離線、被限流）只寫紀錄，不打擾使用者；標籤不是版本號時視為失敗，不會說「已是最新」

## 2026-12-19 — RiserBot：韌體更新（SWU）

- RiserBot 頁新增第五個分頁「**韌體更新**」：選一個 `.swu`，透過 Pi 上 swupdate 的網頁伺服器（`POST /upload`，進度與結果從 WebSocket `/ws` 收）安裝，顯示上傳與安裝兩條進度、裝置回報的紀錄，上傳階段可取消。開始前一定會跳出確認視窗（預設「否」）
- 這個通道沒有加密也沒有認證；不送 RiserBot Token。swupdate 若開了 Digest 認證，目前會回報「被裝置拒絕（HTTP 401）」，尚不支援
- 成功以 swupdate 的 `status: SUCCESS` 為準；之後裝置會自己跑 post-update 指令並重新啟動，連線隨之中斷，這不算失敗。成功前連線中斷則顯示「結果不明」
- 設定頁新增「更新服務埠」（預設 8080），與 RiserBot 通訊埠分開
- 檔案以串流上傳（不整檔讀進記憶體），上傳用的 `HttpClient` 沒有逾時。檔名固定送 `update.swu`；multipart 的欄位名與檔名手動加引號，因為 swupdate 的解析器是照瀏覽器與 curl 的格式寫的

## 2026-12-17 — 終端機連線：多行進度列原地更新

- 修正：`docker pull`、`docker compose up` 這類用游標往上重畫的進度列，每次更新都印成新的幾行。一般畫面現在支援游標上下移動（`ESC [ A/B/E/F`，限最後一個畫面高度內）與清除游標以下（`ESC [ J`）

## 2026-12-16 — 兩種安裝檔

- Release 提供兩個安裝檔：含 .NET 執行環境、不含執行環境（`-NoRuntime`）。不再提供免安裝 zip

## 2026-12-16 — 0.3.0：RiserBot：日曆同步、天氣設定、分頁

- **版本**：連線時在首頁的 RiserBot 卡片與狀態分頁顯示 Pi 的前端、後端版本。後端版本來自 `hello.ack`；前端版本來自 `ui.info`，riserbotd 支援之前顯示「未回報」
- RiserBot 頁改為四個分頁：**狀態、快速啟動、日曆、天氣**。快速啟動不再是側邊欄的獨立項目（`AppPage.Launcher` 已移除）；連線設定仍在設定頁
- **日曆**：連結 Google 與 Outlook（唯讀），未來 7 天的行程合併後以 `calendar.events` 送到 Pi（最多 100 筆、每則 ≤ 4096 bytes、間隔 100 ms）。token 與 client secret 以 DPAPI 存在 `secrets\`，不送到 Pi；某一家抓失敗時沿用它上次的行程
- **天氣**：讀寫 riserbotd 的 `/api/config`（`weather.*`），城市用 Open-Meteo Geocoding 搜尋，不需要 API key
- 修正：送給 riserbotd 的 JSON 不再把非 ASCII 字元跳脫成 `\uXXXX`。先前快速啟動清單只要有一個中文名稱，整份清單就會被 Pi 拒絕

## 2026-12-16 — 常用封包、終端機右鍵選單、設定存檔、同 IP 多台 SSH 裝置

- 序列埠監看右側新增**常用封包**：每頁 12 顆按鈕，點一下送出，Shift+F1～F12 送出、Alt+Shift+F1～F12 複製到輸入框；固定 10 頁，存在 `terminals\predefine_commands.json`，所有視窗共用
- 終端機連線可用滑鼠選取文字，右鍵有複製、貼上、全選、清除畫面；有選取時 Ctrl+C 是複製，沒選取仍送給裝置。序列埠監看的列表右鍵可複製
- 兩個工具列都有「新視窗」與「儲存設定」。設定按下儲存才寫入 `settings.json`，監看與終端機各存各的
- SSH：同一個 IP 換成另一台裝置時不再直接拒絕，改為顯示警告與新舊指紋，使用者同意後兩台都信任。回答指紋問題超過握手逾時時會自動重連一次

## 2026-12-16 — 待辦頁分頁、訊息來源與備註

- 「分類與客戶來源」不再是獨立頁面，併入**待辦**頁成為第二個分頁（`TodoPageView` / `TodoPageViewModel`；`AppPage.Categories` 已移除）
- 待辦頁與紀錄頁的切換改為 Pivot 樣式（文字 + 選取底線，`PivotTabControl`），各頁標題字級 28 → 20
- **客戶來源**改名為**訊息來源**、**客戶**欄位改名為**備註**。Migration `RenameMessageSourceAndNote` 只改資料表與欄位名稱（`MessageSources`、`MessageSourceId`、`Note`），既有資料保留；升級前照常自動備份

## 2026-12-16 — 序列埠監看 xTools 樣式、文字大小、多視窗

- 序列埠監看改成類似 xTools 的顯示：每收到一包一列，`[Rx 09:54:37] 50 4D 58`，方向與時間上色。不再依換行切列，二進位資料不會被 `0A` 切斷
- 序列埠監看與終端機連線的文字大小可在設定頁調整，寫入 `settings.json`，已開啟的視窗立即套用
- 工作列圖示與系統匣圖示的右鍵都有「新增序列埠監看視窗」「新增終端機連線視窗」「立即檢查貼文」（系統匣另有開啟與結束）。新增的，每個視窗有自己的連線與設定
- 終端機與序列埠的連線與檢視設定不再儲存，每次開啟都是預設值（文字大小除外）
- 「文字主控台」改名為「終端機連線」

## 2026-12-16 — 0.2.1：修正從 0.1.1 升級後開不起來

- 0.2.0 把三個 Migration 合併成新 id 的 `InitialCreate`，0.1.1 的資料庫因此會被重跑 `CREATE TABLE` 而啟動失敗。`DatabaseInitializer` 現在會在備份之後、Migrate 之前，對 history 含 `20261215034709_RemoveMail` 的資料庫補記 `InitialCreate` 已套用（兩版 schema 相同，不動資料）
- 啟動期間的例外不再被吞掉留下沒有視窗的 process：`StartupGuard` 會寫 log、跳出錯誤訊息（含 log 資料夾）並以代碼 1 結束
- 版本 0.2.1

## 2026-12-16 — 主控台支援全螢幕程式與更多按鍵

- 文字主控台現在能跑**全螢幕程式**（raspi-config／whiptail、htop、vim、less、nano……）：裝置切到替代螢幕時，主控台變成固定大小的字元格線，支援絕對游標定位、捲動區域、插入／刪除行與字元、清除、儲存／還原游標、反白、隱藏游標，以及 DEC 線條字元集（方框）。離開程式後會回到原本的 shell 內容。寬字元（中日韓）佔一格，不傳送滑鼠
- 格線永遠符合視窗大小：頁面量出能放幾個字，並通知裝置（SSH window-change），程式就會依實際大小排版；SSH shell 一開始也用這個大小
- 更多按鍵：方向鍵、Home／End、Insert／Delete、Page 與 F1–F12 可搭配 Shift／Alt／Ctrl（xterm 格式）、Alt+字母／數字（Meta）、Ctrl+Space、Ctrl+[ \\ ]，以及 ncurses 程式要求的「應用程式游標鍵」模式（ESC O 形式）。Ctrl+Shift+C／V 仍是複製／貼上，Alt+F4 仍是關閉視窗

## 2026-12-16 — 主控台只留序列埠與 SSH、密碼每次詢問

- 文字主控台現在只有**序列埠與 SSH**（TCP／UDP 留在序列埠監看）；`settings.json` 裡舊的 TCP／UDP 選擇會退回序列埠
- SSH 密碼（或金鑰密語）**每次連線都在彈出視窗詢問**，只用一次、不保存。頁面上的密碼欄與「記住密碼」都移除了；加密的秘密儲存不再被 App 使用
- 較細的序列埠設定（資料位元、同位檢查、停止位元、流量控制）收進鮑率旁的「…」按鈕

## 2026-12-16 — 序列埠監看與文字主控台

- 側邊欄新增兩頁，主頁也能直接進入。**序列埠監看**（序列埠／TCP／UDP）顯示收發的資料，有時間戳記、HEX 檢視、關鍵字過濾、以文字或 HEX 傳送、儲存成檔案。**文字主控台**（序列埠／TCP／UDP／SSH）像終端機一樣操作：點一下畫面就能打字，每個按鍵都直接送給裝置（Enter、Backspace、方向鍵、Ctrl+C……以終端機的代碼送出），裝置回傳的內容（含它自己的回顯與 ANSI 顏色）連同游標畫在畫面上，沒有另外的輸入列。它不是全螢幕終端機（不支援 vim、htop）
- 主頁新增兩張快速前往卡片（序列埠監看、文字主控台），樣式與「快速啟動」頁的卡片相同
- 傳輸層：Core 有 `ITransport`，Infrastructure 有 `SerialTransport`（System.IO.Ports）、`TcpTransport`、`UdpTransport`、`SshTransport`（SSH.NET）；App 以共用的 `TransportSession` 供兩頁使用（背景收到的位元組先排隊，每 50 毫秒搬到 UI）
- SSH：可用密碼或金鑰檔；密碼／密語只放在記憶體，開啟「記住」（預設關）時以 DPAPI 加密存在 `secrets\ssh-*`。第一次連線必須確認主機指紋並存入 `terminals\known-hosts.json`；指紋改變一律拒絕、沒有繞過。紀錄只寫主機、埠、使用者與結果
- 本筆不更動版本號

## 2026-12-16 — RiserBot 併入 CatToolBox

- CatToolBox 現在做 `riserbot-desktop`（C++/Qt）做的事：連到 Pi（`ws://主機:8000/ws/agent`，協定 v1）、每秒回報這台電腦、執行 Pi 的指令（音量、麥克風、亮度、組合鍵、電源、快速啟動）
- 新專案 `CatToolBox.Riserbot`（客戶端、指令處理、Windows 實作；不依賴 WPF）。規則與設定在 Core（`Core/Riserbot`），權杖（DPAPI，`secrets\riserbot-token`）與 `riserbot\launcher.json` 在 Infrastructure
- 電腦狀態用 NuGet 套件 **LibreHardwareMonitorLib**（CPU／GPU 使用率、RAM、網路、溫度）；溫度需要系統管理員權限，否則送 `null`。音量與麥克風用 NAudio，亮度用 DDC/CI
- 頁面：「RiserBot」（連線狀態、這台電腦、即時數值）與子頁「快速啟動」（清單、測試、匯入舊版 `launcher.json`）；設定頁的 RiserBot 區段；紀錄頁的「RiserBot 訊息」分頁（可篩選、token 遮蔽、不寫進 log 檔）；首頁第三張狀態卡
- 連線**預設關閉**：通道未加密，且能遠端關機。Pi 一次只接受一個桌面端，舊的 Qt 版不能同時開著

## 2026-12-15 — 精簡未使用的程式碼、單一 Migration

- 視為全新專案：`InitialCreate`、`CustomerSources`、`RemoveMail` 三個 Migration 合併成重新產生的單一 `InitialCreate`；舊資料庫升級的測試（`MailRemovalMigrationTests`、`TC_INF_SRC_06`）一併移除。Migration 前備份保留，供日後升級使用
- 移除未使用的 `HexColorConverter`（含 2 個測試）與 5 個未使用字串（`Field.TodoTitle`、`Todos.MoreFieldsTip`、`Todos.CustomerTip`、`Src.NameTip`、`Settings.SecondsUnit`）
- 修正 `Abstractions.cs` 中放錯型別的註解

## 2026-12-15 — UI 改用 AdonisUI

- UI 框架由 ModernWpf 換成 **AdonisUI 1.17.1**（NuGet `AdonisUI`、`AdonisUI.ClassicTheme`）深色主題；頁面與功能不變
- AdonisUI 沒有的控制項自己補：側邊欄（`ListBox` + `NavItem`，直接綁目前頁面）、`CommandButton`、`NumberBox`。`FaIconExtension` 不再需要，已移除
- 分類新增／修改改為獨立的小視窗（原本是視窗內的 `ContentDialog`）；儲存進行中不能關閉
- 待辦工具列在視窗較窄時換行（原本是收進「…」選單）

## 2026-12-15 — 更多貓

- 六種貓（橘貓、三花貓、白貓、虎斑貓、賓士貓、黑貓），每種有喜/無/哀三張圖：`Assets/Cat/{breed}-{mood}.png`（透明背景、高 600 像素，貓旁有工具箱）
- 設定新增「首頁的貓」（`AppSettings.CatBreed`，預設橘貓），首頁立即跟著換
- 哀的背景由深藍改為深灰

## 2026-12-15 — 紀錄頁字型

- 紀錄頁改用 Consolas（中文字由微軟正黑體補上），並縮小行距

## 2026-12-15 — 首頁

- 新增第一頁「首頁」（成為啟動頁）：待辦數量、前 5 筆待辦、Catch 到的貼文通知數量
- 以 XAML 繪製的貓，表情依待辦數量切換（Core 的 `CatMoodRule`）：0-2 喜、3-7 無、8 以上哀

## 2026-12-15 — GitHub Actions

- 新增 `.github/workflows/ci.yml`（沿用 TodoMe 的架構）：測試與覆蓋率門檻、smoke、打包；推 `vX.Y.Z` 標籤時發布 GitHub Release

## 2026-12-15 — 安裝檔腳本

- 新增 `installer\`：`build-installer.ps1` 發佈 App 並用 NSIS 打包成安裝檔
- 安裝只限目前使用者（不需管理員權限）；解除安裝只刪自己裝的檔案，保留 `Documents\CatToolBox\`

## 2026-12-15 — TodoMe 與 ApifyAlert 合併為貓貓工具箱

- 由 TodoMe 複製改名為 CatToolBox；移除收件匣與信箱同步（Migration `RemoveMail`，套用前自動備份，待辦保留）
- 貼文提醒的設定併入 `settings.json`（`Apify` 區段）
- ApifyAlert 以「貼文提醒」併入：檢查邏輯移到 Core，儲存與 HTTP 在 Infrastructure；Token 移到 `secrets\`
- 紀錄獨立成側邊欄的「紀錄」頁，顯示整個 App 的 log（含貼文提醒）
- 設定合併為一頁，版面仿 Windows 設定（卡片與可展開卡片）
- 修正沿用自 TodoMe 的問題：`NumberBox` 上下箭頭顯示成方框；通知顯示失敗時沒有接住例外
- 修正：主視窗最小化時通知看不到（通知視窗不再掛在主視窗下，App 改為隨主視窗結束）
- 不做 AOT：WPF 不支援（`NETSDK1168`）

> 以下是合併前 TodoMe 的歷史，名稱已隨改名調整。

## 2026-11-10 — 文件整理與圖表補齊

- 逐一比對文件與程式碼，修正過時的描述：側邊欄為 `NavigationView`、設定頁無儲存按鈕也無卡片、`SmokeRunner` 為 13 項、`SourceLabel` 已不存在（改為 `CustomerSource`）。架構、領域知識、測試案例、`agent.md`、`VERIFY.md`、`plan.md` 與 README 皆已同步修正（中英文）
- 補記：`CustomerSources` Migration（`20261110035244`）先前未寫入變更歷史。它新增 `CustomerSources` 表與 `Todos.CustomerSourceId`，把舊的 `SourceLabel` 值搬進固定 Id 的預設來源，之後移除 `SourceLabel` 欄位
- 新增 Mermaid 圖：App 內部元件（`architecture` §1.1）、手動輸入流程（§5.1）、收件匣與待辦狀態圖（§5.2）、資料庫 ER 圖（§6.1）；`plan.md` §4 的文字流程圖改為 Mermaid，原草圖保留供對照
- 測試數以 `dotnet test CatToolBox.slnx` 重新計數：Core 55、Infrastructure 48、App 96，全數通過、0 skipped、輸出無警告／錯誤；`VERIFY.md` 與測試案例狀態表已更新（SMOKE 13 項、MAN 17 項）
- 已被取代的舊測試案例（TC-APP-SET-01／04、MAN-08／11）改為標註「已由 §9.2／MAN-14／MAN-16 取代」，不刪除
- 未處理：SMOKE 未重跑（需要桌面）；MAN 清單仍待人工確認；`Hardcodet.NotifyIcon.Wpf` 的授權尚未確認並記錄於 README

## 2026-11-10 — 分類與客戶來源合併成一頁

- 已將待辦篩選列的「復原刪除」命令與搜尋及篩選控制項對齊
- 側邊欄的兩個項目合併為 **分類與客戶來源**（`ClassificationView` / `ClassificationViewModel`，只是把原本兩個 ViewModel 放在一起；`AppPage.Sources` 已移除）。每個清單上方改用 `CommandBar`（新增／編輯／刪除），取代右側的編輯面板
- 新增、編輯、以及 **在項目上按兩下** 都會開啟小型的 `ItemEditDialog`（ModernWpf `ContentDialog`：名稱，分類另有顏色）。儲存被拒絕（例如名稱重複）時，視窗不會關閉並在裡面顯示錯誤
- **修正：分類頁的高亮不會跟著選取移動**。原因是 ModernWpf 的 `DropDownButton` 內容放 `Rectangle` 時會讓 UI 執行緒持續 100% 忙碌，頁面停止重繪（高亮、色塊都是舊的）。`ColorField` 改用一般 `Button` + `Popup`
- 待辦的分類下拉最前面新增「（無）」項目（`CategoryCatalog.Options`），和客戶來源一致；沒有分類的待辦不再讓前一個高亮留在原處
- 已知、非本次造成：SMOKE-09 回報設定頁文字「Display language」找不到，因為它是 `ControlHelper.Header`，而該檢查只讀 `TextBlock`

## 2026-11-10 — UI 改用 ModernWpf、提醒改用 Notifications.Wpf

- UI 框架改為 **ModernWpf 0.9.6**（NuGet `ModernWpfUI`）；原本的 WPFDarkTheme 原始碼（`Themes/`）已移除
- 自製側邊欄 → 內建 `NavigationView`（「設定」是它自己的項目；`MainWindow` 負責與 `CurrentPage` 同步，並在切換語言時重新命名）。待辦篩選列 → 內建 `CommandBar`（搜尋框、三個下拉選單、復原刪除）。設定頁 → `ToggleSwitch`、`NumberBox`、`ControlHelper.Header`、內建文字樣式，沒有儲存按鈕
- ModernWpf 沒有 ColorPicker，所以分類顏色用自製的 `ColorWheel` + `ColorField`（色相／飽和度色輪、明度滑桿、十六進位輸入框；演算在 `ColorMath`）。`FaIcon` 標記讓 ModernWpf 的 `Icon` 屬性可以使用 FontAwesome 字元
- **設定檔沒有被儲存**：原因是只有語言會自動存檔，其他值要按儲存按鈕，而且第一次變更前 `settings.json` 根本不存在。現在每次變更立即存檔（暫存檔原子取代），且第一次啟動就建立檔案 (SMOKE-12)
- 字型：ModernWpf 文字樣式固定用 Segoe UI；`App.xaml` 重新套用 `TextBlock` 樣式，設定頁具名樣式的 TextBlock 在本地設定字型（SMOKE-08 再次通過）
- 提醒彈窗改用 **Notifications.Wpf.Core**（`NotificationsToast` 實作 `IToastWindow`）；移除 `ToastWindow`、`ToastPlacement` 與它們的 3 項單元測試；SMOKE-05 改為檢查「確實顯示了提醒」
- 測試：Core 47、Infrastructure 42、App 90；smoke 執行 SMOKE PASS (01-13)

## 2026-11-10 — 移除 App 內的示範功能

- 依需求**把 App 內的「示範收件匣」功能全部清除**：`DemoMessageSource`、`MessageSourceType.Demo`、種子的示範來源帳號、設定頁的示範來源開關（`SettingsViewModel` 不再依賴帳號 Repository）、相關字串與 smoke 的假信來源
- 產品目前**沒有任何郵件來源**（M4 才接公司信箱），背景同步每輪都安靜地回報 0 封；收件匣在那之前不會有新信
- `DatabaseInitializer` 會清掉舊資料庫殘留的示範帳號與假信（用假信建立的待辦保留）
- 測試用的假來源只留在 Test 專案（`ScriptedSource`、`TestDb.AddSourceAccountAsync`）；smoke 改為把一封信直接寫入收件匣再驗證分流與提醒

## 2026-11-10 — 語系、側邊欄、App 圖示

- **後續調整（驗收回饋）**：標題欄不再顯示圖示；側邊欄頂端的 App 標誌移除（圖示仍用於 exe/工作列與系統匣）；**設定頁改為卡片式**（比照 Windows 設定：分區標題、圓角卡片、左側標題與說明、右側下拉/開關/數字輸入）；**Demo 示範來源預設停用**（不再產生假信與提醒；測試與 smoke 明確啟用）
- **中英文語系**：字串放在 WPF 內建的 XAML `ResourceDictionary`（`Localization/Strings.zh-TW.xaml`、`Strings.en.xaml`）；XAML 以 `{l:Tr Key}` 取字串，`Translator` 負責切換並通知所有綁定，**不需重開即時生效**。程式端的文字（驗證錯誤、同步狀態、系統匣、提醒、下拉選單）也走同一套
- Core 的驗證例外改帶穩定的 `Key` 與參數（英文訊息作備援），由 UI 翻成目前語言
- `AppSettings.Language`（`zh-TW`/`en`，預設依 Windows 語言）；設定頁新增**語言切換**（選了立刻套用並存檔）；資料庫預設分類與 Demo 來源名稱依首次啟動的語言播種
- **設定頁的同步功能先隱藏**（間隔、示範來源、立即同步）：`SettingsViewModel.ShowSyncSection = false`，背景同步本身不變，要重新顯示只需改成 true
- **側邊欄改為窄圖示欄**：上方 App 標誌，圖示在上、文字在下，選取項目有左側色條與淡底，收件匣有未處理數量徽章，設定固定在最下方
- **App 圖示**改用 FontAwesome 的 clipboard-check：exe、視窗標題列、系統匣共用 `Assets/app.ico`，由 `build/MakeAppIcon.cs` 產生（可重跑）
- 測試：Core 47、Infrastructure 41、App 62、smoke 10 項（新增語言切換、圖示與同步區隱藏檢查）
- 發現並修正：切換語言曾觸發待辦清單重新載入，導致正在編輯的內容被丟棄（`TC-APP-LOC-05`）
- 發現並修正：`ToImageSource` 需先有 `Application` 才能載入字型；小尺寸 PNG 壓縮的 ICO 在 `System.Drawing.Icon` 載入失敗，改為小尺寸用 BMP、256 用 PNG

## 2026-11-10 — M1–M3

### M1 待辦核心 ✅
- Core：`TodoItem`／`Category` 等實體與列舉；`TodoService`（驗證、時間戳、完成、軟刪除）、`CategoryService`（唯一名稱、`#RRGGBB`）
- Infrastructure：`CatToolBoxDbContext`（UTC ticks、Enum 字串、軟刪除 filter）、`InitialCreate` Migration、Repository、`DatabaseInitializer`（Migration 前備份、WAL、播種預設分類）、`JsonSettingsService`
- App：待辦清單（搜尋／視圖／優先權／分類篩選、排序）、快速新增列（可標註 LINE 等來源與客戶）、編輯面板、垃圾桶與復原刪除、分類管理
- 資料庫查詢排序：未完成優先 → 優先權 → 截止日 → 建立時間

### M2 收件匣與分流 ✅
- `InboxMessage`（唯一索引去重）、`InboxService`（分流／忽略，同一筆交易，已處理不可再處理）
- 收件匣畫面：優先權必選、分類／標題／截止日；`DemoMessageSource` 作為假來源

### M3 同步與提醒 ✅
- `SyncOrchestrator`（逐帳號、冪等寫入、成功才推進 cursor、失敗退避、單輪閘門）
- `SyncCoordinator` + `SyncBackgroundService`（啟動延遲 3 秒 → 每 N 分鐘）
- 右上角提醒（`ToastWindow`／`ToastPresenter`／`ToastNotifier`／`ToastPlacement`）、系統匣、關閉縮到系統匣、設定頁
- `--smoke` 端到端檢查（8 項）、`CATTOOLBOX_ROOT` 隔離
- 全軟體字體統一為**微軟正黑體**（`AppFont`；主題 `Controls.xaml` 4 處 `FontFamily` 指向共用資源）

### 測試
- 先規劃測試案例（[test-cases.md](test-cases.md)）再實作：Core 38、Infrastructure 36、App 44、smoke 8，全數通過
- 共用 `CatToolBox.TestSupport`（in-memory SQLite + 真實 Migration）
- 改用 xUnit 內建斷言 + NSubstitute（FluentAssertions 8 起為商業授權）

### 發現並修正的問題
- 提醒視窗若是唯一的視窗，關閉後 WPF 結束整個程式 → 啟動時先建立（不顯示）主視窗（smoke 抓到）
- `OverrideMetadata` 改 `FontFamily` 預設值會在啟動時丟 `ArgumentException` → 改用資源 + 視窗繼承
- EF Core 的 SQL 記錄刷爆 log → 壓到 Warning 以上
- 審查後精簡：移除未使用的 `ICategoryRepository.GetAsync`、抽出 `DateInput`、`WpfDispatcher` 關閉後不再 NRE

### 規劃變更
- `Priority` 以整數儲存（排序需要），其餘 Enum 為字串
- 文件改為中英雙語；`agent.md`、`VERIFY.md` 僅英文
- App 端原則：一個類別只做一件事

## 2026-11-10 — M0 與規劃

### M0 專案骨架 ✅
- `CatToolBox.slnx`、`CatToolBox.Core`／`Infrastructure`／`App`（WPF, net10.0-windows）、`Infrastructure.Tests`
- 引入 WPFDarkTheme 原始碼（MIT）、`IAppPaths`／`AppPaths`、Generic Host + DI、Serilog、全域 UI 例外處理

### 規劃決策
- 補上測試策略（plan.md §11）
- 郵件來源由 Microsoft Graph 改為 **IMAP（MailKit）**：公司信箱為非 M365 的其他網域帳號
- **移除 LINE 整合**，改為手動輸入；新增 `Origin`、`SourceLabel`、`CustomerName`
- 里程碑調整：M4 為公司信箱（IMAP），M5 為打磨與發佈
- 初版 plan.md：技術選型、分層架構、資料模型、流程、儲存位置、里程碑與風險

## 後續
M4 公司信箱（IMAP）→ M5 打磨與發佈（單一執行個體、開機啟動、安裝包）。詳見 [../plan.md](../plan.md) §12。

