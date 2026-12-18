# CatToolBox Verification

- Baseline **2026-12-16** (.NET SDK 10.0.405): build 0 warnings; tests Core 148, Infrastructure 124, Riserbot 109, App 330, 0 skipped; smoke `SMOKE PASS`.
- Not covered by the above: the real Apify API, the real Google, Microsoft and Open-Meteo APIs, a real Pi, the tray menu, clicking a notification, multiple monitors and DPI scaling.
- macOS shell (V5), baseline **2026-12-18** on macOS 26.7.3 arm64 (.NET SDK 10.0.402, Swift 6.4.4): both shells build with 0 warnings; tests Core 156, Infrastructure 133 + 2 skipped (Windows-only), Riserbot 115, Riserbot.Mac 29, App.Shared 309, Mac 27. The Windows counts above predate the split; WPF tests (CatToolBox.App.Tests) were not run on macOS.

## V1: Build and tests

```powershell
dotnet build CatToolBox.slnx
```

```powershell
dotnet test CatToolBox.slnx
```

Expect 0 warnings and every test passing. Judge by the totals per project, not only the exit code.

## V2: Smoke (real app, throw-away data, fake Apify)

```powershell
$work = Join-Path $env:TEMP "cattoolbox-verify"; New-Item -ItemType Directory -Force $work | Out-Null
$p = Start-Process "src\CatToolBox.App\bin\Debug\net10.0-windows10.0.19041.0\CatToolBox.App.exe" -ArgumentList "--smoke","$work\smoke.txt" -PassThru
if (-not $p.WaitForExit(90000)) { $p.Kill(); "TIMEOUT" }
Get-Content "$work\smoke.txt"
```

Expect the last line `SMOKE PASS` (cases in [docs/test-cases.en.md](docs/test-cases.en.md)). Then look at the PNGs next to the result file: a passing check does not replace looking. It shows one real notification. No result file means the app exited early.

## V3: Normal run with an isolated root

Set `CATTOOLBOX_ROOT` to a temp folder, start the exe, confirm it stays alive and the log says `CatToolBox started`. With settings filled in and auto check on, launching calls the real Apify API once.

## V3b: Terminals by hand (needs hardware or a host; not covered by the automatic checks)

- [ ] Real serial port (or a USB-serial adapter with TX wired to RX): send and receive in the Serial monitor and the Text console
- [ ] Unplug the device while connected: the page shows the error, nothing hangs, reconnecting works
- [ ] Real SSH host: the first connection asks to confirm the fingerprint; after that it connects without asking
- [ ] Change the host key (or edit `terminals\known-hosts.json`): the connection is refused, with no way to accept it from the dialog
- [ ] The SSH password / passphrase is not in the log (`logs\`) and not in `settings.json`; the password is asked for on every connect and nothing is written under `secrets\`
- [ ] Text console over SSH: run `sudo raspi-config`, `htop` and `nano`: boxes, colours, arrow keys and Tab / Enter work; resizing the window re-lays the program out; quitting returns to the shell
- [ ] Text console: type, Backspace, arrows, Tab completion and Ctrl+C behave as in a normal shell; paste with Ctrl+V

## V4: Manual

The manual list in [docs/test-cases.en.md](docs/test-cases.en.md). Unchecked items are unknown, not passed.

## V5: macOS shell (spike branch `spike/macos-avalonia`)

Build both shells and run the tests that run on macOS (the WPF tests need Windows):

```bash
dotnet build src/CatToolBox.Mac -p:TreatWarningsAsErrors=true
dotnet build src/CatToolBox.App -p:EnableWindowsTargeting=true -p:TreatWarningsAsErrors=true
for p in Core Infrastructure Riserbot Riserbot.Mac App.Shared Mac; do dotnet test tests/CatToolBox.$p.Tests; done
```

Expect 0 warnings and every test passing, judged by the totals per project. `CatToolBox.Mac.Tests` drives the real composition root and every page on Avalonia's headless platform, so it also runs with the screen locked; `CatToolBox.Riserbot.Mac.Tests` reads this Mac's real counters and audio devices.

```bash
installer/macos/build-app.sh
codesign --verify --deep --strict publish/macos/CatToolBox.app
CATTOOLBOX_ROOT="$(mktemp -d)" publish/macos/CatToolBox.app/Contents/MacOS/CatToolBox
```

By hand on the running app (a display must be awake; unchecked items are unknown, not passed):

- [ ] The menu bar item shows the template icon in a light and a dark menu bar; its menu runs Open, New serial monitor window, New text console window, Check posts now, Quit CatToolBox
- [ ] The Dock icon's menu has the three commands; with the window hidden, clicking the Dock icon shows it again
- [ ] Red button / ⌘W: hides to the menu bar with "Keep running in the menu bar" on, quits with it off (after the last terminal window); ⌘Q quits
- [ ] Settings → language: the window, the menu bar item, the Dock menu and the app menu are relabelled at once
- [ ] System Settings → Appearance light / dark: the window follows without a restart
- [ ] The first launch asks for notification permission once; Settings → test notification shows a banner with the picture; clicking it opens the page
- [x] Saving a secret (Apify token) creates one Keychain item `CatToolBox` / `secrets-key`; the token survives a restart; `secrets/` is mode 700 (2026-12-18, isolated `CATTOOLBOX_ROOT`; the item and the temp root were removed afterwards)
- [ ] V3b on macOS: a USB-serial adapter appears as `/dev/cu.*`; SSH to a host; `htop` / `nano` in the text console; ⌘C / ⌘V; an input method (Zhuyin) types into the console

## When a check fails

Record the command, input, exit code and output. Fix the product for a product bug, the document for doc drift; never bend an expectation to fit.
