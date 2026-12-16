# 貓貓工具箱（CatToolBox）

> English: [README.en.md](README.en.md)

常駐在 Windows 系統匣的小工具箱。起因很單純：客戶訊息散在各處、社團貼文要自己刷、
手邊的開發板又要另開終端機軟體。與其開三個程式，不如收進一個視窗。

資料都存在自己的電腦（`Documents\CatToolBox\`），不上雲。介面可即時切換繁體中文／英文。

## 主要特點

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="首頁"><br>
      <strong>首頁總覽</strong><br>未完成待辦、抓到的貼文與接下來要做的事，一眼看完，還有隻貓貓替你表達喜怒哀樂。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/todos.png" alt="待辦事項"><br>
      <strong>待辦事項</strong><br>記客戶訊息與工作事項，可分類、標訊息來源、寫備註、設優先權與截止日。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/apify.png" alt="貼文提醒"><br>
      <strong>貼文提醒（Apify）</strong><br>接自己的 Apify，貼文含關鍵字就跳 Windows 通知。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/riserbot.png" alt="RiserBot"><br>
      <strong>RiserBot</strong><br>連到 Pi，回報這台電腦狀態並接受音量、亮度、電源等指令。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/serial-monitor.png" alt="序列埠監看"><br>
      <strong>序列埠監看</strong><br>序列埠、TCP、UDP 收發，有時間戳記、HEX、過濾與存檔。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/text-console.png" alt="終端機連線"><br>
      <strong>終端機連線</strong><br>點一下就能打字的終端機，支援序列埠與 SSH。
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

產出 `publish\installer\CatToolBox-Setup-<版本>.exe`。版本取自 `Directory.Build.props`，可用 `-Version x.y.z` 覆寫。預設內含 .NET 執行環境；加 `-FrameworkDependent` 可縮小安裝檔，但目標電腦需先裝 .NET 10 Desktop Runtime。

安裝在 `%LOCALAPPDATA%\Programs\CatToolBox`，不需系統管理員權限。升級直接執行新版安裝檔。解除安裝不會動 `Documents\CatToolBox\` 的資料。

## CI 與發布

[.github/workflows/ci.yml](.github/workflows/ci.yml)：推到 `main`／`master` 或發 PR 時，跑測試（警告視為錯誤、行覆蓋率至少 65%）、smoke，並把安裝檔存成 build artifact。

發布新版：推一個 `vX.Y.Z` 標籤，版本號取自標籤；GitHub Release 會附上安裝檔、免安裝 zip 與 `SHA256SUMS.txt`。

## 使用貼文提醒

1. 開「設定」頁的「貼文提醒」區段，填 Apify Token、Task 或 Actor ID、至少一個關鍵字。改了就存。
2. 回「貼文提醒」頁按「立即檢查」。第一次只跳一則彙總通知。
3. 「啟動時自動檢查」開著時，之後每次啟動會依間隔自動檢查。系統匣選單也有「立即檢查貼文」。

通知停留幾秒就消失；漏看的貼文仍在清單裡（最多 500 筆）。

## 從舊版升級

舊資料庫第一次開啟時會先備份到 `data\backups\`，再移除收件匣與信箱相關的表。詳見 [docs/architecture.md](docs/architecture.md) §5。

## 文件

[docs/README.md](docs/README.md) 為文件地圖；貢獻規則 [agent.md](agent.md)、驗證 [VERIFY.md](VERIFY.md)（英文）。

## 貢獻者

- 貓咪形象：Paris @ Muse
