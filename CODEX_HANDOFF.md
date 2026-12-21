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
| `MainWindow.Playback.cs` / `Controls/PreviewPlayback.cs` / `Controls/CompatiblePreview.cs` | Single-clip preview, per-source WPF playback, and optional audio compatibility preparation. |
| `MainWindow.Thumbnails.cs` / `Controls/VideoThumbnailReader.cs` / `Controls/MediaFoundationInterop.cs` | Thumbnail job lifetime and cache, background Windows Media Foundation frame extraction, and native interop. |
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

- **Video (`VideoToolPanel`)** — Visible **only** when `Video` is selected. Contains `PlayPauseButton`, scrollable `TimelineScrollViewer` / `TimelineHost`, true rounded `RectangleGeometry` (`r=8`) clip on `FilmstripWell`, 8 static thumbnails (`FilmstripThumbnails`), dimmed masks extending to handle midpoints (`TrimMaskLeft`, `TrimMaskRight`), `TrimSelectionOutline` ending at inner handle edges, rounded asymmetric trim handles (`TrimStartHandle`, `TrimEndHandle`, gray at full range / yellow when trimmed), `PlayheadSlider` aligned flush to handle inner edges at exact `00:00.0` and `01:24.0` (or exact trimmed endpoints), drag-only / brief-click timestamp bubble (`PlayheadTimestampBubble`), lower row with distinct `TimelineHorizontalScrollBar`, and circular buttons in order: `ZoomOutButton`, `ZoomInButton`, `AddVideoButton`, `RemoveVideoButton`. Horizontal panning supports `PreviewMouseWheel` and `WM_MOUSEHWHEEL` (`0x020E`) touchpad swipes.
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
- **Playback and trim.** The Play/Pause button and the main window's Space shortcut share `TogglePlayback`. A 25 ms dispatcher timer follows the media position. The existing `PlayheadSlider` seeks through `SeekPreview`. A thumb drag pauses playback and resumes it on release if it was running and the release is before the trim end. The clip’s duration and trim ratios determine the exact slider bounds. At trim end the preview pauses with the playhead at that boundary. Playing again from the end restarts at trim start.
- **Limits.** Windows decoder seek granularity and dispatcher scheduling affect the displayed frame and trim stop timing. The scrubber retains exact trim boundaries in its timeline values. Drag-and-drop, clip management, audio controls, adjustments, filters, cropping, and export remain future work.

### Timeline frame extraction

