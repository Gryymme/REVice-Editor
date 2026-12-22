# REVice Editor — Codex Handoff

This document is self-contained so Codex can implement real editor behavior and media processing directly from the repository without prior chat context.

## 1. Release Build Summary

- **Command:** `dotnet restore REViceEditor.csproj; dotnet build REViceEditor.csproj -c Release --no-restore`
- **SDK:** .NET 8 SDK (`8.0.428` verified on this machine; machine-level dependency outside the project folder)
- **Target Framework:** `net8.0-windows` (`UseWPF=true`, `OutputType=WinExe`)
- **Third-Party Packages:** None (`REViceEditor.csproj` has zero `<PackageReference>` items)
- **Result:** **Succeeded — 0 warnings, 0 errors**
- **Executable:** `bin\Release\net8.0-windows\REViceEditor.exe`
- **Bundled License Output:** `bin\Release\net8.0-windows\Assets\Fonts\OFL.txt`

## 2. Project Map

| Path | Purpose |
|---|---|
| `REViceEditor.csproj` | Project file (`net8.0-windows`, embeds `Assets\Samples\*.png` and `Assets\Fonts\*.ttf` as `<Resource>`, copies `Assets\Fonts\OFL.txt`). |
| `nuget.config` | Project-local NuGet config (`globalPackagesFolder = .\.nuget\packages`). No external packages are currently used. |
| `App.xaml` / `App.xaml.cs` | Empty startup, explicit `--sample-preview` and theme review flags, live Windows system theme tracking, and `ApplySystemTheme(bool useLightTheme)` using pack component URIs. |
| `MainWindow.xaml` / `MainWindow.xaml.cs` | Single-window editor shell, top corner pills, video preview/empty state, floating bottom panel (`ToolPanelsHost` fixed at `Height="152"`), all 5 tool tabs, and the `SaveVideoModalOverlay` dialog. |
| `MainWindow.Playback.cs` / `Controls/PreviewPlayback.cs` / `Controls/CompatiblePreview.cs` | WPF playback of the active clip, retained-range transitions, and optional audio compatibility preparation. |
| `MainWindow.Thumbnails.cs` / `Controls/VideoThumbnailReader.cs` / `Controls/MediaFoundationInterop.cs` | Thumbnail job lifetime and cache, background Windows Media Foundation frame extraction, and native interop. |
| `MainWindow.Timeline.cs` | Ordered source-time trims, edited-time playback mapping, animated filmstrip geometry, and selection. |
| `MainWindow.Export.cs` / `Export/` | Save dialog integration, source inspection, per-stream export plans, size estimates, and cancellable writing. |
| `tools/PlaybackBenchmark/` | Standalone Release benchmark and FFmpeg fixture generator. Both run independently of the editor build. |
| `Controls/RulerSlider.xaml` / `Controls/RulerSlider.xaml.cs` | Shared horizontal scrolling ruler slider reused by **Adjust** and **Filters**. Fixed center yellow marker, continuous smooth drag between ticks, snap-on-release `DoubleAnimation`, click-to-snap, 1-unit keyboard stepping, and single whole-number drag-only readout (`DragValueText`). |
| `Themes/Theme.Dark.xaml` | Dark palette (`#000000` window background, `#161618` floating panel, `#FFFFFF` selected Adjust fill & Filter outline, `#FFD60A` active yellow). |
| `Themes/Theme.Light.xaml` | Light palette (`#FFFFFF` window background, `#F2F2F7` floating panel, `#1C1C20` selected Adjust fill, `#000000` Filter outline, `#EAB308` active yellow). |
| `Themes/Typography.xaml` | Bundled **Manrope** pack font URI (`Font.Primary`) and icon font (`Segoe Fluent Icons, Segoe MDL2 Assets`). |
| `Themes/Controls.xaml` | Reusable flat styles/templates: pills (`Button.PillOpen`, `Button.PillCancel`, `Button.PillDone`, `Button.GearIcon`), segmented options (`RadioButton.SegmentOption`), `Toggle.PlayPause`, `Button.MuteToggle`, `Thumb.TrimHandleLeft`/`Right`, `Slider.PlayheadScrubber`, `Slider.AudioVolume`, `RadioButton.AdjustCircle` (with `SelectedFill` fade), `RadioButton.FilterSquare` (with `SelectedOutline` fade), `RadioButton.CropPreset`, `Button.TimelineIcon`, `ScrollBar.TimelineRow`, `ComboBox.ModalDropdown`, `ScrollViewer.ToolStrip`. |
| `Assets/Fonts/` | Bundled `Manrope-Regular.ttf`, `Manrope-Medium.ttf`, `Manrope-SemiBold.ttf`, `Manrope-Bold.ttf`, and `OFL.txt`. |
| `Assets/Samples/` | Offline placeholder images: `sample-frame.png` (1280×720), `thumb-01.png`–`thumb-08.png` (240×135), and `filter-*.png` (10× 128×128 squares). |

## 3. Per-Tab & Control Inventory

All five tabs share the same floating panel height (`240.0px` at normal launch, `ToolPanelsHost.Height="152"`). Switching tabs crossfades via cancellation-safe `_transitionVersion`.

