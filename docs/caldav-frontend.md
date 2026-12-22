# CalDAV 前端（設定頁）如何加入

日期：2026-12-22。範圍：RiserBot 頁面「日曆」分頁裡的 CalDAV 區塊（WPF，MVVM）。後端與資料模型見 [changelog](changelog.md) 同日條目。

## 檔案一覽

| 檔案 | 做什麼 |
|---|---|
| `src/CatToolBox.App/Views/Riserbot/CalendarView.xaml` | 在 Outlook 區與「同步」區之間加入 CalDAV 區塊（帳號清單 + 新增表單） |
| `src/CatToolBox.App/Views/Riserbot/CalendarView.xaml.cs` | 處理 `PasswordBox`（不能資料繫結）：按鈕或 Enter 時取出密碼交給 ViewModel |
| `src/CatToolBox.App/ViewModels/Riserbot/CalendarViewModel.cs` | 新增 `CalDavSectionViewModel`、`CalDavAccountItem`，並掛在 `CalendarViewModel.CalDav` |
| `src/CatToolBox.App/Localization/Strings.zh-TW.xaml`、`Strings.en.xaml` | 新增 `Calendar.CalDav.*` 與 `Calendar.Error.CalDav*` 字串 |

不需要改 `AppHost`：`CalendarViewModel` 從 `CalendarSyncService.Sources` 取出 `CalDavCalendarSource`（找不到時為 null，介面就是空的，單元測試因此不用改）。

## 畫面結構

```
CalDAV                                  ← 區段標題（Section 樣式）
說明文字（Note 樣式）
┌ 已新增的帳號（ItemsControl，數量不限）┐
│ SettingCard：名稱 / 帳號 · 網址   狀態  [移除] │
└────────────────────────────────────┘
新增帳號
  名稱（選填）  | TextBox
  伺服器網址    | TextBox（說明：必須是 https）
  帳號          | TextBox
  密碼          | PasswordBox
  錯誤訊息（IndianRed）
  [新增並測試連線]
```

- 全部沿用既有控制項與樣式：`c:SettingCard`、`Section`、`Note`、`{l:Tr key}` 本地化標記，視覺與 Google / Outlook 區一致。
- 帳號清單用 `ItemsControl` + `DataTemplate`，每個項目一張 `SettingCard`，所以新增幾個就顯示幾張，沒有上限。
- 文字欄位用 `UpdateSourceTrigger=PropertyChanged`，ViewModel 隨時拿到最新值。

## ViewModel

`CalendarViewModel`
- 建構時 `CalDav = new(_sync.Sources.OfType<CalDavCalendarSource>().FirstOrDefault(), sync, log)`。
- 既有的 `Refresh()`（同步完成、語言切換時會被呼叫）多呼叫 `CalDav.Refresh()`，帳號狀態因此自動更新。

`CalDavSectionViewModel`
- 屬性：`Name`、`ServerUrl`、`Username`、`Error`、`IsAdding`、`CanAdd`、`HasAccounts`，集合 `Accounts`。
- `AddAsync(password)`：呼叫 `CalDavCalendarSource.AddAccountAsync` 驗證登入並儲存；成功就清空表單、重新整理清單並立即同步；失敗把 `CalendarConnectException.Key` 轉成本地化錯誤訊息。記錄檔只寫失敗種類，不寫網址與帳號。
- `RemoveAsync(id)`：移除最後一個帳號時走 `CalendarSyncService.DisconnectAsync("caldav")`（同時清掉快取行程並通知 Pi）；還有其他帳號時只 `RemoveAccount` 後重新同步。
- `Refresh()`：依設定重建 `Accounts`；密碼失效的帳號顯示「需要重新登入」，其餘顯示「已連結：帳號」。

`CalDavAccountItem`
- 單一帳號列：`Title`、`Description`、`Status` 與 `RemoveCommand`。

## 密碼處理

`PasswordBox.Password` 不能繫結，所以由 `CalendarView.xaml.cs` 處理：

1. 按「新增並測試連線」或在密碼欄按 Enter → 讀出密碼並立刻 `Clear()` 清空輸入框。
2. 交給 `CalDavSectionViewModel.AddAsync`。
3. 若失敗，把密碼放回輸入框，使用者只需修正錯的欄位。

密碼只存在加密儲存（DPAPI），不會進 `settings.json` 或記錄檔。

## 本地化字串

兩個語系檔都加在 `Calendar.Section.Sync` 之前：

- `Calendar.CalDav.Desc / AddTitle / Name / Server / ServerHint / Username / Password / Add / Remove`
- `Calendar.Error.CalDavUrl`（網址不合法）、`CalDavLogin`（帳密錯誤）、`CalDavServer`（連不上或不是 CalDAV）、`CalDavNoCalendar`（找不到日曆）

## 新增一個欄位或錯誤時的步驟

1. 在 `CalDavSectionViewModel` 加 `[ObservableProperty]`。
2. 在 `CalendarView.xaml` 的新增表單加一張 `SettingCard`，標題用 `{l:Tr ...}`。
3. 在兩個 `Strings.*.xaml` 都加上對應 key（缺一個語系會顯示 key 本身）。
4. 錯誤情況：後端丟 `CalendarConnectException("Calendar.Error.XXX", detail)`，並在字串檔加上 `Calendar.Error.XXX`。

## 尚未驗證

- 還沒有實際開啟畫面確認版面與換行。
- 沒有對真實 Nextcloud / Synology 做過手動連線。
