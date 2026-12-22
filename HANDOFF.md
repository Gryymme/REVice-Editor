# REVice Editor handoff

REVice Editor is a native C# and WPF editor for opening, trimming, previewing, and exporting an ordered sequence of local video clips. The current implementation includes clip selection, append pop-up and landing-screen click/drop opening, independent source trims with concentric rounded handle curves, Undo/Redo history with animated top-bar pill, top-right Cancel-to-clear, `<first_clip>_Edited` default export naming, generated thumbnails, working Audio controls (0–100% volume, mute/unmute, Same as source / Stereo / Mono) in preview and export, persisted window state, and Save Video with an inline export plan and yellow rounded progress bar. The Adjust, Filters, and Crop tabs expose controls and UI state; media effects from those tabs remain future work.

## Build and run

Use the project root as the working directory. The project targets `net8.0-windows` and requires Windows with WPF and .NET 8. The verification desktop runs Windows 11 x64 with SDK 8.0.428. The app uses Windows media decoders, which vary by OS and installed codec. The framework-dependent executable needs .NET 8 Desktop Runtime. There are no third-party NuGet packages. `nuget.config` keeps package storage in `.nuget/packages/`. The project embeds Manrope and static sample PNGs and copies the font license into the build output.

```powershell
dotnet restore REViceEditor.csproj
dotnet build REViceEditor.csproj -c Debug --no-restore
dotnet build REViceEditor.csproj -c Release --no-restore

dotnet run --project REViceEditor.csproj
.\bin\Release\net8.0-windows\REViceEditor.exe
dotnet run --project REViceEditor.csproj -- --sample-preview --theme=dark
.\bin\Release\net8.0-windows\REViceEditor.exe --theme=light
```

Startup is empty by default. `--sample-preview` opens the bundled static review state. `--empty` or `--preview=empty` overrides that flag. The theme flags override Windows app theme detection for the session.

### Media helpers and deployment

| Helper | Used for | Verified local file size |
|---|---|---:|
| `ffmpeg.exe` | Stereo AAC MKV preview fallback, export, fixture generation | 99,264,000 bytes |
| `ffprobe.exe` | Export metadata, chapters, trims, and packet verification | 99,066,368 bytes |

The local Windows x64 FFmpeg 8.0.1 Essentials tools live under `tools/PreviewCompatibility/` and are ignored by Git. When present there, `REViceEditor.csproj` copies them beside the Debug and Release executable. Native preview and Windows Media Foundation thumbnails can run without the helpers. The MKV compatibility path requires FFmpeg. Save Video requires both executables beside the running editor.

```powershell
dotnet publish REViceEditor.csproj -c Release --no-build --no-restore -o obj/HandoffPublish
```

Publish explicitly excludes the two executables. To enable Save in a deployed folder, deliver the tools beside the app with the upstream license materials. Together they add about 189.14 MiB. Build a fresh publish directory when checking exclusions. `Sample-Video/`, fixture outputs under `obj/`, and `preview-cache/` are ignored. A fresh clone needs suitable footage supplied locally.

## Code map

