# CatToolBox.UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 用自己的 `CatToolBox.UI` 取代 AdonisUI，加入亮暗主題、24 色換色、Dashboard 首頁（含現在天氣）與簡體中文。

**Architecture:** 新的 WPF 類別庫提供主題權杖、控制項樣式、視窗與對話框，主程式與 MeetingLab 參考它。顏色全部以 `DynamicResource` 取用，換主題就是換一份色票字典。天氣設定存進 `AppSettings`，由電腦保管並照舊上傳 RiserBot；首頁向 Open-Meteo 查現況。

**Tech Stack:** .NET 10、WPF、CommunityToolkit.Mvvm 8.4.2、FontAwesome.Sharp 6.6.0、xunit 2.9.3

**Spec:** `docs/superpowers/specs/2027-01-01-ui-library-design.md`

## Global Constraints

- TargetFramework `net10.0-windows10.0.19041.0`；`Nullable`、`ImplicitUsings` 開啟。
- `CatToolBox.UI` 不得參考 `CatToolBox.App`、`Core`、`Infrastructure`、`Riserbot`；只可參考 FontAwesome.Sharp。不發佈 NuGet。
- 不改 `external/contracts` 與 RiserBot（Pi 端）；上傳 `/api/config` 的 `weather.*` 內容不變。
- 側欄頁面與順序不變。各頁功能與資料流程不變。首頁不新增統計或圖表。
- 終端機與序列埠畫面在兩種主題都維持深色。
- 主題預設「跟隨系統」；強調色預設 `blue`（`#0D6EFD`）。強調色對背景對比至少 3:1。
- 所有介面文字走 `{l:Tr Key}`，三份語系檔（`zh-TW`、`en`、`zh-CN`）鍵值一致。
- 建置不得增加警告。

## Review Focus

- 改地點時舊的天氣查詢還沒回來：舊結果要丟掉（Task 8）。
- 改地點後 Open-Meteo 失敗：不可把舊城市的數值標成「非最新」顯示（Task 8）。
- 從 Pi 匯入時使用者已經自己填了地點：不可覆蓋（Task 7）。
- `settings.json` 沒有新欄位，或 `AccentColor` 是 `null`、亂填：回到預設，程式照常啟動（Task 5）。
- 用一種語言存的會議紀錄，切到簡中後仍能開啟（Task 6）。

## 驗證指令

- 建置：`dotnet build CatToolBox.slnx`
- 測試：`dotnet test CatToolBox.slnx`
- Smoke：`dotnet run --project src/CatToolBox.App -- --smoke <結果檔完整路徑>`，結束代碼 0 且結果檔全部通過。

---

### Task 0: 整理起點

- [ ] **Step 1:** `git status`。目前分支 `merge/meeting-and-photos` 有照片整理的未提交修改（含新檔 `LocalizedText.cs`、刪除 `HiddenUnlessConverter.cs`）。**向使用者確認後**跑測試並提交；不確認就不要動。
- [ ] **Step 2:** 從提交後的狀態開新分支 `feat/ui-library`。
- [ ] **Step 3:** 跑一次建置、測試、Smoke，記下警告數與結果，作為之後的基準。提交規格與本計畫。

---

### Task 1: 函式庫骨架、色票與主題管理

**Files:**
- Create: `src/CatToolBox.UI/CatToolBox.UI.csproj`、`Theming/UiTheme.cs`、`Theming/AccentPalette.cs`、`Theming/ColorContrast.cs`、`Theming/ThemeManager.cs`（皆在 `src/CatToolBox.UI/` 下）
- Modify: `CatToolBox.slnx`、`src/CatToolBox.App/CatToolBox.App.csproj`（加 ProjectReference）
- Test: `tests/CatToolBox.App.Tests/Ui/ThemeTests.cs`

**Interfaces (Produces，namespace `CatToolBox.UI.Theming`):**

