# 貓貓工具箱（CatToolBox）

[English](README.md) | 繁體中文

常駐在 Windows 系統匣的小工具箱。當初只是為了整理待辦事項，後來一時興起，把想做的東西都整合進來，變成一個酷東西吧(?)
資料都存在自己的電腦（`Documents\CatToolBox\`），不上雲。

## 主要功能

<table width="100%">
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/home.png" alt="首頁"><br>
      <strong>首頁</strong><br>現在天氣、未完成待辦、抓到的貼文、RiserBot 狀態、功能入口，還有一隻替你表達喜怒哀樂的貓貓。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/todos.png" alt="待辦事項"><br>
      <strong>待辦事項</strong><br>分類、訊息來源、優先權與截止日，卡片或表格檢視。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/photos.png" alt="照片整理"><br>
      <strong>照片整理</strong><br>依拍攝日期歸檔，用類似修圖軟體的畫面挑連拍：E 保留、← → 換照片，不會永久刪除。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/meeting.png" alt="會議紀錄"><br>
      <strong>會議紀錄</strong><br>本機即時中英語音辨識，可接 LLM 總結，存成 Markdown。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/serial-monitor.png" alt="序列埠監看"><br>
      <strong>序列埠監看</strong><br>序列埠、TCP、UDP 收發，時間戳記、HEX、過濾、常用指令與存檔。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/text-console.png" alt="文字主控台"><br>
      <strong>文字主控台</strong><br>序列埠與 SSH 終端機，支援全螢幕程式與顏色。
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/apify.png" alt="貼文提醒"><br>
      <strong>貼文提醒</strong><br>接 Apify 爬蟲結果，貼文含關鍵字就跳通知。
    </td>
    <td width="50%" valign="top" align="center">
      <img src="docs/images/settings.png" alt="主題與語言"><br>
      <strong>主題與語言</strong><br>亮色／暗色、24 種強調色，繁體中文／简体中文／English 即時切換。
    </td>
  </tr>
</table>

另外還有 RiserBot 連動（電腦狀態、可拖曳排序的快速啟動卡片、Google／Outlook／CalDAV 日曆、韌體更新）、[Open-Meteo](https://open-meteo.com/) 天氣、懸浮按鈕與系統匣選單。

> 截圖使用示範資料。

## 安裝

到 [Releases](https://github.com/minexo79/CatToolbox/releases) 下載安裝檔，裝給目前使用者即可，不需系統管理員權限。
`-NoRuntime` 版本較小，需另外安裝 .NET 10 Desktop Runtime (x64)。

## 使用前設定

| 功能 | 第一次使用前 |
|---|---|
| 貼文提醒 | 設定 → 貼文提醒：Apify Token、Task 或 Actor ID、至少一個關鍵字。 |
| 照片整理 | 設定 → 照片整理：暫存與輸出資料夾。放入照片按「開始整理」，再到「連拍」挑選。未勾選的照片確認後移到 `_待刪除`。連拍只依拍攝時間分組。 |
| 會議紀錄 | 設定 → 會議紀錄：下載辨識模型（約 134 MB）；要自動總結再選 LLM 服務（逐字稿會傳給它）。建議戴耳機。 |
| 天氣 | 設定 → 天氣：搜尋城市即可，不需帳號（免費方案限非商業用途）。 |
| RiserBot | 設定 → RiserBot：啟用並填主機與 Token。連線與韌體更新沒有加密，請只在信任的網路使用。 |
| Google 日曆 | 建立已啟用 Calendar API 的「電腦版應用程式」OAuth 用戶端，同意畫面要**發布**，把 Client ID 與 Secret 填到 RiserBot → 日曆。 |
| Outlook | 在 Microsoft Entra 註冊應用程式（含個人帳戶、redirect `http://localhost`、`Calendars.Read`），填入 Client ID。 |

## 建置

Windows 10/11 與 [.NET 10 SDK](https://dotnet.microsoft.com/download)。

```powershell
dotnet build CatToolBox.slnx
```

```powershell
dotnet test CatToolBox.slnx
```

```powershell
dotnet run --project src/CatToolBox.App
```

安裝檔（需 [NSIS 3](https://nsis.sourceforge.io/)）：`.\installer\build-installer.ps1`。推 `vX.Y.Z` 標籤即發布。

使用 .NET 10 WPF、CommunityToolkit.Mvvm、自製的 `CatToolBox.UI`、EF Core + SQLite、SSH.NET、sherpa-onnx、OpenCvSharp；Token 以 DPAPI 加密。

更多請看[架構](docs/architecture.md)、[變更歷史](docs/changelog.md)、[貢獻規則](agent.md)、[驗證](VERIFY.md)。

## 貢獻者

- 貓咪形象：Paris @ Muse

## Star 趨勢

[![Star History Chart](https://api.star-history.com/svg?repos=minexo79/CatToolbox&type=Date)](https://star-history.com/#minexo79/CatToolbox&Date)
