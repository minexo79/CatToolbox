# 貓貓工具箱（CatToolBox）

> English: [README.en.md](README.en.md)

常駐在 Windows 系統匣的小工具箱。會放很多有的沒的功能在裡面。<br>
當初只是為了整理當前的待辦事項，後來一時興起，乾脆把想做的東西整合再一起，變成一個酷東西吧(?)

資料都存在自己的電腦（`Documents\CatToolBox\`），不上雲。介面可即時切換繁體中文／英文。

## 主要特點

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="首頁"><br>
      <strong>首頁總覽</strong><br>未完成待辦、抓到的貼文與接下來要做的事，還有隻貓貓替你表達喜怒哀樂。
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
      <strong>RiserBot 天氣</strong><br>搜尋城市、選溫度單位與更新間隔，設定要在 RiserBot 顯示的天氣資訊。
    </td>
  </tr>
</table>

> 截圖來自 `--smoke` 端到端檢查（見 [VERIFY.md](VERIFY.md)），所以清單與畫面是空的或測試資料。

## 技術概要

| 項目 | 技術 | NuGet 套件 |
|---|---|---|
| 平台 | .NET 10、WPF、MVVM | CommunityToolkit.Mvvm 8.4.2、Microsoft.Extensions.Hosting 10.0.14 |
| 介面 | 深色主題、圖示、微軟正黑體 | AdonisUI 1.17.1、AdonisUI.ClassicTheme 1.17.1、FontAwesome.Sharp 6.6.0 |
| 通知／系統匣 | Windows 原生通知（WinRT） | Hardcodet.NotifyIcon.Wpf 2.0.1 |
| 資料 | EF Core + SQLite；Apify 設定與紀錄為 JSON；Token 以 DPAPI 加密 | Microsoft.EntityFrameworkCore.Sqlite 10.0.14、System.Security.Cryptography.ProtectedData 10.0.14 |
| 序列埠／SSH | 序列埠、TCP、UDP、SSH 連線 | System.IO.Ports 10.0.14、SSH.NET 2026.0.1 |
| RiserBot | 電腦狀態與音量、亮度控制 | LibreHardwareMonitorLib 0.9.6、NAudio.Wasapi 2.2.1 |
| Log | 每日滾動，保留 30 天 | Serilog.Extensions.Hosting 10.0.0、Serilog.Sinks.File 7.0.0 |
| macOS 外殼（試作） | Avalonia（Fluent，淺色／深色跟著系統）、選單列項目、透過 Swift 小程式庫使用 UserNotifications、秘密金鑰存在鑰匙圈 | Avalonia 12.2.2、Avalonia.Desktop 12.2.2、Avalonia.Themes.Fluent 12.2.2、Microsoft.Identity.Client.Extensions.Msal 4.93.0 |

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

### macOS（試作，分支 `spike/macos-avalonia`）

需求：macOS 14 以上、.NET 10 SDK、Xcode 命令列工具（`swiftc` 用來編譯通知用的小程式庫）。`dotnet test CatToolBox.slnx` 會連 WPF 的測試一起跑，所以要指定能在 macOS 跑的專案：

```bash
for p in Core Infrastructure Riserbot Riserbot.Mac App.Shared Mac; do dotnet test tests/CatToolBox.$p.Tests; done
dotnet run --project src/CatToolBox.Mac
installer/macos/build-app.sh --dmg      # publish/macos/CatToolBox.app 與 DMG
```

沒有加 `--sign "Developer ID Application: …"` 時是 ad-hoc 簽章：別台 Mac 會拒絕開啟，而且每次重新建置後，macOS 可能會再問一次通知與鑰匙圈權限。請從 `publish/macos` 或「應用程式」資料夾執行。資料放在 `~/Library/Application Support/CatToolBox/`。

## 製作安裝檔

需求：另外安裝 [NSIS 3](https://nsis.sourceforge.io/)。

```powershell
.\installer\build-installer.ps1
```

產出在 `publish\installer\`：

- `CatToolBox-Setup-<版本>.exe`：內含 .NET 執行環境（預設）
- `CatToolBox-Setup-<版本>-NoRuntime.exe`：不含執行環境，加 `-FrameworkDependent` 產生；檔案較小，目標電腦需先裝 .NET 10 Desktop Runtime (x64)

版本取自 `Directory.Build.props`，可用 `-Version x.y.z` 覆寫。

安裝在 `%LOCALAPPDATA%\Programs\CatToolBox`，不需系統管理員權限。升級直接執行新版安裝檔。解除安裝不會動 `Documents\CatToolBox\` 的資料。

## CI 與發布

[.github/workflows/ci.yml](.github/workflows/ci.yml)：推到 `main`／`master` 或發 PR 時，跑測試（警告視為錯誤、行覆蓋率至少 65%）、smoke，並把兩個安裝檔存成 build artifact。另有一個 macOS job 跑能在 macOS 跑的測試，並把 ad-hoc 簽章的 DMG 存成 build artifact（不發布）。

發布新版：推一個 `vX.Y.Z` 標籤，版本號取自標籤；GitHub Release 會附上含與不含執行環境的兩個安裝檔，以及 `SHA256SUMS.txt`。

## 使用貼文提醒

1. 開「設定」頁的「貼文提醒」區段，填 Apify Token、Task 或 Actor ID、至少一個關鍵字。改了就存。
2. 回「貼文提醒」頁按「立即檢查」。第一次只跳一則彙總通知。
3. 「啟動時自動檢查」開著時，之後每次啟動會依間隔自動檢查。系統匣選單也有「立即檢查貼文」。

通知停留幾秒就消失；漏看的貼文仍在清單裡（最多 500 筆）。

## 使用 RiserBot 的日曆與天氣

先在**設定**頁啟用 RiserBot 連線並填入主機與 Token，再到 **RiserBot** 頁的「日曆」或「天氣」分頁。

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

在天氣分頁搜尋城市並選一筆結果即可。城市搜尋使用 [Open-Meteo](https://open-meteo.com/)，不需要帳號或 API key（免費方案限非商業用途）。天氣資料由 Pi 上的 riserbotd 抓取，riserbotd 也要改用 Open-Meteo

## 從舊版升級

舊資料庫第一次開啟時會先備份到 `data\backups\`，再移除收件匣與信箱相關的表。詳見 [docs/architecture.md](docs/architecture.md) §5。

## 文件

[docs/README.md](docs/README.md) 為文件地圖；貢獻規則 [agent.md](agent.md)、驗證 [VERIFY.md](VERIFY.md)（英文）。

## 貢獻者

- 貓咪形象：Paris @ Muse