```csharp
public enum UiTheme { Light, Dark }
public sealed record AccentColor(string Key, string Hex);
public static class AccentPalette { IReadOnlyList<AccentColor> All; const string DefaultKey = "blue"; AccentColor Find(string? key); }
public static class ColorContrast { double Ratio(Color a, Color b); Color EnsureContrast(Color color, Color background, double minimum = 3.0); Color TextOn(Color fill); }
public static class ThemeManager {
    UiTheme Current; string AccentKey;
    ResourceDictionary BuildPalette(UiTheme theme, string? accentKey);
    void Apply(Application app, UiTheme theme, string? accentKey);   // 換掉上一份色票字典
    UiTheme SystemTheme();   // HKCU ...\Themes\Personalize\AppsUseLightTheme，讀不到回 Light
    event EventHandler? Changed;
}
```

色票鍵（`SolidColorBrush`，字首 `Ui.Brush.`）：`Background`、`Surface`、`SurfaceAlt`、`Sidebar`、`Border`、`Text`、`TextMuted`、`Accent`、`AccentHover`、`AccentSubtle`、`OnAccent`、`Success`、`Warning`、`Danger`、`DataSurface`、`Terminal`、`TerminalText`。

24 色（Key → Hex，依此順序）：`golden-brown #B8905A`、`dark-brown #5A3A28`、`black #222222`、`brown #8B5A2B`、`dark-green #0B6B3A`、`green #1FA34A`、`yellow-green #8CC63F`、`ultramarine #1F3F99`、`blue #0D6EFD`、`sky-blue #1E9BD7`、`aqua #7FD0E6`、`grey #9AA0A6`、`white #F4F4F4`、`pink #F28AB2`、`peach #F7C9A0`、`yellow #FFD51E`、`marigold #F9AE1B`、`orange #F57C1F`、`vermilion #E8491D`、`red #D7182A`、`magenta #C4186C`、`purple #7B2D8E`、`violet #4B3A9B`、`indigo #1B2A5B`。

- [ ] **Step 1: 寫失敗的測試**

```csharp
[Fact] public void Palette_has_24_unique_keys()
{ Assert.Equal(24, AccentPalette.All.Select(a => a.Key).Distinct().Count()); }

[Theory] [InlineData(null)] [InlineData("")] [InlineData("nope")]
public void Unknown_accent_falls_back_to_blue(string? key) => Assert.Equal("blue", AccentPalette.Find(key).Key);

[Fact] public void Every_accent_is_readable_in_both_themes()
{
    foreach (var theme in new[] { UiTheme.Light, UiTheme.Dark })
    foreach (var a in AccentPalette.All)
    {
        var p = ThemeManager.BuildPalette(theme, a.Key);
        Color C(string k) => ((SolidColorBrush)p["Ui.Brush." + k]).Color;
        Assert.True(ColorContrast.Ratio(C("Accent"), C("Background")) >= 3.0, $"{theme} {a.Key}");
        Assert.True(ColorContrast.Ratio(C("Accent"), C("Surface")) >= 3.0, $"{theme} {a.Key} surface");
        Assert.True(ColorContrast.Ratio(C("OnAccent"), C("Accent")) >= 4.5, $"{theme} {a.Key} text");
    }
}

[Fact] public void Terminal_stays_dark_in_both_themes()
{ /* BuildPalette(Light)["Ui.Brush.Terminal"] 與 Dark 的顏色相同 */ }
```

- [ ] **Step 2:** `dotnet test tests/CatToolBox.App.Tests --filter ThemeTests`，預期因型別不存在而失敗。
- [ ] **Step 3:** 實作。`EnsureContrast` 用 HSL 明度往遠離背景的方向每次調 2%，直到達標；`TextOn` 取黑白中對比較高者。中性色採 Bootstrap 5.3 亮暗兩組值。
- [ ] **Step 4:** 測試通過，建置通過。
- [ ] **Step 5:** 提交 `feat(ui): CatToolBox.UI project with themes and accent palette`。

---

### Task 2: 控制項樣式與元件

