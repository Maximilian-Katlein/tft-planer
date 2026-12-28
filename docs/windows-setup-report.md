# TFT-Planer: Windows setup report

For the coding agent working on https://github.com/Maximilian-Katlein/tft-planer

- Date: 2026-12-28
- Commit: `b7b739887f0b2575a4ee7c0a0df2acdf0ed013b8` (`main`), app version 0.4.0
- Route: "Build from source on Windows" in the README
- Repo files changed during setup: none

## Summary

The app builds, passes its tests and opens. No code change was needed. Two things on the PC had to be fixed first: there was no .NET 8 SDK, and NuGet had no package source. The README does not mention the second one.

The review also found a dependency problem that needs a decision (ImageSharp) and three problems in the test tooling.

## Test machine

| Item | State before setup |
|---|---|
| OS | Windows 11 Pro, build 26300, x64, German |
| .NET | Runtime 10.0.16 only, no SDK |
| NuGet | User config present, `packageSources` empty |
| Git | 2.52.0 |
| GitHub CLI | Missing |
| Claude Code | `%USERPROFILE%\.local\bin\claude.exe` |
| Gemini CLI | npm global install |
| Codex CLI | Missing |
| Windows OCR languages | `de-DE`, `en-US` |
| TFT | Installed under `C:\Riot Games` |

## What worked without changes

- Cloning over HTTPS without signing in (the repo is public).
- Unit tests, once packages could be restored: 119 passed, 0 failed, 0 skipped.
- The README's `dotnet publish` command. `TFT-Planer.exe` is about 190 MB, with `Resources` next to it.
- App start: the main window opened and responded. It was still running at the later check, with no matching error in the Windows event log.
- `TFTClient-Probe.exe ocr`: round 44/45, level 45/45, gold 45/45. The one miss was a round `4-7` read as empty.

## What had to be fixed on the PC

### 1. .NET 8 SDK missing

`dotnet` was on the PATH, but only as a .NET 10 runtime. SDK 8.0.428 was installed for the current user with Microsoft's `dotnet-install.ps1` into `%LOCALAPPDATA%\Microsoft\dotnet`. This needs no admin rights.

Side effects of a per-user install:
- Plain `dotnet` still resolves to `C:\Program Files\dotnet`, which has no SDK. The README commands therefore need the full path to the per-user `dotnet.exe`.
- Framework-dependent programs such as the probe need `DOTNET_ROOT`. Without it the probe exited with `-2147450730` (`0x80008096`). With it, it ran.
- The published app is self-contained and is not affected.

### 2. NuGet had no package source

Restore failed with `NU1100` for every package, for example:

```
error NU1100: "SixLabors.ImageSharp (>= 3.1.12)" kann für "net8.0-windows10.0.19041" nicht aufgelöst werden.
```

Fix:

```powershell
dotnet nuget add source https://api.nuget.org/v3/index.json -n nuget.org
```

### 3. Extras, not required by the app

- A Start menu shortcut was created by hand.
- GitHub CLI 2.108.0 was installed with winget. It is signed in and connected to git. Its token has no `workflow` scope, so pushing changes to `.github/workflows` over HTTPS from this PC first needs `gh auth refresh -h github.com -s workflow`.

## Findings and suggested changes

### A. ImageSharp 3.1.12 has known vulnerabilities, and the fix needs a licence key (high)

The build reports six advisories, four high and two medium. All are listed as fixed in 3.2.0:

| Advisory | Severity | Area |
|---|---|---|
| GHSA-j3p4-wp97-rph4 | high | Histogram equalization |
| GHSA-j9gm-c75j-xc9q | high | TIFF CCITT T4 encoder |
| GHSA-jjfr-hcj7-qf5w | high | TIFF CCITT T6 encoder |
| GHSA-v76p-62qx-wwq2 | high | Tiled fax TIFF decoding |
| GHSA-gwg2-r3hj-4w44 | medium | ICC CLUT parsing |
| GHSA-wmxv-xphr-5c9g | medium | BigTIFF IFD count |

Upgrading to 3.2.0 was tried in a separate copy. The build stopped:

