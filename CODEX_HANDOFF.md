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
| `App.xaml` / `App.xaml.cs` | App startup, CLI review flags (`--empty`, `--theme=dark`, `--theme=light`), live Windows system theme tracking (`AppsUseLightTheme` + `SystemEvents.UserPreferenceChanged`), and `ApplySystemTheme(bool useLightTheme)` using pack component URIs. |
| `MainWindow.xaml` / `MainWindow.xaml.cs` | Single-window editor shell, top corner pills, video preview/empty state, floating bottom panel (`ToolPanelsHost` fixed at `Height="152"`), all 5 tool tabs, and the `SaveVideoModalOverlay` dialog. |
| `MainWindow.Playback.cs` / `Controls/PreviewPlayback.cs` | Single-clip preview workflow and per-source WPF playback adapter. |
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

- **Input.** `OnOpenVideoClick` opens the standard Windows single-file picker. This phase targets local `.mp4` files with H.264 video and optional AAC audio. The installed Windows media stack determines decoding support.
- **Open and replace.** `OpenPreviewClip` stages a fresh `PreviewPlayback` instance in `PreviewMediaHost`. The adapter uses a manually controlled WPF `MediaElement` with scrubbing enabled. After `MediaOpened` confirms that the source has video and a positive duration, the editor swaps to it, fits the timeline, and resets the playhead and trim. The active clip stays in place if the candidate fails or times out after 20 seconds. Canceling the picker keeps the current state. Failure messages appear beside Open video.
- **Playback and trim.** `OnPlayPauseClick` starts or pauses the clip. A 25 ms dispatcher timer follows the media position. The existing `PlayheadSlider` seeks through `SeekPreview`. A thumb drag pauses playback and resumes it on release if it was running and the release is before the trim end. The clip’s duration and trim ratios determine the exact slider bounds. At trim end the preview pauses with the playhead at that boundary. Playing again from the end restarts at trim start.
- **Limits.** Real clips use a neutral filmstrip placeholder. Windows decoder seek granularity and dispatcher scheduling affect the displayed frame and trim stop timing. The scrubber retains exact trim boundaries in its timeline values. Drag-and-drop, clip management, audio controls, adjustments, filters, cropping, thumbnail extraction, and export remain future work.

## 5. Preview-Only Actions & Placeholders

| Control | Current Behavior (Exact) |
|---|---|
| `SamplePreviewImage` | Static bundled PNG (`sample-frame.png`) used for the default review state until a local clip opens. |
| `OpenVideoButton` | Opens the Windows file picker for local MP4 preview. |
| `CancelButton` | Top-right red pill; no click handler or command bound (only disabled in `--empty` mode). |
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
| Thumbnails | `ClipPlaceholderTrack` for real clips, bundled `FilmstripThumbnails` for sample | `FilmstripWell` | Extract thumbnails from the source and display them across the track. |
| Timeline trim & zoom | `_trimStartRatio`, `_trimEndRatio`, `_timelineZoom` | `GetPlayheadAllowedRange()`, `TrimStartHandle`, `TrimEndHandle`, `TrimStartRatio`, `TrimEndRatio`, `SetTrimRange(s, e)`, `SetTimelineZoom(z)` | Reuse the selected range when export is implemented. |
| Clip management | `_clipCount = 1`, unreferenced `AppendSampleClip()` | `AddVideoButton`, `RemoveVideoButton` | Wire real clip list, selection state, add/remove commands. |
| Audio | `_isMuted`, `_savedVolumeBeforeMute`, `AudioVolume`, `AudioChannelMode` | `AudioMuteButton`, `AudioVolumeSlider`, `AudioDefaultTab`/`Stereo`/`Mono` | Bind volume (`0..100`), mute flag, channel mode to audio pipeline. |
| Adjustments | `AdjustValues` (`Dictionary<string, double>`) | `SelectedAdjust`, `AdjustRulerSlider` (`-100..100` signed, `0..100` unsigned) | Apply values to live preview shader/pipeline and export graph. |
| Filters | `FilterIntensities`, static `filter-*.png` | `SelectedFilter`, `FilterIntensitySlider` (`0..100`) | Generate filter previews from real video frame; wire active filter + intensity. |
| Cropping | `SelectedCropPreset` (`"FREE"`..`"CUSTOM"`) | `CropPresetsRow`, `CropSelectionOverlay` | Add live preview crop overlay rectangle and custom dimension editor for `CUSTOM`. |
| Export / Save | `_saveBaseFileName = "Sample Video"`, `SaveVideoModalOverlay` | `SaveQualityOriginalTab`/`CustomTab`, `SaveResolutionCombo`, `SaveFrameRateCombo`, `SaveQualityCombo`, `SaveFilenameLink`/`TextBox`, `ContainerMp4Tab`/`Mov`/`Mkv`, `SaveConfirmButton`, `OpenClipClipGoButton` | Wire real FFmpeg/MediaFoundation export, progress/error UI, file save picker, and ClipClipGO launch. |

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
