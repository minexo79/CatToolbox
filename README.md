# 貓貓工具箱（CatToolBox）

> English: [README.en.md](README.en.md)

常駐在 Windows 系統匣的小工具箱。會放很多有的沒的功能在裡面。<br>
當初只是為了整理當前的待辦事項，後來一時興起，乾脆把想做的東西整合再一起，變成一個酷東西吧(?)

資料都存在自己的電腦（`Documents\CatToolBox\`），不上雲。介面可即時切換繁體中文／簡體中文／英文，亮色與暗色主題、24 種強調色。

## 主要特點

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="首頁"><br>
      <strong>首頁總覽</strong><br>現在天氣、未完成待辦、抓到的貼文與 RiserBot 狀態，接下來要做的事與功能入口，右下角還有隻貓貓替你表達喜怒哀樂。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/todos.png" alt="待辦事項"><br>
      <strong>待辦事項</strong><br>可以檢視待辦訊息與，可以分類、標註訊息來源、還可設定優先權與截止日。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/apify.png" alt="貼文提醒"><br>
      <strong>貼文提醒（Apify）</strong><br>接 Apify 的爬蟲資訊，若貼文含你想要的關鍵字就可以跳出通知。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/riserbot.png" alt="RiserBot"><br>
      <strong>RiserBot</strong><br>連到 Riserbot 桌面端與之同步。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/serial-monitor.png" alt="序列埠監看"><br>
      <strong>序列埠監看</strong><br>序列埠、TCP、UDP 收發，有時間戳記、HEX、過濾與存檔。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/text-console.png" alt="終端機連線"><br>
      <strong>終端機連線</strong><br>支援序列埠與 SSH 功能。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/calendar.png" alt="RiserBot 日曆"><br>
      <strong>RiserBot 日曆</strong><br>連結 Google 日曆與 Outlook（唯讀），把行程同步到 RiserBot 顯示。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/weather.png" alt="RiserBot 天氣"><br>
      <strong>天氣</strong><br>在「設定 → 天氣」搜尋城市、選溫度單位與更新間隔；首頁顯示，RiserBot 也用同一份設定。
    </td>
  </tr>
</table>

> 截圖來自 `--smoke` 端到端檢查（見 [VERIFY.md](VERIFY.md)），所以清單與畫面是空的或測試資料。

## 技術概要

| 項目 | 技術 | NuGet 套件 |
|---|---|---|
| 平台 | .NET 10、WPF、MVVM | CommunityToolkit.Mvvm 8.4.2、Microsoft.Extensions.Hosting 10.0.14 |
| 介面 | 亮／暗主題、換色、微軟正黑體（簡中用微軟雅黑） | 自製的 `CatToolBox.UI`（WPF 控制項樣式）、FontAwesome.Sharp 6.6.0 |
| 通知／系統匣 | Windows 原生通知（WinRT） | Hardcodet.NotifyIcon.Wpf 2.0.1 |
| 資料 | EF Core + SQLite；Apify 設定與紀錄為 JSON；Token 以 DPAPI 加密 | Microsoft.EntityFrameworkCore.Sqlite 10.0.14、System.Security.Cryptography.ProtectedData 10.0.14 |
| 序列埠／SSH | 序列埠、TCP、UDP、SSH 連線 | System.IO.Ports 10.0.14、SSH.NET 2026.0.1 |
| RiserBot | 電腦狀態與音量、亮度控制 | LibreHardwareMonitorLib 0.9.6、NAudio.Wasapi 2.2.1 |
| 會議紀錄 | 本機即時語音辨識（中英）、LLM 總結 | org.k2fsa.sherpa.onnx 2.0.4、NAudio.Wasapi 2.2.1、SharpZipLib 1.4.2 |
| 照片整理 | 讀拍攝時間、清晰度計算 | MetadataExtractor 2.10.0、OpenCvSharp4 4.14.0.20261127 |
| Log | 每日滾動，保留 30 天 | Serilog.Extensions.Hosting 10.0.0、Serilog.Sinks.File 7.0.0 |

## 建置與執行

需求：Windows 10/11、[.NET 10 SDK](https://dotnet.microsoft.com/download)。

```powershell
dotnet build CatToolBox.slnx
```

```powershell
dotnet test CatToolBox.slnx
```

```powershell
dotnet run --project src/CatToolBox.App
```

端到端檢查（拋棄式資料夾、假的 Apify，不連網、不碰 Documents）見 [VERIFY.md](VERIFY.md)。

## 製作安裝檔

需求：另外安裝 [NSIS 3](https://nsis.sourceforge.io/)。

```powershell
.\installer\build-installer.ps1
```

產出在 `publish\installer\`：

- `CatToolBox-Setup-<版本>.exe`：內含 .NET 執行環境（預設）
- `CatToolBox-Setup-<版本>-NoRuntime.exe`：不含執行環境，加 `-FrameworkDependent` 產生；檔案較小，目標電腦需先裝 .NET 10 Desktop Runtime (x64)

版本取自 `Directory.Build.props`，可用 `-Version x.y.z` 覆寫。

安裝在 `%LOCALAPPDATA%\Programs\CatToolBox`，不需系統管理員權限。升級直接執行新版安裝檔；程式正在執行時，安裝程式會詢問後自動關閉它。解除安裝不會動 `Documents\CatToolBox\` 的資料。

## CI 與發布

[.github/workflows/ci.yml](.github/workflows/ci.yml)：推到 `main`／`master` 或發 PR 時，跑測試（警告視為錯誤、行覆蓋率至少 65%）、smoke，並把兩個安裝檔存成 build artifact。

發布新版：推一個 `vX.Y.Z` 標籤，版本號取自標籤；GitHub Release 會附上含與不含執行環境的兩個安裝檔，以及 `SHA256SUMS.txt`。

## 使用貼文提醒

1. 開「設定」頁的「貼文提醒」區段，填 Apify Token、Task 或 Actor ID、至少一個關鍵字。改了就存。
2. 回「貼文提醒」頁按「立即檢查」。第一次只跳一則彙總通知。
3. 「啟動時自動檢查」開著時，之後每次啟動會依間隔自動檢查。系統匣選單也有「立即檢查貼文」。

通知停留幾秒就消失；漏看的貼文仍在清單裡（最多 500 筆）。

## 使用照片整理

1. 到「設定 → 照片整理」選暫存資料夾與輸出資料夾（兩者不可相同或互相包含）。
2. 把照片、影片放進暫存資料夾，或拖進「照片整理」頁（會複製進暫存區，原檔不動），按「開始整理」。檔案依拍攝日期搬到 `yyMMdd\照片`、`yyMMdd\影片`，同名的 JPG、RAW、XMP 一起走。
3. 到「連拍」分頁挑選。所有連拍照片排在下方縮圖列，建議保留的那張在各組最前面（點縮圖換大圖，按大圖看原尺寸、拖曳移動，確認有沒有糊；按 E 保留，← → 換照片）。**勾選要留下的照片**，沒勾的都會列為待刪除，**一組連拍一張都沒勾就會整組移走**；不在連拍組的照片與影片不受影響。也可以按工具列的「只留建議」一次完成。按「移到待刪除」看過清單並確認後，才移到輸出資料夾的 `_待刪除`。**程式不會永久刪除任何檔案**，要自己清空那個資料夾。
4. 兩個步驟都可以復原（「復原上次整理」、「復原上次移除」）。

限制：連拍只依拍攝時間分組（同一台相機、相鄰 2 秒內），不比對畫面；「疑似糊」的 40% 門檻尚未用實際照片驗證；沒有拍攝時間的檔案用檔案建立時間（用檔案總管複製會讓建立時間變成複製當天）。

## 使用 RiserBot 的日曆與天氣

先在**設定**頁啟用 RiserBot 連線並填入主機與 Token，再到 **RiserBot** 頁的「日曆」分頁，天氣則在**設定 → 天氣**。

**Google 日曆**

1. [Google Cloud Console](https://console.cloud.google.com/)：建立專案，啟用 Google Calendar API
2. OAuth 同意畫面選「外部」並**發布為正式版**（測試狀態的登入 7 天就會過期）
3. 建立「電腦版應用程式」類型的 OAuth 用戶端，取得 Client ID 與 Client Secret
4. 填入日曆分頁的兩個欄位，按「連結」並在瀏覽器完成登入

**Outlook**

1. [Microsoft Entra](https://entra.microsoft.com/)：應用程式註冊，帳戶類型要包含個人 Microsoft 帳戶
2. 新增平台「行動與桌面應用程式」，redirect URI 填 `http://localhost`
3. API 權限加入委派權限 `Calendars.Read`
4. 把 Application (client) ID 填入日曆分頁，按「連結」

