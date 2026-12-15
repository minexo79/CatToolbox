# 貓貓工具箱（CatToolBox）

> English: [README.en.md](README.en.md)

放在 Windows 系統匣的個人小工具箱。

- **待辦**：手動記下客戶訊息與工作事項，可分類、標客戶來源、設優先權與截止日。
- **貼文提醒**：定時讀取 Apify 的執行結果，貼文含關鍵字時跳右上角通知。
- **序列埠監看／文字主控台**：以序列埠、TCP、UDP（監看與主控台）或 SSH（僅主控台）和裝置對話；主控台像終端機一樣，點一下就能打字。主頁有兩頁的快速前往卡片。

資料都存在自己的電腦（`Documents\CatToolBox\`）。介面為繁體中文／英文，可即時切換。

## 技術概要

| 項目 | 選擇 |
|---|---|
| 平台 | .NET 10、WPF、MVVM（CommunityToolkit.Mvvm） |
| UI | AdonisUI 1.17.1、FontAwesome.Sharp、微軟正黑體 |
| 通知／系統匣 | Windows 原生通知（WinRT）、Hardcodet.NotifyIcon.Wpf |
| 資料 | EF Core + SQLite；Apify 設定與紀錄為 JSON；Token 以 DPAPI 加密 |
| Log | Serilog（每日滾動，保留 30 天） |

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
