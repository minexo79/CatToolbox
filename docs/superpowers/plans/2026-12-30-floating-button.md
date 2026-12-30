# Floating Button Implementation Plan

> Executed inline with superpowers:test-driven-development.

**Goal:** A bookmark-shaped always-on-top button that snaps to a screen edge and opens the tray menu.

**Architecture:** Pure geometry in `Core/Desktop`; a WPF window plus a small service in `App`; the menu is built in one class used by the tray and the button.

**Spec:** docs/superpowers/specs/2026-12-30-floating-button-design.md

## Global Constraints

- 0 build warnings. UI text only via keys in both `Strings.zh-TW.xaml` and `Strings.en.xaml`.
- Core references no WPF. Settings apply and save at once. Default off.
- Docs updated in both languages.

## Review Focus

- Stored screen no longer exists → primary screen.
- Stored offset out of range or NaN, unknown edge → normalised.
- Work area smaller than the button → button stays at the area's origin, no exception.
- Screens left of / above the primary (negative coordinates) → snapping stays on that screen.
- Saving another setting must not wipe the stored position.

## Task 1: Geometry (`src/CatToolBox.Core/Desktop/FloatingPlacement.cs`, test in Core.Tests)

Produces: `ScreenEdge { Left, Top, Right, Bottom }`, `PixelRect(int X, int Y, int Width, int Height)`,
`ScreenArea(string Name, PixelRect Work, bool IsPrimary)`, `FloatingPosition(string Screen, ScreenEdge Edge, double Offset)` with `Default` and `Normalize()`,
`FloatingPlacement.Snap(PixelRect window, IReadOnlyList<ScreenArea>) → FloatingPosition`,
`FloatingPlacement.Place(FloatingPosition, int width, int height, IReadOnlyList<ScreenArea>) → PixelRect`,
`FloatingPlacement.IsDrag(int dx, int dy, int thresholdX, int thresholdY) → bool`,
`FloatingPlacement.IsFullscreen(PixelRect window, PixelRect screenBounds, bool maximizedWithCaption) → bool`.

- [ ] Failing tests → implement → pass → commit

## Task 2: Setting

`AppSettings.ShowFloatingButton` (bool, false), `AppSettings.FloatingButtonPosition` (`FloatingPosition?`), normalised;
`SettingsViewModel.ShowFloatingButton`; `SettingCard` in the General tab; keys `Settings.FloatingTitle`, `Settings.FloatingDesc`.
Tests in `SettingsAndMainTests.cs`: saved at once; position survives other changes and a reload.

- [ ] Failing tests → implement → pass → commit

## Task 3: Window, service, shared menu

- `Services/AppContextMenu.cs`: `ContextMenu Menu`, built from `AppMenu.Items`, relabels on language change; `TrayService` uses it.
- `Services/FloatingButtonService.cs`: shows/hides by setting; 1 s tick (full screen, placement, topmost).
- `Views/FloatingButtonWindow.xaml(.cs)`: the button; drag vs click; menu.
- `Services/NativeScreens.cs`: Win32 only.
- Test: the menu holds one item per `AppMenu.Items`, runs its command, relabels.

- [ ] Failing test → implement → pass → commit

## Task 4: Docs and verification

- architecture, domain-knowledge, test-cases, changelog (both languages); VERIFY.md baseline.
- `dotnet build`, `dotnet test`, smoke, run with `CATTOOLBOX_ROOT` temp folder and check drag, snap, menu, Alt+Tab, full screen.
