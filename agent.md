# agent.md

CatToolBox: a Windows tray app in C# / .NET 10 + WPF (MVVM) with independent tools such as todos, Apify post alerts and a photo organizer. EF Core + SQLite, AdonisUI (dark), native Windows toasts, FontAwesome.
These rules apply to every contributor, human or AI. (This file and [VERIFY.md](VERIFY.md) are English only; the other docs are bilingual.)

## Read first

[docs/architecture.en.md](docs/architecture.en.md) · [docs/domain-knowledge.en.md](docs/domain-knowledge.en.md) · [docs/test-cases.en.md](docs/test-cases.en.md) · [VERIFY.md](VERIFY.md) · [docs/changelog.en.md](docs/changelog.en.md)

## Workflow

1. Understand before implementing; offer options and a recommended plan, and say what existing behaviour the plan touches.
2. Small change: reuse existing code. Large change: plan test cases first, then TDD and MVVM.
3. Review after implementing: anything redundant, can it be simpler, does it meet VERIFY.md, does every App class still do one thing?
4. On a problem, stop, say what happened, and leave the work consistent.

## Where to change things

- Business rule → `Core` with a test. Core references no WPF, EF or HTTP implementation.
- Table or column → entity, mapping in `CatToolBoxDbContext`, `dotnet tool run dotnet-ef migrations add <Name> -c CatToolBoxDbContext -p src/CatToolBox.Infrastructure -s src/CatToolBox.Infrastructure -o Persistence/Migrations`, an Infrastructure test, and the ER diagram. `photos.db` has its own `PhotoDbContext` (`-c PhotoDbContext -o Photos/Migrations`).
- Screen → view model, view, `DataTemplate` in `MainWindow.xaml`, `AppPage`, `NavItem`, dictionary key.
- Transport → `ITransport` implementation (Infrastructure), `TransportFactory`, `Choices`, dictionary keys (`Terminal.*`, errors as `Terminal.Error.*`).
- Setting → the settings object, its view model, a `SettingCard` or `SettingExpander` in `SettingsView.xaml`, a test. There is no Save button: a change applies at once.
- Look → AdonisUI styles and `adonisUi:Brushes` first, `Controls/AppStyles.xaml` for what it lacks; no fixed greys. Controls on a card need `LayerExtension.IncreaseLayer` on the card.
- UI text → a key in both `Strings.zh-TW.xaml` and `Strings.en.xaml`; never hard-coded. Core errors carry a key, never a localised string.
- Log → `ILogger`; it reaches both the log file and the Log page.

## Ground rules

- Data lives in `Documents\CatToolBox\`, paths come only from `IAppPaths`. Tests and smoke runs use a temp folder or `CATTOOLBOX_ROOT`, never the real one.
- Secrets are DPAPI-encrypted in `secrets\`. The token and post text never appear in logs or settings.
- Code must build with 0 warnings. Comment the steps and failure behaviour of coordinating classes.
- Font is Microsoft JhengHei everywhere, except the output areas of the Log, Serial monitor and Text console pages (Consolas, falling back to JhengHei for Chinese); icon glyphs keep their icon font (smoke TC-SMOKE-08).
- Switching language must not reload lists.
- Update the matching docs in both languages in the same change.
- Deleting user data, publishing, pushing or installing global tools needs the owner's explicit say-so.
