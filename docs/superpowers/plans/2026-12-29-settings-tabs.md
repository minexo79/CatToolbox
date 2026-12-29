# 設定頁分頁 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 設定頁由單一長捲動頁改為「一般／終端機／貼文提醒／RiserBot」四個分頁。

**Architecture:** `SettingsView` 套用現有的 `PivotTabControl`，選取的分頁記在 `SettingsPageViewModel`（`MainViewModel` 持有同一個實例，所以切頁後仍保留）。不換行的行為改在共用樣式上。

**Tech Stack:** .NET 10、WPF、AdonisUI、CommunityToolkit.Mvvm、xUnit

**Spec:** `docs/superpowers/specs/2026-12-29-settings-tabs-design.md`

## Global Constraints

- 建置 0 warnings。
- UI 文字同時放在 `Strings.zh-TW.xaml` 與 `Strings.en.xaml`，不寫死。
- 沒有儲存按鈕：變更立即套用；`settings.json` 的內容與位置不變。
- 字型一律 Microsoft JhengHei；不使用固定灰色。
- 切換語言不重新載入清單。
- 文件中英文兩版在同一次修改中更新（`agent.md` 例外，只有英文）。
- 目前在 `master`：動工前先開分支 `feature/settings-tabs`。推送需擁有者同意。

## Review Focus

1. 在文字框或 Token 欄輸入後直接點另一個分頁：值要存起來（Task 2，TC-SMOKE-16）。
2. 視窗很窄或英文介面：分頁列保持一行、可捲動（Task 2，TC-SMOKE-16）。
3. 在設定頁切換語言：停在原分頁，分頁文字跟著換（Task 2，手動檢查）。
4. 分頁裡的下拉選單改值，不可讓分頁跳走（Task 1 綁定、Task 2 手動檢查）。
5. 視窗很寬：標題、分頁列、內容維持同一個左緣（Task 2，看截圖）。

---

### Task 1: 記住選取的分頁

**Files:**
- Modify: `src/CatToolBox.App/ViewModels/SettingsPageViewModel.cs`
- Test: `tests/CatToolBox.App.Tests/SettingsAndMainTests.cs`（`MainViewModelTests`）

**Interfaces:**
- Produces: `SettingsPageViewModel : ObservableObject`（`partial`），建構參數不變；`public int SelectedTab { get; set; }`（`[ObservableProperty]`，預設 `GeneralTab`）；`public const int GeneralTab = 0, TerminalsTab = 1, PostAlertsTab = 2, RiserbotTab = 3`。

- [ ] **Step 1: 寫失敗的測試**

```csharp
[Fact]
public void The_settings_page_stays_on_the_tab_it_was_left_on()
{
    Assert.Equal(SettingsPageViewModel.GeneralTab, _sut.SettingsPage.SelectedTab);

    _sut.CurrentPage = AppPage.Settings;
    _sut.SettingsPage.SelectedTab = SettingsPageViewModel.RiserbotTab;
    _sut.CurrentPage = AppPage.Home;
    _sut.CurrentPage = AppPage.Settings;

    var page = Assert.IsType<SettingsPageViewModel>(_sut.CurrentViewModel);
    Assert.Equal(SettingsPageViewModel.RiserbotTab, page.SelectedTab);
}
```

- [ ] **Step 2: 確認失敗**

Run: `dotnet test tests/CatToolBox.App.Tests --filter The_settings_page_stays_on_the_tab_it_was_left_on`
Expected: 編譯失敗，`SettingsPageViewModel` 沒有 `SelectedTab`

- [ ] **Step 3: 依 Interfaces 實作**（寫法比照 `TodoPageViewModel`；更新類別摘要註解）

- [ ] **Step 4: 確認通過**

Run: 同 Step 2
Expected: PASS

- [ ] **Step 5: Commit** — `feat: settings page remembers its selected tab`

---

### Task 2: 分頁版面、不換行的分頁列、冒煙檢查與文件

**Files:**
- Modify: `src/CatToolBox.App/Controls/AppStyles.xaml`（`PivotTabControl`）
- Modify: `src/CatToolBox.App/Views/SettingsView.xaml`
- Modify: `src/CatToolBox.App/Localization/Strings.zh-TW.xaml`、`Strings.en.xaml`
- Modify: `src/CatToolBox.App/Diagnostics/SmokeRunner.cs`
- Modify: `docs/architecture.md`／`.en.md`（約第 138 行）、`docs/test-cases.md`／`.en.md`（TC-SMOKE 表）、`docs/changelog.md`／`.en.md`、`VERIFY.md`（基準線）

**Interfaces:**
- Consumes: `SettingsPageViewModel.SelectedTab` 與四個分頁常數。
- Produces: `SettingsView` 內 `<TabControl x:Name="Tabs">`；RiserBot 主機欄位 `x:Name="RiserbotHostBox"`。

- [ ] **Step 1: 先寫冒煙檢查 TC-SMOKE-16**