**Files:**
- Create: `src/CatToolBox.UI/Themes/Controls.xaml`（只做合併）與 `Themes/Controls/*.xaml`（每類控制項一檔）、`Watermark.cs`
- Create: `src/CatToolBox.UI/Controls/{CommandButton.cs,SettingCard.cs,NumberBox.xaml(.cs),Spinner.xaml(.cs)}` 與 `Themes/Controls/SettingCards.xaml`（從 App 的同名檔案改寫；App 的原檔在 Task 4 刪除）
- Test: `tests/CatToolBox.App.Tests/Ui/StyleTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `Ui.Brush.*`。
- Produces:
  - 單一入口 `pack://application:,,,/CatToolBox.UI;component/Themes/Controls.xaml`。
  - 隱含樣式：Button、ToggleButton、RepeatButton、TextBlock、TextBox、PasswordBox、ComboBox(Item)、CheckBox、RadioButton、ListBox(Item)、DataGrid（含 Row/Cell/ColumnHeader）、TabControl、TabItem、ScrollViewer/ScrollBar、ContextMenu、MenuItem、Separator、ToolTip、ProgressBar、Slider、Expander、DatePicker、Calendar。
  - 具名樣式：`Ui.Button.Primary`、`Ui.Button.Outline`、`Ui.Button.Danger`、`Ui.Button.Toolbar`、`Ui.ToggleButton.Toolbar`、`Ui.ToggleSwitch`、`Ui.Card`（Border）、`Ui.Badge`（Border）、`Ui.Alert`（Border）、`Ui.PivotTabControl`、`Ui.ReadingTextBox`。
  - 附加屬性 `CatToolBox.UI.Watermark.Text`（TextBox、PasswordBox）。

樣式規格：圓角 6（卡片 8）、1px `Border`、扁平、鍵盤焦點 2px `Accent` 外框、滑過只換底色、停用 `Opacity=0.5`。

- [ ] **Step 1: 寫失敗的測試**（STA 執行緒載入字典）：`All_named_styles_exist`（上列每個具名鍵都在字典裡）、`Implicit_styles_cover_used_controls`（上列每個型別都有隱含樣式）。
- [ ] **Step 2:** `--filter StyleTests`，預期失敗。
- [ ] **Step 3:** 實作樣式與元件；元件的公開屬性與現有 App 版本相同（`CommandButton.Icon/Label`、`SettingCard.Icon/Title/Description`、`NumberBox.Value/Minimum/Maximum`）。
- [ ] **Step 4:** 測試與建置通過。
- [ ] **Step 5:** 提交 `feat(ui): control styles and components`。

---

### Task 3: 視窗與訊息對話框

**Files:**
- Create: `src/CatToolBox.UI/Windows/{UiWindow.cs,UiMessageBox.cs,MessageWindow.xaml(.cs)}`、`Themes/Controls/Window.xaml`
- Test: `tests/CatToolBox.App.Tests/Ui/DialogTests.cs`

**Interfaces (Produces，namespace `CatToolBox.UI.Windows`):**

```csharp
public class UiWindow : Window   // WindowChrome 自訂標題列：標題、最小化、最大化/還原、關閉
public enum UiMessageKind { Question, Warning }
public static class UiMessageBox {
    bool Confirm(Window? owner, string title, string message, string yesText, string noText, UiMessageKind kind, bool defaultYes);
}
```

- [ ] **Step 1: 寫失敗的測試**：建立 `MessageWindow`（不 Show），`defaultYes=false` 時 `NoButton.IsDefault` 為真、`YesButton.IsDefault` 為假；`NoButton.IsCancel` 永遠為真（Esc 等於否）。
- [ ] **Step 2:** `--filter DialogTests`，預期失敗。
- [ ] **Step 3:** 實作。最大化時要補 `SystemParameters.WindowResizeBorderThickness`，避免內容超出螢幕；不可調整大小的視窗不顯示最大化鈕。
- [ ] **Step 4:** 測試與建置通過。
- [ ] **Step 5:** 提交 `feat(ui): window chrome and message dialog`。

---

### Task 4: 主程式與 MeetingLab 換掉 AdonisUI

兩者一起做：MeetingLab 連結了 App 的樣式檔。

**Files:**
- Modify: 兩個專案的 `.csproj`（移除 `AdonisUI`、`AdonisUI.ClassicTheme`；MeetingLab 加 `CatToolBox.UI` 參考並移除已搬走的連結檔）、`App.xaml`、`MeetingLab/Theme.xaml`、`MeetingLab/MainWindow.xaml(.cs)`
- Modify: `grep -rln -i adonis src` 列出的每個 `.xaml`、`.cs`
- Modify: `Services/WpfSwUpdateDialogs.cs`、`Terminals/MessageBoxHostKeyPrompt.cs`（改用 `UiMessageBox.Confirm`；按鈕文字用新鍵 `Common.Yes`、`Common.No`；預設鈕維持現有行為）
- Modify: `ViewModels/AboutViewModel.cs`（移除 AdonisUI 一列）、`Diagnostics/SmokeRunner.cs`
- Delete: App 內已搬到函式庫的 `Controls/{CommandButton.cs,SettingCard.cs,SettingCards.xaml,NumberBox.*,Spinner.*}`
- Keep: `Controls/AppStyles.xaml` 只留 `NavItemStyle`（改用 `Ui.Brush.*`）

