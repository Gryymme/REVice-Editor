# REVice Editor

Lightweight native Windows WPF video editor for previewing, trimming, and exporting a sequence of local clips.

## Current Status

The editor starts empty. Open or append local MP4, MKV, and MOV clips, trim each clip, or play and scrub the retained sequence. The timeline generates thumbnails from the original files. Save Video exports the retained clips in order and asks for approval when the export plan requires conversion or chapter omission. See [HANDOFF.md](HANDOFF.md) for tool setup, supported paths, and verification commands.

## Prerequisites

- **OS:** Windows 10 or Windows 11 (uses native WPF desktop rendering and reads `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` for default theme detection).
- **.NET SDK:** **.NET 8 SDK** (`net8.0-windows`), e.g., `8.0.428` (verified on this machine; installed machine-wide via `winget install --id Microsoft.DotNet.SDK.8 --exact`).
  - To run the compiled Release executable on another machine without building, install the **.NET 8 Desktop Runtime** (`Microsoft.WindowsDesktop.App` 8.x).
- **Third-party NuGet packages:** **None.** Zero external package dependencies.
- **Bundled font:** **Manrope** (Regular 400, Medium 500, SemiBold 600, Bold 700) and its SIL Open Font License (`OFL.txt`) are bundled in `Assets/Fonts/` and work offline.

## Restore, Build, and Run

From the project root:

```powershell
# Restore (no third-party packages required)
dotnet restore REViceEditor.csproj

# Compile Release build inside the project folder
dotnet build REViceEditor.csproj -c Release --no-restore

# Run Release executable
.\bin\Release\net8.0-windows\REViceEditor.exe
```

Optional preview launch flags:

```powershell
# Explicit theme override for visual review (defaults to Windows system app theme)
.\bin\Release\net8.0-windows\REViceEditor.exe --theme=dark
.\bin\Release\net8.0-windows\REViceEditor.exe --theme=light

# Bundled sample for UI review
dotnet run -- --sample-preview
.\bin\Release\net8.0-windows\REViceEditor.exe --sample-preview
```

## Release Executable Path

`bin\Release\net8.0-windows\REViceEditor.exe`

## Transferring to Another Computer

Copy the entire project folder (relative paths are used throughout; no machine-specific paths exist in the project file or source code). Install the .NET 8 SDK on the target Windows machine and run the restore/build commands above. `Assets/Fonts/OFL.txt` is automatically copied into `bin\Release\net8.0-windows\Assets\Fonts\OFL.txt`.

## Contributor handoff

Start with [HANDOFF.md](HANDOFF.md) for the project map, media preservation rules, known limitations, and verification results.
