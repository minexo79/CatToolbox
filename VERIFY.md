# CatToolBox Verification

- Baseline **2026-12-31** (.NET SDK 10.0.405): build 0 errors, 4 warnings (all from MeetingLab and its tests); tests Core 247, Infrastructure 201, Riserbot 181, App 432, MeetingLab 9, 0 skipped; smoke `SMOKE PASS`.
- Not covered by the above: the real Apify API, the real Google, Microsoft and Open-Meteo APIs, a real Pi (the firmware update was tried once against a real device by hand), the tray menu, a real meeting (microphone, system sound, a real LLM service, 30+ minutes), clicking a notification, multiple monitors and DPI scaling.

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

## When a check fails

Record the command, input, exit code and output. Fix the product for a product bug, the document for doc drift; never bend an expectation to fit.