**Interfaces:** Consumes Task 1–3 全部。啟動時暫以 `ThemeManager.Apply(this, UiTheme.Dark, "blue")`（Task 5 接上設定）。

- [ ] **Step 1: 寫失敗的測試** `Ui/NoAdonisTests.cs`：`App_does_not_reference_AdonisUI` — `typeof(MainWindow).Assembly.GetReferencedAssemblies()` 沒有名稱以 `AdonisUI` 開頭者。
- [ ] **Step 2:** 執行，預期失敗。
- [ ] **Step 3:** 替換。視窗改繼承 `UiWindow`；`adonisUi:Brushes.*` 依語意對到 `Ui.Brush.*`；watermark 改 `ui:Watermark.Text`。
- [ ] **Step 4: 清掉寫死的顏色**：`grep -rnE '#[0-9A-Fa-f]{6,8}|"White"' src/CatToolBox.App --include=*.xaml`。隨主題變的改用權杖；終端機畫面用 `Ui.Brush.Terminal`/`TerminalText`；彩色底上的白字、分類顏色、貓咪圖保留。
- [ ] **Step 5:** 建置、測試通過；`grep -rni adonis src` 無結果；Smoke 通過；啟動 MeetingLab 確認可開。
- [ ] **Step 6:** 提交 `refactor: replace AdonisUI with CatToolBox.UI`。

---

### Task 5: 主題與強調色設定

**Files:**
- Modify: `src/CatToolBox.Core/Abstractions/Abstractions.cs`、`ViewModels/SettingsViewModel.cs`、`Views/SettingsView.xaml`、`MainWindow.xaml`、`Messages/AppMessages.cs`（`Choices.Themes`）、`Startup/AppHost.cs`、`App.xaml.cs`、`Localization/Strings.{zh-TW,en}.xaml`
- Create: `src/CatToolBox.App/Services/ThemeService.cs`
- Test: `tests/CatToolBox.App.Tests/Ui/ThemeSettingsTests.cs`

**Interfaces:**
- Produces: `enum AppTheme { System, Light, Dark }`（不可叫 `ThemeMode`，WPF 已有同名型別）；`AppSettings.Theme`、`AppSettings.AccentColor`（string，預設 `"blue"`）；`Core.Abstractions.AccentColors.Keys`（24 個鍵，順序同 Task 1）。
- `ThemeService(ISettingsService settings)`：`void Start(Application app)`、`static UiTheme Resolve(AppTheme choice, UiTheme system)`。訂閱 `ISettingsService.Changed` 與 `SystemEvents.UserPreferenceChanged`。
- `SettingsViewModel.Theme`、`.AccentColor`、`ToggleThemeCommand`（目前顯示亮就設 `Dark`，反之 `Light`）、`SelectAccentCommand(string key)`。

- [ ] **Step 1: 寫失敗的測試**

```csharp
[Fact] public void Core_and_ui_accent_keys_match() => Assert.Equal(AccentPalette.All.Select(a => a.Key), AccentColors.Keys);

[Theory] [InlineData(null)] [InlineData("nope")]
public void Bad_accent_normalizes_to_blue(string? v) => Assert.Equal("blue", new AppSettings { AccentColor = v! }.Normalize().AccentColor);

[Fact] public void Bad_theme_normalizes_to_system() => Assert.Equal(AppTheme.System, new AppSettings { Theme = (AppTheme)9 }.Normalize().Theme);

[Fact] public void Resolve_follows_system_only_when_asked()
{ Assert.Equal(UiTheme.Dark, ThemeService.Resolve(AppTheme.System, UiTheme.Dark));
  Assert.Equal(UiTheme.Light, ThemeService.Resolve(AppTheme.Light, UiTheme.Dark)); }

[Fact] public void Choosing_theme_and_accent_is_saved() { /* 設 sut.Theme、執行 SelectAccentCommand("red")，_settings.Current 兩值都更新 */ }
```

