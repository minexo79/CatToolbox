# RiserBot 端要為 CalDAV 加的東西

日期：2026-12-22。對象：RiserBot 的 backend（riserbotd）與 Pi 上的 UI（frontend）。桌面程式（CatToolbox）已經完成，現在送出的行程會帶 `source: "caldav"`；RiserBot 端不改，這些事件會被拒收。

> 這份只列出「需要改什麼」。riserbotd 與 Pi UI 的原始碼不在本倉庫，檔名與函式請以你們那邊的實際程式為準；下面以契約檔（`external/contracts`）為準。

## 1. 為什麼要改

桌面程式把 Google、Outlook、以及使用者新增的**任意數量** CalDAV 帳號合併後，用 `calendar.events` 推給 riserbotd。CalDAV 的所有帳號一律回報成同一個值 `caldav`，所以協定只需要多**一個**值，不管使用者加幾個 CalDAV 帳號都不用再改。

目前契約只允許 `google`、`outlook`，所以含 `caldav` 的訊框會被判為不合法，整批同步被丟棄（riserbotd 回 `bad_args`，並保留舊清單）。

## 2. 契約（`external/contracts`）要改的 3 處

| 檔案 | 位置 | 現在 | 改成 |
|---|---|---|---|
| `agent.schema.json` | `calendar.events` → `sources.items` | `["google", "outlook"]` | `["google", "outlook", "caldav"]` |
| `agent.schema.json` | `calendar.events` → `events.items.source` | `["google", "outlook"]` | `["google", "outlook", "caldav"]` |
| `calendar.schema.json` | `events.items.source` | `["google", "outlook"]` | `["google", "outlook", "caldav"]` |

同時：
- `calendar.schema.json` 的 `description` 把「Google Calendar / Outlook」改成「Google Calendar / Outlook / CalDAV（Nextcloud、Synology 等）」。
- 兩個 README（`README.md`、`README.zh-TW.md`）若有列出來源種類，一併更新。
- 既有限制不變：每次同步最多 100 筆、標題最多 80 個 UTF-16 單位（桌面端已截斷）、`sources` 不可重複、每筆的 `source` 必須出現在 `sources` 裡。

契約是獨立倉庫（submodule），請在那邊提交，再讓本倉庫更新 submodule 指標。

## 3. riserbotd（backend）

1. **驗證**：接受 `sources` 與每筆事件 `source` 為 `caldav`。如果程式裡有寫死的列舉、字典或資料庫欄位限制，一起放寬。
2. **「source 必須列在 sources」的檢查**：維持，但把 `caldav` 當成一般成員，不要特別處理。
3. **快取與合併**：目前若是依來源分開存再合併，新增一個 key 即可；若是整份清單覆蓋，不用改。依 `startMs` 排序、最多 100 筆的規則不變。
4. **推給 UI**：`calendar.events`（`calendar.schema.json`）原樣轉送，`source` 帶 `caldav`。連線時的快照（`sync.done` 之前）也要包含它。
5. **向下相容**：舊版桌面程式不會送 `caldav`，所以放寬列舉不會影響舊版。反過來，新版桌面程式連到**舊版** riserbotd 時，只要使用者有 CalDAV 帳號，整批同步都會被拒（連 Google、Outlook 的行程也一起收不到）。因此請先部署 riserbotd，再讓使用者升級桌面程式。

## 4. Pi UI（frontend）

1. **事件列表**：行程依 `source` 顯示來源標記（色點、圖示或縮寫）。為 `caldav` 加一個標記與文字（建議顯示 "CalDAV"）；沒有對應的 `source` 時不要丟例外，退回通用樣式。
2. **來源篩選或圖例**（如果有）：加入 CalDAV。
3. **本地化**：UI 的來源名稱字串加入 `caldav`（繁中、英文）。行程標題照原樣顯示，不翻譯（契約既有規定）。
4. **提醒**：`calendar.remind`、`calendar.sound` 是依事件時間決定的，與來源無關，不需要改；CalDAV 行程會自動套用同樣的提醒。
5. **空狀態**：「尚未連結任何日曆」的判斷若是看 `sources` 是否為空，使用者只有 CalDAV 帳號時 `sources` 是 `["caldav"]`，會正確視為已連結，不需要改，但請確認沒有寫成「只認 google 或 outlook」。

## 5. 測試

契約與 riserbotd：
- `calendar.events` 含 `sources: ["caldav"]` 與一筆 `source: "caldav"` 的事件 → 驗證通過、UI 收到。
- `sources: ["google", "outlook", "caldav"]` 混合、三種來源的事件交錯 → 依 `startMs` 排序，合計最多 100 筆。
- `source: "caldav"` 但 `sources` 沒列出它 → 仍然被拒（`bad_args`），舊清單保留。
- 不認得的值（例如 `"notion"`）→ 被拒。
- 多訊框同步：第二個訊框的 `sources` 與第一個不同 → 整批丟棄（既有行為，確認沒被改壞）。

Pi UI：
- 只有 CalDAV 行程時能正常顯示、有來源標記。
- 三種來源混合時，標記不會互相混淆。

整合（與桌面程式）：
- 桌面程式加 2 個以上 CalDAV 帳號，按「立即同步」，Pi 上看到全部帳號的行程，並且在開始時間前依 `calendar.remind` 跳出提醒。
- 移除全部 CalDAV 帳號後，Pi 上的 CalDAV 行程立刻消失（桌面端會送出新的清單，`sources` 不再含 `caldav`）。

## 6. 順序建議

1. 契約修改（第 2 節）→ 合併。
2. riserbotd 與 Pi UI 更新並部署。
3. 發布桌面程式新版（CalDAV 版）。

## 7. 這份文件沒有涵蓋

- Notion 來源（桌面端尚未實作）；日後若加入，同樣需要在 `source` 列舉多一個值 `notion`，做法與上面相同。
- 桌面端的設定畫面，見 [caldav-frontend.md](caldav-frontend.md)。