| Area | Project-relative path and entry points |
|---|---|
| Window and settings | [MainWindow.xaml](MainWindow.xaml) sets the native window to 1120×760 DIPs with 760×560 minimums, centered and resizable. [App.xaml.cs](App.xaml.cs) uses `OnStartup`, `ApplySystemTheme`, `IsSystemLightTheme`, and calls `window.RestoreSavedWindowState()` before `window.Show()`. [MainWindow.xaml.cs](MainWindow.xaml.cs) persists `WindowState` (`Normal`, `Maximized`, or `Minimized|<lastNonMinimized>`) to `window-state.txt` beside `AppContext.BaseDirectory` using `RestoreSavedWindowState`, `SaveWindowState`, `OnStateChanged` (including `_restoreMaximizedOnUnminimize` when unminimizing after a minimized maximized launch), and `OnClosed`. Theme brushes live in `Themes/Theme.Light.xaml` and `Themes/Theme.Dark.xaml`. |
| History, Cancel, landing & Add modal | [MainWindow.History.cs](MainWindow.History.cs) owns `EditorSnapshot`, `_undoStack`/`_redoStack` (`HistoryLimit = 100`), `CaptureSnapshot`, `PushUndoSnapshot`, `ResetHistory`, `DisposeUnreferencedClips`, `Undo`, `Redo`, `ClearTimeline`, and `UpdateHistoryPillLayout` (fade + `BlurEffect` + sliding `ThemeGearTransform`). `MainWindow.xaml` places `PreviewStatusText` in its own non-hit-testable row (Row 1) beneath the top controls, hosts `HistoryPill` (`UndoButton`, `RedoButton`), clickable `EmptyStateLayer` (`"Click or drop a video file to start the project."`), and `AddVideoModalOverlay` / `SaveVideoModalOverlay` with zero-shift top-right overlay `X` close buttons (`Button.ModalClose`, `AutomationProperties.Name="Close"`). `MainWindow.xaml.cs` routes `OnWindowDragOver`/`OnWindowDrop`, `Ctrl+Z`/`Ctrl+Y`, `OpenAddVideoModal` (guarded when `_clips.Count == 0`), and `RefreshDefaultExportName` (`<first_clip>_Edited`). |
| Timeline and trim | [MainWindow.Timeline.cs](MainWindow.Timeline.cs) owns `TimelineClip` (including disposable `StereoPreview`/`MonoPreview` cache slots), `RebuildTimeline`, `LayoutClipStrips`, `SelectClip`, `SaveSelectedTrim`, and `UpdateSelectedTrimVisuals`. [MainWindow.xaml.cs](MainWindow.xaml.cs) handles zoom, scroll sync, trim drag events (single undo step on commit), and separate timestamp bubbles. `MainWindow.xaml` contains `TimelineHost`, `ClipThumbnails`, `TrimMaskCanvas`, `TrimSelectionOutline` (`SnapsToDevicePixels="False"`, `UseLayoutRounding="False"`), and `TrimHandlesCanvas`. Concentric `r=8` outer / `r=5` inner concave grip templates (`Thumb.TrimHandleLeft`/`Right`), `Button.HistoryIcon`, `FocusVisual.Rounded`, and `ProgressBar.ExportProgress` live in [Themes/Controls.xaml](Themes/Controls.xaml). |
| Thumbnails | [MainWindow.Thumbnails.cs](MainWindow.Thumbnails.cs) manages strip tiles, visibility requests, job lifetimes, cache, and disposal (including `StereoPreview`/`MonoPreview` copies in `DisposeTimelineClip`). [Controls/VideoThumbnailReader.cs](Controls/VideoThumbnailReader.cs) and [Controls/MediaFoundationInterop.cs](Controls/MediaFoundationInterop.cs) extract video frames on a worker from the original file. |
| Open and preview | [MainWindow.Playback.cs](MainWindow.Playback.cs) owns `ChooseVideo`, `RequestOpen`, `OnPreviewClipOpened`, `SeekPreview`, `TogglePlayback`, `OnPlaybackTick`, and lazy audio channel preview preparation (`GetPreviewCopyForChannelMode`, `ApplyPreviewAudioChannelMode`, `StartChannelPreviewPreparation`, `UpdatePreviewAudioVolume`). [Controls/PreviewPlayback.cs](Controls/PreviewPlayback.cs) wraps the WPF `MediaElement` with live `Volume`, `IsMuted`, and `ActivePreviewCopy`. [Controls/CompatiblePreview.cs](Controls/CompatiblePreview.cs) manages disposable AAC preview files (mono or stereo, MKV or MP4/MOV). The main window key handler routes Space. |
| Audio UI and processing | `MainWindow.xaml` contains `AudioToolPanel`, `AudioVolumeSlider` (`Width="168"`), mute toggle, and `Same as source` / `Stereo` / `Mono` selectors (`AudioChannelGrid` `Width="366"` with `Padding="6,0"` so all labels fit at 760 px minimum width). [MainWindow.xaml.cs](MainWindow.xaml.cs) updates `SetMuted`, `OnAudioVolumeChanged`, and `OnAudioChannelChecked`, calling `UpdatePreviewAudioVolume` (instant, no regeneration) and `ApplyPreviewAudioChannelMode`. Export channel conversion and volume filtering are in `ExportPlanner.Create`, `ExportPlanner.ChannelFilter`, and `VideoExporter.ConfigureEncoder`. |
| Save dialog | Done opens `OpenSaveModal` in [MainWindow.xaml.cs](MainWindow.xaml.cs). [MainWindow.Export.cs](MainWindow.Export.cs) implements `InspectExportInputs`, `RefreshExportPlan` (inline stream copy/convert details, audio output format, notices, and estimated size), `OnExportSaveClick` (no secondary approval pop-up; stale-plan guard refreshes if settings drifted), and cancellation. `MainWindow.xaml` contains `SaveVideoModalOverlay`, Original Quality and Custom settings, filename editing, container tabs, plan and size text, and yellow rounded `ProgressBar.ExportProgress`. |
| Export | [Export/ExportTools.cs](Export/ExportTools.cs) probes original sources, defines cuts and packet information, and launches helpers. [Export/ExportPlanner.cs](Export/ExportPlanner.cs) makes per-track copy/conversion, layout, chapter, and size decisions. [Export/VideoExporter.cs](Export/VideoExporter.cs) stages and joins segments, verifies the output, and finalizes the destination. |

## Editing and playback behavior

- Open replaces the sequence and Add appends after Windows validates the candidate. Both use a combined MP4/MKV/MOV picker. Canceling or a failed candidate preserves the edit. Remove selects a neighbor or returns to the empty state. Outside clicks keep clip selection.
- Each clip keeps `TrimStart` and `TrimEnd` in source seconds. Edited playback and export use retained ranges in order. Display layout is a separate coordinate system. The selected strip expands to full source with source-time handles, while unselected strips show retained footage. Selection animates over 160 ms. Handle space and visual gaps add no time.
- The selected strip dims excluded footage within its own eight-DIP clip. The grips use the same outer radius and their outline ends at the grips' inside edges. Full-range grips and outline are gray. A saved trim makes them yellow. Adjacent strips have a nominal ten-DIP seam in the panel color. An unselected outer strip reaches its timeline edge. A trim drag shows source time above the grip. The playhead bubble shows sequence time.
- The 25 ms playback timer projects the active player's source clock onto the edit. The app opens one active player at a time and can stage a paused candidate. Playback advances through retained ranges and stops at the edited end. Play there restarts at the first retained in-point. Space toggles once per key press and respects text input and the Save dialog. A decoder switch can introduce a short preview gap.
- The native playback path was tested with H.264/AAC-LC and video-only H.264 in all three containers. For an MKV missing-decoder error, the app can remux its first video track and encode the first audio track as stereo AAC into `preview-cache/` beside the executable. The clip owns the copy and disposes it when released. `TimelineClip.OriginalSource` and `PreviewPlayback.OriginalSource` still identify the chosen file. Only the preview player reads the compatibility URI. Thumbnails and export read the original.
- Background thumbnails use a bounded 16-clip cache with up to 16 samples per clip and reuse cached frames during pan, zoom, and trim. The compatible playback path uses 12 tiles for a full single strip. Extraction runs independently of audio preparation. A missing frame leaves a neutral tile.