**天氣**

在「設定 → 天氣」搜尋城市並選一筆結果即可，不啟用 RiserBot 也能用（首頁會顯示現在天氣）。設定由這台電腦保存，RiserBot 不在線上時改的內容會在連上後補送。城市搜尋使用 [Open-Meteo](https://open-meteo.com/)，不需要帳號或 API key（免費方案限非商業用途）。天氣資料由 Pi 上的 riserbotd 抓取，riserbotd 也要改用 Open-Meteo

## 使用 RiserBot 的韌體更新

前提：Pi 上的 swupdate 以網頁伺服器模式執行（預設埠 8080）。先在**設定**頁填好 RiserBot 主機（更新服務埠預設 8080），再到 **RiserBot** 頁的「韌體更新」分頁，選 `.swu` 檔、按「開始更新」並確認。上傳與安裝各有一條進度條；完成後裝置會自己重新啟動。這個通道沒有加密也沒有認證，請只在信任的網路使用，安裝期間不要關閉裝置電源。

## 使用會議紀錄

1. 到「設定 → 會議紀錄」下載辨識模型（約 134 MB，放在 `Documents\CatToolBox\models\`）。
2. 要自動總結的話，選一個 LLM 服務（Gemini、Groq、OpenRouter、Ollama、OpenAI、Claude 或自訂的 OpenAI 相容端點），填 API Key 與模型；不選就只記逐字稿。
3. 在「會議紀錄」頁按「開始」，或從系統匣（與懸浮按鈕）選單開始；按「停止」後存成 `Documents\CatToolBox\meetings\` 裡的 Markdown 檔。

麥克風記為「我」，電腦播放的聲音記為「其他人」，建議戴耳機。辨識在本機進行；使用雲端服務時，逐字稿會傳給該服務。

## 從舊版升級

舊資料庫第一次開啟時會先備份到 `data\backups\`，再移除收件匣與信箱相關的表。詳見 [docs/architecture.md](docs/architecture.md) §5。

## 文件

[docs/README.md](docs/README.md) 為文件地圖；貢獻規則 [agent.md](agent.md)、驗證 [VERIFY.md](VERIFY.md)（英文）。

## 貢獻者

- 貓咪形象：Paris @ Muse
