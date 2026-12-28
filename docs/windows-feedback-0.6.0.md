# TFT-Planer 0.6.0: Windows feedback

For the coding agent working on https://github.com/Maximilian-Katlein/tft-planer

- Date: 2026-12-28
- Commit: `6179c9ba7bd2ff0939413f1b541f54145e81f837` (`main`, `v0.6.0`), updated from 0.5.0
- PC: Windows 11 Pro build 26300, German, .NET SDK 8.0.428, PowerShell 7.6.11 and Windows PowerShell 5.1
- Follow-up to `docs/windows-setup-report.md` on this branch
- Repo source files changed: none

## Summary

0.6.0 is installed and runs. There is one bug to fix: `windows/setup.ps1` fails in PowerShell 7. A second point, about failed updates, comes from reading the code. Nothing has been tested in a real match yet.

## 1. Fix: `setup.ps1` fails in PowerShell 7

**To reproduce:** `pwsh -NoProfile -ExecutionPolicy Bypass -File windows\setup.ps1 -Yes`

**Result:** all tests pass, then publish stops:

```
MSBUILD : error MSB1008: Only one project can be specified.
... windows/TFTPlaner/TFTPlaner.csproj PublishSingleFile=true IncludeNativeLibrariesForSelfExtract=true ...
dotnet publish failed with exit code 1
```

(The first line is translated, the PC shows it in German.)

**Cause:** line 49 passes `-p:PublishSingleFile=true` without quotes to the function `Invoke-Dotnet`, which forwards it with `@args` (line 16). PowerShell reads `-p:` as a parameter name and passes on two arguments, `-p:` and `PublishSingleFile=true`.

Both PowerShell versions split the argument. In 5.1 the setup still works, because the MSBuild command line there contains the rejoined `--property:PublishSingleFile=true`. In 7 the `-p:` is lost. The README command and the CI job both use `powershell` (5.1), so CI does not see the bug.

**Fix:** quote both arguments on line 49:

```powershell
Invoke-Dotnet publish windows/TFTPlaner/TFTPlaner.csproj -c Release -r win-x64 --self-contained true '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' -o $ziel
```

Checked with a small copy of `Invoke-Dotnet` and `dotnet msbuild -getProperty:PublishSingleFile`: the quoted form returns `true` in both versions, the unquoted form fails in both. The full `setup.ps1` with this fix has not been run.

**Done when:** the setup script job in `build-windows.yml` runs `setup.ps1` with `powershell` and with `pwsh`, and both pass.

**Workaround until then:** use the README command with `powershell`. That is how 0.6.0 was installed here.

## 2. Check: a failed update gives no message

Found by reading `Update.cs` and `App.xaml.cs`, not reproduced.

- `Updater.Helfer` returns exit code 1 when `Tausche` fails, but nothing reads or stores it. `AppState.UpdateBeimBeenden` also swallows errors when the helper cannot start.
- The user then has the old version without knowing why. The app would download the patch again at the next check and could fail the same way each time.

**Suggestion:** write the failure reason and the patch number to a small file in `%LOCALAPPDATA%\TFT-Planer`, outside the `update` folder because `Raeume` deletes that one. Show it at the next start next to the update status.

**Done when:** a test with a locked file in the target folder leaves the old version working and the next start shows the message.

## What was checked

| Check | Result |
|---|---|
| Unit tests | 158 of 158 passed |
| `setup.ps1` in Windows PowerShell 5.1 | Passed, Start menu shortcut created |
| `setup.ps1` in PowerShell 7.6.11 | Failed, see 1 |
| Installed version | `0.6.0+6179c9b` |
| App start | Window open and responding after 20 s, no matching errors in the event log |
| Update check in the running app | Works, shows "The app is up to date" |

## Not tested

- Downloading and installing a patch with the updater. 0.6.0 is the newest release, so the next patch will be the first real test on this PC.
- A real match: window detection, screen reading, overlay position, coach answers and speed, buy icons, recording and review.
