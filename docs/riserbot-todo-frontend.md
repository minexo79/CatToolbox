# RiserBot 端要為「代辦清單」加的東西（前端為主）

日期：2026-12-22。對象：RiserBot 的 frontend（Pi 上的 Qt 6 QML UI）與 backend（riserbotd）。桌面程式（CatToolbox）已完成：連線後會把**未完成的代辦**用新訊息 `todo.list` 推給 riserbotd。

> 這份只列出「需要改什麼」。frontend / riserbotd 的原始碼不在本倉庫，檔名與函式請以你們那邊的實際程式為準；協定以契約檔（`external/contracts`，獨立倉庫 / submodule）為準。
>
> 相容性：舊版 riserbotd 不認得 `todo.list` 會回 `error{bad_type}`；桌面端會忽略它、連線不中斷，只是看不到代辦。所以順序不限，但要顯示代辦，必須 backend 與 frontend 都更新。

## 1. 流程

```
CatToolbox 代辦頁 ──(新增 / 編輯 / 完成 / 刪除)──▶ TodoFeed（500 ms 內合併，內容沒變就不送）
                                                    │
                      連線成功 或 清單變了 ─────────▶ TodoPusher ──▶ todo.list（每則 ≤ 4096 bytes、間隔 100 ms）
                                                                      │
                                                          riserbotd 快取 ──▶ UI（frontend）
```

- 送的是「整份清單」，不是差異；`last:true` 的那一則到齊才生效，取代舊清單。
- 只含**進行中與待辦**（狀態 Todo / InProgress）。已完成、封存、垃圾桶裡的不送。
- 排序已排好：優先度高到低，同優先度依到期日由近到遠（沒到期日的排後面）。**請照順序顯示，不要重排。**
- 最多 50 筆；標題超過 80 個 UTF-16 單位已在桌面端截斷。
- 代辦沒有變動也會在**每次重新連線**時重送整份（從 `seq 0` 開始）。
- 用到的欄位只有標題、優先度、狀態、到期時間；描述、備註、分類、訊息來源都**不會**送出。

## 2. 協定：`todo.list`（agent → riserbotd）

```json
{"type":"todo.list","seq":0,"last":true,"todos":[
  {"title":"買牛奶","priority":"urgent","status":"inProgress","dueMs":1797386400000},
  {"title":"寫日記","priority":"low","status":"todo"}
]}
```

| 欄位 | 型別 | 說明 |
|---|---|---|
| `type` | string | `"todo.list"` |
| `seq` | integer ≥ 0 | 從 0 開始，每則 +1 |
| `last` | boolean | `true` 才生效 |
| `todos` | array（每訊息 ≤ 50 筆） | 見下 |
| `todos[].title` | string，1–80（UTF-16） | 沒有控制字元；原樣顯示、不翻譯；不含 `\u` 跳脫（與 `calendar.events` 相同，原始 UTF-8） |
| `todos[].priority` | `"low"｜"normal"｜"high"｜"urgent"` | |
| `todos[].status` | `"todo"｜"inProgress"` | |
| `todos[].dueMs` | integer ≥ 0，**可省略** | Unix 毫秒；省略 = 沒有到期日 |

規則（與 `calendar.events` 相同）：`seq` 跳號、斷線、不合法的訊框 → 整批丟棄、回 `bad_args`、保留舊清單。沒有 ack。**沒有代辦也要送**：`{"type":"todo.list","seq":0,"last":true,"todos":[]}`，這樣使用者清空後 Pi 上也會清空。

### 契約（`external/contracts`）要改

1. `agent.schema.json`：在 `oneOf` 新增上面的 `todo.list`（`additionalProperties: false`，`dueMs` 非必填）。
2. 新增 `todo.schema.json`：riserbotd → UI 的 `todo.list`（整份清單，欄位同上，不含 `seq` / `last`，最多 50 筆），風格參考 `calendar.schema.json`。
3. 兩個 README 的表格各加一列（Used by：frontend、backend、desktop）。
4. 在契約倉庫提交後，各倉庫更新 submodule 指標。

## 3. riserbotd（backend）

1. 在 agent 通道驗證並組批 `todo.list`，規則照 `calendar.events` 的處理（可重用同一套組批 / 丟棄邏輯）。
2. `last:true` 到齊後，以整份清單**取代**快取，並推給 UI。
3. 快取要在 UI 連線時給出（與日曆快照一起，`sync.done` 之前）。agent 斷線時：沿用最後一份，不要清空（Pi 平常拿來顯示，不應因為電腦睡眠而消失）；若要標示「資料可能過期」，可在 UI 用最後更新時間判斷。
4. 重新開機後是否保留快取由你們決定；不保留的話，到桌面程式下次連線前 UI 會是空的，要有空狀態（見下）。