- [ ] **Step 2:** 執行，預期失敗。
- [ ] **Step 3:** 實作。設定頁「一般」加兩張 `SettingCard`（主題下拉；24 個圓形色票，選中者有外框，ToolTip 為色名 `Accent.<key>`）。側欄在「紀錄」上方加切換鈕（圖示 `CircleHalfStroke`），收合時只剩圖示。系統列選單與浮動按鈕視窗也要跟著主題。
- [ ] **Step 4:** 測試、建置、Smoke 通過。
- [ ] **Step 5:** 提交 `feat: light/dark theme and accent colors`。

---

### Task 6: 簡體中文

**Files:**
- Create: `Localization/Strings.zh-CN.xaml`
- Modify: `Core/Abstractions/Abstractions.cs`、`Core/Apify/ApifyModels.cs`、`Messages/AppMessages.cs`、`Apify/ApifyText.cs`、`ViewModels/Meetings/MeetingText.cs`、`Startup/AppFont.cs`、`App.xaml.cs`、`Infrastructure/Persistence/DatabaseInitializer.cs`、三份語系檔
- Test: `tests/CatToolBox.App.Tests/LocalizationTests.cs`、`tests/CatToolBox.Core.Tests/ErrorKeyAndLanguageTests.cs`、`tests/CatToolBox.Core.Tests/Meetings/SavedMeetingTests.cs`

**Interfaces (Produces):**
- `AppLanguages.SimplifiedChinese = "zh-CN"`；`static string AppLanguages.ForCulture(CultureInfo culture)`；`Default => ForCulture(CultureInfo.CurrentUICulture)`。
- `ApifySettings.DefaultNotificationTitleCn`、`DefaultNotificationBodyCn`。
- `static string AppFont.FamilyFor(string language)`；`Apply(Application app, string language)`。

- [ ] **Step 1: 寫失敗的測試**

```csharp
[Theory]
[InlineData("zh-CN", "zh-CN")] [InlineData("zh-SG", "zh-CN")] [InlineData("zh-Hans-HK", "zh-CN")]
[InlineData("zh-TW", "zh-TW")] [InlineData("zh-HK", "zh-TW")] [InlineData("ja-JP", "en")]
public void Default_language_follows_culture(string culture, string expected)
    => Assert.Equal(expected, AppLanguages.ForCulture(CultureInfo.GetCultureInfo(culture)));
```

另外：`Three_dictionaries_have_the_same_keys`（含 `{0}` 佔位符數量一致）；`Simplified_seed_names` — `DefaultCategoryNames("zh-CN")` 等於 `["客户需求","客诉/问题","报价/合约","内部事务","其他"]`，來源為 `["LINE","电话","Email","其他"]`；`Summary_language_for_zh_CN` 回 `"简体中文"`；`Meeting_saved_in_zh_TW_opens_under_zh_CN`（及反向）。

- [ ] **Step 2:** 執行，預期失敗。
- [ ] **Step 3:** 實作。語系檔用中國大陸用語（設定→设置、紀錄→日志、資料夾→文件夹、序列埠→串口、終端機→终端）。`Lang.ZhCn` 三份皆為「简体中文」，`Weather.GeoLanguage` 為 `zh`。字型：`zh-CN` 用 `Microsoft YaHei UI, Microsoft YaHei`，其他不變，切語言時重新 `Apply`。語音辨識維持只有 `zh-TW` 轉繁體。MeetingLab 不改。
- [ ] **Step 4:** 測試、建置、Smoke 通過（TC-SMOKE-09 加上 zh-CN 一輪）。
- [ ] **Step 5:** 提交 `feat: Simplified Chinese UI`。

---

### Task 7: 天氣設定搬到應用程式

