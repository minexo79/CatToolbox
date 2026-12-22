# RiserBot 端要為「正在播放」加的東西

日期：2026-12-22。對象：RiserBot 的 frontend 與 backend（riserbotd）。桌面程式（CatToolbox）已完成：連線後會把電腦目前播放的媒體（Spotify、瀏覽器、播放器等 Windows 媒體工作階段）用 `media.now` 與 `media.art` 推給 riserbotd。

> 協定以契約檔（`external/contracts`）為準；契約要照本文新增。相容性：舊版 riserbotd 會回 `error{bad_type}`，桌面端忽略它、連線不中斷。
> Pi 可以用 `media.control` 控制上一首 / 播放暫停 / 下一首（見第 3a 節）。
> UI 預計改用 Slint；本文只描述資料與畫面內容，與框架無關。

## 1. 流程

```
Windows 媒體工作階段 ─▶ MediaFeed（500 ms 內合併；只有「Pi 看得到的差異」才通知）
                         │
   連線成功 或 內容變了 ─▶ MediaPusher ─▶ media.now（一則）─▶ media.art（封面，若這條連線還沒有）
                                                          │
                                              riserbotd 快取 ──▶ UI
```

- 變動才送：換歌、播放 / 暫停、封面改變、停止。**單純播放進度前進不會送**，Pi 要自己在 `playing` 時依 `positionMs` 往後計時。
- 使用者在電腦上拖曳進度條（seek）也不會送新訊息，Pi 的進度會暫時偏差，下一次換歌或暫停時校正。
- 每次重新連線都會重送目前狀態與封面。
- 沒有任何媒體在播（停止、關閉、沒有工作階段）會送 `active:false`，Pi 要清掉畫面。

## 2. `media.now`（agent → riserbotd，一則，≤ 4096 bytes）

```json
{"type":"media.now","active":true,"app":"Spotify","title":"逍遙→0","artist":"Kumachan","album":"…","playing":true,"durationMs":200000,"positionMs":5000,"artId":7}
{"type":"media.now","active":false}
```

| 欄位 | 型別 | 說明 |
|---|---|---|
| `active` | boolean | `false` 時只有 `type` 與 `active` |
| `app` | string ≤ 40，可省略 | 來源程式的簡稱（如 `Spotify`、`chrome`） |
| `title` | string 1–100 | 沒標題時為 `"-"`；原樣顯示、不翻譯 |
| `artist` / `album` | string ≤ 80，可省略 | 空的就省略 |
| `playing` | boolean | `false` = 暫停 |
| `durationMs` | integer > 0，可省略 | 直播或未知時省略 |
| `positionMs` | integer ≥ 0，可省略 | 送出當下的位置（≤ `durationMs`）；沒有 `durationMs` 時不保證有 |
| `artId` | integer，可省略 | 這首歌封面的編號；省略 = 沒有封面。同一張封面編號相同 |

字串都是原始 UTF-8、不含 `\u` 跳脫（與 `calendar.events` 相同），沒有控制字元。

## 3. `media.art`（agent → riserbotd，封面，多則）

```json
{"type":"media.art","artId":7,"seq":0,"last":false,"data":"<base64>"}
```

- 封面是 **JPEG，最長邊 ≤ 96 px，≤ 16 KB**，切成每則最多 2700 bytes 原始資料（base64 後 ≤ 3600 字元）。
- `data` 依 `seq`（從 0、每則 +1）串接後再 base64 解碼，就是一個完整的 JPEG；`last:true` 到齊才生效。
- `media.now` 一定**先於**同 `artId` 的 `media.art`：先顯示文字，封面到齊再換上。
- 同一條連線上，`artId` 沒變就不會重送（暫停 / 繼續只送 `media.now`）。`seq` 跳號、斷線 → 整批丟棄，沿用舊封面或無封面。
- 收到 `media.now` 的 `artId` 與目前快取的封面不同、而封面尚未到齊時，不要顯示上一首的封面（顯示預設圖）。

## 3a. `media.control`（riserbotd → agent）

```json
{"type":"media.control","action":"playPause"}
```

