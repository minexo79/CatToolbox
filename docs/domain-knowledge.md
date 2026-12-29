# 領域知識與注意事項

> English: [domain-knowledge.en.md](domain-knowledge.en.md)

## Apify
- 取「最近 N 次成功執行」的 dataset，不是只取最後一次，電腦關機期間的結果才補得回來。
- 貼文 ID 優先用 `shortCode`；沒有網址時組成 Instagram 貼文網址。
- **先全部抓完再記錄「看過」**：中途失敗若先記了，那些貼文永遠不會再通知。
- 網址來自外部資料，只開絕對的 http/https。
- Token、貼文內容不寫進紀錄（smoke 會掃描 log）。

## 儲存與安全
- 路徑一律由 `IAppPaths` 取得。`CATTOOLBOX_ROOT` 只用於測試隔離。
- SQLite 放在被 OneDrive 同步的 Documents 內可能損毀；限單機使用。
- Token 以 DPAPI CurrentUser 加密，換電腦或帳號後解不開，需重填。
- 寫檔採暫存檔後取代；損毀的檔案另存，不默默清空。

## EF Core / SQLite
- `DateTimeOffset` 存 UTC ticks；Enum 存字串，**`Priority` 例外存整數**才能正確排序。
- 軟刪除用 Query Filter；垃圾桶與依 Id 取得用 `IgnoreQueryFilters()`。
- 搜尋用 `EF.Functions.Like` 並跳脫 `%`、`_`、`\`。
- 一律 `IDbContextFactory`，每個操作一個短生命週期 context。

## WPF / .NET 10
- WPF 不支援 AOT 與裁剪（`NETSDK1168`）。
- WPF 專案的 ImplicitUsings 不含 `System.IO`。
- 關閉最後一個視窗會結束程式，所以啟動時先建立（不顯示）主視窗。
- 不能用 `OverrideMetadata` 改 `FontFamily` 預設值；用資源加在視窗上設定。
- `App.xaml` 的 `TextBlock` 樣式會套到函式庫控制項內部的文字，圖示字元一律用 FontAwesome 的 `IconBlock`（不受該樣式影響），否則顯示成方框。smoke TC-SMOKE-08 會抓。
- AdonisUI 用「層」決定底色：卡片是第 1 層，卡片要設 `LayerExtension.IncreaseLayer`，上面的控制項才會用第 2 層的顏色，不會和卡片融在一起。它只看邏輯樹的子元素，所以要設在控制項本身，不能設在 `ControlTemplate` 裡的 `Border`。
- AdonisUI 沒有 `RepeatButton` 樣式，儲存格也不會垂直置中，要自己補。
- 不要把 `AdonisWindow.Icon` 設成 null：1.17.1 會丟例外。隱藏圖示用 `IconVisibility`。
- `IMessenger`／排程事件可能在背景執行緒，ViewModel 一律經 `IUiDispatcher` 更新。

## 語系
- 用 XAML `ResourceDictionary` 而非 .resx，才能執行期切換。
- 切換語言不可重載清單（會清掉使用者正在輸入的內容）。
- Core 例外只帶 `Key`、參數與英文備援訊息。
- 通知範本仍是任一語言的預設值時跟著語言走，自訂內容不動。

## 名詞
| 名詞 | 意義 |
|---|---|
| MessageSource | 訊息來源（LINE／電話／Email／其他，可自行增刪改），僅供標示與篩選 |
| 符合列表 | 含關鍵字且未被排除字擋掉的貼文 |
| Smoke | `CatToolBox.App.exe --smoke <file>` 端到端自我檢查 |

## 照片整理
- MetadataExtractor 讀不到 MTS／M2TS，用檔案建立時間。MP4／MOV 的建立時間視為 UTC；部分相機直接寫當地時間（尚未用實際檔案驗證）。
- Windows 複製檔案會給新的建立時間；程式自己搬移或複製時會保留來源的。
- OpenCV 讀不了中文路徑：用 `File.ReadAllBytes` + `Cv2.ImDecode`。
- 清晰度取最清晰 10% 區塊，淺景深照片才不會被大片模糊背景拉低；只能在同一組內比較。