## Save, approval, and preservation

Save snapshots original paths and source-time trims. Source metadata and bounded packet indexes are cached. The plan is recomputed when settings change. Original Quality copies compatible streams independently, including TrueHD/Atmos in MKV. A copied trimmed track needs a compatible packet boundary and an independent start packet where applicable. Differing stream codec configuration, audio layout, cuts, or destination constraints may require conversion. Video conversion alone leaves compatible original audio copied. A stereo preview never becomes export audio.

Original Quality stays available for supported conversions and shows the high-quality plan in place. Its output canvas uses the highest retained pixel count, with aspect-preserving scale and padding. It targets the highest measured source video bitrate without padding the output to hit an exact value. Encoded H.264 MKV preserves presentation cadence, including the verified 30/60 fps splice. Other encoded paths disclose fixed timing. Custom offers explicit resolution, rate, codec, and quality controls.

Audio conversion can use the widest compatible speaker layout. Stereo maps to front left and right in 7.1, with the remaining channels silent. Automatic MKV conversion uses 24-bit FLAC to avoid AAC priming at the splice. Custom and other containers use AAC when conversion is required. Converting TrueHD loses Atmos metadata and is disclosed. Compatible full or boundary-aligned TrueHD is copied where supported.

MKV export intersects chapters with retained ranges and shifts them by the preceding retained durations. The muxed chapter times and titles are verified. Precise MP4/MOV interval preservation is unavailable in this path. The plan discloses omission and asks for approval even when both media tracks can copy. Invalid intervals and conflicting track labels also require review. Chapters alone do not cause media re-encoding.

The dialog lists copied and encoded streams, per-track converted audio output details (`Codec`, channels, layout, sample rate, description), video settings, chapter handling, and an estimated file size from the active plan. When conversion or review notices apply, it states that clicking Save authorizes the displayed plan. Estimates use source bytes, known packet sizes or stream bitrate for copies, target bitrate or quality heuristics for video, planned AAC bitrate or a FLAC range, and mux overhead. The current FLAC range is 25–100% of uncompressed PCM size. Content-dependent estimates can fall outside the displayed range. Clicking Save checks for a stale plan (refreshing in place if settings changed), opens the native file picker for a new destination, and starts export without a separate `"Approve export"` pop-up. The exporter opens original sources read-only, stages output alongside the destination, verifies tracks, trimmed copied packets, chapters, and duration, and moves the finished file into place only after success. Cancel stops the process and cleans staging. Existing destination files are preserved.

Audio volume (0–100%), mute, and channel mode (`Same as source`, `Stereo`, `Mono`) apply in both preview and export. Volume and mute adjust `PreviewPlayback` directly without regenerating preview files. Selecting `Stereo` or `Mono` prepares a cached per-clip preview copy off the UI thread (reusing `item.Compatibility` for Stereo when present) and switches playback without modifying the original source. On export, `100%` volume and `Same as source` are neutral and copy compatible original streams (including TrueHD/Atmos in MKV). Mixed-layout `Same as source` joins disclose the common speaker mapping in the Save Video plan. `Stereo` and `Mono` conversion and non-100% volume/mute always encode from the original source audio, using FFmpeg's `volume` filter and standard `-ac`/`-channel_layout` conversion (with `pan=` retained for speaker-preserving subset mappings).

## Verification commands

### Checked-in benchmark

Generate the H.264/AAC and video-only MP4/MKV/MOV fixtures from the project root with the staged helper. Run on a foreground desktop with the editor visible.

```powershell
$ffmpeg = (Resolve-Path 'tools/PreviewCompatibility/ffmpeg.exe').Path
& .\tools\PlaybackBenchmark\New-PlaybackFixtures.ps1 -Ffmpeg $ffmpeg
$editorBuild = (Resolve-Path 'bin/Release/net8.0-windows').Path
dotnet build tools/PlaybackBenchmark/PlaybackBenchmark.csproj -c Release "-p:EditorBuild=$editorBuild" -o obj/PlaybackBenchmark/current
foreach ($extension in 'mp4', 'mkv', 'mov') {
    dotnet obj/PlaybackBenchmark/current/PlaybackBenchmark.dll "obj/PlaybackFixtures/test-720p.$extension"
}
```

Use the same fixtures, display, and power settings for before/after comparisons and interleave runs. Startup, first-frame, and seek values estimate screen pixel changes. The existing history used a Ryzen 7 3700U Windows 11 desktop with roughly 7 GiB RAM. See the historical measurements below. The benchmark was not rerun during handoff preparation.

### Local regression harnesses and manual fallback

These harnesses and their results already exist in this workspace under ignored `obj/`. They are not shipped or available from a fresh clone. The WPF harness references the main Release build. For its Save and compatible MKV tests, stage the two executables beside the harness. The chapter test also uses `obj/JoinVerification/chapters.mkv`. The joined-playback test reads the verification exports produced by the console harness. The console harness also needs the local 4K and 1080p fixtures under `obj/JoinVerification/` for its fixture mode.

