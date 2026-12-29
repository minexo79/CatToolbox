# 照片整理 實作計畫

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把暫存區的照片與影片依日期歸檔，找出連拍相似與疑似糊掉的照片，經使用者確認後移到 `_待刪除`。

**Architecture:** 規則放 `Core/Photos`（純邏輯、可單元測試）；檔案、中繼資料、OpenCV、ONNX、下載與 `photos.db` 放 `Infrastructure/Photos`；頁面與設定放 App。所有搬移（歸檔、移除、復原）都走同一個有紀錄的 `MediaArchiver`。

**Tech Stack:** .NET 10、WPF（CommunityToolkit.Mvvm、AdonisUI）、EF Core + SQLite、MetadataExtractor、OpenCvSharp4（+ runtime.win）、Microsoft.ML.OnnxRuntime、xunit。

**Spec:** [docs/superpowers/specs/2026-12-29-photo-organizer-design.md](../specs/2026-12-29-photo-organizer-design.md)

## Global Constraints

- 遵守 `agent.md`：建置 0 警告；Core 不參考 WPF／EF／HTTP 實作；UI 文字兩份字典都要有 key；路徑只從 `IAppPaths` 取得；中英文文件同一次更新。
- 資料夾名稱固定：`照片`、`影片`、`_待刪除`，日期資料夾 `yyMMdd`。
- **不永久刪除任何使用者照片**。唯一可刪除的是：跨磁碟搬移且 SHA-256 相符後的來源、程式自己的 `.partial` 暫時檔。
- 資料庫：`Documents\CatToolBox\data\photos.db`（獨立 `PhotoDbContext`）；模型：`Documents\CatToolBox\models\`。
- 讀不到拍攝時間：檔案**建立**時間，標「日期不確定」。程式複製或跨磁碟搬移時保留來源的建立與修改時間。
- OpenCV 一律 `File.ReadAllBytes` + `Cv2.ImDecode`；`Cv2.ImRead` 在 Windows 讀不到中文路徑。
- 預設值：連拍間隔 2 秒、相似度 0.85、組內模糊比例 40%。
- 資料庫只存狀態代碼；切換語言不重載清單。
- 下載任何檔案（含開發時下載模型）前先問使用者。合併、推送、發版要使用者明確同意。
- 每個 Task 結束：`dotnet build CatToolBox.slnx`（0 警告）、`dotnet test CatToolBox.slnx`（全過），commit。

## Review Focus

1. 中文路徑（`照片`、使用者的中文資料夾）：分析要能讀到 → Task 9
2. 重新匯入同一張記憶卡：內容相同的留在暫存區並回報；只有部分相同（JPG 同、RAW 新）整組加序號 → Task 4
3. 大小寫與附屬檔命名混用（`IMG_1.JPG` + `img_1.cr2` + `IMG_1.CR2.xmp`）要是同一單位 → Task 2
4. 輸出／暫存資料夾不存在、拔掉、相同或互相包含：明確錯誤，什麼都不搬 → Task 7
5. 搬到一半檔案被鎖或程式被關：單位回到原狀或下次啟動續做，不留半個單位 → Task 6

---

## 階段一：歸檔（做完讓使用者試用）

### Task 1: 設定與路徑

**Files:** Create `Core/Photos/PhotoSettings.cs`；Modify `Core/Abstractions/Abstractions.cs`（`AppSettings.Photos`、`Normalize`）、`IAppPaths.cs`、`Infrastructure/AppPaths.cs`；Test `Infrastructure.Tests/AppPathsTests.cs`、`SettingsAndSourceTests.cs`

**Produces:**
- `record PhotoSettings { string StagingFolder=""; string OutputFolder=""; int BurstSeconds=2; double Similarity=0.85; int BlurRatioPercent=40; double SingleBlurThreshold=100; string PhotoExtensions; string VideoExtensions; PhotoSettings Normalize(); }`（副檔名是空白分隔字串，預設值照 spec 第 5 節；`SingleBlurThreshold` 的 100 是暫定值，Task 11 校正）
- `IAppPaths.PhotoDatabasePath`、`IAppPaths.ModelsDirectory`（`EnsureCreated` 會建立）

- [ ] 寫失敗測試：舊的 `settings.json`（沒有 `Photos`）載入後為預設值且其他設定不變；超出範圍的值被夾住（間隔 1–60、相似度 0.5–0.99、比例 1–99）；副檔名正規化成小寫、去掉 `.`；`PhotoDatabasePath` 以 `data\photos.db` 結尾
- [ ] 實作、測試通過、commit

### Task 2: 照片單位

**Files:** Create `Core/Photos/PhotoUnitBuilder.cs`；Test `Core.Tests/Photos/PhotoUnitBuilderTests.cs`

**Produces:**
- `enum MediaKind { Photo, Raw, Video, Sidecar }`（Photo = jpg/jpeg/png/tif/tiff）
- `record UnitFile(string Path, MediaKind Kind)`；`record PhotoUnit(IReadOnlyList<UnitFile> Files) { UnitFile? Jpeg; bool IsVideo; }`
- `record UnitBuildResult(IReadOnlyList<PhotoUnit> Units, IReadOnlyList<string> Unrecognized)`
- `static UnitBuildResult PhotoUnitBuilder.Build(IEnumerable<string> paths, PhotoSettings settings)`

- [ ] 寫失敗測試：
  - `[a\IMG_1.JPG, a\img_1.cr2, a\IMG_1.CR2.xmp]` → 1 個單位、3 個檔案
  - `a\IMG_1.jpg` 與 `b\IMG_1.jpg` → 2 個單位
  - `IMG_1.jpg` 與 `IMG_1.mp4` → 2 個單位；`IMG_1.xmp` 跟照片
  - `x.heic`、`y.txt`、落單的 `z.xmp` → `Unrecognized`
- [ ] 實作、測試通過、commit

### Task 3: 拍攝時間

**Files:** Create `Core/Photos/CaptureInfo.cs`、`Infrastructure/Photos/MediaDateReader.cs`；Modify `CatToolBox.Infrastructure.csproj`（`MetadataExtractor`）；Test `Infrastructure.Tests/Photos/MediaDateReaderTests.cs`

**Produces:**
- `record CaptureInfo(DateTime Local, bool Uncertain, string Camera)`
- `interface IMediaDateReader { CaptureInfo Read(PhotoUnit unit); }`

規則：有 JPG 讀 JPG，否則讀 RAW 中繼資料；`DateTimeOriginal` + `SubSecTimeOriginal`；MP4/MOV/AVI/MKV 讀容器建立時間（UTC 欄位轉當地）；任何失敗或值早於 1990 年 → 建立時間、`Uncertain=true`。`Camera` = Make + Model + 序號。

- [ ] 寫失敗測試（測試內自行產生最小的含 EXIF JPEG，不放二進位範例檔）：有 `DateTimeOriginal=2026:12:25 23:59:59`、`SubSec=50` → `Local` 毫秒 500、`Uncertain=false`；無 EXIF 的檔案 → 等於建立時間、`Uncertain=true`；損毀的檔案不丟例外
- [ ] 實作、測試通過、commit

### Task 4: 歸檔規劃

**Files:** Create `Core/Photos/ArchivePlanner.cs`；Test `Core.Tests/Photos/ArchivePlannerTests.cs`

**Produces:**
- `record PlannedMove(string Source, string Target)`
- `record ArchivePlan(IReadOnlyList<PlannedMove> Moves, bool Duplicate)`
- `static ArchivePlan ArchivePlanner.Plan(PhotoUnit unit, CaptureInfo info, string outputRoot, Func<string,bool> exists, Func<string,string,bool> sameContent)`
- `static ArchivePlan ArchivePlanner.PlanInto(PhotoUnit unit, string targetDirectory, Func<string,bool> exists, Func<string,string,bool> sameContent)`（`Plan` 與 Task 15 共用）

規則：n = 0, 1, 2…：全部目標都存在且內容相同 → `Duplicate`；全部目標都不存在 → 採用；否則 n+1。序號加在主檔名（`IMG_1_1.CR2.xmp` 保留雙副檔名）。

- [ ] 寫失敗測試：`261225\照片`／`261225\影片`；23:59:59 與隔天 00:00:00 分到兩個日期；RAW 目標被不同內容佔用 → 整組 `_1`；全部相同 → `Duplicate=true`、`Moves` 空；JPG 相同但 RAW 是新的 → 整組 `_1`
- [ ] 實作、測試通過、commit

### Task 5: photos.db

**Files:** Create `Core/Photos/PhotoEntities.cs`、`IPhotoRepository.cs`、`Infrastructure/Photos/PhotoDbContext.cs`、`PhotoRepository.cs`、`PhotoDatabaseInitializer.cs`、`Migrations`（`-c PhotoDbContext -o Photos/Migrations`）；Modify `DependencyInjection.cs`、`AppHost.PrepareAsync`、`agent.md`（migration 指令加 `-c`）、`architecture`（ER 圖）；Test `Infrastructure.Tests/Photos/PhotoRepositoryTests.cs`

**Produces:**
- `enum MoveState { Planned, Copied, Done, Undone }`、`enum BatchKind { Archive, Remove }`
- `MoveRecord { Guid Id; Guid BatchId; Guid UnitId; BatchKind Kind; string Source; string Target; MoveState State; DateTimeOffset At; }`
- `PhotoRecord { string Path; long Length; DateTimeOffset ModifiedUtc; DateTime CapturedLocal; bool DateUncertain; string Camera; byte[]? Embedding; double? Sharpness; bool Unanalyzable; PhotoMark Mark; }`；`enum PhotoMark { Keep, Delete }`
- `IPhotoRepository`：`AddMovesAsync`、`SetStateAsync`、`UnfinishedMovesAsync`、`LastBatchAsync(BatchKind)`、`MovesOfBatchAsync`、`UpsertPhotoAsync`、`PhotosAsync`、`SetMarkAsync`、`RenamePhotoAsync(oldPath, newPath)`（皆帶 `CancellationToken`）

- [ ] 寫失敗測試：全新建立；紀錄往返與狀態更新；`RenamePhotoAsync` 保留 `Mark`；待辦資料庫檔案不受影響
- [ ] 實作、產生 Migration、測試通過、commit

### Task 6: 搬移、續做、復原

**Files:** Create `Core/Photos/IMediaArchiver.cs`、`Infrastructure/Photos/MediaArchiver.cs`；Test `Infrastructure.Tests/Photos/MediaArchiverTests.cs`

**Consumes:** `PlannedMove`、`IPhotoRepository`
**Produces:**
- `record MoveOutcome(bool Success, string? ErrorKey, string? FailedPath)`
- `Task<MoveOutcome> MoveUnitAsync(Guid batchId, BatchKind kind, IReadOnlyList<PlannedMove> moves, CancellationToken ct)`
- `Task ResumeAsync(CancellationToken ct)`、`Task<IReadOnlyList<MoveOutcome>> UndoBatchAsync(Guid batchId, CancellationToken ct)`
- 建構子接受 `Func<string,string,bool> sameVolume`，讓測試能走跨磁碟路徑

流程：先寫全部紀錄 → 同磁碟 `File.Move`（不覆寫）；跨磁碟複製到 `.partial` → 比 SHA-256 → 改名 → 設回時間 → 刪來源。任一檔失敗：已移的搬回。開始整個批次前檢查跨磁碟剩餘空間（在 Task 7）。

- [ ] 寫失敗測試：兩種路徑都成功且建立時間不變；第二個檔案被獨占開啟 → 兩個檔案都在原處；目標已存在 → 失敗且不覆寫；在 `Copied` 狀態中斷後 `ResumeAsync` → 只剩目標一份；只剩 `.partial` → 清掉後重做；`UndoBatchAsync` 搬回原位，原位已有檔案時回報失敗不覆寫
- [ ] 實作、測試通過、commit

### Task 7: 掃描、匯入、歸檔流程

**Files:** Create `Core/Photos/PhotoArchiveService.cs`、`Infrastructure/Photos/StagingScanner.cs`；Test `Core.Tests/Photos/PhotoArchiveServiceTests.cs`、`Infrastructure.Tests/Photos/StagingScannerTests.cs`

**Produces:**
- `interface IStagingScanner { Task<ScanResult> ScanAsync(string folder, CancellationToken ct); Task ImportAsync(IReadOnlyList<string> paths, string stagingFolder, CancellationToken ct); }`、`record ScanResult(IReadOnlyList<string> Ready, IReadOnlyList<string> Busy)`
- `PhotoArchiveService.RunAsync(PhotoSettings, IProgress<ArchiveProgress>, CancellationToken) → ArchiveSummary(int Moved, IReadOnlyList<string> Duplicates, Unrecognized, Busy, Failed, Guid BatchId, string? ErrorKey)`

穩定判斷：可獨占開啟，且相隔 500 ms 兩次大小相同；同一單位有任一檔忙碌就整組略過。匯入是複製、保留時間、同名不覆寫（加序號）。

- [ ] 寫失敗測試：子資料夾會掃到；寫入中的檔案列 `Busy` 且同單位一起留下；資料夾未設定／不存在／相同／互相包含 → 對應 `ErrorKey`、零搬移；空間不足 → 零搬移；取消後已完成的單位保持完整；匯入後來源仍在
- [ ] 實作、測試通過、commit

### Task 8: 頁面與設定分頁

**Files:** Create `App/ViewModels/Photos/PhotosViewModel.cs`、`PhotoSettingsViewModel.cs`、`App/Views/Photos/PhotosView.xaml(.cs)`、`App/Services/IFolderPicker.cs`；Modify `AppPage`（`Photos`，接在 `Apify` 前）、`MainWindow.xaml`、`MainViewModel.cs`、`AppHost.cs`、`SettingsPageViewModel.cs`（`PhotosTab = 4`）、`SettingsView.xaml`、兩份字典、`SmokeRunner.cs`（TC-SMOKE-18 分頁數 5；新增 TC-SMOKE-21：暫存資料夾放 JPG+CR2，整理後在 `yyMMdd\照片`，復原後回到暫存區）；Test `App.Tests/PhotoViewModelTests.cs`

**Consumes:** `PhotoArchiveService`、`IStagingScanner`、`IMediaArchiver`
**Produces:** `PhotosViewModel`：`Files`、`StartCommand`、`CancelCommand`、`UndoCommand`、`ImportCommand(string[])`、`IsBusy`、`Progress`、`StatusText`

- [ ] 寫失敗測試：沒設資料夾時 `StartCommand` 顯示提示、不執行；執行中 `StartCommand` 不可用而 `CancelCommand` 可用；設定改了就存；切換語言後清單筆數與狀態不重載
- [ ] 實作（拖放用 `AllowDrop`；執行在背景執行緒）、測試通過
- [ ] 冒煙檢查（VERIFY.md V2）最後一行 `SMOKE PASS`，看過截圖兩種語言沒有截斷，commit
- [ ] **停下**：請使用者用自己的檔案（先用複本）試歸檔，並提供第 3 步的照片

---

## 階段二：分析

### Task 9: 清晰度

**Files:** Create `Infrastructure/Photos/SharpnessScorer.cs`、`Core/Photos/IImageAnalyzers.cs`；Modify csproj（`OpenCvSharp4`、`OpenCvSharp4.runtime.win`）；Test `Infrastructure.Tests/Photos/SharpnessScorerTests.cs`

**Produces:** `interface ISharpnessScorer { double? Score(string jpegPath); }`（無法解碼回 `null`）；`interface IFeatureExtractor { bool Available { get; } float[]? Extract(string jpegPath); }`（回傳 L2 正規化向量）

演算法照 spec 第 6 節步驟 3（長邊 1024、高斯 3×3、8×8 區塊、最高 10% 即 7 塊的平均）。

- [ ] 寫失敗測試（測試內用 OpenCV 產生影像）：清楚的棋盤 > 同圖模糊後的 2.5 倍；只有中央清楚、背景模糊 → 分數高於全圖模糊；中文路徑可讀；EXIF 方向 6 的圖解碼後寬高互換；非影像回 `null`
- [ ] 實作、測試通過、commit

### Task 10: 模型下載

**Files:** Create `Core/Photos/ModelSpec.cs`、`Infrastructure/Photos/ModelDownloader.cs`；Modify `PhotoSettingsViewModel`、`SettingsView.xaml`、字典；Test `Infrastructure.Tests/Photos/ModelDownloaderTests.cs`

**Produces:** `record ModelSpec(string FileName, Uri Url, string Sha256, long Bytes)`；`ModelDownloader`：`bool IsReady`、`Task<bool> DownloadAsync(IProgress<double>, CancellationToken)`

- [ ] 寫失敗測試（假 `HttpMessageHandler`）：成功後檔案存在；雜湊不符、中途取消、HTTP 錯誤 → 回 `false`、沒有任何殘留檔
- [ ] 實作、測試通過
- [ ] 問使用者後下載兩個模型版本做 Task 11；取得 `onnx-community/dinov2-small` 的 commit 與 SHA-256
- [ ] commit

### Task 11: 特徵向量與校正（需要使用者的照片）

**Files:** Create `Infrastructure/Photos/OnnxFeatureExtractor.cs`；Modify csproj（`Microsoft.ML.OnnxRuntime`）、`ModelSpec`（固定選定版本）、spec 與 `PhotoSettings` 預設值

前處理：短邊 256 → 置中裁 224 → RGB → ImageNet mean/std；取 `last_hidden_state` 的第 0 個 token。

- [ ] 實作；測試：模型不在或壞掉 → `Available=false`、不丟例外
- [ ] 一次性腳本（scratchpad，不進 git）對標好分組的照片跑兩個版本，列出同組／異組相似度分布、清晰度分數、每張耗時
- [ ] 把結果給使用者看，決定模型版本、相似度門檻、單張模糊門檻；更新程式預設值與 spec，commit

### Task 12: 分組與評級

**Files:** Create `Core/Photos/BurstGrouper.cs`；Test `Core.Tests/Photos/BurstGrouperTests.cs`

**Produces:**
- `record GroupInput(string Path, DateTime CapturedLocal, bool DateUncertain, string Camera, float[]? Embedding, double? Sharpness)`
- `record PhotoGroup(IReadOnlyList<string> Paths, string Suggested, IReadOnlySet<string> Blurry)`
- `record Grouping(IReadOnlyList<PhotoGroup> Groups, IReadOnlyList<string> BlurrySingles)`
- `static Grouping BurstGrouper.Group(IEnumerable<GroupInput>, PhotoSettings)`

- [ ] 寫失敗測試：間隔 2.0 秒同批、2.1 秒不同批；連拍鏈 0/1.5/3.0 秒同批；不同相機不同批；相似度 0.85 加入、0.84 另開；與群組**平均**向量比較；日期不確定或沒有向量的不分組，但仍做單張模糊判斷；組內低於最高分 40% 標糊；單張低於 `SingleBlurThreshold` 進 `BlurrySingles`
- [ ] 實作、測試通過、commit

### Task 13: 分析流程與快取

**Files:** Create `Core/Photos/PhotoAnalysisService.cs`；Modify `PhotosViewModel`（歸檔後接著分析）；Test `Core.Tests/Photos/PhotoAnalysisServiceTests.cs`

**Produces:** `Task<AnalysisSummary> AnalyzeAsync(IReadOnlyList<PhotoUnit> units, IProgress<ArchiveProgress>, CancellationToken)`、`Task<Grouping> RegroupAsync(PhotoSettings, CancellationToken)`

範圍：本次歸檔的照片，加上先前已分析、尚未審核完的照片。

- [ ] 寫失敗測試（假分析器）：大小與修改時間沒變就不重算；下載模型後重跑會補齊缺的向量；只有 RAW／PNG／解碼失敗 → 無法分析；取消保留已算結果；`RegroupAsync` 不呼叫分析器且 `Mark` 不變
- [ ] 實作、測試通過、commit

---

## 階段三：審核與移除

### Task 14: 審核畫面

**Files:** Create `App/ViewModels/Photos/ReviewViewModel.cs`、`App/Views/Photos/ReviewView.xaml(.cs)`、`PhotoViewerWindow.xaml(.cs)`、`App/Converters/ThumbnailConverter.cs`；Modify `PhotosView.xaml`、字典、`SmokeRunner`（TC-SMOKE-22）；Test `App.Tests/ReviewViewModelTests.cs`

**Produces:** `ReviewViewModel`：`Groups`、`Current`、`Blurry`、`MarkedCount`、`KeepSuggestedOnlyCommand`、`KeepAllCommand`、`PreviousCommand`、`NextCommand`、`ConfirmCommand`、`LoadAsync`

縮圖用 `DecodePixelWidth`、依 EXIF 轉正、`CacheOption=OnLoad`（不鎖檔）。分頁用 `PivotTabControl`。「相似 {0} 組」「第 {0} 組 / 共 {1} 組（{2} 張）」用完整格式字串。

- [ ] 寫失敗測試：預設全部 `Keep`；只留建議 → 其他 `Delete`；標記寫進資料庫，重新載入還在；檔案不見 → 標示遺失、不計入刪除數；切換語言不改標記與目前組別
- [ ] 實作、測試與冒煙通過、commit

### Task 15: 移到 _待刪除

**Files:** Create `Core/Photos/PhotoRemovalService.cs`；Modify `ReviewViewModel`（確認清單、結果、復原）、字典；Test `Core.Tests/Photos/PhotoRemovalServiceTests.cs`

**Consumes:** `ArchivePlanner.PlanInto`、`IMediaArchiver`
**Produces:** `Task<RemovalSummary> RemoveAsync(IReadOnlyList<string> markedPaths, string outputRoot, CancellationToken)`、`Task UndoLastAsync(CancellationToken)`

目的地：`<輸出>\_待刪除\yyMMdd\照片`。整個照片單位一起移；目標內容相同時也加序號（不可當重複略過，否則「移除」沒發生）。

- [ ] 寫失敗測試：JPG+RAW+XMP 一起移；一檔失敗整組留下、其他單位照常；沒按確認就零搬移；復原回原位且標記還在
- [ ] 實作、測試通過、commit

### Task 16: 收尾

**Files:** Modify `PhotosViewModel`（啟動時 `ResumeAsync`、模型缺少提示）、`README`、`docs/architecture`、`domain-knowledge`、`test-cases`、`changelog`（皆中英）、`VERIFY.md` 基準數字

- [ ] 逐項核對 spec 第 10 節錯誤處理與第 11 節驗收條件
- [ ] 手動：跨磁碟（隨身碟）歸檔中途強制結束程式，重開後檔案齊全
- [ ] 手動：下載模型（先問使用者）
- [ ] `installer\build-installer.ps1` 建出安裝檔，裝好後能分析（原生 DLL 有帶到）；記下安裝檔大小
- [ ] 建置 0 警告、測試全過、`SMOKE PASS`，commit