- After a successful clip replacement, `StartClipThumbnails` makes eight equal-width slots over `ClipPlaceholderTrack`. `VideoThumbnailReader` samples the midpoint of each eighth of the full duration. It seeks to a keyframe and advances toward the target timestamp, using the last decoded frame if the stream ends first.
- A separate Windows Media Foundation Source Reader decodes video on a worker thread after the visible preview has had a chance to lay out. It generates frozen RGB bitmaps with a maximum edge of 192 pixels. The thumbnail reader has no reference to the playback element or its clock. No runtime package or executable is added. [Windows Media Foundation Source Reader](https://learn.microsoft.com/en-us/windows/desktop/api/mfreadwrite/nn-mfreadwrite-imfsourcereader)
- The eight active bitmap references are the cache. Their pixel payload is at most 1.125 MiB, excluding temporary decoder surfaces and WPF overhead. Zoom, pan and trim reuse the same references. The existing rounded filmstrip clip and trim overlay wrap the neutral background and thumbnail slots.
- A successful replacement or window close cancels the prior job. A serial gate limits extraction to one native reader at a time, including during replacement. Cancellation is cooperative between native reads, with a 30-second budget once a reader starts. Published frames must still belong to the active clip. Missing frames stay neutral and extraction errors leave playback available. Canceling the picker or failing to open a candidate preserves the active clip and its cache.

## 5. Preview-Only Actions & Placeholders

| Control | Current Behavior (Exact) |
|---|---|
| `SamplePreviewImage` | Static bundled PNG (`sample-frame.png`) loaded for explicit `--sample-preview` review. |
| `OpenVideoButton` | Opens the Windows file picker for local MP4, MKV, and MOV preview. |
| `CancelButton` | Top-right red pill; no click handler or command bound. Disabled in the empty state. |
| `PlayPauseButton` | Controls the current local clip. The bundled sample retains its visual toggle for UI review. |
| `AddVideoButton` | Visible circular plus button; **unwired** (click handler removed, leaves timeline unchanged). |
| `RemoveVideoButton` | Visible circular trash-can button (`"Remove selected video"`); **unwired** (leaves timeline unchanged). |
| `OpenClipClipGoButton` | Inside Save Video modal; no click handler or external process launch wired. |
| `SaveConfirmButton` | Yellow `Save` pill inside Save Video modal; no export/save logic wired. |
| `ThemeToggleButton` | Temporary live dark/light toggle (intended to be repurposed or removed later). |

## 6. Codex Integration Points

No MVVM framework or data-binding ViewModel is currently present. Controls expose clear `x:Name` identifiers and code-behind state properties ready to bind or move into a ViewModel:

| Area | Sample State to Replace | Controls / Properties to Reuse | Commands / Bindings to Add |
|---|---|---|---|
| Drag/drop | `AllowDrop="True"` | `OpenPreviewClip`, `EmptyStateLayer` | Add `DragOver`/`Drop` handlers if needed. |
| Thumbnails | Timeline frames in `ClipThumbnails`, bundled images in `FilmstripThumbnails` for sample review | `FilmstripWell`, `VideoThumbnailReader` | Use the current fixed-slot cache for timeline display. |
| Timeline trim & zoom | `_trimStartRatio`, `_trimEndRatio`, `_timelineZoom` | `GetPlayheadAllowedRange()`, `TrimStartHandle`, `TrimEndHandle`, `TrimStartRatio`, `TrimEndRatio`, `SetTrimRange(s, e)`, `SetTimelineZoom(z)` | Reuse the selected range when export is implemented. |
| Clip management | `_clipCount = 1`, unreferenced `AppendSampleClip()` | `AddVideoButton`, `RemoveVideoButton` | Wire real clip list, selection state, add/remove commands. |
| Audio | `_isMuted`, `_savedVolumeBeforeMute`, `AudioVolume`, `AudioChannelMode` | `AudioMuteButton`, `AudioVolumeSlider`, `AudioDefaultTab`/`Stereo`/`Mono` | Bind volume (`0..100`), mute flag, channel mode to audio pipeline. |
| Adjustments | `AdjustValues` (`Dictionary<string, double>`) | `SelectedAdjust`, `AdjustRulerSlider` (`-100..100` signed, `0..100` unsigned) | Apply values to live preview shader/pipeline and export graph. |
| Filters | `FilterIntensities`, static `filter-*.png` | `SelectedFilter`, `FilterIntensitySlider` (`0..100`) | Generate filter previews from real video frame; wire active filter + intensity. |
| Cropping | `SelectedCropPreset` (`"FREE"`..`"CUSTOM"`) | `CropPresetsRow`, `CropSelectionOverlay` | Add live preview crop overlay rectangle and custom dimension editor for `CUSTOM`. |
| Export / Save | `_saveBaseFileName = "Sample Video"`, `SaveVideoModalOverlay` | `PreviewPlayback.OriginalSource`, `SaveQualityOriginalTab`/`CustomTab`, `SaveResolutionCombo`, `SaveFrameRateCombo`, `SaveQualityCombo`, `SaveFilenameLink`/`TextBox`, `ContainerMp4Tab`/`Mov`/`Mkv`, `SaveConfirmButton`, `OpenClipClipGoButton` | Follow the [export preservation contract](#11-export-preservation-contract) when adding the export workflow. |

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

Preserve the selected source file and change only what the user explicitly edits or approves. `PreviewPlayback.OriginalSource` is assigned when a clip is created and retained when preview preparation retries the open. Future exports must read both audio and video from that original file and write to a separate output. The temporary preview copy, its stereo AAC stream, and the WPF playback element's source URI have no role in export.

### Preserve streams independently

- Decide what to copy or encode per track. **Save in Original Quality** must prefer copying the original encoded streams when the requested edit and container permit it. An encode using similar settings changes the encoded data.
- For untouched video, preserve the original codec, encoded quality, resolution, frame rate or variable frame timing, and relevant color, HDR, and orientation metadata wherever the destination can represent them. A trim-only export copies the retained encoded video packets whenever the cut permits. A shorter output can have a different average bitrate even when every retained packet was copied.
- For untouched audio, preserve the original codec, channel layout, and tracks. In a compatible MKV, copy TrueHD/Atmos intact. A video-only edit or stereo AAC preview must never cause an audio downmix.
- For an audio-only edit, copy untouched video whenever the output permits it. For a video-only edit such as a crop or filter, encode the changed video as needed and copy untouched audio whenever the output permits it. Preserve unrelated settings wherever the chosen encoder and container support them.

### Resolve preservation trade-offs before saving

If the container or an exact cut prevents copying, identify each affected stream and explain the reason before export. For example, the container may not carry TrueHD, or a video cut may require frames that depend on packets before the selected boundary. Offer a compatible container or, when appropriate, a nearby boundary that permits copying. Ask for approval before converting any stream the user expected to preserve. An explicit edit or approved export plan must cover every codec change, downmix, and track removal.

### Future export acceptance checks

1. Perform a compatible trim on a `Sample-Video` MKV without effects or audio edits. Compare the output's retained H.264 and TrueHD/Atmos packet payloads in order against the corresponding packets from the original source. Check track mapping and packet counts. Account for timestamp rebasing and reversible container framing without treating a changed coded payload as a copy. Codec labels, average bitrate, and channel counts alone do not verify preservation.
2. Make an audio-only edit and verify the untouched video payloads came from the original encoded stream when the output supports it. Make a video-only edit and verify the untouched audio payloads and track layout came from the original, including TrueHD/Atmos in a compatible MKV. Run the video-only case with the stereo fallback active to verify it cannot become export audio.
3. Choose an incompatible container and an exact trim that needs re-encoding in separate tests. Verify the editor identifies the affected streams, offers applicable preservation options, and requests approval before writing an output that converts an untouched stream. Verify that canceling preserves the source and edit.

### Source tracking verification

Release built with zero warnings and errors. All 22 playback-side preservation checks passed. Each `Sample-Video` MKV retained its exact original path while its separate stereo AAC copy played and sought. A native MP4 opened directly from its original, and replacing the fallback clip removed its temporary copy. The three original MKVs matched their pre-test SHA-256 checksums. The playback check log is in `obj/MkvDiagnostics/source-preservation.txt`. The export acceptance checks above are pending export implementation.