```powershell
dotnet build obj/PreviewVerification/Verification.csproj -c Release
$sta = 'obj/PreviewVerification/bin/Release/net8.0-windows'
foreach ($tool in 'ffmpeg.exe', 'ffprobe.exe') {
    if (!(Test-Path "$sta/$tool")) { Copy-Item "tools/PreviewCompatibility/$tool" -Destination $sta }
}
& "$sta/Verification.exe" --chapter-approval
& "$sta/Verification.exe" --trim-layout
& "$sta/Verification.exe" --clip-export
& "$sta/Verification.exe" --space

dotnet build obj/JoinVerification/JoinVerification.csproj -c Release
$join = 'obj/JoinVerification/bin/Release/net8.0'
foreach ($tool in 'ffmpeg.exe', 'ffprobe.exe') {
    if (!(Test-Path "$join/$tool")) { Copy-Item "tools/PreviewCompatibility/$tool" -Destination $join }
}
& "$join/JoinVerification.exe"
& "$join/JoinVerification.exe" trim
& "$join/JoinVerification.exe" fixture
& "$join/JoinVerification.exe" chapters
& "$sta/Verification.exe" --joined-playback
```

On a fresh checkout, build Release, use known-good local inputs, and exercise open/append, thumbnail loading, trim restoration, seeking, playback across a retained boundary, and zoom/pan in both themes. With the original `Sample-Video/Amaze.mkv` and `Sample-Video/Natures_Fury.mkv`, export a full MKV join and repeat with source ranges 4.250–13.750 s and 11.200–21.700 s. Choose No in conversion and chapter-omission reviews and verify neither destination appears. Inspect output duration, layouts, and chapter intervals with FFprobe. For passthrough verification compare the packet payloads in source order, accounting for timestamp rebasing.