在 `SmokeRunner` 新增 `private async Task CheckSettingsTabsAsync()`，在 `RunAsync` 中接在 `CheckNavigationAsync()` 之後；類別摘要的清單補上 16。切到 `AppPage.Settings`、`window.Activate()` 後檢查三項，全部成立才 `Record(true, "TC-SMOKE-16", …)`：

1. `view.Tabs.Items.Count == 4`。
2. 暫時設 `view.Tabs.Width = 200`，`UpdateLayout` 後四個 `TabItem` 的 `TranslatePoint(new Point(), view.Tabs).Y` 相同；之後設回 `double.NaN`。以英文介面檢查（檢查完還原語言）。
3. 選 `RiserbotTab` → `RiserbotHostBox.Focus()` → `Text = "smoke-host"` → 對「一般」的 `TabItem` 呼叫 `Focus()`（等同使用者點分頁；只改 `SelectedIndex` 不會移動焦點）→ `Idle()` 後 `ISettingsService` 或 RiserBot 設定存放區讀到 `smoke-host`（依 `RiserbotSettingsViewModel` 實際寫入的來源）。結束前寫回原本的主機值。

`CheckPagesRenderAsync` 中設定頁的截圖改為逐一分頁：設 `vm.SettingsPage.SelectedTab`，展開該分頁的 `SettingExpander`，在該分頁的 `ScrollViewer` 分段捲動，檔名 `settings-{general|terminals|postalerts|riserbot}[-{part}]`，結束後回到 `GeneralTab`。

- [ ] **Step 2: 建置並跑冒煙，確認失敗**

Run: `dotnet build CatToolBox.slnx`，再依 `VERIFY.md` V2 執行
Expected: 編譯失敗（`SettingsView` 尚無 `Tabs`）

- [ ] **Step 3: 共用樣式改為不換行**

`PivotTabControl` 範本中的 `TabPanel` 外包一層 `ScrollViewer`：`DockPanel.Dock="Top"`、`HorizontalScrollBarVisibility="Auto"`、`VerticalScrollBarVisibility="Disabled"`、`Focusable="False"`。`Margin="-8,0,0,12"` 與 `TabIndex="1"` 移到 `ScrollViewer`，`TabPanel` 保留 `IsItemsHost="True"`。

- [ ] **Step 4: 改寫 `SettingsView.xaml`**

- 根元素：`DockPanel Margin="32,20,32,0" MaxWidth="1024"`（維持寬視窗時整塊置中）；標題 `Nav.Settings` 停靠在上。
- `TabControl x:Name="Tabs" Style="{StaticResource PivotTabControl}" SelectedIndex="{Binding SelectedTab}"`。
- 每個 `TabItem` 內是 `ScrollViewer VerticalScrollBarVisibility="Auto"` > `StackPanel Margin="0,0,0,32"`。
- 現有卡片原封不動搬入（綁定、`x:Name`、事件不變），歸屬依設計文件的分頁表；順序維持原本相對順序。
- 終端機、RiserBot 分頁不放區段標題；註解「沒有儲存按鈕」那段保留並更新版面描述。

分頁標題鍵與字串：

| 鍵 | zh-TW | en |
|---|---|---|
| `Settings.Tab.General`（新增） | 一般 | General |
| `Settings.Tab.Terminals`（新增） | 終端機 | Terminals |
| `Nav.Apify`（沿用） | 貼文提醒 | Post alerts |
| `Nav.Riserbot`（沿用） | RiserBot | RiserBot |
| `Apify.Settings.SectionSource`（改值） | 來源 | Source |
| `Apify.Settings.SectionMatch`（改值） | 比對 | Matching |
| `Apify.Settings.SectionData`（改值） | 資料 | Data |

刪除不再使用的 `Settings.SectionTerminals`（兩個字典）。改值前用搜尋確認這些鍵沒有其他使用處。

- [ ] **Step 5: 全部驗證**

Run: `dotnet build CatToolBox.slnx`，`dotnet test CatToolBox.slnx`
Expected: 0 warnings，全部通過

Run: `VERIFY.md` V2
Expected: 最後一行 `SMOKE PASS`，含 `PASS TC-SMOKE-16`

- [ ] **Step 6: 看截圖並手動檢查**

- 開 `settings-*.png`：分頁樣式與 `riserbot-*.png` 一致，沒有遺漏的卡片。
- `todos`、`log`、`riserbot` 的截圖分頁列沒有走樣。
- 依 `VERIFY.md` V3 啟動：在「一般」切換語言仍停在原分頁；改下拉選單分頁不跳走；`Ctrl+Tab` 與方向鍵可切換且看得出焦點。
- `Ctrl+Tab` 離開正在輸入的文字框後，值有存起來。若沒有，回報並修正。

- [ ] **Step 7: 更新文件**

架構文件寫明設定頁分四個分頁、新增設定時要放進哪個分頁；測試案例表加 `TC-SMOKE-16`；變更歷史加 2026-12-29 一筆；`VERIFY.md` 基準線換成這次實際跑出的數字。

- [ ] **Step 8: Commit** — `feat: settings page split into tabs`
