# agent.md

CatToolBox: a tray app in C# / .NET 10 (MVVM) with two independent tools: todos and Apify post alerts. EF Core + SQLite. Two shells over one shared presentation layer (`CatToolBox.App.Shared`): WPF on Windows (AdonisUI dark, native Windows toasts, FontAwesome) and Avalonia on macOS (`CatToolBox.Mac`: Fluent, menu bar item, UserNotifications through a Swift helper).
These rules apply to every contributor, human or AI. (This file and [VERIFY.md](VERIFY.md) are English only; the other docs are bilingual.)

## Read first

[docs/architecture.en.md](docs/architecture.en.md) · [docs/domain-knowledge.en.md](docs/domain-knowledge.en.md) · [docs/test-cases.en.md](docs/test-cases.en.md) · [VERIFY.md](VERIFY.md) · [docs/changelog.en.md](docs/changelog.en.md)

## Workflow

1. Understand before implementing; offer options and a recommended plan, and say what existing behaviour the plan touches.
2. Small change: reuse existing code. Large change: plan test cases first, then TDD and MVVM.
3. Review after implementing: anything redundant, can it be simpler, does it meet VERIFY.md, does every App class still do one thing?
4. On a problem, stop, say what happened, and leave the work consistent.

## Where to change things

- Business rule → `Core` with a test. Core references no UI framework, EF or HTTP implementation.
- Shared behaviour (view models, scheduling, terminal sessions) → `App.Shared`, which references neither WPF nor Avalonia; OS work goes through its seams (`IAppShell`, `IUiDispatcher`, `IToastService`, the SSH prompts).
- Table or column → entity, mapping in `CatToolBoxDbContext`, `dotnet tool run dotnet-ef migrations add <Name> -p src/CatToolBox.Infrastructure -s src/CatToolBox.Infrastructure -o Persistence/Migrations`, an Infrastructure test, and the ER diagram.
- Screen → view model, `AppPage`, dictionary key; on Windows a view, `DataTemplate` in `MainWindow.xaml` and `NavItem`; on macOS a view in `src/CatToolBox.Mac/Views` named after the view model (`ViewLocator`) and a sidebar entry in `MainWindow.axaml`, with a headless test in `tests/CatToolBox.Mac.Tests`.
- Transport → `ITransport` implementation (Infrastructure), `TransportFactory`, `Choices`, dictionary keys (`Terminal.*`, errors as `Terminal.Error.*`).
- Setting → the settings object, its view model, a `SettingCard` or `SettingExpander` in `SettingsView.xaml` and a `SettingCard` in the Mac `SettingsPageView.axaml`, a test. There is no Save button: a change applies at once.
- Look → AdonisUI styles and `adonisUi:Brushes` first, `Controls/AppStyles.xaml` for what it lacks; no fixed greys. Controls on a card need `LayerExtension.IncreaseLayer` on the card. macOS: Fluent and `Styles/AppStyles.axaml`; colours only from the theme brushes (`DynamicResource`), which follow the system's light / dark mode.
- UI text → a key in both `Strings.zh-TW.xaml` and `Strings.en.xaml`; never hard-coded. Core errors carry a key, never a localised string.
- Log → `ILogger`; it reaches both the log file and the Log page.

## Ground rules

- Data lives in `Documents\CatToolBox\` (Windows) or `~/Library/Application Support/CatToolBox/` (macOS); paths come only from `IAppPaths`. Tests and smoke runs use a temp folder or `CATTOOLBOX_ROOT`, never the real one.
- Secrets are encrypted in `secrets\` through `ISecretProtector`: DPAPI on Windows, AES-GCM with a key in the login Keychain on macOS; never plain text. Tests encrypt with a test key (`TestSecrets`; the Mac UI tests' `MacShellHarness` replaces the protector) and never touch the real Keychain. The token and post text never appear in logs or settings.
- Code must build with 0 warnings, both shells (on macOS the WPF app cross-builds with `-p:EnableWindowsTargeting=true`). Comment the steps and failure behaviour of coordinating classes.
- Font on Windows is Microsoft JhengHei everywhere, except the output areas of the Log, Serial monitor and Text console pages (Consolas, falling back to JhengHei for Chinese); icon glyphs keep their icon font (smoke TC-SMOKE-08). On macOS the system font, and `MonoFont` (Menlo, falling back to PingFang TC) for those output areas.
- Switching language must not reload lists.
- Update the matching docs in both languages in the same change.
- Deleting user data, publishing, pushing or installing global tools needs the owner's explicit say-so.