`action` 只有 `"playPause"`、`"next"`、`"previous"`；其他值桌面端忽略並記日誌。作用在 Windows 目前的媒體工作階段。沒有回覆訊息，結果由下一則 `media.now` 反映。

## 4. 契約（`external/contracts`）要改

1. `agent.schema.json`：在 `oneOf` 新增 `media.now`、`media.art`（`additionalProperties: false`；`active:false` 的 `media.now` 只允許 `type`、`active`）。
2. 新增 `media.schema.json`：riserbotd → UI 的整份狀態（`active`、`app`、`title`、`artist`、`album`、`playing`、`durationMs`、`positionMs`、`artUrl` 或內嵌 `art`（base64 JPEG），風格參考 `calendar.schema.json`）。
3. 兩個 README 的表格各加一列（Used by：frontend、backend、desktop）。

## 5. riserbotd

1. 驗證 `media.now`；不合法 → 回 `bad_args`、保留舊狀態。`active:false` → 清空快取。
2. 組 `media.art`（依 `artId` 與 `seq`）；`artId` 變了就丟掉舊的半成品。到齊後把 JPEG 存在記憶體（≤ 16 KB），推給 UI。
3. UI 連線時給出最後的狀態（日曆快照之後、`sync.done` 之前）。agent 斷線：保留最後一份，但**不要再往前走進度**，並顯示為暫停或標示過期。
4. 一份快取就夠，不需要歷史。重新開機不必保留。

## 6. Pi UI 要顯示的

- 封面（96 px 以內，置中裁切成方形；沒有封面用預設圖）、曲名（單行省略）、歌手與專輯、來源 App 名稱。
- 播放 / 暫停圖示；進度條與 `mm:ss / mm:ss`（有 `durationMs` 才顯示；`playing` 時每秒自己前進，到結尾停住）。
- 空狀態兩種分開：「還沒收到桌面程式的資料」與「目前沒有播放」（`active:false`）。
- 字串要有繁中與英文（頁面標題、兩種空狀態、「播放中」「已暫停」）。曲名、歌手、專輯不翻譯。
- 上一首 / 播放暫停 / 下一首按鈕送 `media.control`；`active:false` 時停用。

## 7. 測試

- 單則 `media.now`；`active:false`；沒有 `durationMs`、沒有 `artId`；`title` 為 `"-"`。
- 封面多則依序到齊 → 顯示；`seq` 跳號、中途斷線 → 丟棄；`artId` 中途改變 → 丟棄舊的。
- 暫停 → 進度停止；繼續 → 從 `positionMs` 起算（桌面端已把播放器上次更新到現在的時間補進去）。
- 整合：開 Spotify 播歌，Pi 在一兩秒內出現曲名與封面；切歌、暫停、關閉 Spotify 都能在約 1 秒內反映；重新連線後自動回來。

## 8. 桌面端對應的程式

| 檔案 | 做什麼 |
|---|---|
| `src/CatToolBox.Core/Riserbot/MediaPush.cs` | `MediaNow`、`MediaSnapshot`、`IMediaSource`、`IMediaFeed` |
| `src/CatToolBox.App/Services/WindowsMediaSource.cs` | 讀 Windows 媒體工作階段；封面縮成 ≤ 96 px 的 JPEG |
| `src/CatToolBox.Riserbot/MediaFeed.cs` | 500 ms 合併；只有顯示內容變了才通知（進度不算） |
| `src/CatToolBox.Riserbot/MediaFrames.cs` | 組 `media.now` 與切 `media.art` |
| `src/CatToolBox.Riserbot/MediaPusher.cs` | 連線成功或變動時送出；封面每條連線只送一次 |
| `src/CatToolBox.App/Startup/AppHost.cs` | 註冊並啟動 |
| `tests/CatToolBox.Riserbot.Tests/MediaPushTests.cs`、`tests/CatToolBox.App.Tests/WindowsMediaSourceTests.cs` | 測試 |

## 9. 沒有涵蓋

- 桌面端沒有「是否把正在播放送到 Pi」的開關，連上 RiserBot 就會送（通道未加密；曲名也算個人資訊）。要加開關另行處理。
- 在 Pi 上拖曳進度（seek）。
- Slint 改寫本身（在 RiserBot 倉庫另開專案）。