## 4. Pi UI（frontend，Qt 6 QML）

1. **資料模型**：新增代辦的 model（建議 `ListModel` 或 C++ `QAbstractListModel`），收到 `todo.list` 就整份取代，不要逐筆合併。
2. **畫面**：一個「代辦」頁或首頁卡片：
   - 每列：標題（單行、超出省略）、優先度標記、到期時間。
   - 優先度：`urgent` / `high` / `normal` / `low` 各一個顏色或圖示（建議 urgent 紅、high 橘、normal 預設、low 灰）；不認得的值退回 normal 樣式，**不要丟例外**。
   - `inProgress` 加「進行中」標記（小圖示或文字）。
   - 到期時間：`dueMs` 轉本地時區；今天只顯示時間，其他日期顯示月 / 日；已過期用警示色。沒有 `dueMs` 就不顯示這一欄。
3. **空狀態**：兩種要分開 —— 「還沒收到桌面程式的資料」（沒連線過）與「沒有未完成的代辦」（收到空清單，可以放一句鼓勵的話）。
4. **更新**：清單變動時直接重繪；列數最多 50，不需要分頁，但要能捲動。
5. **本地化**：新增的 UI 字串加繁中與英文（頁面標題、空狀態兩句、優先度名稱、「進行中」、「已過期」）。代辦標題不翻譯。
6. **唯讀**：Pi 這一版只顯示，不提供在 Pi 上新增、完成或刪除（協定也沒有回傳通道）。若之後要做，需要新增 riserbotd → agent 的指令與契約，另開一份設計。

## 5. 測試

契約與 riserbotd：
- 合法的單訊框、多訊框（`seq` 0、1…，最後 `last:true`）→ 取代舊清單、UI 收到。
- `todos: []` 的 `last:true` → 清單被清空。
- 沒有 `dueMs` 的項目 → 通過；`dueMs` 為負數、`priority` 不認得、`status` 為 `"done"`、多出的欄位 → 被拒（`bad_args`），舊清單保留。
- 51 筆以上 → 被拒。
- `seq` 跳號或中途斷線 → 整批丟棄，舊清單保留。

Pi UI：
- 四種優先度、`inProgress`、有 / 沒有 `dueMs`、已過期，顯示正確。
- 50 筆、80 字全中文標題時版面不破；emoji 標題正常。
- 空狀態兩種都出現正確的文字。

整合（與桌面程式）：
- 桌面程式開啟 RiserBot 連線後，Pi 在一兩秒內出現所有未完成的代辦。
- 在桌面程式勾選完成一筆 → 約 1 秒內從 Pi 消失；新增一筆 → 出現；只改備註 / 描述 → Pi 不會收到新訊息。
- 重新連線（桌面程式重啟、Pi 重開）後清單自動回來。

## 6. 桌面端對應的程式（供對照）

| 檔案 | 做什麼 |
|---|---|
| `src/CatToolBox.Core/Riserbot/TodoPush.cs` | `TodoPushItem`、`TodoSnapshot`、`ITodoFeed` |
| `src/CatToolBox.App/ViewModels/Riserbot/TodoFeed.cs` | 讀出未完成代辦；`TodoChanged` 後 500 ms 合併重讀；內容沒變不通知 |
| `src/CatToolBox.Riserbot/TodoFrames.cs` | 切成每則 ≤ 4096 bytes 的 `todo.list`（最多 50 筆、標題 80 字） |
| `src/CatToolBox.Riserbot/TodoPusher.cs` | 連線成功或清單變動時送出，一批只屬於一條連線，訊框間隔 100 ms |
| `src/CatToolBox.App/Startup/AppHost.cs` | 註冊並啟動 `TodoFeed`、`TodoPusher` |
| `tests/CatToolBox.Riserbot.Tests/TodoPushTests.cs`、`tests/CatToolBox.App.Tests/TodoFeedTests.cs` | 訊框格式與推送行為的測試 |

## 7. 這份文件沒有涵蓋

- 桌面端沒有「是否把代辦送到 Pi」的開關，連上 RiserBot 就會送（通道未加密，見 `agent.schema.json`）。若要加開關，另行處理。
- 在 Pi 上操作代辦（見第 4 節第 6 點）。