- **Video (`VideoToolPanel`)** — Visible **only** when `Video` is selected. Contains `PlayPauseButton`, scrollable `TimelineScrollViewer` / `TimelineHost`, true rounded `RectangleGeometry` (`r=8`) clip on `FilmstripWell`, 8 static thumbnails (`FilmstripThumbnails`), dimmed masks extending to handle midpoints (`TrimMaskLeft`, `TrimMaskRight`), `TrimSelectionOutline` ending at inner handle edges, rounded asymmetric trim handles (`TrimStartHandle`, `TrimEndHandle`, gray at full range / yellow when trimmed), `PlayheadSlider` aligned flush to handle inner edges at exact `00:00.0` and `01:24.0` (or exact trimmed endpoints), playback, drag, and brief-click timestamp bubble (`PlayheadTimestampBubble`), lower row with distinct `TimelineHorizontalScrollBar`, and circular buttons in order: `ZoomOutButton`, `ZoomInButton`, `AddVideoButton`, `RemoveVideoButton`. Horizontal panning supports `PreviewMouseWheel` and `WM_MOUSEHWHEEL` (`0x020E`) touchpad swipes.
- **Audio (`AudioToolPanel`)** — Single centered row: crossfading mute/unmute button (`AudioMuteButton`, dynamic `"Mute audio"` / `"Unmute audio"` accessible name), shortened `240px` `AudioVolumeSlider` with elastic drag overshoot/bounce and animated mute/unmute volume restoration (`_savedVolumeBeforeMute` captured before animation), percentage readout (`AudioVolumeText`), and sliding pill segmented control (`Default`, `Stereo`, `Mono`).
- **Adjust (`AdjustToolPanel`)** — Starts with no tool selected (`SelectedAdjust == ""`) and ruler hidden (`Opacity == 0`). Selecting any of the 14 circular icon buttons (`EXPOSURE` with large `±` glyph and no inner circle, `HIGHLIGHTS`, `SHADOWS`, `CONTRAST`, `BRIGHTNESS`, `BLACK POINT`, `SATURATION`, `VIBRANCE`, `WARMTH`, `TINT`, `SHARPNESS`, `DEFINITION`, `NOISE REDUCTION`, `VIGNETTE`) fades the label and shared `AdjustRulerSlider` in, switches button fill smoothly (white+dark icon in dark mode, black+light icon in light mode), and retains per-tool values in `AdjustValues`. Signed tools use `-100..+100`; `SHARPNESS`, `DEFINITION`, and `NOISE REDUCTION` use `0..100`.
- **Filters (`FiltersToolPanel`)** — 10 rounded-clipped square static thumbnails (`ORIGINAL`, `VIVID`, `VIVID WARM`, `VIVID COOL`, `DRAMATIC`, `DRAMATIC WARM`, `DRAMATIC COOL`, `MONO`, `SILVERTONE`, `NOIR`) with smooth-fading outline (white in dark mode, black in light mode). Shared `FilterIntensitySlider` (`0..100`) is hidden on `ORIGINAL` and retained per filter in `FilterIntensities`.
- **Crop (`CropToolPanel`)** — Horizontally scrollable row of 18 presets (`FREE`, `ORIGINAL`, `SQUARE`, `FLAT`, `SCOPE`, `9:16`, `16:9`, `4:5`, `5:4`, `3:4`, `4:3`, `2:3`, `3:2`, `5:7`, `7:5`, `1:2`, `2:1`, `CUSTOM`) with constant button geometry (zero shift/resize) and a single non-hit-testable sliding overlay outline (`CropSelectionOverlay`) kept aligned on scroll and resize.
- **Temporary Theme Switch (`ThemeToggleButton`)** — Circular gear immediately right of `OpenVideoButton`. Calls `App.ApplySystemTheme(!app.IsLightThemeActive)` without resetting editor state; tooltip and accessible name announce the target theme.
- **Save Video Dialog (`SaveVideoModalOverlay` / `SaveVideoModalCard`)** — Opens on `Done` click with pop-in scale+fade animation; dismisses on `Cancel`, backdrop click, or `Escape` with fade-out keeping the modal active until completion. First-open `SaveQualityIndicator` (`Save in Original Quality` | `Custom`) renders immediately via `UpdateLayout()`. Switching to `Custom` reveals `SaveCustomOptionsPanel` (`SaveResolutionCombo`, `SaveFrameRateCombo`, `SaveQualityCombo`) whose selections persist when toggling back. Clicking `SaveFilenameLink` opens inline `SaveFilenameTextBox`; extension stays tied to `SaveContainerIndicator` (`MP4`, `MOV`, `MKV`).

## 4. Local Video Preview

- **Input.** Plain `dotnet run` and the Release executable start empty. Use `dotnet run -- --sample-preview` for the bundled review state. `OnOpenVideoClick` defaults to a combined Windows picker filter for local `.mp4`, `.mkv`, and `.mov`. Playback coverage includes H.264 with AAC-LC and video-only H.264 in each container. The installed Windows media stack determines decoding support.
- **Open and replace.** `OpenPreviewClip` stages a fresh `PreviewPlayback` instance in `PreviewMediaHost`. The adapter uses a manually controlled WPF `MediaElement` with scrubbing enabled. After `MediaOpened` confirms that the source has video and a positive duration, the editor swaps to it, fits the timeline, and resets the playhead and trim. The active clip stays in place if the candidate fails or times out after 20 seconds. Canceling the picker keeps the current state. Failure messages appear beside Open video.
- **Backend.** WPF `MediaElement` opens the original clip first. An optional local FFmpeg helper can prepare compatible audio after a missing-decoder error on an MKV. The prepared copy uses the same WPF playback adapter and timeline as a native open. `PreviewPlayback.OriginalSource` always identifies the selected file. Only the WPF playback element uses the compatibility copy's playback URI.
- **Playback and trim.** Play/Pause and Space share `TogglePlayback`. A 25 ms dispatcher timer follows the active player's source time and maps it to the edited playhead. Filmstrip presses and thumb drags seek through `SeekPreview`. Dragging pauses playback and resumes it on release when the release precedes the edited end. The slider follows the current display layout. The preview pauses at the edited end and playing again restarts at the first clip's retained in-point.
- **Limits.** Windows decoder seek granularity and dispatcher scheduling affect the displayed frame and trim stop timing. Clip changes can briefly show the next decoder opening. Drag-and-drop and processing for the Audio, Adjust, Filters, and Crop tabs remain future work.

### Timeline frame extraction