```powershell
$output = Get-ChildItem obj/JoinVerification -Filter 'actual-full-*.mkv' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
& tools/PreviewCompatibility/ffprobe.exe -v error -show_streams -show_format -show_chapters $output
foreach ($path in 'Sample-Video/Amaze.mkv', 'Sample-Video/Natures_Fury.mkv', $output) {
    & tools/PreviewCompatibility/ffprobe.exe -v error -select_streams a:0 -show_packets `
        -show_entries packet=pts_time,data_hash -show_data_hash sha256 -of csv=p=0 $path
}
```

For an export made manually, set `$output` to its path. The full export opens through the compatibility preview on the verification machine. The trimmed FLAC export opens natively. The full join fades to black at the splice. Verify a rendered frame after the fade around 73.5 s.

## Results and recent changes

### Latest update (Esc modal order, centered status, timeline animations, playhead overlay, centered thumbnails)

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Playback.cs`, `MainWindow.Timeline.cs`, `MainWindow.Thumbnails.cs`, `MainWindow.History.cs`, `Themes/Controls.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Pop-up `Esc` order:** Updated `OnPreviewKeyDown` to dismiss the topmost active pop-up first (`SaveVideoModalOverlay` at `ZIndex=100`, then `AddVideoModalOverlay` at `ZIndex=95`) through the same `CloseSaveModal()` / `CloseAddVideoModal()` paths as their `X` buttons, consuming `e.Handled = true` so `Esc` never triggers main editor Cancel or clears clips.
- **True horizontally centered status feedback:** Returned `PreviewStatusText` to Row 0 spanning `Grid.ColumnSpan="2"` with `HorizontalAlignment="Center"`, `VerticalAlignment="Center"`, `TextAlignment="Center"`, `TextTrimming="CharacterEllipsis"`, `IsHitTestVisible="False"`, and symmetric left/right margins computed by `UpdateStatusTextBounds()` (`Math.Max(leftEdge, rightEdge) + 16.0`) so it stays at the exact horizontal center of the full window width and clear of both button groups at narrow widths and during gear animation. Returned `RootLayout` to 3 rows (`Grid.RowSpan="3"` on both modal overlays).
- **Timeline animations (selection & Undo/Redo):** Added `VisualBefore`, `VisualAfter`, `VisualTrimStart`, `VisualTrimEnd` on `TimelineClip` and unified `AnimateTimelineTransition(Dictionary<TimelineClip, ClipVisualState>)` (`160 ms` cubic ease-out via `CompositionTarget.Rendering`). Both `SelectClip` (horizontal handle-room shift) and `ApplySnapshot` (when clip list/order matches) now animate smoothly from current in-flight visual values, reusing cached `clip.Frames` without reloading while keeping exact model trim times, playhead position, and history behavior intact.
- **Playhead above trim handles:** Added `PlayheadOverlayCanvas` (`Panel.ZIndex="5"`, `IsHitTestVisible="False"`) with `PlayheadOverlayLine` synced via `UpdatePlayheadOverlayLine()`, while keeping `PlayheadSlider`'s hitbox at `Panel.ZIndex="3"` (and making its internal vertical line `Fill="Transparent"`). Both the playhead and trim handles stay independently draggable at endpoints while the yellow line renders clearly over both handles and their inward curves.
- **Centered thumbnail cropping:** Replaced `Image` (`Stretch.UniformToFill`, which WPF clips from top-left inside `UniformGrid`) with `Border` tiles using `ImageBrush` (`Stretch.UniformToFill`, `AlignmentX.Center`, `AlignmentY.Center`) in both `MainWindow.Thumbnails.cs` and `AddSampleThumbnails()`, so zooming/cropping keeps every thumbnail centered horizontally and vertically.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF visual & behavioral checks (Release `REViceEditor.dll`):
  - **Passed:** Status text exact horizontal centering at `1120px` (`560.0/560.0`, `gapL=254.0`, `gapR=328.9`), `920px` (`460.0/460.0`, `gapL=19.1`, `gapR=94.0`), and `760px` (`380.0/380.0`, `gapL=17.6`, `gapR=92.5`), `IsHitTestVisible == false`, symmetric margins, clear of gear and Cancel.
  - **Passed:** Playhead overlay `ZIndex` above `TrimHandlesCanvas` (`5 > 4`) while `PlayheadSlider` stays below (`3 < 4`); 6× zoomed crops at `0:00.0` and exact end confirm the yellow line sits cleanly above both handles and their inward concave curves.
  - **Passed:** Thumbnail centering verified (`UniformToFill`, `AlignmentX=Center`, `AlignmentY=Center`) and visually inspected at `1.0×` and `2.5×` zoom (sun/horizon centered inside every tile).
  - **Passed:** Real routed `Key.Escape` closes topmost `SaveVideoModalOverlay` first (leaving `AddVideoModalOverlay` open and 2 clips intact), then closes `AddVideoModalOverlay` (clips still intact), consuming `e.Handled`.
  - **Passed:** `SelectClip(c2)` and `Undo()`/`Redo()` on a trim start `_stripAnimation` smoothly, update model `TrimStart` immediately, and settle `VisualTrimStart` at the exact target (`0.0` and `8.0`).
- **Not live-desktop-tested in this pass:** physical rapid mouse-clicking between clips during live playback, and real video thumbnail zooming with non-16:9 portrait source footage.

### Prior update (status row overlap, append proxy disposal bug, landing subtitle, Add Video guard, modal X buttons)

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Playback.cs`, `Themes/Controls.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Confirmed root causes & fixes:
- **Playback failure after adding a clip (`"Playback stopped because Windows couldn’t read the video."`):** In `MainWindow.Playback.cs` (`OnPreviewClipOpened`), `_candidate = null` ran before `PushUndoSnapshot(CaptureSnapshot())` (on append) and before `ResetHistory()` (on open/replace), while `_clips.Add(item)` had not yet happened. Because `RequestThumbnails(item, [0])` had already placed `item` in `_thumbnailCache`, `DisposeUnreferencedClips()` saw `item` as unreferenced and called `DisposeTimelineClip(item)`, scheduling deletion of `item.Compatibility`'s `preview-cache/*.mkv` proxy file right before `item` was added to `_clips`. Seeking or playing across the join then failed with `MediaFailed`. **Fix:** Add `item` to `_clips` *before* calling `PushUndoSnapshot(before)` (append) and *before* calling `ResetHistory()` (open/replace), keeping `item` and its proxy live while still disposing replaced old clips cleanly. No decoder or fallback changes were required.
- **Top-left controls overlap:** Because `HistoryPill` and `ThemeToggleButton` use `TranslateTransform.X`, Row 0 Column 0's layout width only matched `OpenVideoButton`, so `PreviewStatusText` in Column 1 rendered directly across the Undo/Redo pill and settings gear. **Fix:** Moved `PreviewStatusText` to its own Row 1 directly beneath the top controls (`Margin="24,2,24,4"`, `TextWrapping="Wrap"`, `IsHitTestVisible="False"`, collapsed when empty), bumping `PreviewStage`, `FloatingBottomPanel`, and both modal overlays (`Grid.RowSpan="4"`).
- **Landing page & Add Video guard:** Changed `EmptyStateLayer` subtitle to exact `"Click or drop a video file to start the project."`. Disabled `AddVideoButton` in XAML and `ApplyStaticPreviewState` whenever `_clips.Count == 0`, and guarded `OpenAddVideoModal()` with `if (_clips.Count == 0 || SaveVideoModalOverlay.Visibility == Visibility.Visible) return;`.
- **Pop-up close buttons (`X`):** Added `Button.ModalClose` in `Themes/Controls.xaml` and placed zero-shift top-right overlay `X` buttons (`AutomationProperties.Name="Close"`, `ToolTip="Close"`) on both `AddVideoModalCard` (`OnAddVideoCloseClick`, dismisses without opening picker) and `SaveVideoModalCard` (`OnSaveModalCancelClick`, routes through `CloseSaveModal` preserving in-progress export cancellation and cleanup).

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF visual & automated checks + real media append/join test (Release `REViceEditor.dll` with bundled `ffmpeg.exe`/`ffprobe.exe`):
  - **Passed:** Status row layout at `1120px` (dark) and `760px` (light, wrapped to 2 lines): `statusTop=60.0` sits strictly below `OpenVideoButton`, `HistoryPill`, and `ThemeToggleButton`, `IsHitTestVisible == false`, collapses when cleared.
  - **Passed:** Empty landing screen renders exact `"Click or drop a video file to start the project."` subtitle; `AddVideoButton.IsEnabled == false` and `OpenAddVideoModal()` guard keeps overlay collapsed.
  - **Passed:** `AddVideoCloseButton` and `SaveVideoCloseButton` both report `AutomationProperties.Name == "Close"`, sit cleanly in top-right overlays with zero content shift, and dismiss their modals on click without triggering the file picker.
  - **Passed (real `Sample-Video/Spheres.mkv` + `Sample-Video/Amaze.mkv` + `obj/PlaybackFixtures/corrupt.mkv`):** Opened `Spheres.mkv` (`30.00s`, proxy present, `AddVideoButton` re-enabled), set a trim and seeked to `2.0s`, appended `Amaze.mkv` (`63.00s`, proxy present and **retained after 1.6 s**, past the `8 × 125 ms` delete retry loop), confirmed playhead & trim preserved, seeked across the join into `Amaze.mkv` and back into `Spheres.mkv` with zero error, and appended `corrupt.mkv` confirming error reported while preserving both clips, active player, and playhead.
- **Not live-desktop-tested in this pass:** clicking Undo/Redo/Gear interactively with a physical mouse while a wrapped status message is displayed, physical Explorer drag-and-drop onto the Add Video pop-up, and continuous real-time audio/video playback across the join through speakers.

### Prior update (trim handle curves, default export name, Cancel/Undo/Redo, landing drop, Add Video pop-up)

Files changed: `MainWindow.History.cs` (new), `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Playback.cs`, `MainWindow.Timeline.cs`, `Themes/Controls.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Trim handle curves:** Replaced the `r=8` inner wing edge with smooth mirrored concentric **`r=5` concave arcs** tangent to the `3px` horizontal border (`y=3`/`y=69`) and vertical inner handle edge (`x=14` / `x=8`), with solid wings extending across `x=14..22` (left) and `x=0..8` (right) to cover all four `r=8` thumbnail corners completely. Disabled `SnapsToDevicePixels` and `UseLayoutRounding` on the handle `Path`/host and `TrimSelectionOutline` for clean joins across 100%, 125%, and 150% DPI while keeping exact `0:00.0`/end playhead reachability, hit targets, and trim timing intact.
- **Default export name:** `RefreshDefaultExportName()` suggests `<first_clip_name>_Edited` (no source extension; uses `_clips[0]` for multi-clip projects) when opening Save Video. User-typed names set `_userEditedSaveFileName = true` and persist across container changes and dialog reopen; opening/replacing a project via `Open video` or clearing the timeline resets it.
- **Cancel, Undo, and Redo:** Wired top-right `CancelButton` to `ClearTimeline()` (leaving original files untouched; Save dialog Cancel still only closes that dialog). Added `MainWindow.History.cs` with `EditorSnapshot` state-only undo/redo (reusing live `TimelineClip` media resources and calling `DisposeUnreferencedClips()` only when clips leave all stacks). Added the shared `HistoryPill` (`UndoButton` / `RedoButton` with tooltips, accessible names, and disabled states) between `OpenVideoButton` and `ThemeToggleButton`, fading and blurring in/out while sliding the gear via `ThemeGearTransform`. Continuous trim drags and volume slider drags commit as one entry; `Open video` calls `ResetHistory()`; `Ctrl+Z` / `Ctrl+Y` (and `Ctrl+Shift+Z`) work even when empty after Cancel while respecting `TextBoxBase`/`PasswordBox` focus and modal overlays. Playback, seeking, selection, and zoom do not create history entries.
- **Empty landing screen:** Made `EmptyStateLayer` clickable (and `Enter`/`Space` accessible) to open the same `ChooseVideo(false)` picker, set its subtitle to exactly `"Click OPEN VIDEO in the top left"`, and enabled drag-and-drop anywhere on the window for `.mp4`, `.mkv`, and `.mov` while the landing screen is visible. Added the missing `FocusVisual.Rounded` style in `Themes/Controls.xaml` (used by `EmptyStateLayer`, `AddVideoModalCard`, and modal dropdowns).
- **Add Video pop-up:** Changed the timeline `+` button (`OnAddVideoClick`) to open `AddVideoModalOverlay` with a centered file-add icon, title `"Add a Video File to the Project"`, and subtitle `"Click or drop a video file here to add another video to the project."`. Clicking inside opens the picker, dropping a supported file anywhere on the window while open closes the pop-up and appends via `RequestOpen(..., append: true)`, clicking outside or pressing `Escape` cancels, and a validated append records one undoable edit while load failures report the error and preserve the existing timeline.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF render & automated harness (Release `REViceEditor.dll`):
  - **Passed:** 6× zoomed crops of all four trim-handle corners in dark and light themes at 100%, 125%, and 150% DPI (`z_tl`/`z_bl`/`z_tr`/`z_br`) — smooth concentric curves, zero corner gaps, clean horizontal joins, playhead flush at `0:00.0`.
  - **Passed:** Empty landing screen renders and exact `"Click OPEN VIDEO in the top left"` subtitle + clickable `Hand` cursor verification.
  - **Passed:** Add Video modal renders (dark & light) and exact title/subtitle text verification.
  - **Passed:** Top bar with revealed shared Undo/Redo pill (enabled/disabled states) and slid gear (dark & light).
  - **Passed:** Default export name (`Amaze.mkv` → `Amaze_Edited` for single- and multi-clip projects, custom name preserved across container switch to `.mov` and reopen).
  - **Passed:** Undo/Redo for clip append, single trim drag, `Cancel` (`ClearTimeline` hiding the pill, then restoring clips, order, trims, `EXPOSURE=25`, and mute state via `Undo()` while pill is hidden), and `ResetHistory()` (`Open video` starts empty un-undoable history).
- **Not live-desktop-tested in this pass:** physical OS Explorer drag-and-drop onto the window, live blur/fade/slide visual playback at 60 fps, real file-picker selection/error reporting for corrupted files in the Add Video modal, and physical `Ctrl+Z`/`Ctrl+Y` keystrokes inside `SaveFilenameTextBox`.

### Prior update (Save Video, trim handles, Audio, window state)

Files changed: `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Export.cs`, `MainWindow.Timeline.cs`, `MainWindow.Thumbnails.cs`, `MainWindow.Playback.cs`, `Themes/Controls.xaml`, `Controls/PreviewPlayback.cs`, `Controls/CompatiblePreview.cs`, `Export/ExportPlanner.cs`, `Export/VideoExporter.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Save Video:** Replaced the green progress fill with yellow (`ProgressBar.ExportProgress`, `Brush.TrimActive`, `Height="8"`, rounded `CornerRadius="4"` track and indicator, staying rounded at partial progress and 100%). Removed the separate `"Approve export"` `MessageBox` pop-up; full stream/conversion/output/notice/estimate details render inline before clicking Save, and Save checks for a stale plan before proceeding. Fixed dark-mode text contrast by adding explicit theme `Foreground` brushes to `Video codec`, `Estimated file size`, and `ExportSizeText`. Passed `AudioVolume` and `AudioChannelMode` into the alternate-container check so container suggestions stay accurate when audio triggers encoding.
- **Timeline trim handles:** Widened `Thumb.TrimHandleLeft`/`Right` to `22` DIPs with mirrored `r=8` concave inward curves covering the clip-corner panel background gaps, keeping outer corners rounded and grips aligned without changing saved trim times or exact `0:00.0` / end playhead reachability. Shifted `TrimEndHandle` left by `ClipCornerRadius` (`8` DIPs) and updated `UpdateTrimTimestamp` accordingly.
- **Audio tab:** Renamed `Default` to `Same as source` and adjusted widths/padding (`AudioVolumeSliderHost Width="168"`, `AudioChannelGrid Width="366"`, `RadioButton.SegmentOption` template-bound `Padding="6,0"` on the three audio segments) so all three labels fit without truncation at the 760 px minimum width. Wired live `Volume`/`IsMuted` in `PreviewPlayback`, lazy cached per-clip channel preview copies via `CompatiblePreview.PrepareAsync` (off UI thread, never triggered by volume/mute), and real export audio conversion/volume/mute from original sources in `ExportPlanner` and `VideoExporter`.
- **Window state:** Added lightweight `window-state.txt` persistence beside `AppContext.BaseDirectory` (zero new dependencies) storing `Normal`, `Maximized`, or `Minimized|<lastNonMinimized>`, restoring state on startup before `Show()` and tracking `_restoreMaximizedOnUnminimize` so restoring from a minimized-from-maximized launch returns to `Maximized`.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF render & UI harness (Release `REViceEditor.dll`):
  - **Passed:** `Normal`, `Maximized`, `Minimized|Maximized`, and `Minimized|Normal` `RestoreSavedWindowState()` checks.
  - **Passed:** `AudioDefaultTab` displays `"Same as source"` and `AudioChannelMode == "Same as source"`.
  - **Passed:** At minimum window width `760px`, Audio row measures `660px <= 664px`; inspected rendered PNG confirms `"Same as source"`, `"Stereo"`, and `"Mono"` fit with no truncation.
  - **Passed:** Inspected dark & light mode captures of `t_trim_yellow_dark.png` and `t_trim_yellow_light.png` (and full-range gray captures): mirrored inward curves cover the rounded corners with zero panel-background gap; exact playhead line sits at the inner edge.
  - **Passed:** Inspected `t_progress_partial.png` (38%, dark mode) and `t_progress_full.png` (100%, light mode): yellow progress fill and track stay rounded at both ends, `"Estimated file size"` and `"51.54–68.18 MiB"` are crisp and legible, and inline export plan details appear with `"Clicking Save authorizes this plan."`.
- Real FFmpeg/FFprobe audio export, passthrough & planner checks (compiling `Export/ExportTools.cs`, `Export/ExportPlanner.cs`, `Export/VideoExporter.cs` with bundled `tools/PreviewCompatibility/ffmpeg.exe` and `ffprobe.exe`):
  - **Passed Case 1 (`test-720p.mp4`, mono AAC, `Same as source`, 100%):** `Copy=true`, `NeedsApproval=false`, all `1,126` audio packet SHA-256 hashes match source identically.
  - **Passed Case 2 (`test-720p.mp4`, `Stereo`, 100%):** output `aac`, `48000 Hz`, `channels=2`, `channel_layout=stereo`, `mean_volume=-38.1 dB` (`-3.0 dB` equal-power pan from `-35.1 dB` mono source).
  - **Passed Case 3 (`test-720p.mp4`, `Mono`, 50%):** output `aac`, `48000 Hz`, `channels=1`, `channel_layout=mono`, `mean_volume=-41.1 dB` (exact `-6.0 dB` delta from `-35.1 dB`).
  - **Passed Case 4 (`test-720p.mp4`, `Same as source`, Mute 0%):** output `aac`, `48000 Hz`, `channels=1`, `channel_layout=mono` (source layout preserved), `mean_volume=-91.0 dB`, `max_volume=-91.0 dB`.
  - **Passed Case 5 (`Sample-Video/Amaze.mkv`, 7.1 TrueHD/Atmos, trimmed 1–3 s, `Stereo`, 100%):** output `flac`, `48000 Hz`, `channels=2`, `channel_layout=stereo`; plan discloses `converting from 7.1 to stereo, without TrueHD/Atmos metadata`.
  - **Passed Case 6 (`Sample-Video/Amaze.mkv`, trimmed 1–3 s, `Mono`, 50%):** output `flac`, `48000 Hz`, `channels=1`, `channel_layout=mono`; plan discloses `setting audio volume to 50%, converting from 7.1 to mono, without TrueHD/Atmos metadata`.
  - **Passed Case 7 (plan-only mixed `test-720p.mkv` mono + `Amaze.mkv` 7.1, `Same as source`, 100%):** discloses `mapping speakers to 7.1 with unused channels silent, without TrueHD/Atmos metadata`.
  - **Passed Case 8 (`Sample-Video/Amaze.mkv` full, `Same as source`, 100%):** plans `truehd`, `8ch` passthrough (`Copy=true`).
- **Not live-desktop-tested in this pass:** interactive GUI clicking of Save through the native file picker to watch live progress animation, clicking the taskbar icon to unminimize a minimized-launch window, listening to real-time audio volume/mute/channel switching in speakers, and live OS light/dark theme change events.

### Prior handoff milestone results

Handoff preparation re-ran restore and built Debug and Release with zero warnings and errors. Release publish to `obj/HandoffPublish/` confirmed the media helpers were excluded. The earlier Release assembly passed all 32 foreground corner and approval checks in `obj/Handoff-chapter-approval.txt`. The other entries below are retained local milestone results. The longer exports and benchmarks were not rerun for this pass.

| Scope | Evidence in this workspace |
|---|---|
| Rounded corners and Save approval | `obj/JoinVerification/foreground-final.txt` records 32 checks with one and two actual MKVs in both themes. It covers matching radii, inward grips and mask clipping, Original Quality availability, and declining both conversion and omission. |
| Exported playback | `obj/JoinVerification/wpf-joined-playback-final.txt` records 12 foreground checks across the two exported joins, including rendered frames and audible output. |
| Real full MKV join | `obj/JoinVerification/full.txt` records 174.677 s, with both tracks and the retained chapter beginning the second section at 63.500 s. All 209,612 TrueHD payloads matched their original hashes in order. Target and actual video bitrate were 19.10 and 19.642 Mb/s. The result was 544.86 MiB against a 537.42 MiB estimate. |
| Real trimmed MKV join | `obj/JoinVerification/trim-final.txt` records a 20.008 s output and chapter from 9.500 to 20.000 s. The second section's first audio and video timestamps were 9.500 and 9.508 s. Target and actual video bitrate were 19.10 and 21.428 Mb/s. The 56.79 MiB result fell inside the 51.54–68.18 MiB estimate. |
| Mixed canvas and cadence | `obj/JoinVerification/fixture-final.txt` verifies 3840×2160 output, 29.992 and 60.016 fps in the respective sections, all eight channels in the first section, and stereo mapped only to FL/FR in the second. Target and actual video bitrate were 15.81 and 16.059 Mb/s. The 12.59 MiB output was below the 13.09–18.08 MiB estimate. |
| Chapter-only MKV join | `obj/JoinVerification/chapters.txt` records four checks for title and interval remapping with both original media packet sequences copied. A separate direct MOV/MP4 mux probe moved the test interval from 0.500–2.200 s to 0.000–1.700 s, motivating the explicit omission path. |
| Earlier regressions | `obj/trim-layout-final.txt` records 125 trim/layout checks, `obj/per-clip-foreground-final.txt` records 34 timeline and Save checks, and `obj/per-clip-space-final.txt` records 44 Space checks. `obj/export-engine-verified.txt` records 33 earlier engine checks, including all three output containers and cancellation. These are records of prior milestones. |

Amaze and Natures Fury have 1920×1080 H.264 at 24 fps and 48 kHz TrueHD/Atmos 7.1. Their video decoder configurations differ. Amaze has no chapter. Natures Fury carries the titled interval across its whole source. The original sample hashes matched their earlier baseline after export verification. The recent timeline work moved grips outside full-range thumbnails, introduced source-time drag labels, and gave each strip and dimmed mask its own rounded clip. The recent export work removed the chapter blocker, enabled the approved Original Quality conversion path, and added variable cadence and channel-position-preserving joins. Test videos remain outside Git.

### Historical performance

On the earlier Windows 11 test machine, the interleaved 720p MP4 runs at the container-support milestone estimated 3,252 ms to the first frame before and after, about 600 ms paused seek, and about 198–199 MiB peak working set. Raw trials are in `obj/PlaybackFixtures/*.jsonl`. At the thumbnail milestone, first/full strip estimates for the same fixtures changed from 6.58/13.61 to 4.59/12.71 s for Amaze, 6.43/7.93 to 6.12/7.35 s for Natures Fury, 2.45/8.78 to 1.80/5.50 s for Spheres, and 0.91/1.40 to 0.39/1.12 s for the 720p MP4. Those are historical comparisons, not a current performance baseline.

## Limitations and next work

- Wire Adjust, Filters, and Crop to processing before promising those effects. The current Save gate requires their defaults (`Adjust` at 0, `Filters` at `ORIGINAL`, `Crop` at `FREE` or `ORIGINAL`). Open ClipClipGO remains a placeholder. There is no project save file or window bounds/position persistence beyond `WindowState` (`window-state.txt`).
- Multi-clip exports require compatible track counts and kinds. Subtitle and attachment timestamp remapping, unverified speaker mappings, and HDR encoding or tone mapping remain unsupported. The planner blocks those cases instead of silently dropping content. Broader codec, container, HDR metadata, and variable timing coverage outside the tested H.264 MKV path remains unverified.
- The current code relies on WPF and Windows codecs for preview seeking and rendering. Cross-clip decoder opening, exact preview frame presentation near edits, performance on a two-vCPU/4 GB runner, and compatibility with other Windows builds remain unverified for the current build. The foreground theme tests use the app's setting. They do not establish live OS theme-change behavior or physical touchpad panning on this pass.