**Files:**
- Create: `src/CatToolBox.Core/Weather/WeatherSettings.cs`、`src/CatToolBox.App/Views/WeatherView.xaml(.cs)`（從 `Views/Riserbot/` 搬，原檔刪除）
- Modify: `Abstractions.cs`（`AppSettings.Weather`）、`ViewModels/Riserbot/WeatherViewModel.cs`、`RiserbotPageViewModel.cs`、`Views/Riserbot/RiserbotPageView.xaml`、`SettingsPageViewModel.cs`、`Views/SettingsView.xaml`、`Startup/AppHost.cs`、`SmokeRunner.cs`（設定分頁 6→7）、語系檔
- Test: `tests/CatToolBox.App.Tests/CalendarWeatherViewModelTests.cs`、`RiserbotHarness.cs`

**Interfaces (Produces):**

```csharp
public sealed record WeatherSettings {   // namespace CatToolBox.Core.Weather
    string City = ""; double Lat; double Lon; string Units = "metric"; int IntervalMinutes = 15;
    IReadOnlyList<string> PendingKeys = [];   // 尚未送到 Pi 的 weather.* 鍵
    bool Imported;
    bool HasPlace { get; }   // City 非空，或 Lat、Lon 任一非 0
    WeatherSettings Normalize();   // Lat ±90、Lon ±180、Units metric|imperial、Interval 5|15|30|60
}
```

- `WeatherViewModel(PiWeatherClient pi, GeocodingClient geo, ISettingsService settings)`：`Task LoadAsync()`、`Task FlushPendingAsync()`。欄位永遠可編輯；`IsConnected` 移除。
- `SettingsPageViewModel.WeatherTab = 6`（排最後）。

- [ ] **Step 1: 改寫與新增失敗的測試**（沿用現有的假 Pi）：
  - `Edit_without_pi_is_saved_locally_and_marked_pending`：Pi 連不上，設 `City="台中"` → `settings.Current.Weather.City=="台中"`、`PendingKeys` 含 `weather.city`、`StatusText==T("Weather.State.NotSent")`。
  - `Flush_sends_only_pending_keys_and_clears_them`。
  - `Edit_with_pi_posts_the_same_body_as_before`：POST 內容仍為 `{"values":{"weather.city":…}}`。
  - `First_load_imports_from_pi_once`。
  - `Import_never_overwrites_a_place_the_user_entered`：本機已有地點，或 GET 回來前使用者剛改過。
  - `No_riserbot_configured_shows_saved_not_warning`。
- [ ] **Step 2:** 執行 `--filter WeatherViewModelTests`，預期失敗。
- [ ] **Step 3:** 實作。先寫本機再送 Pi；送失敗（`Unauthorized`、`Unreachable`）留在 `PendingKeys`，`BadArgs` 移除並顯示原錯誤。`AppHost` 在 `RiserbotService` 轉為 `Online` 時呼叫 `FlushPendingAsync`，啟動時呼叫一次 `LoadAsync`。
- [ ] **Step 4:** 測試、建置、Smoke 通過。
- [ ] **Step 5:** 提交 `feat: weather settings owned by the app`。

---

### Task 8: 現在天氣查詢與卡片 ViewModel

**Files:**
- Modify: `src/CatToolBox.Riserbot/Weather.cs`、`Startup/AppHost.cs`、`Messages/AppMessages.cs`、`ViewModels/MainViewModel.cs`、語系檔
- Create: `src/CatToolBox.App/ViewModels/WeatherCardViewModel.cs`
- Test: `tests/CatToolBox.Riserbot.Tests/WeatherClientTests.cs`、`tests/CatToolBox.App.Tests/WeatherCardViewModelTests.cs`

**Interfaces:**
- Consumes: `AppSettings.Weather`（Task 7）。
- Produces:

```csharp
public enum WeatherCondition { Clear, Partly, Cloudy, Rain, Storm, Snow, Fog }
public sealed record CurrentWeather(double Temp, double Feels, int Humidity, WeatherCondition Condition);
public sealed class ForecastClient(HttpClient http) {
    Task<CurrentWeather?> GetCurrentAsync(double lat, double lon, string units, CancellationToken ct = default);  // 任何失敗回 null
    static WeatherCondition FromWmo(int code);
}
public enum WeatherCardState { NoPlace, Loading, Ready, Stale, Unavailable }
// WeatherCardViewModel(ForecastClient, ISettingsService, TimeProvider, IUiDispatcher, IMessenger)
//   State, City, TempText, FeelsText, HumidityText, ConditionText, UpdatedText, Icon; Task RefreshAsync(); OpenSettingsCommand
public sealed record NavigateRequest(/* 現有參數 */, int? SettingsTab = null);
```

