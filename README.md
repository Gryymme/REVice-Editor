# REVice Editor

Lightweight native Windows WPF/XAML video editor for opening a video, trimming, adjusting, filtering, cropping, and saving a copy.

## Current Status

**Single-video preview.** The editor starts empty. Open a local MP4, MKV, or MOV with H.264 video and optional AAC audio, play or pause it, and scrub within the selected trim range. The timeline uses the clip’s duration and generates frames from the clip in the background. See [`CODEX_HANDOFF.md`](CODEX_HANDOFF.md) for tested codecs, playback details, and benchmark instructions.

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

## For Codex

Start with [`CODEX_HANDOFF.md`](CODEX_HANDOFF.md) for the complete project map, per-tab inventory, preview-only placeholders, exact integration points, and Release verification summary.