```
SixLabors.ImageSharp.targets(35,5): error : No Six Labors license found. Set $(SixLaborsLicenseKey), set $(SixLaborsLicenseFile), or add a 'sixlabors.lic' file to the project/workspace.
```

NuGet lists no 3.1.x version after 3.1.12. 4.x was not tried.

Exposure looks limited, based on a text search and not a full audit: the app's file-loading calls use WebP-only decoder options with `SkipMetadata = true`, and no use of TIFF or `HistogramEqualization` was found in `windows/TFTPlaner`.

Options: check whether the project qualifies for a Six Labors licence and how to supply the key locally and in CI, or replace ImageSharp with another library that can decode WebP. Do not just bump the version, because that breaks the build for anyone without a key.

### B. The simulated match can use the real Claude (high for local runs)

`windows/TFTPlaner.Probe/Program.cs` puts its own folder first on `PATH` so that the scripted `claude.cmd` is found. `CliHelper.FindCli` in `windows/TFTPlaner/ClaudeCoach.cs` checks fixed locations before `PATH`, starting with `%USERPROFILE%\.local\bin\claude.exe`.

On a PC with Claude Code installed there, the probe would pick the real CLI. That could use the owner's subscription, send screenshots of the simulated game, and make the results unpredictable. This comes from reading the code. The full probe was not run for this reason.

Suggestion: `ClaudeCoach.cs` line 208 already uses `ClaudePath ?? FindClaudePath()`. Set that path explicitly in the probe, or add an override that `FindCli` checks first. Add a test for it.

### C. The OCR check in CI cannot fail on bad recognition (medium)

In `Program.cs`, the `ocr` mode always returns 0:

```csharp
if (args.FirstOrDefault() == "ocr") { OcrAsync().GetAwaiter().GetResult(); return 0; }
```

`OcrAsync` prints `FEHLER` when a value falls below 95 percent, but never passes that on. The workflow only checks `$LASTEXITCODE`, so it stays green.

Suggestion: return a non-zero exit code below the threshold.

### D. No `nuget.config` in the repo (medium)

Suggestion: add one at the repo root so that restore does not depend on the PC's own settings:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
```

### E. No simple download for Windows users (medium)

The repo has no GitHub releases. The README points to an Actions artifact, which needs a GitHub sign-in and expires after 90 days.

Suggestion: publish a zip as a GitHub release on version tags. The exe is unsigned, so the SmartScreen note in the README is still needed.

### F. No setup script (low)

Suggestion: add `windows/setup.ps1` that:
1. checks for a .NET 8 SDK with `dotnet --list-sdks` (finding `dotnet` is not enough) and offers the per-user install,
2. sets `DOTNET_ROOT` and calls that `dotnet.exe` by full path,
3. runs the tests and stops if they fail,
4. publishes the app and creates a Start menu shortcut.

Tests and publish should not run at the same time in one checkout, because they share the `obj` folder. Separate copies worked.

### G. README gaps (low)

- Say that a .NET runtime alone is not enough, and show `dotnet --list-sdks` as the check.
- Add `NU1100` and its fix to the troubleshooting table.
- Mention `DOTNET_ROOT` for per-user installs.

## Not tested

- A real TFT match: overlay above the game, board alignment, click-through, hotkeys, item reading.
- The live coach and the Meta Agent with a real AI account.
- The full simulated match (see B).
- The prebuilt Actions download and the SmartScreen prompt.
- Windows 10, other display scaling, several monitors.

## Suggested order

1. B and C, so the test tooling can be trusted.
2. D and G, which are small and fix the setup failure seen here.
3. A, after the owner decides between a licence and another library.
4. E and F.

## Reproduce

Uses the per-user SDK path from this setup.

```powershell
$env:DOTNET_ROOT = "$env:LOCALAPPDATA\Microsoft\dotnet"
$dn = "$env:DOTNET_ROOT\dotnet.exe"
git clone https://github.com/Maximilian-Katlein/tft-planer.git
cd tft-planer
& $dn test windows/TFTPlaner.Tests/TFTPlaner.Tests.csproj -c Release
& $dn publish windows/TFTPlaner/TFTPlaner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/TFT-Planer-win-x64
.\dist\TFT-Planer-win-x64\TFT-Planer.exe
```