- Fit view uses 16 samples for a native single clip and 12 for a clip using compatible audio. Multiple clips share the strip in proportion to duration. Visible tiles request canonical samples from the clip cache. The rounded filmstrip clip and trim overlay cover the neutral background and the individual clip strips.
- A video-only Windows Media Foundation Source Reader runs on a worker thread. It primes the first tile from the original source during validation and obtains duration from the presentation descriptor when playback duration is unavailable. It publishes frozen bitmaps progressively, up to 192 pixels on the longest edge. On a long GOP it advances between nearby tiles to avoid repeatedly decoding the same prefix. [Windows Media Foundation Source Reader](https://learn.microsoft.com/en-us/windows/win32/medfound/processing-media-data-with-the-source-reader)
- The cache holds up to 16 clips with up to 16 frames per clip. One reader runs at a time with a cooperative 30-second budget per job. Zoom, pan, and trim reuse cached samples. Removal, replacement, and cache eviction cancel stale work. Missing frames remain neutral.

## 5. Editor Actions & Placeholders

| Control | Current Behavior (Exact) |
|---|---|
| `SamplePreviewImage` | Static bundled PNG (`sample-frame.png`) loaded for explicit `--sample-preview` review. |
| `OpenVideoButton` | Opens the Windows file picker for local MP4, MKV, and MOV preview. |
| `CancelButton` | Top-right red pill; no click handler or command bound. Disabled in the empty state. |
| `PlayPauseButton` | Controls the current local clip. The bundled sample retains its visual toggle for UI review. |
| `AddVideoButton` | Opens the combined MP4, MKV, and MOV picker and appends a validated clip. |
| `RemoveVideoButton` | Removes the selected clip in a sequence or the sole clip in a one-clip timeline. |
| `OpenClipClipGoButton` | Inside Save Video modal; no click handler or external process launch wired. |
| `SaveConfirmButton` | Chooses a destination, requests approval if the plan encodes, and starts cancellable export. |
| `ThemeToggleButton` | Temporary live dark/light toggle (intended to be repurposed or removed later). |

## 6. Codex Integration Points

No MVVM framework or data-binding ViewModel is currently present. Controls expose clear `x:Name` identifiers and code-behind state properties ready to bind or move into a ViewModel:

| Area | Sample State to Replace | Controls / Properties to Reuse | Commands / Bindings to Add |
|---|---|---|---|
| Drag/drop | `AllowDrop="True"` | `OpenPreviewClip`, `EmptyStateLayer` | Add `DragOver`/`Drop` handlers if needed. |
| Thumbnails | Timeline frames in `ClipThumbnails`, bundled images in `FilmstripThumbnails` for sample review | `FilmstripWell`, `VideoThumbnailReader` | Use the current fixed-slot cache for timeline display. |
| Timeline trim & zoom | `TimelineClip.TrimStart`, `TimelineClip.TrimEnd`, `_timelineZoom` | `TrimStartHandle`, `TrimEndHandle`, `TrimStartRatio`, `TrimEndRatio`, `SetTrimRange(s, e)`, `SetTimelineZoom(z)` | Live source trims and a separate display range. The sample UI retains its ratio-based state. |
| Clip management | Ordered `TimelineClip` records in `_clips` | `AddVideoButton`, `RemoveVideoButton`, `TimelineClip.OriginalSource` | Export snapshots the ordered original-source paths and per-clip trim intervals. |
| Audio | `_isMuted`, `_savedVolumeBeforeMute`, `AudioVolume`, `AudioChannelMode` | `AudioMuteButton`, `AudioVolumeSlider`, `AudioDefaultTab`/`Stereo`/`Mono` | Bind volume (`0..100`), mute flag, channel mode to audio pipeline. |
| Adjustments | `AdjustValues` (`Dictionary<string, double>`) | `SelectedAdjust`, `AdjustRulerSlider` (`-100..100` signed, `0..100` unsigned) | Apply values to live preview shader/pipeline and export graph. |
| Filters | `FilterIntensities`, static `filter-*.png` | `SelectedFilter`, `FilterIntensitySlider` (`0..100`) | Generate filter previews from real video frame; wire active filter + intensity. |
| Cropping | `SelectedCropPreset` (`"FREE"`..`"CUSTOM"`) | `CropPresetsRow`, `CropSelectionOverlay` | Add live preview crop overlay rectangle and custom dimension editor for `CUSTOM`. |
| Export / Save | `ExportPlan`, `SaveVideoModalOverlay` | `TimelineClip.OriginalSource`, quality and container tabs, resolution, frame rate, codec and quality selectors, inline filename, and `SaveConfirmButton` | Follow the [export preservation contract](#11-export-preservation-contract) for future editing features. |

## 7. Release Verification Results

### Independent Release build

The initial restore and Release build passed with zero warnings and errors. The post-change Release build also passed with zero warnings and errors.

### Independent UI checks

An independent WPF STA harness passed **39 checks** against the updated Release assembly. It covered theme colors and gear accessibility, panel heights, sample timeline geometry and trim endpoints, zoom and pan state, unwired actions, and the Audio, Adjust, Filters, Crop, and Save dialog controls.

### Independent real-video checks

The foreground Windows run passed **39 checks** using [MDN’s flower MP4](https://interactive-examples.mdn.mozilla.net/pages/tabbed/video.html) and the [Sintel trailer](https://media.w3.org/2010/05/sintel/trailer.mp4). It exercised the native picker, visible decoded frames at open and after a paused seek, play/pause, click and thumb-drag seeking, full and trimmed endpoints, stopping and restarting, scrollbar and mouse-wheel pan, zoom and pan state preservation, cancel, corrupt-file rejection, replacement, and superseded load isolation.

Physical touchpad horizontal panning, visual animation timing, and live Windows system theme switching remain pending.

### Antigravity baseline

Antigravity reported **38 automated checks** passing against the pre-playback **Release** assembly in an offscreen .NET 8 WPF STA harness. The original harness is absent from the project.

- **Passed:** Dark (`#000000`) & Light (`#FFFFFF`) themes; gear toggle label/tooltip + state preservation; equal `FloatingBottomPanel` height across all 5 tabs; flush playhead alignment at exact `00:00.0` & `01:24.0` (full & trimmed); one-step Zoom In (`1.5×`) clip/scrollbar update; pan preservation of playhead & trim; one-step Zoom Out (`1.0×`) immediate restoration (`offset=0`) preserving trim; `AddVideoButton` & `RemoveVideoButton` leave timeline unchanged; Audio `240px` slider, mute zeroes & unmute restores `73%`; Adjust starts unselected/hidden, signed `-34`/`+47` stick on release and persist, `SHARPNESS`/`DEFINITION`/`NOISE REDUCTION` clamp at `0`; Filters `ORIGINAL` hides ruler, `VIVID` retains `64`; Crop 18 presets with zero layout shift on `ORIGINAL`; Save Video dialog first-open & reopen pill width `>180px`, `Custom` options visibility & persistence, container extension update (`.mkv`).
- **Failed:** None.
- **Could not be run:** Live foreground desktop mouse-wheel/touchpad panning, real-time animation timing inspection, and OS registry theme switching.

### MKV and MOV milestone verification

- Baseline and updated Release builds passed with zero warnings and errors. The previous harness in `obj/PreviewVerification` passed 39 UI checks and 39 foreground MP4 checks.
- A direct WPF decoder probe passed four checks for rendering and playback clock advance after opening the H.264/AAC MKV and MOV.
- The extended foreground suite passed 84 checks across MP4, MKV, and MOV. Each container rendered, played, paused, sought by click and thumb drag, stopped at the trim end, and restarted at trim start. Windows audio endpoint metering verified that the AAC tracks emitted audio during playback and went quiet on pause. Video-only variants also rendered and played.
- The suite rejected a corrupt file in each container and an unsupported FFV1 MKV, preserving the active preview and timeline. Successful replacements reset to the new clip’s full range and fit view.
- Phone-recorded HEVC MOV, other codec combinations, physical touchpad panning, live Windows theme switching, and visual animation timing remain unverified.

## 8. Repeatable Playback Benchmark

Run on a foreground Windows desktop without other windows covering the editor. Use the same display, power settings, fixture files, and test procedure for each build.

The fixture generator uses FFmpeg 8.0.1 Essentials for Windows x64. The archive used here was about 101 MiB and the extracted toolkit about 296 MiB. It lives under `obj/PlaybackTools` for testing and ships zero bytes with the app. [FFmpeg Windows builds](https://www.gyan.dev/ffmpeg/builds/)

Run these commands in PowerShell from the project root. The archived source is used to build a separate baseline without modifying the working tree.

```powershell
New-Item -ItemType Directory -Force obj/PlaybackTools | Out-Null
curl.exe -fL -o obj/PlaybackTools/ffmpeg-8.0.1.zip https://github.com/GyanD/codexffmpeg/releases/download/8.0.1/ffmpeg-8.0.1-essentials_build.zip
Expand-Archive obj/PlaybackTools/ffmpeg-8.0.1.zip obj/PlaybackTools -Force
$ffmpeg = (Resolve-Path 'obj/PlaybackTools/ffmpeg-8.0.1-essentials_build/bin/ffmpeg.exe').Path
& tools/PlaybackBenchmark/New-PlaybackFixtures.ps1 -Ffmpeg $ffmpeg

git archive --format=zip -o obj/PlaybackBaselineSource.zip f61343e4cb6b0654c2818115b01d116efc73d4d3
Expand-Archive obj/PlaybackBaselineSource.zip obj/PlaybackBaselineSource -Force
dotnet build obj/PlaybackBaselineSource/REViceEditor.csproj -c Release
dotnet build REViceEditor.csproj -c Release

$editorBuilds = @{
    before = (Resolve-Path 'obj/PlaybackBaselineSource/bin/Release/net8.0-windows').Path
    after = (Resolve-Path 'bin/Release/net8.0-windows').Path
}

foreach ($phase in 'before', 'after') {
    $runner = Join-Path (Get-Location).Path "obj/PlaybackBenchmark/$phase"
    dotnet build tools/PlaybackBenchmark/PlaybackBenchmark.csproj -c Release "-p:EditorBuild=$($editorBuilds[$phase])" -o $runner
    if ($LASTEXITCODE -ne 0) { throw "Benchmark build failed for $phase" }

    $extensions = if ($phase -eq 'before') { 'mp4' } else { 'mp4', 'mkv', 'mov' }
    foreach ($extension in $extensions) {
        1..3 | ForEach-Object {
            dotnet (Join-Path $runner 'PlaybackBenchmark.dll') "obj/PlaybackFixtures/test-720p.$extension"
            if ($LASTEXITCODE -ne 0) { throw "Benchmark failed for $phase $extension" }
        } | Tee-Object -FilePath "obj/PlaybackFixtures/$phase-$extension.jsonl"
    }
}

# Alternate builds to check for changes in machine conditions between batches.
$interleaved = @{ before = @(); after = @() }
foreach ($phase in 'before', 'after', 'after', 'before', 'before', 'after') {
    $runner = Join-Path (Get-Location).Path "obj/PlaybackBenchmark/$phase/PlaybackBenchmark.dll"
    $result = dotnet $runner 'obj/PlaybackFixtures/test-720p.mp4'
    if ($LASTEXITCODE -ne 0) { throw "Interleaved MP4 benchmark failed for $phase" }
    $interleaved[$phase] += $result
}
foreach ($phase in 'before', 'after') {
    $interleaved[$phase] | Set-Content -Path "obj/PlaybackFixtures/interleaved-$phase-mp4.jsonl"
}
```

The harness loads the specified Release assembly and runs the production WPF startup and `OpenPreviewClip` path in its own process. **Startup, first-frame, and seek times are estimates** from foreground screen-pixel changes sampled at roughly 15 ms intervals. Startup starts before WPF app construction and excludes process launch. The current harness uses the visible Open video button as the startup signal so it works in both startup states. The historical container results below used the visible bundled sample. First-frame timing starts when the path is submitted to the editor and excludes picker interaction. Seek timing starts when the paused slider value is set to 2, 11, 4, or 9 seconds and ends when a visibly different frame is sampled. Use a changing fixture so frame changes are observable.

Idle working set is sampled 1.2 seconds after the startup visual signal. Peak working set is the process high-water mark through all measurements. Playback CPU is the process CPU-time delta over eight wall-clock seconds divided by the logical processor count. Process figures include the in-process harness and exclude GPU utilization and other processes.

### Test machine and fixture

- HUAWEI NBLK-WAX9X, AMD Ryzen 7 3700U (4 cores, 8 logical processors), Radeon RX Vega 10, 7,448,702,976 bytes of physical RAM reported by Windows (6.94 GiB).
- Windows 11 Pro x64, build 26300, .NET SDK 8.0.428, interactive desktop, High performance power plan.
- Synthetic 1280 × 720 at 30 fps, 24 seconds, H.264 High profile (yuv420p, one-second GOP) and mono AAC-LC at 48 kHz. The files are approximately 10.8 MiB and 3.8 Mb/s. FFmpeg stream hashes matched across the MP4, MKV, and MOV remuxes for both encoded tracks. The silent fixtures carry the same video stream.
- The 4 GB RAM and two-vCPU target remains unverified. No usable Windows guest or constrained Windows runner was available.

### Measurements

Each row is the median of three fresh Release processes. The seek column is the median of 12 paused seeks per row. Timing values are in milliseconds and the first-frame range shows the shortest and longest of the three trials.

| Build and container | Startup est. | First frame est. (range) | Idle working set | Peak working set | Playback CPU | Seek est. |
|---|---:|---:|---:|---:|---:|---:|
| Before MP4, initial | 1,655 | 2,039 (2,003–2,254) | 127.7 MiB | 191.0 MiB | 5.30% | 601 |
| After MP4, initial | 1,642 | 3,202 (3,201–3,468) | 130.4 MiB | 198.3 MiB | 5.67% | 600 |
| After MKV | 1,582 | 3,218 (2,039–3,219) | 130.6 MiB | 199.1 MiB | 7.08% | 600 |
| After MOV | 1,610 | 2,040 (2,039–3,268) | 130.4 MiB | 198.6 MiB | 6.02% | 600 |
| Before MP4, interleaved | 1,616 | 3,252 (2,022–3,451) | 130.5 MiB | 199.3 MiB | 6.76% | 600 |
| After MP4, interleaved | 1,736 | 3,252 (2,022–3,402) | 130.4 MiB | 198.4 MiB | 5.84% | 600 |

The initial MP4 batches showed a longer first-frame time and higher working set after the change. Those differences disappeared when the builds were alternated on the same fixture. Both builds had first-frame estimates from about 2.0 to 3.4 seconds and paused seek estimates around 600 ms. The comparison showed no clear MP4 playback regression on this machine. Raw trial records are in `obj/PlaybackFixtures/*.jsonl` in the verification workspace.

## 9. Empty Startup and Thumbnail Milestone

### Picker and startup checks

The older playback executable in `obj/PlaybackBaseline` showed the native `MP4 video (*.mp4)` filter from commit `f61343e`. Before this milestone’s edits, plain `dotnet run` already showed all three types in the working checkout. The older executable demonstrates the MP4-only behavior. The exact executable behind the original report was unavailable. The current picker sets the combined filter as filter index 1.

Final Debug and Release builds passed with zero warnings and errors. In both plain `dotnet run` and the Release executable, the empty view appeared on startup and remained after canceling the picker. In an actual Windows picker folder with three named fixtures, all three entries were visible under the default filter. Selecting each list item and pressing Open yielded working MP4, MKV, and MOV playback.

### Thumbnail and playback checks

- Passed 39 UI checks with `--sample-preview`, 39 foreground MP4 playback checks and 34 thumbnail workflow checks against Release.
- Verified eight distinct 192-pixel-wide frames for each changing 720p MP4, MKV and MOV fixture. Each of the 24 thumbnails matched the closest independently decoded reference for its slot midpoint.
- Verified playback during queued and active extraction, real replacement during extraction on an 80-second long-GOP fixture, cancellation of the old job, and isolation of the replacement’s slots.
- Verified cache identity through zoom, pan and trim, exact trimmed playhead bounds, filmstrip rounding, and preservation of the current clip, edit and cached frames after picker cancellation and a corrupt candidate.

### Repeating the thumbnail performance comparison

Use the existing 720p MP4 fixture from section 8 and the pre-thumbnail Release snapshot retained in `obj/ThumbnailBaseline`. That snapshot includes the combined picker from the preceding milestone. Run on the same visible Windows desktop with the benchmark windows unobstructed.

```powershell
$preThumbnails = (Resolve-Path 'obj/ThumbnailBaseline').Path
dotnet build REViceEditor.csproj -c Release
dotnet build tools/PlaybackBenchmark/PlaybackBenchmark.csproj -c Release "-p:EditorBuild=$preThumbnails" -o obj/ThumbnailBenchmark/before
dotnet build tools/PlaybackBenchmark/PlaybackBenchmark.csproj -c Release -o obj/ThumbnailBenchmark/after

$runs = @{ before = @(); after = @() }
foreach ($phase in 'before','after','after','before','before','after') {
    $result = dotnet "obj/ThumbnailBenchmark/$phase/PlaybackBenchmark.dll" obj/PlaybackFixtures/test-720p.mp4
    if ($LASTEXITCODE -ne 0) { throw "Thumbnail benchmark failed for $phase" }
    $runs[$phase] += $result
}
foreach ($phase in 'before','after') {
    $runs[$phase] | Set-Content "obj/ThumbnailBenchmark/interleaved-$phase.jsonl"
}
```

### Thumbnail performance measurements

The benchmark used the same Windows machine and 720p H.264/AAC MP4 described in section 8. Each interleaved row is the median of three fresh Release processes. Seek is the median of all 12 attempts in that row.

| Build | Startup est. | First visible frame est. (range) | Idle working set | Process peak | Peak sampled during playback | Playback CPU | Seek est. |
|---|---:|---:|---:|---:|---:|---:|---:|
| Before thumbnails | 1,599 ms | 3,234 ms (2,271–3,283) | 127.9 MiB | 194.8 MiB | 194.7 MiB | 6.68% | 600 ms |
| After thumbnails | 1,606 ms | 2,639 ms (2,623–2,639) | 119.4 MiB | 234.0 MiB | 194.0 MiB | 6.98% | 599 ms |

The process high-water mark increased by **39.2 MiB** with thumbnail generation enabled. The sampled working set during playback stayed close to the earlier build. Startup idle working set fell by 8.5 MiB with the empty default. Median time to the first visible frame did not increase in this comparison. The initial pre-change batch varied from 2,020 to 3,851 ms, so treat the opening-time difference as an estimate with run-to-run variation. Raw logs are in `obj/ThumbnailBenchmark/*.jsonl`.

## 10. TrueHD MKV Playback and Space Shortcut

### Reproduction and diagnosis

Plain `dotnet run` reproduced the open failure through the actual Windows picker for all three unchanged files under `Sample-Video`. FFprobe identified these streams.

| File | Duration | Video track | Audio track |
|---|---:|---|---|
| `Amaze.mkv` | 63.500 s | H.264 High level 4.1, 1920×1080, 24 fps, 8-bit `yuv420p`, default | Dolby TrueHD + Atmos, 48 kHz, 8 channels (7.1), default |
| `Natures_Fury.mkv` | 111.177 s | H.264 High level 4.1, 1920×1080, 24 fps, 8-bit `yuv420p`, BT.709, default | Dolby TrueHD + Atmos, 48 kHz, 8 channels (7.1), default |
| `Spheres.mkv` | 30.905 s | H.264 High level 4.1, 1920×1080, 24000/1001 fps, 8-bit `yuv420p` | Dolby TrueHD + Atmos, 48 kHz, 8 channels (7.1), default, tagged “Surround 7.1” |

Each has one video track followed by one audio track. A standalone WPF `MediaElement` returned `COMException 0xC00D109B` (`NS_E_WMPCORE_CODEC_NOT_FOUND`) for each file. Two control MKVs remuxed from `Amaze.mkv` opened in the same WPF probe with its H.264 video copied unchanged. One omitted audio and one used stereo AAC. The controls isolate this machine's decoder failure to TrueHD audio. Windows Media Foundation also extracted thumbnails from the original video tracks of all three. [Microsoft HRESULT reference](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-erref/705fb797-2175-4a90-b5a3-3918024b10b8)

### Compatibility helper

On this MKV decoder error, REVice can run a local FFmpeg executable in the background. It copies the video stream, converts the first audio track to 192 kb/s stereo AAC, and opens the resulting MKV through the same WPF player. The original remains the source for thumbnails and future exports. The temporary copy's stereo audio is for playback only and carries no Atmos metadata. A new file choice or window close cancels pending preparation. A failed preparation or failed WPF retry preserves the current edit. With the helper absent, the editor identifies the missing Windows decoder and FFmpeg helper.

The fallback uses a single optional executable instead of a second playback engine. The Gyan FFmpeg 8.0.1 Essentials executable used here is **99,264,000 bytes (94.7 MiB)**. Normal `dotnet publish` excludes it. For project-local use, place an FFmpeg executable that supports Matroska, TrueHD decoding, and AAC encoding at `tools/PreviewCompatibility/ffmpeg.exe` before building. Debug and Release builds copy that optional file beside the editor. An installed copy can use an executable placed beside `REViceEditor.exe`. [FFmpeg Windows builds](https://www.gyan.dev/ffmpeg/builds/)

The editor needs a writable `preview-cache` directory beside its executable for the compatibility copy. Preparation takes time and temporary disk space proportional to the copied video. Normal replacement and close release the copy. Abrupt termination can leave a file in that directory.

### Space shortcut

The window intercepts unmodified Space on preview key-down and calls the same playback action as the Play/Pause button. Handled repeats do not toggle playback. Save dialog controls and text fields receive their normal input. When the save overlay covers an editor control that still has focus, Space cannot activate the covered control. With no active video, Space has no playback action.

### Verification

- Plain `dotnet run` opened, played, paused, and sought each exact sample through Open video after staging the optional helper. The Release foreground harness passed 22 sample checks, including rendered frames after seeking, audio measured at the Windows output endpoint, thumbnails from the original sources, and cancellation and cleanup when a native open superseded audio preparation.
- All three source files matched their original SHA-256 checksums. The independent WPF failure log and verification output are under `obj/MkvDiagnostics`.
- The native regression suite passed 84 foreground checks with known-good H.264/AAC and video-only MP4, MKV, and MOV. The missing-helper run passed five checks, including preservation of the active clip, playhead, trim, zoom and thumbnail cache.
- The foreground keyboard suite passed 44 checks. It covered the Play/Pause button, timeline scrubber, zoom button, Audio volume and mute controls, tools on Adjust, Filters and Crop, key repeats and release, restart at trim end, empty startup, save modal focus, and typing a space in the filename.
- Debug and Release built with zero warnings and errors. A Release publish verified that the optional helper is excluded.

## 11. Export Preservation Contract

Preserve each selected source file and change only what the user explicitly edits or approves. Every `TimelineClip.OriginalSource` is assigned when the clip is created and retained when preview preparation retries the open. Export reads audio and video from these original paths and writes a separate output. The temporary AAC preview belongs exclusively to playback.

### Preserve streams independently

- Decide what to copy or encode per track. **Save in Original Quality** must prefer copying the original encoded streams when the requested edit and container permit it. An encode using similar settings changes the encoded data.
- For untouched video, preserve the original codec, encoded quality, resolution, frame rate or variable frame timing, and relevant color, HDR, and orientation metadata wherever the destination can represent them. A trim-only export copies the retained encoded video packets whenever the cut permits. A shorter output can have a different average bitrate even when every retained packet was copied.
- For untouched audio, preserve the original codec, channel layout, and tracks. In a compatible MKV, copy TrueHD/Atmos intact. A video-only edit or stereo AAC preview must never cause an audio downmix.
- For an audio-only edit, copy untouched video whenever the output permits it. For a video-only edit such as a crop or filter, encode the changed video as needed and copy untouched audio whenever the output permits it. Preserve unrelated settings wherever the chosen encoder and container support them.

### Resolve preservation trade-offs before saving

If the container or an exact cut prevents copying, identify each affected stream and explain the reason before export. For example, the container may not carry TrueHD, or a video cut may require frames that depend on packets before the selected boundary. Offer a compatible container or, when appropriate, a nearby boundary that permits copying. Ask for approval before converting any stream the user expected to preserve. An explicit edit or approved export plan must cover every codec change, downmix, and track removal.

### Export acceptance checks

1. Perform a compatible trim on a `Sample-Video` MKV without effects or audio edits. Compare the output's retained H.264 and TrueHD/Atmos packet payloads in order against the corresponding packets from the original source. Check track mapping and packet counts. Account for timestamp rebasing and reversible container framing without treating a changed coded payload as a copy. Codec labels, average bitrate, and channel counts alone do not verify preservation.
2. Make an audio-only edit and verify the untouched video payloads came from the original encoded stream when the output supports it. Make a video-only edit and verify the untouched audio payloads and track layout came from the original, including TrueHD/Atmos in a compatible MKV. Run the video-only case with the stereo fallback active to verify it cannot become export audio.
3. Choose an incompatible container and an exact trim that needs re-encoding in separate tests. Verify the editor identifies the affected streams, offers applicable preservation options, and requests approval before writing an output that converts an untouched stream. Verify that canceling preserves the source and edit.

### Source tracking verification

The source-tracking milestone passed 22 playback-side checks. Each `Sample-Video` MKV retained its original path while a separate stereo AAC copy played and sought. A native MP4 opened directly from its original, and replacing the fallback clip removed its temporary copy. The three original MKVs matched their pre-test SHA-256 checksums. The playback log is in `obj/MkvDiagnostics/source-preservation.txt`. See §13 for the export milestone's packet comparisons.

## 12. Dense Thumbnails and Multi-Clip Timeline

### Thumbnail timing

The Release STA harness timed file submission to the first visible tile with an assigned image and to the last visible tile with an assigned image at fit zoom. The before and after runs used the same four files and sampled the UI dispatcher at about 10 ms. These measurements include image delivery to WPF and estimate when the strip becomes visible. They exclude picker interaction and display scan-out.

| Source | Tiles before → after | First thumbnail before → after | Full strip before → after |
|---|---:|---:|---:|
| `Amaze.mkv` | 8 → 12 | 6.58 → 4.59 s | 13.61 → 12.71 s |
| `Natures_Fury.mkv` | 8 → 12 | 6.43 → 6.12 s | 7.93 → 7.35 s |
| `Spheres.mkv` | 8 → 12 | 2.45 → 1.80 s | 8.78 → 5.50 s |
| `test-720p.mp4` | 8 → 16 | 0.91 → 0.39 s | 1.40 → 1.12 s |

The old MKV path waited until audio preparation and WPF open completed before starting any thumbnail. In the updated run, audio preparation took approximately 2.99, 5.05, and 1.23 seconds for the three MKVs in table order. Reopening the prepared copy took another 0.66, 0.33, and 0.34 seconds. The original video reader finished the first tile during validation, so that tile could appear as soon as playback committed the clip. A failed candidate never replaces the visible strip.

FFprobe showed roughly ten-second keyframe intervals in Amaze and Spheres and roughly one-second intervals in Natures Fury. The higher-bitrate Natures Fury filled faster than Amaze in the initial runs. Reader traces put the remaining delay in seeking and decoding. For example, the final Amaze reader took about 0.12 seconds to set up and about 8.24 seconds overall, consistent with the 8.12-second gap from the first tile to the filled strip. A 16-tile trial using separate seeks took 18.49 seconds for Amaze and 13.80 seconds for Spheres. The compatibility path now uses 12 tiles with sequential decoder reuse inside long GOPs. No additional runtime dependency was required.

### Earlier timeline behavior and verification

- Open video replaces the sequence. The plus button uses the same combined picker to validate and append a distinct clip, including repeated uses of one file. Appending resets trim to the complete sequence. The timeline maps overall time to local clip time and opens one playback clip at a time. File validation can briefly open a separate paused player. Clip boundaries can have a short decoder-opening gap.
- Pressing the filmstrip seeks within the trim bounds. Holding and moving scrubs across boundaries. Clip selection follows the initial press and is independent of the clip playing. Outside clicks clear selection, while the timeline controls and the file picker actions preserve it. Multi-clip selection leaves the chosen thumbnails at full brightness and applies a stronger neutral gray overlay to the others. In a one-clip timeline the sole clip is the implicit trash target with no selection overlay.
- Removing a clip closes the gap and shifts the playhead and trim by the removed interval. If the retained trim interval would be shorter than the minimum gap, the remaining timeline becomes the full trim range. Removing the sole clip restores the empty view. Each timeline record retains its original source and owns any compatibility copy until removal or replacement. The export preservation contract remains applicable.
- Debug and Release builds passed with zero warnings and errors. The foreground harness passed 31 mixed-container checks, 44 Space-key checks, 39 playback checks, and 22 original-source and compatibility checks. It covered actual picker append and cancellation, rejection of a bad append, selection and deselection, click and held scrubbing, cross-clip playback, exact trim stop and restart, zoom and pan state, cache reuse, and first, middle, last, and sole clip removal. All three `Sample-Video` SHA-256 hashes matched. The timing and foreground logs are under `obj`.

### Timeline presentation refinement

The timestamp follows the playhead during playback and stays visible while the next clip opens. Paused clicks retain the timed fade, and paused drags retain the callout until release. Multi-clip junctions use a four-DIP visual gap with rounded ends and the floating panel brush. The timed columns and trim geometry still use the original clip durations. Selection uses neutral dimming on the other clips, with the yellow accents reserved for the playhead and trim indicators.

Debug and Release built with zero warnings and errors. The two-clip foreground harness passed 40 presentation checks across dark and light themes and 31 multi-clip regression checks. It verified the callout through a playback junction and while zoomed and panned, paused click and drag behavior, gap width and corner clipping, selected and unselected appearance, and exact overall trim bounds.

## 13. Per-Clip Trim and Save Video

### Timeline model

Each clip stores `TrimStart` and `TrimEnd` in seconds from the original source start. `Start` and `End` locate its retained footage in the edited sequence. The playhead clock, playback junctions, and export use these edited positions. A separate display layout expands the selected filmstrip to its full source duration and clips other filmstrips to their retained footage. Selection transitions ease over 160 ms and reuse cached frames. The playhead is remapped against the displayed strip as it animates. The layout reserves grip space only beside the selected strip and leaves a ten-DIP visual seam at ordinary junctions. The seams and grip space contribute no edited time.

The editor selects the first clip on open. Append and outside clicks keep the selection. Removing the selected clip selects the next clip, or the previous clip when removing the last. Only the selected clip shows handles and outside-trim shading. The selected clip's preview uses the same retained ranges as the rest of the sequence. Play at the edited end restarts at the first clip's saved trim start.

Full-range grips and outline use the theme's gray trim brush. A saved in-point or out-point inside the source switches them to yellow. During a grip drag, the separate trim timestamp reports the selected clip's source time. The playhead timestamp continues to report edited sequence time. The local STA harness `--trim-layout` covers both themes with `Amaze.mkv` and `Spheres.mkv`, including restoring full range by dragging, switching the selected edge clip, cancellation, zoom, pan, and resize.

### Save plan and approval

- `MainWindow.Export` snapshots `TimelineClip.OriginalSource` and the saved boundaries. `ExportTools` inspects original metadata and packet sizes. Metadata is reused by path, size, and last write time. A trimmed source is indexed when Save Video is opened. The editor caches up to six packet indexes with a combined 600,000-packet limit. Sizing and plan refresh use the prepared per-track summaries after inspection. The exporter checks the inspected sources and holds read-only handles through export.
- `ExportPlanner` evaluates stream copy independently for each track. A copied trim needs an independent start packet, such as a video keyframe or a TrueHD sync packet, and a compatible end boundary. Packet timing is read at the source's reported precision. The planner offers a container that can preserve every track when possible. Custom can retain compatible video when the plan only needs audio conversion. The approval lists each copy or conversion, output settings, and the current estimate. Choosing No starts no export process.
- H.264 is the mixed-codec default. The common source codec is preferred for supported H.264, HEVC, and VP9 encoders. Copies retain original frame timing. §14 describes automatic encoding, audio layout, and chapter handling. The approval states the target layout and loss of TrueHD/Atmos metadata where applicable.
- `VideoExporter` stages the clips in order, remuxes the staged segments when joining, and checks trimmed copied packets against the original payload hashes and timestamps. It checks the output track count and duration before moving the result into place. Save uses a new filename. Cancel interrupts the active tool, clears staged output, and leaves the edit available for retry.

### File size estimate

For full passthrough, use the source file sizes as the base, including container data. For other plans, sum known retained packet sizes where indexed, or multiply copied-stream bitrate by retained duration. AAC estimates use 96 kb/s per channel, capped at 512 kb/s per track. The Custom video estimate uses the planned pixel count, rate, and duration with H.264 ranges of 0.04–0.10, 0.06–0.19, or 0.10–0.28 bits per pixel per frame for Low, Medium, and High. HEVC and VP9 estimates use 75% of those ranges. The plan adds 1% plus 4 KiB for mux overhead. Quality-based output varies with footage. Missing source bitrate can make an estimate unavailable. The estimate follows the active tab's approved export plan.

### Tooling and current scope

Save uses standalone FFmpeg and FFprobe 8.0.1 Essentials. FFmpeg was already used for preview compatibility. FFprobe adds 99,066,368 bytes (94.48 MiB) and supplies stream metadata, cut eligibility, and payload verification. Together they use 198,330,368 bytes (189.14 MiB). There are no NuGet additions. Place the Windows executables in `tools/PreviewCompatibility/` before building to copy them beside the Debug and Release editor. Publish retains the existing optional-tool packaging policy. To enable Save in a published folder, deploy both executables beside the editor with the appropriate upstream license materials.

Original Quality refuses unsupported or incompatible track layouts when joining would discard information. Subtitle and attachment remapping and HDR encoding or tone mapping are outside the verified paths. Audio, Adjust, Filters, and Crop panel settings are still UI state. Export requires their defaults until those effects can be applied and disclosed. See §14 for current chapter and Original Quality join behavior.

### Verification and size comparison

Debug and Release builds passed with zero warnings and errors. The foreground harness passed 34 per-clip and Save checks, 44 Space shortcut checks, and four checks exporting with the audio compatibility preview active. The Save checks verified estimate updates, the retained duration, a new approval review after a settings change, and declining without starting export. The engine suite passed 33 checks, including cancellation and staged-output cleanup. A Release publish confirmed the existing optional-tool packaging policy.

The export suite used Windows fixtures with H.264/AAC and the original 7.1 TrueHD/Atmos `Sample-Video/Amaze.mkv`. MP4, MOV, and MKV passthrough retained both fixture streams. Matched clips joined in timeline order and a mixed MOV/MP4 edit with exact source cuts decoded through the exported junction. In the matched test, the decoded color and tone changes were within about 24 ms of each other. Tone timing is estimated with a 25 ms analysis window.

The foreground Save workflow exported `Amaze.mkv` from 0 to 10.417 seconds while the stereo preview fallback was active. FFprobe reported the same ordered packet hashes and presentation timestamps as the originals for 250 H.264 and 12,500 TrueHD packets. The video-only Custom test preserved the full TrueHD packet sequence. The MP4 compatibility case retained the original video packets with an approved AAC audio conversion. The 10.417–20.833-second MKV cut needed audio conversion because its first audio packet was not an independent TrueHD sync packet. The output retained the original video packet data and timing. All three `Sample-Video` original file hashes matched the prior baseline.

| Export plan | Estimate shown (MiB) | Actual (MiB) |
|---|---:|---:|
| H.264/AAC passthrough MP4 | About 0.06 | 0.054 |
| Joined H.264/AAC passthrough MP4 | About 0.11 | 0.106 |
| Full `Amaze.mkv` passthrough | About 140.95 | 139.547 |
| `Amaze.mkv` passthrough trim | About 9.20 | 9.195 |
| `Amaze.mkv`, 240p Custom with copied TrueHD | 52.31–54.75 | 53.265 |
| Moving 720p fixture, balanced Custom | 5.08–15.46 | 8.968 |
| Static-color exact trim, balanced Custom MOV | 0.06–0.12 | 0.030 |
| Mixed trimmed MOV/MP4, balanced Custom MOV | 0.24–0.57 | 0.258 |

Actual size is file length divided by 1,048,576. Display values are rounded to two decimals. The whole TrueHD remux estimate was about 1% high. The flat-color encode came in 0.030 MiB below the lower bound. The ranges are heuristics and can overestimate highly compressible material.

### Repeating the checks

1. Stage both executables, then run `dotnet build -c Debug` and `dotnet build -c Release`. Run the Release editor and open two local clips. Trim each, switch selection, zoom and pan, then play across their retained junction and restart from the edited end.
2. Open `Sample-Video/Amaze.mkv`, set the selected clip to 0–10.417 seconds, then choose Done, MKV, and Save in Original Quality. Save to a new file. Compare `ffprobe -v error -show_packets -show_entries packet=stream_index,pts_time,data_hash -show_data_hash sha256 -of csv=p=0 <source-or-output>` per stream. For this cut, use the original packets with `pts_time < 10.417`. Retain payload order and allow timestamp rebasing for nonzero in-points.
3. Compare the size row before and after changing Custom resolution, frame rate, and quality. Save to a new path, decline the conversion prompt, and verify that the file and staging folder do not appear. Change a setting and repeat. Confirm the new prompt shows the updated estimate before approving. After a successful export, use `(Get-Item <output>).Length / 1MB` for actual MiB. While a longer export is active, cancel and verify that the output is absent and the edit remains usable.
4. In this workspace the existing WPF STA harness under `obj/PreviewVerification` has `--clip-export`, `--fallback-export`, and `--space` modes. Build it in Release, place the tools beside the harness executable, and run each mode on the foreground desktop. The local engine harness is `dotnet run --project obj/ExportChecks -c Release`. These scratch harnesses and fixtures are under ignored `obj`. See `per-clip-foreground-final.txt`, `per-clip-space-final.txt`, `fallback-export-foreground.txt`, `fallback-export-packets.txt`, and `export-engine-verified.txt` there for the run logs.

## 14. Rounded Filmstrips and Original Quality Joins

Each filmstrip clips its own thumbnail and background layer at the eight-DIP radius used at the first timeline edge. The trim-mask layer clips at the same selected strip bounds and radius, including when the handles sit inside the source range. The outline between the handles ends at their flat inside edges. The outer grip corners use eight DIPs. The ten-DIP panel-colored seams and the edited timeline clock are independent of the clipping.

`Amaze.mkv` and `Natures_Fury.mkv` both have 1920×1080 H.264 at 24 fps and 48 kHz TrueHD/Atmos 7.1. Amaze runs 63.500 s and carries no chapter. Natures Fury runs 111.177 s and carries chapter `(01)00:00:00:000` over its full range. The old planner blocked the combined Original Quality save while reporting that it could not remap chapters. The video decoder configuration differs across the two clips. Their audio can be copied intact in a whole-clip MKV join. A trim inside dependent TrueHD packets can still require audio conversion.

- The MKV plan intersects source chapters with each retained interval and offsets the result by the cumulative retained duration. It writes a separate FFmetadata input and verifies the muxed intervals and titles before finalizing. Chapter handling does not change stream-copy decisions. Precise chapter remapping is currently limited to MKV. A chapter-bearing MP4 or MOV plan discloses omission and requires approval, even when both media streams can copy. [FFmpeg metadata format](https://ffmpeg.org/ffmpeg-formats.html#Metadata)
- Original Quality leaves Save available for a supported conversion. It shows the encoded and copied tracks, planned bitrate, frame timing, chapter handling, and size estimate before approval. The default canvas uses the highest retained source pixel count. Custom can set a different resolution. Aspect-preserving scale and padding fit other sources within the output canvas. The H.264 MKV path keeps source presentation cadence. Other encoded paths disclose the fixed frame rate. The automatic encoder uses the highest known source video bitrate, with a packet-size fallback when the video stream lacks bitrate metadata. It uses average bitrate control without padding. The estimate uses that target, the planned audio rate or copied track bytes, and mux overhead.
- Audio conversion uses the widest source layout when the channel positions can be mapped by name. A stereo segment in a 7.1 join goes to front left and front right, with the other six channels silent. Automatic MKV audio conversions use 24-bit FLAC to avoid AAC priming at the splice. The estimate budgets 25–100% of uncompressed PCM bytes for FLAC. Custom and other containers use AAC when conversion is required. Approval discloses layout changes and loss of Atmos for converted audio. Missing language or title tags can be supplied by another clip. Conflicting labels and dispositions require review. Joins with unverified speaker mappings, mismatched track counts, or unsupported effects remain blocked. [FFmpeg channel mapping](https://ffmpeg.org/ffmpeg-filters.html#pan)

The MOV and MP4 chapter probe rewrote a `0.500–2.200 s` test chapter to `0.000–1.700 s` and generated an auxiliary data track. The editor asks before omitting those chapter intervals. The chapter-only MKV test preserved two titled intervals and both original packet sequences across the join. The output test with approved Atmos conversion used the source intervals `4.250–13.750 s` and `11.200–21.700 s`. Its two streams started at zero, and the first audio and video timestamps in the second section were `9.500` and `9.508 s`. The output lasted `20.008 s` and placed the surviving chapter at `9.500–20.000 s`.

The shaded-corner and approval harness used both original sample files and both themes. It confirmed equal filmstrip and grip radii, clipped masks, and outline termination with one clip, with both clips, and with both grips moved inward. Declining a real conversion plan and declining chapter omission on an otherwise compatible MP4 plan each left no export job or destination file.

The synthetic comparison joined three seconds of 3840×2160 H.264 at 30 fps with AAC 7.1 and three seconds of 1920×1080 H.264 at 60 fps with AAC stereo. The 3840×2160 output lasted 6.008 s. Packet presentation times measured 29.992 and 60.016 fps away from the seam. Decoded FLAC retained signal on all eight channels in the first section. In the second section the front pair carried the tones and the six remaining channels measured zero. The video target was 15.81 Mb/s and actual packet bitrate was 16.059 Mb/s. Whole-file size was 12.59 MiB against a 13.09–18.08 MiB estimate. The fixture's simple tones compressed below the FLAC range. The real trimmed join was 56.79 MiB against a 51.54–68.18 MiB estimate and encoded video at 21.428 Mb/s against the 19.10 Mb/s target.

The full Natures Fury join lasted exactly 174.677 s. Both streams started the second clip at 63.500 s, and the named chapter ran from 63.500 to 174.677 s. All 209,612 TrueHD packet payloads matched their original hashes in source order. FFmpeg decoded both media streams through the junction. The measured video packet bitrate was 19.642 Mb/s against the 19.10 Mb/s target. Whole-file size was 544.86 MiB against the 537.42 MiB estimate. The three sample files still matched their baseline SHA-256 hashes.

Release built with zero warnings and errors. The STA harness passed 32 corner and approval checks and 12 exported playback checks. To repeat them in this workspace, build the harness and run `--chapter-approval` and `--joined-playback` with the tools beside it. The local console harness under `obj/JoinVerification` runs the whole sample join by default and accepts `trim`, `fixture`, and `chapters` for the other cases. Generated fixtures, outputs, and check logs are in that ignored directory. The WPF full-join test uses the existing stereo compatibility preview, while the trimmed FLAC export opens natively. The full-length footage fades to black at the splice, so check the post-fade image around 73.5 s when measuring rendered pixels.