網址：`https://api.open-meteo.com/v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code`，`imperial` 時加 `&temperature_unit=fahrenheit`；數字用 InvariantCulture。

- [ ] **Step 1: 寫失敗的測試**
  - `FromWmo`：`0→Clear`、`1,2→Partly`、`3→Cloudy`、`45,48→Fog`、`51,67,80,82→Rain`、`71,77,85,86→Snow`、`95,99→Storm`、`1234→Cloudy`。
  - 用戶端：解析正常回應；500、非 JSON、逾時回 `null`；`imperial` 網址含 `temperature_unit=fahrenheit`。
  - ViewModel：`No_place_asks_for_one`（不發出請求）；`Success_is_ready`；`Failure_after_success_is_stale_and_keeps_numbers`；`Failure_without_data_is_unavailable`；`Changing_place_then_failing_drops_old_numbers`（`Unavailable`，`TempText` 為空）；`Late_reply_for_old_place_is_ignored`；`Refreshes_after_the_interval`（`FakeTimeProvider` 前進 15 分鐘，請求數 +1）；`Open_settings_goes_to_weather_tab`。
- [ ] **Step 2:** 執行，預期失敗。
- [ ] **Step 3:** 實作。以版本號丟棄過期回應；地點或單位改變時先清掉數值；`MainViewModel.Receive` 依 `SettingsTab` 設 `SettingsPage.SelectedTab`。
- [ ] **Step 4:** 測試通過。
- [ ] **Step 5:** 提交 `feat: current weather from Open-Meteo`。

---

### Task 9: Dashboard 首頁

**Files:**
- Modify: `Views/HomeView.xaml`、`ViewModels/HomeViewModel.cs`、`SmokeRunner.cs`、語系檔
- Delete: `Controls/WeatherBackdrop.xaml(.cs)`
- Test: `tests/CatToolBox.App.Tests/HomeViewModelTests.cs`

**Interfaces:** Consumes `WeatherCardViewModel`（Task 8）、`Ui.Card`（Task 2）。Produces `HomeViewModel.Weather`。

版面依規格的示意圖：第一列四張卡（現在天氣、未完成待辦、貼文提醒、RiserBot）；第二列兩個清單（即將到來、貼文提醒）；第三列四個入口（會議總結 `Microphone`、照片整理 `Images`、序列埠監看、文字主控台）；貓（高 90）與心情文字以覆蓋層固定右下角，捲動內容底部留 120。寬度不足時卡片換行（視窗最小寬 820）。

- [ ] **Step 1: 寫失敗的測試**：`OpenPage_navigates_to_meeting_and_photos`、`Weather_is_exposed_for_the_card`。
- [ ] **Step 2:** 執行，預期失敗。
- [ ] **Step 3:** 實作。新鍵 `Home.Go.Meeting`、`Home.Go.Photos`（及 `Hint`）。空清單的雲朵改 `Ui.Brush.TextMuted`（保留 `NoTodosCloud`、`NoAlertsCloud` 名稱，Smoke 會找）。貓的覆蓋層 `IsHitTestVisible="False"`。
- [ ] **Step 4:** 測試、建置、Smoke 通過。
- [ ] **Step 5:** 提交 `feat: dashboard home page`。

---

### Task 10: 文件與整體檢查

**Files:** `README.md`、`README.en.md`、`docs/architecture(.en).md`、`docs/changelog(.en).md`、`docs/test-cases(.en).md`

- [ ] **Step 1:** 更新文件：UI Library、主題與換色、首頁、天氣設定位置、簡中。
- [ ] **Step 2:** 讓 `SmokeRunner.CheckPagesRenderAsync` 亮暗各截一輪（檔名加 `-light`、`-dark`），執行 Smoke。
- [ ] **Step 3:** 逐張看截圖：看不清的字、跑版、漏掉的深色區塊，修到沒有為止。
- [ ] **Step 4:** 建置（警告數不高於 Task 0）、測試全數通過。
- [ ] **Step 5:** 提交 `docs: UI library, themes, dashboard`。
