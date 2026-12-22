# 行事曆新來源：CalDAV 與 Notion 資料庫 — 設計

日期：2026-12-19　狀態：待核准

## 意圖與原因

RiserBot 目前只顯示 Google 與 Outlook 的行程，並由 RiserBot 端依 `calendar.remind` 設定跳出提醒。使用者的行程還散在別處：自架的 Nextcloud、NAS（Synology / QNAP）上的行事曆，以及 Notion 資料庫裡帶日期的項目。目標是讓這些行程併入同一份清單，並自動套用既有的提醒，不需要另外做通知。

## 目標

- 新增**唯讀**來源 `CalDavCalendarSource`，涵蓋 Nextcloud、ownCloud、Synology Calendar、QNAP，以及任何標準 CalDAV 伺服器。
- 新增唯讀來源 `NotionCalendarSource`，讀取使用者指定的 Notion 資料庫中的日期項目。
- 兩者的 token 與密碼都用既有的加密儲存（`DpapiSecretStore`）。
- 沿用既有行為：單一來源失敗就沿用舊資料，全部失敗才不更新。

## 非目標

- 不寫回任何服務（不把 Google / Outlook 行程寫進 Nextcloud 或 Notion）。
- 不接 Notion Calendar 應用程式本身。它沒有公開 API（未上網確認），它顯示的內容來自 Google / iCloud 與 Notion 資料庫，前者已有來源，後者由 `NotionCalendarSource` 負責。
- 不做通用 ICS 訂閱網址來源（記為後續想法）。
- ~~不支援同一種來源的多個帳號~~ 2026-12-22 更新：CalDAV 已改為支援任意數量帳號（全部併在 `caldav` 之下，見 changelog）；Notion 仍是單一帳號。

## 反目標

- 不可讓 token 或密碼出現在 `settings.json`、記錄檔或錯誤訊息。
- 背景抓取不可開瀏覽器或彈出視窗。
- 不可因為新來源而讓既有的 Google / Outlook 行為改變。

## 限制

- `ICalendarSource` 每種 `Id` 一個實例，所以 CalDAV 與 Notion 各自只能有**一個帳號**。若要多個伺服器，要另外改架構。
- 協定 `external/contracts/calendar.schema.json` 的 `source` 只允許 `google`、`outlook`。新增 `caldav`、`notion` 需要 riserbotd 一起更新，在該端更新前，推送新來源的事件會被拒絕。
- 該協定標記為 DRAFT，標題上限 120 字、最多 200 筆，新來源也受此限制。

## 做法比較

**CalDAV**
1. 通用 `CalDavCalendarSource` 加預設選項（採用）：一份程式涵蓋所有 CalDAV 服務，設定頁提供 Nextcloud、ownCloud、Synology、QNAP、自訂網址五個選項，各帶預設網址格式。
2. 為每個服務各寫一個來源：重複程式，協定要加四種 `source`，沒有好處。

**Notion**
- A. Notion API 讀資料庫（採用）：資料庫項目可提醒，更新即時；要使用者自己建 integration 並授權資料庫。
- B. 只靠 Google 同步：不用寫程式，但資料庫項目進不來，達不到目的。

**iCalendar 解析**：用 Ical.Net，不自己寫；重複行程請伺服器展開（`calendar-query` 的 `expand`），本機不計算。

## 設計

### CalDAV 來源

- `CalendarSourceIds.CalDav = "caldav"`。
- 設定（`CalendarSettings` 新增）：`CalDavPreset`（nextcloud / owncloud / synology / qnap / custom）、`CalDavServerUrl`、`CalDavUsername`、已選行事曆清單。密碼放加密儲存。
- 連線（`ConnectAsync`）：不開瀏覽器，用設定頁填的網址、帳號、App Password 做 principal 與 calendar-home-set 探索，列出行事曆供勾選，驗證成功才算 Linked。
- 抓取：對勾選的行事曆發 `REPORT calendar-query` 加 `expand`，範圍 [from, to)；剔除已取消與已拒絕的項目；全天事件對應 `AllDay`，結束時間為排他。
- 驗證失敗（401）丟 `CalendarLoginRequiredException`，狀態變成 `NeedsLogin`；網路錯誤視為一般失敗，沿用舊資料。
- 只接受 `https`；自簽憑證預設拒絕，不提供「略過驗證」選項。

### Notion 來源

- `CalendarSourceIds.Notion = "notion"`。
- 設定：`NotionDatabaseId`、`NotionDateProperty`、`NotionTitleProperty`。token 放加密儲存。
- 連線：使用者貼 integration token，程式呼叫 Notion API 列出該 integration 能看到的資料庫，由使用者選一個，再從該資料庫的屬性中選日期欄位與標題欄位。
- 抓取：查詢資料庫，以日期欄位篩選與 [from, to) 重疊的項目。日期含時間則為定時事件，只有日期則為全天；有結束日期就用，沒有就視為單點（定時事件長度採 1 小時，這是我的決定）。
- token 失效（401）→ `NeedsLogin`。遇到 rate limit（429）依 `Retry-After` 稍後再試，本輪沿用舊資料。

### 共同部分

- `AppHost` 註冊兩個新來源；`CalendarSyncService` 與 `CalendarScheduler` 不改，只是多兩個來源。
- `CalendarFrames`、`CalendarPusher` 不改；只需確認 `source` 字串能通過協定。
- 設定頁（`SettingsView.xaml`）在既有行事曆區塊下新增兩個帳號區，連線 / 中斷、狀態文字比照 Google / Outlook。字串加進 `Strings.zh-TW.xaml` 與 `Strings.en.xaml`。
- 文件：更新 `docs/architecture.md`（含英文版）的行事曆章節、`docs/changelog.md`、`docs/test-cases.md`，並在 `external/contracts/` 記下協定需求。

## 測試

- 單元測試：CalDAV 回應的解析（全天、定時、取消、拒絕、重複展開）、Notion 回應的解析（有無結束時間、全天）、401 與 429 的處理。
- 以假的 HTTP handler 測整合流程，不連真的伺服器，比照 `CalendarInfrastructureTests`。
- 手動驗證：對一台 Nextcloud 與一個 Notion 資料庫各跑一次完整連線與提醒。

## 分階段

1. CalDAV 來源，Nextcloud 為第一個驗證對象。
2. Notion 來源。
3. 協定更新與 riserbotd 對齊。這步要和第一階段同時處理，否則新事件推不出去。

## 留給實作者

- Ical.Net 的版本選擇，以及 `expand` 在 ownCloud、Synology、QNAP 的支援程度（不支援時退回本機展開，需另外評估）。
- Notion API 版本標頭的選用。
- 設定頁細節的版面。

## 待確認

- riserbotd 那邊能否同步新增 `caldav`、`notion`？若不行，退而求其次是把兩者都映射成既有的 `outlook` 之類的值，但會讓來源標示失真。
