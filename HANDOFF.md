# REVice Editor handoff

REVice Editor is a native C# and WPF editor for trimming, previewing, and exporting local video clips and for editing one still image at a time. The current implementation includes per-clip trims, crop geometry, and speed, Undo/Redo, generated thumbnails, audio processing, project-wide video adjustments and filters, and persistent History for successful video and photo saves.

## Updated Vignette, Mirror, and Rotate icons

Files changed: `MainWindow.AdjustIcons.cs`, `MainWindow.Crop.cs`, and `HANDOFF.md`.

- **Vignette (`CreateVignetteIcon` in `MainWindow.AdjustIcons.cs`):** Replaced with the inner symbol from the standalone Vignette reference (`CombinedGeometry` excluding an inscribed `r=6.3` circle from a `16×16` rounded square), omitting the outer square frame.
- **Mirror (`CreateMirrorIcon` in `MainWindow.Crop.cs`):** Redrawn as two mirrored outlined right triangles with a horizontal double-headed arrow above them.
- **Rotate (`CreateRotateQuarterTurnIcon` in `MainWindow.Crop.cs`):** Redrawn as a rounded square with a counterclockwise curved arrow above its top-right corner on the 90° rotate button (`CropRotateVideoButton`). The Crop/Rotate group-switch icon remains unchanged.
- All three symbols bind to ancestor `RadioButton.Foreground` / `Button.Foreground` and preserve existing button frames, commands, tooltips, and accessible names.

### Build and checks run

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Visual verification (`obj/IconsAndPillCheck`):** Visually inspected all three updated glyphs at actual button size in both **Dark** and **Light** themes (`adjust_dark_unselected.png`, `adjust_light_unselected.png`, `crop_dark_unselected.png`, `crop_light_unselected.png`).

## Inline preview zoom editor, fine Ctrl steps, divider fade, and Vignette icon

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.PreviewZoom.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.AdjustIcons.cs`, and `HANDOFF.md`.

- **Clickable inline zoom editor:** Clicking `PreviewZoomPillPercentButton` opens `PreviewZoomPillEditHost` with `PreviewZoomPillTextBox` (`Width="30"`, `MaxLength="3"`) prefilled with the current zoom percentage and `%` rendered outside the input. Accepts digits only (typed and pasted) within `100–800%`. Enter or clicking away applies valid values; invalid/out-of-range values keep the previous zoom; Escape restores the previous zoom. Keeps the pill expanded while active.
- **Divider fade:** `PreviewZoomPillDivider` fades out (`Opacity = 0.0`, `140 ms`) when the percentage or its editor is visible and fades back in (`Opacity = 1.0`, `180 ms`) in sync with pill contraction.
- **Synchronized contraction:** `SlideGearWithZoomPill` uses the matching `180 ms` `CubicEase EaseInOut`, and `OnPreviewZoomPillSizeChanged` locks `ThemeGearTransform.X` to `PreviewZoomPill`'s live right edge + `HistoryPillGap` so the gap remains exact (`10.0 DIP`) at fit, while expanded, and after contraction.
- **Fine zoom control:** Holding `Ctrl` with mouse wheel over the preview or `Ctrl+=` / `Ctrl+-` changes zoom by exactly `±1%` per step. Normal increments remain unchanged without `Ctrl`, timeline scrolling is untouched, and shortcuts are inactive while typing in `PreviewZoomPillTextBox`.
- **Centered Vignette icon:** Replaced `StrokeDashArray` with 12 mathematically centered, evenly spaced `1.45×1.45` vector dots (`radius = 4.9`) inside the concentric `17×17` outer ring in `CreateVignetteIcon()`.

### Build and checks run

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Verification (`obj/FinalPolishCheck`):** **ALL CHECKS PASSED** (14/14 assertions):
  - Divider visible at fit (`opacity=1.00`), faded out when expanded (`opacity=0.00`), faded back in after collapse (`opacity=1.00`).
  - `Ctrl+=` (`101.00%`, `102.00%`) and `Ctrl+wheel` down (`101.00%`).
  - Inline editor prefilled (`'200'`), typed `'325'` applied (`325%`), invalid `'999'`, `'50'`, `'abc'` rejected (kept `325%`), Escape restored `325%`.
  - Gap between `PreviewZoomPill` and three-dot menu exact at fit (`10.0 DIP`), while expanded (`10.0 DIP`), and after contraction (`10.0 DIP`).
  - Visually inspected `obj/FinalPolishCheck/out/zoom_editor_dark.png` and `vignette_check.png`.

## Expandable preview zoom pill and updated Adjust/Crop icons

Files added/changed: `MainWindow.AdjustIcons.cs` (new), `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.PreviewZoom.cs`, `MainWindow.History.cs`, `MainWindow.Crop.cs`, and `HANDOFF.md`.

### Preview zoom pill

- Replaced the magnifying-glass glyphs on the top-left `PreviewZoomPill` with plain vector minus (`−`) and plus (`+`) strokes (`Path`), leaving timeline magnifying-glass zoom buttons untouched.
- Added an expandable `PreviewZoomPillPercentHost` (`Width` `0` → `42`) with `PreviewZoomPillPercentText` between minus and plus:
  - Zooming above fit smoothly expands the pill (`180 ms`), then fades in the live percentage (`140 ms`), sliding the three-dot menu right in lockstep.
  - Returning to fit (`1.0x`, including pressing `0`) keeps `"100%"` visible for `2000 ms`, then fades out the number (`140 ms`) and contracts the pill (`180 ms`) while sliding the three-dot menu back left.
  - Zooming in again during the 2-second delay cancels the pending collapse timer and displays the new percentage without flickering.
  - Silent resets on new file open collapse immediately. Mouse wheel, `=`, `-`, `0`, toolbar buttons, and general context-menu actions share the same `_previewZoom` value and keep the brief centered preview badge.

### Adjust and Crop vector icons (`MainWindow.AdjustIcons.cs`)

- Redrew the 10 referenced **Adjust** glyphs and 3 referenced **Crop** transform glyphs as scalable WPF vector artwork bound to ancestor `RadioButton.Foreground` (preserving all existing frames, labels, and selection styling):
  - **Adjust:** `HIGHLIGHTS` (striped left / solid right), `SHADOWS` (empty left / striped right), `CONTRAST` (empty left / solid right), `SATURATION` (rainbow horizontal gradient), `VIBRANCE` (vertical rainbow stripes), `TINT` (droplet with wavy liquid fill), `SHARPNESS` (solid right-angled triangle), `DEFINITION` (outlined triangle with perpendicular), `NOISE REDUCTION` (diagonal checkerboard circle), `VIGNETTE` (outer ring + inner dotted circle).
  - **Crop:** `STRAIGHTEN` (split filled circle with horizontal extending ticks), `VERTICAL` (split vertical keystone trapezoid with extending ticks), `HORIZONTAL` (split horizontal keystone trapezoid with extending ticks).
- Left `EXPOSURE`, `BRIGHTNESS`, `BLACK POINT`, `WARMTH`, `Mirror`, `Rotate`, `Reset`, and group-switch icons untouched.

### Build and checks run

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Verification (`obj/IconsAndPillCheck`):** Verified collapsed fit state, smooth expansion to `42.0 DIP` showing `164%` (`opacity=1.00`), gear sliding right, `100%` hold on reset, contraction cancellation when zooming during the 2-second delay (`118%`, `w=42.0`), full fade & collapse back to `w=0.0` after delay, all 14 Adjust buttons, and all 3 Crop Transform buttons in both themes.
- **Visual inspection:** Reviewed `obj/IconsAndPillCheck/out/adjust_dark_unselected.png`, `adjust_dark_selected.png`, `adjust_light_unselected.png`, `adjust_light_selected.png`, `crop_dark_unselected.png`, `crop_light_selected.png`, `zoom_pill_expanded_dark.png`, and `zoom_pill_expanded_light.png`.

## Preview shape, corner transitions, zoom pill, and sequenced toolbar

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.PreviewZoom.cs`, `MainWindow.History.cs`, `MainWindow.ContextMenus.cs`, `MainWindow.Crop.cs`, `MainWindow.Photo.cs`, `MainWindow.Playback.cs`, and `HANDOFF.md`.

### Preview shape, corners, and centered zoom percentage

- `UpdatePreviewBoxSize()` sizes `PreviewViewport` inside `PreviewStage` to the active media's display aspect ratio (`SourceCropAspect`, swapped when rotated 90°/270°). Square, portrait, and landscape files keep their exact box proportions at fit and while zoomed/panned.
- `UpdatePreviewViewportClip()` uses sharp corners (`CornerRadius = 0`) at fit (`1.0x`) and rounded corners (`CornerRadius = 12`) above fit, clipping enlarged media to the rounded edges and restoring sharp corners on return to fit.
- Moved `PreviewZoomBadge` to the center of `PreviewViewport` (still outside `PreviewContentTransformHost` and `PreviewFilterHost`, non-hit-testable, excluded from saves/exports). Triggered by mouse wheel, `=`, `-`, `0`, toolbar Zoom-Out/Zoom-In buttons, and general right-click menu Zoom-In/Zoom-Out actions, reusing the existing fade animation and flicker-free hold timer.

### Preview zoom controls and context menu

- Added joined `PreviewZoomPill` (`PreviewZoomOutButton` `\uE71F`, `PreviewZoomInButton` `\uE8A3`) between `HistoryPill` and `ThemeToggleButton` with tooltips and accessible names (`Zoom-Out` / `Zoom-In`). Visible only when a photo or video is open; both buttons use the existing `[1.0, 8.0]` preview zoom limits.
- Added `Zoom-In` and `Zoom-Out` directly below `Open a Different File` and before `Undo Changes` in `ShowGeneralContextMenu`, reusing the same icons and preview zoom commands. Timeline's own menu zoom items remain separate.
- Updated `UpdateStatusTextBounds()` to account for both `HistoryPill` and `PreviewZoomPill`.

### Sequenced top-left toolbar transitions

- `UpdateHistoryPillLayout` uses a monotonically incremented `_toolbarAnimVersion` and captures current animated values inside `StopToolbarAnimations()` so rapid open/clear actions settle cleanly without snapping back to stale base values:
  - **Opening:** Three-dot menu slides right first; once it arrives, both `HistoryPill` and `PreviewZoomPill` become visible/enabled and fade/unblur in together.
  - **Clearing:** Both pills immediately leave click/focus order (`IsHitTestVisible = false`, `IsEnabled = false`) and fade/blur out first; once collapsed, the three-dot menu slides left beside `Open file`.

### Build and checks run

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)** (also updated `bin\Release\net8.0-windows\REViceEditor.exe` with the cleaned taskbar icon).
- **Verification (`obj/PreviewRefineCheck`):** **ALL CHECKS PASSED** (29/29 assertions):
  - Empty state hides and disables both pills.
  - Toolbar open Stage 1 slides gear right before pills fade in; Stage 2 shows both pills (`103 -> 273`).
  - **Square (`800×800`), Portrait (`600×900`), Landscape (`1200×675`):** exact fit & zoomed box aspect ratios (`1.000`, `0.667`, `1.777`), sharp corners at fit (`r=0`), rounded corners when zoomed (`r=12`), `Zoom-Out` disabled at fit and enabled when zoomed, centered badge shows `139%` on `+` clicks and `100%` on reset.
  - General context menu order confirmed: `[Open a Different File, Zoom-In, Zoom-Out, Undo Changes, Redo Changes, Save Video Frame as Photo]`.
  - Toolbar close Stage 1 disables and fades out both pills while gear stays right; Stage 2 collapses both pills and returns gear to `103`.
  - Visually inspected `obj/PreviewRefineCheck/out/square_fit.png`, `square_zoom.png`, `portrait_zoom.png`, and `landscape_zoom.png`.

## Preview zoom percentage feedback and clean taskbar icon

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.PreviewZoom.cs`, `Assets/Branding/revice-logo.png`, `Assets/Branding/revice-app.ico`, and `HANDOFF.md`.

### Preview zoom feedback

- Added a transient non-hit-testable `PreviewZoomBadge` pill near the top center of `PreviewStage` (outside `PreviewContentTransformHost` and `PreviewFilterHost`, so it never shifts layout, intercepts clicks, or appears in saved frames or exports).
- Displays the rounded zoom percentage (`100%` at fit) whenever the user zooms with the mouse wheel, presses `=` or `-`, or presses `0` to reset. Opening a new file resets zoom silently without showing the badge.
- Styled as a dark translucent pill (`#CC14161A`, border `#33FFFFFF`, white tabular numerals) for readability over both light and dark footage.
- Animates in with a quick fade (`120 ms`) and subtle upward slide (`+6` → `0` over `140 ms`), holds `900 ms`, and fades out smoothly (`220 ms`). Repeated zoom inputs update the existing pill text and restart its hold timer without flickering.

### Taskbar icon cleanup

- Inspected the previous `Assets/Branding/revice-app.ico` and found stray white-ish pixels (`24×24: 1`, `64×64: 1`, `128×128: 2`, `256×256: 2`) causing the white dot visible on the dark taskbar screenshot.
- Regenerated `Assets/Branding/revice-logo.png` (`512×512`, `113,114` bytes) and `Assets/Branding/revice-app.ico` (`63,216` bytes, 7 frames: `16, 24, 32, 48, 64, 128, 256`) using smoothstep white-background removal, isolated speck removal, edge color bleed from solid interior pixels, and premultiplied area-average downsampling.
- Verified `whiteishPixels = 0` across all 7 icon sizes.

### Build and checks run

- **Release build:** Compiled cleanly with **0 Warning(s), 0 Error(s)** to `obj/VerifyRelease/` (`REViceEditor.exe`, `215,552` bytes). Overwriting `bin\Release\net8.0-windows\REViceEditor.exe` was blocked by `MSB3021` because an already-running `REViceEditor.exe` instance held a file lock; close it and re-run `dotnet build REViceEditor.csproj -c Release --no-restore` to update `bin\Release\`.
- **Zoom badge & icon checks (`obj/ZoomBadgeAndIconCheck`):** **ALL CHECKS PASSED** (15/15 assertions) against `obj/VerifyRelease/REViceEditor.dll`:
  - `PreviewZoomBadge` is non-hit-testable and outside `PreviewFilterHost`.
  - **Photo** (`obj/PreviewZoomCheck/out/grid-photo-1.png`) and **Video** (`obj/PlaybackFixtures/test-720p.mp4`): rapid scrolling updates the same pill (`164%`, `opacity=1.00`), `=` updates to `194%`, `-` to `164%`, `0` shows `100%`, and the pill fades out and collapses after the hold.
  - Visually inspected `obj/ZoomBadgeAndIconCheck/out/taskbar_icons_check.png` (`16, 24, 32, 48` on dark `#181C21` and light `#EAECEF` backgrounds), `photo_zoom_badge.png`, and `video_zoom_badge.png`.

## Preview navigation (drag-to-pan, cursors, shortcuts) and updated branding

Files changed: `MainWindow.PreviewZoom.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `Assets/Branding/revice-logo.png`, `Assets/Branding/revice-app.ico`, and `HANDOFF.md`.

### Preview navigation

- Left-click and drag on a zoomed photo or video preview (`PreviewViewport`) pans smoothly, clamped within `[vw * (1 - zoom), 0] × [vh * (1 - zoom), 0]` so media stays within view. Mouse capture tracks drags cleanly and releases on mouse-up or lost capture.
- Hovering over a zoomed preview shows an open-hand **grab** cursor; dragging switches to a closed-hand **grabbing** cursor (both generated as crisp 16×16 in-memory `.cur` streams with fallback to `Cursors.Hand` / `Cursors.SizeAll`). Returning to fit restores the normal cursor (`null`). Crop handles keep their resize cursors and take priority over panning (`FindAncestor<Thumb>` guard).
- Keyboard shortcuts in `OnPreviewKeyDown`: `=` (`Key.OemPlus` / `Key.Add`, no Ctrl/Alt) zooms in centered, `-` (`Key.OemMinus` / `Key.Subtract`, no Ctrl/Alt) zooms out centered, and `0` (`Key.D0` / `Key.NumPad0`, no modifiers) resets zoom and pan to centered fit. All three are inactive while typing (`TextBoxBase` / `PasswordBox`) or while any modal/menu overlay is open; `0` also defers to `RulerSlider` when a ruler has focus.
- Crop guides and handles continue to align with zoomed and panned media via `ApplyPreviewZoomToRect(...)`. Preview navigation never modifies saved crop, export framing, or saved frame captures.

### Logo & branding assets

- Regenerated from the supplied `1024×1024` artwork (`image(20261230-104059).webp`, uploaded as `media_1798627334135_2046e7df.jpg`) with smooth white-background removal and color-decontamination alpha matting (trimmed to `516×631`, centered in a padded `707×707` square canvas preserving colors and proportions):
  - `Assets/Branding/revice-logo.png` — `512×512` 32-bit ARGB transparent PNG (`118,380` bytes), embedded as `<Resource>` and displayed on the landing screen (`MainWindow.xaml`).
  - `Assets/Branding/revice-app.ico` — multi-size 32-bit ARGB PNG-compressed Windows `.ico` (`60,248` bytes) with 7 frames: `16, 24, 32, 48, 64, 128, 256`, referenced by `<ApplicationIcon>` (`REViceEditor.csproj`), `<Resource>`, and `MainWindow.Icon` (title bar, taskbar, Alt+Tab, executable).
- Confirmed no installer or shortcut files exist in this project.

### Build and checks run

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Navigation & branding verification (`obj/PreviewNavCheck`):** **ALL CHECKS PASSED** (28/28 assertions):
  - Verified `Assets/Branding/revice-app.ico` header and all 7 frames (`16, 24, 32, 48, 64, 128, 256` @ 32bpp), `bin/Release/net8.0-windows/REViceEditor.exe` (`212,480` bytes), and `MainWindow.Icon` pack URI.
  - Visually inspected `Assets/Branding/revice-logo.png` and `obj/PreviewNavCheck/out/landing_dark.png` / `landing_light.png` confirming crisp transparency and zero halo in both themes.
  - Tested both **Photo** (`obj/PreviewZoomCheck/out/grid-photo-1.png`) and **Video** (`obj/PlaybackFixtures/test-720p.mp4`): fit cursor (`null`), `=` center zoom (`1.64x`) + grab cursor, `-` zoom out (`1.39x`), drag panning with distinct grabbing cursor and top-left/bottom-right edge clamps, release restores grab cursor, crop guide alignment while zoomed & panned, `CropHandleTopLeft.Cursor == Cursors.SizeNWSE`, `0` reset clears zoom/pan/cursor, and `=` ignored while Save modal is open.

## Preview mouse-wheel zoom

Files added/changed: `MainWindow.PreviewZoom.cs` (new), `MainWindow.xaml`, `MainWindow.Crop.cs`, `MainWindow.Photo.cs`, `MainWindow.Playback.cs`, `MainWindow.EditorMode.cs`, and `HANDOFF.md`.

- `PreviewStage.PreviewMouseWheel` (`OnPreviewStageMouseWheel`) zooms the shared photo/video preview directly with no `Ctrl` key required (scroll up zooms in, scroll down zooms out; step base `1.18` per 120-delta notch). Does nothing in empty mode or when an overlay/menu is open. Leaves `TimelineScrollViewer` untouched because it lives outside `PreviewStage`.
- Enlarged media (`PreviewContentTransformHost` wrapping `PreviewFilterHost` and `CapturedPhotoLayer`) is clamped between fit-to-preview (`MinPreviewZoom = 1.0`) and `MaxPreviewZoom = 8.0`, anchored on the pointer position in `PreviewViewport`, clamped to prevent empty edge gaps, and clipped to the rounded preview viewport (`RectangleGeometry` with radius `12`).
- `PreviewViewport.SizeChanged` scales pan proportionally and re-clamps to the new viewport bounds while preserving zoom level.
- Zoom resets to fit (`1.0x`, `(0, 0)`) when a new photo is presented (`PresentPhoto`), when a new non-append video project opens (`OnPreviewClipOpened`), and when returning to `EditorMode.Empty`.
- `CropPreviewOverlay` stays outside `PreviewContentTransformHost` so handles and guides remain crisp at constant physical size while `CropImageBounds()` transforms displayed media bounds via `ApplyPreviewZoomToRect(...)`. Corner handles stay un-clamped when zoomed so they stay locked to zoomed media corners and clip naturally; pointer input in `CropPointer()` maps directly to source-normalized coordinates.
- Preview zoom never mutates `CurrentCrop`, `PhotoDocument.SaveAsync`, video export framing, or `CaptureVideoFrameAsync` (which captures `PreviewFilterHost` in its own un-transformed local coordinate space).

### Verification run

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Photo & video STA checks (`obj/PreviewZoomCheck`):** Ran against generated grid photos (`grid-photo-1.png` 1200×800, `grid-photo-2.png` 900×900) and `obj/PlaybackFixtures/test-720p.mp4` — **ALL CHECKS PASSED**:
  - Empty mode ignores scroll wheel (`PreviewZoom == 1.0`, event unhandled).
  - Photo center zoom anchoring (`1.94x`, drift `0.000 DIP`), top-left edge pan clamp (`2.70x`), upper limit clamp (`8.00x`).
  - Window resize (`1120×760` → `860×620` → `1120×760`) preserves `8.00x` zoom and re-clamps pan cleanly (`362×241` viewport).
  - Photo crop overlay `CropFrameBorder` aligns exactly with zoomed `CropImageBounds`, viewport clip is active, and 50 DIP screen drag at `2.5x` scales source delta inversely (`dw1 = 0.087`, `dw2.5 = 0.035`).
  - `PhotoDocument.SaveAsync` produces byte-identical output for the same `CropState` regardless of zoom.
  - Scroll down returns photo to fit (`1.0x`, `(0, 0)`); opening a second photo resets zoom to fit.
  - Opening video resets zoom to fit; video center zoom anchoring (`2.29x`) and pan clamp verified; video crop overlay alignment verified; `CaptureVideoFrameAsync` dimensions unchanged (`677×381`) between `2.29x` and `1.0x`; `TimelineScrollViewer` confirmed outside `PreviewStage`.
  - Visually inspected `obj/PreviewZoomCheck/out/photo_zoom_crop.png` and `obj/PreviewZoomCheck/out/video_zoom_crop.png`.

## Quick photo editing

The existing Antigravity Empty, Image, and Video layout now opens and edits real images. The picker and drop both enter `RequestOpen`. Supported video extensions continue into the video loader. Other local files go to the Windows image decoder. Replacing an active edit uses the existing confirmation and only commits after the candidate can be previewed. Drop a replacement onto the preview. **Add Video** still takes video files. In image mode, the preview shares the existing Adjust, Filters, Crop, rulers, handles, and undo/redo. Playback, timeline and audio controls are unavailable, and **Save Video Frame as Photo** is disabled.

`PhotoDocument` decodes the first image through WPF/WIC, applies orientation, and limits the preview to 1280 pixels on its longest edge. **Save Image** defaults to `<name>_edited`. An unchanged save makes a byte-for-byte copy. An edited save reopens the full-resolution source and refuses to overwrite an existing file. The name and format are shown before the destination picker. If editing would flatten animation or pages, the save dialog explains that the PNG will contain only the edited first image. A saved-photo History entry is added after the new file is finalized.

Crop, rotation and mirror can save through WIC alone. Tonal adjustments and rendering a look, straighten, or perspective reuse the existing FFmpeg helper and effect definitions. An alpha branch applies the same geometry to transparency. This introduced no package or runtime dependency. JPEG uses quality 98, TIFF uses ZIP compression, and RGB ICC profiles are retained where the WIC encoder supports them. Edited JPEG/TIFF metadata is written selectively and the orientation and dimensions are set for the new pixels. Arbitrary EXIF, XMP, vendor fields and non-RGB profiles were not verified. The effects renderer uses 8 bits per color channel. The save dialog calls this out when a detected high-precision input uses those effects.

| Fixture | Opened on this Windows PC | Edited output checked |
|---|---|---|
| JPEG, including EXIF orientation 6 and a 6000 × 4000 source | Yes | JPEG. The large fixture used a 1280 × 853 preview and saved a 3000 × 4800 crop and turn from the source. |
| Transparent PNG | Yes | PNG. The retained crop kept full and partial transparency. Exposure changed the color with a pixel-identical alpha channel. |
| Opaque BMP and single-page TIFF | Yes | BMP and TIFF, respectively. |
| Animated GIF, APNG, animated WebP, multi-page TIFF | Yes, first frame or page | PNG with the flattening notice. Confirmed the GIF notice appeared before the native destination picker. |
| Still WebP and AVIF | Yes, with the Windows codecs on this PC | PNG with the format-change notice. |
| HEIC | The installed decoder returned a 1 × 1 placeholder for a 480 × 320 image. REVice rejects it with an image codec error. | No. |
| RAW and JPEG XR | Unverified. There was no fixture for either format. | Unverified. |
| Corrupt PNG | Rejected with a file or codec error. The active photo and its edits remained. | No. |

Unchanged saves were byte-identical for every readable fixture in the table, including animated and multi-page files. The oriented JPEG preview displayed upright. Both the harness JPEG and the JPEG saved from the desktop carried orientation 1, accurate EXIF width and height, and the fixture's original camera make/model, date, copyright and exact ICC data. Edited PNG and TIFF also carried the exact fixture ICC data. The test PC had the Windows WebP, HEIF, AV1 and Raw Image extensions. Codec results depend on the installed decoders.

### ClipClipGO handoff

**Convert File Using ClipClipGo** passes `--convert` and one absolute path. This is the current image's original path or the selected video clip's original path. The install lookup and missing-app Releases fallback are shared with the existing integration. Missing-app behavior was not rerun in this pass. No timeline export or image save is performed by this menu command.

The installed ClipClipGO **2.2.1** originally opened Converter but rejected the JPEG because its launch importer accepted only video. The sibling Clip-Clip-Go project now accepts the Converter's supported still-image formats through `--convert` and retains MP4, MKV, WebM and MOV support. REVice still sends `--convert` and the original path as two arguments.

Built both apps in Release and verified the handoff on Windows without manual desktop control. A WPF harness invoked REVice's actual **Convert File Using ClipClipGo** menu handler, using its executable lookup override to point at an isolated ClipClipGO Release build. The real child process received the exact original path, including spaces and Unicode, for both `Photo café 日本語.JPEG` and `Vidéo テスト clip.mp4`. Both opened on Converter with a rendered thumbnail, the exact source path, suitable output formats, and **Convert file** enabled. Neither opened REVice's Save dialog or started a conversion, and both source files remained byte-identical. The installed ClipClipGO copy was left in place. Test commands and logs are documented in the sibling project's `docs/HANDOFF.md`.

### Release verification

```powershell
dotnet build .\REViceEditor.csproj -c Release
dotnet build .\obj\PhotoVerification\Checks.csproj -c Release -o .\obj\PhotoVerification\verify-bin
Copy-Item .\bin\Release\net8.0-windows\REViceEditor.dll .\obj\PhotoVerification\verify-bin\REViceEditor.dll -Force
dotnet .\obj\PhotoVerification\verify-bin\Checks.dll
$env:REVICE_PHOTO_WINDOW_CHECK = '1'
dotnet .\obj\PhotoVerification\verify-bin\Checks.dll
Remove-Item Env:\REVICE_PHOTO_WINDOW_CHECK
```

Release built with .NET SDK 8.0.414, zero warnings and zero errors. Desktop verification used `obj/PhotoVerification/desktop/REViceEditor.exe`, an isolated Release copy with the existing media helpers. The native picker opened the Unicode JPEG. Dragging Exposure updated the preview, Undo and Redo restored their respective states, Noir updated the picture, and the crop handle moved. Saving the resulting square JPEG recorded a photo in History. Escape canceled a replacement and kept the open photo. The local WPF harness also exercised a routed drop, a failed replacement, undoing discard back to the photo, image-to-video playback and seeking, a video trim, and video-to-image replacement. The codec harness saved all 14 Adjust settings individually and saved a combined Adjust, filter, straighten, both perspectives, rotation, mirror and crop. This pass did not rerun video export or measure audio output. Fixtures, saves and `window-tests.txt`, `codec-tests.txt`, and `metadata-tests.txt` are under ignored `obj/PhotoVerification/`.

## Cancel, empty timeline, and Explorer Open with

Main Cancel opens the existing discard confirmation whenever the timeline has a clip. Escape and the backdrop dismiss it with the timeline intact. Discard Changes clears the timeline. The pop-up uses the existing layout and animations.

The empty timeline label and loading dots align to the playback landing area's center after WPF lays out both surfaces. Window restore also schedules an alignment check after layout, so the correction does not depend on an additional resize.

There is no installer in this project. Build and register from PowerShell at the project root:

```powershell
dotnet build .\REViceEditor.csproj -c Release
.\tools\Register-OpenWith.ps1
```

The script registers `HKCU\Software\Classes\REViceEditor.Video` and adds that ProgID to the `OpenWithProgids` lists for `.mp4`, `.mkv`, and `.mov`. It notifies Explorer of the change and leaves Windows' default associations intact. For a published or relocated build, run the script with `-EditorPath 'C:\path\to\REViceEditor.exe'`. To remove this registration, run `.\tools\Register-OpenWith.ps1 -Remove`. This removes the script's ProgID and three values. Explorer can also retain its own recently used entries. [Microsoft Open with registration guidance](https://learn.microsoft.com/en-us/windows/desktop/shell/how-to-include-an-application-on-the-open-with-dialog-box)

Explorer invokes the quoted executable with one quoted file argument, `"<absolute path to REViceEditor.exe>" "%1"`. To launch the build directly:

```powershell
dotnet run --project .\REViceEditor.csproj -c Release --no-build -- "$PWD\obj\Explorer Verification\Space café 動画.mp4"
```

A path argument opens the file via the same candidate loader used by the picker. A path launch also makes the window visible if the saved session was minimized. No-argument launches retain the empty landing screen. REVice uses separate processes for Explorer launches. The existing replacement confirmation remains in use when choosing another video inside a populated editor.

Release built with zero warnings and errors. Explorer's actual **Open with** submenu launched the Unicode and space-named MP4, MKV, and MOV fixtures into populated timelines. Process command lines confirmed the complete path in each case. Opening the MOV kept the MKV timeline in its separate window. Registration, removal, and re-registration kept the existing VLC defaults. A fresh MP4 showed the warning and survived Escape. After muting it, the warning appeared again, a backdrop click preserved the mute, and Discard Changes cleared the timeline. The maximized editor was minimized and restored without a manual resize. A local WPF check measured a center difference of 0.50 DIP in normal, maximized, restored-from-minimized and restored-down states. That check also verified a missing path produces an error while retaining the active player. The test fixtures and numeric checks are in ignored `obj/Explorer Verification/`.

## ClipClipGO handoff, playback compatibility, and opening profile

### ClipClipGO

REVice detects ClipClipGO via the existing Windows App Paths and Start menu lookup. Both video handoffs give the process two arguments, `--convert` and one absolute path, using `ProcessStartInfo.ArgumentList`. The three-dot action sends the selected clip's original path even when its player is using a preview copy. It is disabled with an empty timeline. Save Video uses the active export plan and starts the process once the finished file exists and both Save overlays are collapsed. A launch exception leaves the finished file in place and presents **Open File Location** in the editor. If installation detection returns no executable, both entry points use the [ClipClipGO Releases page](https://github.com/Gryymme/Clip-Clip-Go/releases) before any destination picker or export.

The actual three-dot menu started ClipClipGO with the original `2026-11-29 18-45-01.mkv` on its command line. The actual Save Video picker produced `obj/OpeningStudy/ClipClipGO Export.mkv` and launched ClipClipGO with that finished file. The export remained 1920×1080 HEVC with stereo AAC. Its encoded video and audio hashes both matched the original. Canceling the Save destination picker left ClipClipGO closed and the Save dialog open. A local STA check intercepted the process arguments for a two-clip edit and verified selection of the second original path. The same check simulated the missing-installation result for both entry points and intercepted the exact Releases URL with no picker, progress overlay, or export.

The installed ClipClipGO 2.2.0 process received the requested arguments for both real launches. It opened to History, and its File Converter showed an empty input after the original-file handoff. Automatic import by the receiving app was unavailable in this build. The public [v2.2.0 release](https://github.com/Gryymme/Clip-Clip-Go/releases/tag/v2.2.0) was still listed as latest when checked. A ClipClipGO build that consumes this contract is needed to verify automatic import end to end.

A controlled launch failure confirmed that the output already existed and both overlays were collapsed at launch time. The recovery link opened File Explorer in the output location.

### MKV and status diagnosis

`C:\Users\User\Videos\2026-11-29 18-45-01.mkv` is a 50.017 s Matroska file from Lavf61.1.100. It has 1920×1080 HEVC Main, 8-bit 4:2:0 BT.709 at 60 fps, and 48 kHz stereo AAC-LC. Both streams start at zero on a 1/1000 time base. Neither has a default or forced flag. Initial video PTS include 0.000, 0.050, 0.017, and 0.033 s with ordinary B-frame reordering. Audio starts at 0.000 s, then advances through 0.021 and 0.043 s. FFmpeg decoded 2,399,232 samples per channel, with a peak and RMS of negative infinity on each channel. This recording has an audio stream with digital silence.

The baseline Open Video picker reproduced “Couldn’t play this MKV with compatible audio.” The original and the existing HEVC plus re-encoded AAC MKV both failed in WPF with `0xC00D109B`. Media Foundation's thumbnail reader on the source also reported `0xC00D5212`, no suitable transform. Repacking the same HEVC and AAC into an `hvc1` MP4 still failed with `0xC00D109B`. An H.264 MP4 containing the original AAC opened. The failing decoder on this machine is the HEVC video path.

REVice still tries native playback first for this MKV and for ordinary native files. When Windows rejects the input, the helper uses source metadata to choose between adapting audio and preparing a preview MP4 with H.264 and compatible audio. The video fallback scales to at most 1280×720, retains presentation cadence, and needs no new runtime. The exact MKV fallback copies its stereo AAC and uses the playable file for timeline thumbnails. Source geometry, exact source frame timestamps, and export retain their original source basis. Video-only fallback is supported. A bad candidate leaves the active player and edit in place.

The NVIDIA track label stayed up because clearing the status invoked code that reinserted the label whenever that clip was active. Opening now posts it as a four-second notice. Save success uses the same timeout. Progress, blocking errors, and messages with a recovery action stay available until the relevant workflow changes them. A superseded notice's timer cannot clear a newer message. The foreground STA check verified both timed dismissal and a newer blocking status surviving the older deadline.

### Opening measurements

Measured on this Windows PC with SDK 8.0.414 and local FFmpeg/FFprobe 8.0.1 Essentials. Foreground timing uses the production editor assembly in the local `obj/OpeningStudy` STA harness. Stage intervals derived from observed status changes and first visible screen pixels are estimates. Trace instrumentation measures the fixed build's probe, selection, preview preparation, and thumbnail reader separately. The two baseline NVIDIA runs and subsequent runs used the same files with OS caching in effect. They are small samples, so the differences include disk-cache and decoder variability.

| Stage | NVIDIA baseline | NVIDIA fixed | MKV baseline | MKV fixed |
|---|---:|---:|---:|---:|
| Source probe and track selection | 0.20–0.37 s combined, estimated | 0.134 s probe, 0.04 ms selection | No separate probe | 0.084–0.422 s probe, 0.63–0.67 ms selection |
| Media preparation | 5.78–6.33 s stream copy, estimated | 2.79 s stream copy | 0.60–0.66 s audio conversion, estimated | 5.44–5.49 s video fallback |
| Native decoder open | 1.34–1.48 s after copy, estimated | 1.10 s after copy, estimated | First attempt about 0.31 s, remux retry about 0.46 s | First attempt 0.40–0.48 s, preview open about 0.19 s |
| Open request to first visible frame | 8.24–9.04 s | 4.29 s in the profile run | No frame, error in 1.39–1.44 s | 6.98–7.19 s |
| Thumbnail reader work | 0.30–0.44 s speculative work, then 1.38 s to fill strip | 1.35 s for 12 frames, no speculative reader | 0.10–0.11 s speculative decoder failure | 1.03–1.17 s for 12 preview frames |

The source probe now starts on a worker and its metadata can be reused by export when the path, size, and write time match. Thumbnail reads start once the candidate is accepted, and packet enumeration for frame stepping starts on the first step request. The same clip keeps its compatibility copy when seeking or switching timeline positions. Preview ownership is tracked separately from thumbnail eviction so replacement and discarded history can release the files. The NVIDIA remux still requires roughly 3.71 GB of temporary disk space and remains the main opening cost. Low-spec playback and opening performance were not verified.

### Foreground and published-build checks

Both reported files were exercised through Release WPF playback with screen pixels, seeking, and Core Audio session and render endpoint measurements. The NVIDIA source rendered peaks of 0.288066 during play and 0.495437 after a seek. The MKV showed changing picture and a successful seek with zero render output, consistent with the source's measured silence. Audible HEVC fallback was checked separately with a generated tone fixture. A local Core Audio meter verified signal output. Direct listening was unavailable in this session.

| Input | Release with helpers and helper-staged publish | Stock publish on this PC |
|---|---|---|
| MP4, MKV and MOV, 8-bit H.264 with AAC (stereo MP4/MKV, mono MOV) | Native. Picture advanced, seek changed visible pixels, output peaks stayed nonzero after seek. | Native picture, seek, and audio passed. |
| MKV, VP9 with mono Opus, variable frame cadence | Native. Picture and seek passed, peak 0.125560 before and after seeking. | Native picture, seek, and audio passed. |
| MKV, 8-bit HEVC with stereo AAC tone | H.264 preview fallback. Moving picture and seek passed, peaks 0.090960 and 0.089740. | Missing decoder, previous edit retained. |
| MP4, AV1 video-only | H.264 preview fallback. Picture and seek passed with zero output as expected. | Native open failed with `0xC00D11B1`. |
| MOV, 10-bit ProRes with mono PCM | H.264/AAC preview fallback. Picture and seek passed, peaks 0.090926 and 0.089122. | Missing decoder. |
| MKV, 10-bit H.264 with 5.1 FLAC | H.264 preview and stereo AAC downmix. Picture and seek passed, peaks 0.136846 and 0.136654. | Native open failed with `0xC00D11B1`. |
| Exact HEVC/AAC MKV | Release preview fallback with visible play and seek. Digitally silent source. | Missing decoder. |
| Exact NVIDIA H.264 MP4 with two default stereo AAC tracks | Release uses the first track in a stream-copy preview. Visible play and seek passed with nonzero output. | Native picture and seek passed, selected audio remained silent on this PC. |

The corrupt MKV produced an EBML parse error and the editor showed a file/codec error. The audio-only MP4 was rejected in about 58 ms with “This file has no usable video track or duration.” The prior player was retained in both tests. The VFR VP9 clip opened without a packet index. The first frame-step request built the index and advanced to 0.132 s, matching the 0.125 s video PTS relative to the −0.007 s container start.

The PC runs Windows 11 Pro build 26300 with a Ryzen 5 5600 and about 32 GiB RAM. Windows had Web Media, VP9, and AV1 extensions registered, and no HEVC Video Extension was listed. AV1 still needed the fallback for this fixture. HDR transfer or tone mapping was not verified. The 10-bit inputs were SDR and used 8-bit fallback video. Automated in-progress export cancellation and encoder failure were not exercised. The export control flow returns without launching on either outcome.

### Reproduction commands and local logs

```powershell
dotnet build .\REViceEditor.csproj -c Release
dotnet run --project .\REViceEditor.csproj -c Release --no-build
dotnet publish .\REViceEditor.csproj -c Release --no-build --no-restore -o obj/OpeningStudy/publish-native

$mkv = 'C:\Users\User\Videos\2026-11-29 18-45-01.mkv'
& .\tools\PreviewCompatibility\ffprobe.exe -v error -show_streams -show_format -of json $mkv
& .\tools\PreviewCompatibility\ffprobe.exe -v error -read_intervals '%+#8' -show_entries packet=stream_index,pts_time,dts_time,duration_time,flags -of compact $mkv
& .\tools\PreviewCompatibility\ffmpeg.exe -nostdin -hide_banner -i $mkv -map 0:a:0 -af astats -f null NUL
Get-CimInstance Win32_Process -Filter "Name='clip-clip-go.exe'" | Select-Object ProcessId,CommandLine
git diff --check
```

Release and publish passed. The Release build reported zero warnings and errors. The stock publish folder excludes FFmpeg and FFprobe. The staged publish used the identical editor DLL with the two existing helpers copied beside it. The ignored `obj/OpeningStudy` folder contains the test harness and fixtures. Timing logs are `baseline.txt`, `after.txt` (the second baseline run), and `fixed-profile.txt`. Verification results are in `native-control.txt`, `fixed-matrix.txt`, `integration-final.txt`, `launch-failure.txt`, `frame-step.txt`, and the `publish-*.txt` logs. No hardware or system codec changes were made.

## NVIDIA DVR MP4 preview audio on the new Windows PC

The recording below has 1920×1080 H.264 video at about 120 fps and two 48 kHz stereo AAC tracks. Both audio tracks are marked default. Across the full file, audio track 1 (stream `0:1`, MP4 track `0x2`) measured −28.7 dBFS mean and −1.1 dBFS peak. Audio track 2 (stream `0:2`, MP4 track `0x3`) stayed at FFmpeg's 16-bit `volumedetect` floor of −91.0 dBFS.

Baseline REVice opened the exact MP4 through Open Video and advanced the playhead. The Audio tab showed 100% volume and the Mute audio action. Windows reported unmuted REVice sessions at full gain with zero render peak. VLC opened the same source using its default audio selection and rendered the first, audible track (session peak 0.502071 linear). In a local WPF `MediaElement` check, an MP4 remux with the first track as the only default still yielded zero session peak. Keeping only the first track or reversing both default-marked tracks restored output. This isolates native preview's selection of the silent last track on this PC.

With the bundled media helpers present, REVice now probes MP4/MOV inputs for multiple audio tracks. It selects the first default track in stream order, or the first audio track when no track is marked default. When the preferred track is AAC, the existing compatibility cache makes a preview copy with the encoded video and selected AAC stream copied directly. REVice displays `Preview audio track 1 of 2` for this file. Channel and speed preview copies use the same selected source track. Single-track files and unsupported or unsuccessful compatibility preparations use the native path. Export and thumbnails continue to use `TimelineClip.OriginalSource`, and export still has the original track set. The recording was opened read-only. This recording's preview cache copy took about 3.71 GB and had the same AAC payload hash as the first source track.

### Commands run from the project root

```powershell
dotnet --list-sdks
Test-Path -LiteralPath 'C:\Users\User\Videos\NVIDIA\Legobatmanlotdk\Legobatmanlotdk 2026.08.13 - 19.39.38.06.DVR.mp4'
dotnet build .\REViceEditor.csproj -c Release
dotnet run --project .\REViceEditor.csproj -c Release --no-build

$recording = 'C:\Users\User\Videos\NVIDIA\Legobatmanlotdk\Legobatmanlotdk 2026.08.13 - 19.39.38.06.DVR.mp4'
& .\tools\PreviewCompatibility\ffprobe.exe -v error -show_streams -show_format -of json $recording
& .\tools\PreviewCompatibility\ffmpeg.exe -hide_banner -nostdin -i $recording -filter_complex '[0:a:0]volumedetect[a];[0:a:1]volumedetect[b]' -map '[a]' -map '[b]' -f null NUL 2>&1 | Select-String 'volumedetect|Error'
& .\tools\PreviewCompatibility\ffmpeg.exe -nostdin -v error -n -i $recording -t 30 -map 0:V:0 -map 0:a:0 -map 0:a:1 -c copy -disposition:a:0 default -disposition:a:1 0 .\obj\first-default.mp4
& .\tools\PreviewCompatibility\ffmpeg.exe -nostdin -v error -n -i $recording -t 30 -map 0:V:0 -map 0:a:0 -c copy .\obj\first-only.mp4
& .\tools\PreviewCompatibility\ffmpeg.exe -nostdin -v error -n -i $recording -t 30 -map 0:V:0 -map 0:a:1 -map 0:a:0 -c copy -disposition:a default .\obj\reversed-defaults.mp4
& .\tools\PreviewCompatibility\ffmpeg.exe -nostdin -v error -n -f lavfi -i 'testsrc2=size=640x360:rate=30' -f lavfi -i 'sine=frequency=440:sample_rate=48000' -t 30 -c:v libx264 -pix_fmt yuv420p -c:a aac .\obj\known-good-tone.mp4
dotnet run --project .\obj\AudioVerification\AudioVerification.csproj -c Release -- .\obj\first-default.mp4 .\obj\first-only.mp4 .\obj\reversed-defaults.mp4 .\obj\known-good-tone.mp4

dotnet build .\REViceEditor.csproj -c Release
dotnet run --project .\REViceEditor.csproj -c Release --no-build
Add-Type -Path .\obj\ReviceMeter.cs
[ReviceMeter]::Measure((Get-Process REViceEditor).Id, 3)

$preview = (Get-ChildItem .\bin\Release\net8.0-windows\preview-cache -Filter *.mp4 | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
& .\tools\PreviewCompatibility\ffprobe.exe -v error -show_entries 'stream=index,codec_name,channels,channel_layout,duration:stream_disposition=default' -of compact $preview
& .\tools\PreviewCompatibility\ffmpeg.exe -v error -i $recording -map 0:a:0 -c copy -f streamhash -
& .\tools\PreviewCompatibility\ffmpeg.exe -v error -i $preview -map 0:a:0 -c copy -f streamhash -
git diff --check
```

Preflight found SDK `8.0.414` and returned `True` for the recording. Both Release builds passed with zero warnings and zero errors. FFmpeg and FFprobe were the existing 8.0.1 Essentials tools in `tools/PreviewCompatibility/`. The WPF comparison harness, Core Audio meter, VLC diagnostic log, and local clips are under ignored `obj/`.

| Release check | REVice session peak | Windows render endpoint peak in the same sample window |
|---|---:|---:|
| Exact recording opened through Open Video and played | 0.342269 | 0.342269 |
| Seek to 02:00 while playing the recording | 0.175052 | 0.175052 |
| Append the known-good H.264/AAC tone clip through Add Video, seek into it, and play | 0.125651 | 0.125651 |
| Seek back into the NVIDIA recording and play | 0.159117 | 0.159117 |

The table reports linear Core Audio render peaks for the REVice process and its Windows output endpoint. Direct listening was unavailable in this session. Export source routing was checked in code. No export was written during this verification.

## Build and run

Use the project root as the working directory. The project targets `net8.0-windows` and requires Windows with WPF and .NET 8. The verification desktop runs Windows 11 x64 with SDK 8.0.428. The app uses Windows media decoders, which vary by OS and installed codec. The framework-dependent executable needs .NET 8 Desktop Runtime. There are no third-party NuGet packages. `nuget.config` keeps package storage in `.nuget/packages/`. The project embeds Manrope and static sample PNGs and copies the font license into the build output.

```powershell
dotnet restore REViceEditor.csproj
dotnet build REViceEditor.csproj -c Debug --no-restore
dotnet build REViceEditor.csproj -c Release --no-restore

dotnet run --project REViceEditor.csproj
dotnet run --project ./REViceEditor.csproj -c Release --no-build
.\bin\Release\net8.0-windows\REViceEditor.exe
dotnet run --project REViceEditor.csproj -- --sample-preview --theme=dark
.\bin\Release\net8.0-windows\REViceEditor.exe --theme=light
```

Startup is empty by default. `--sample-preview` opens the bundled static review state. `--empty` or `--preview=empty` overrides that flag. The theme flags override Windows app theme detection for the session.

An empty timeline offers Video, Open Video, and the landing click and drop targets. Editing tabs and clip controls become available after a clip is ready. The static sample state still shows sample imagery and has no editable clips.

### Media helpers and deployment

| Helper | Used for | Verified local file size |
|---|---|---:|
| `ffmpeg.exe` | Stereo AAC MKV preview fallback, export, fixture generation | 99,264,000 bytes |
| `ffprobe.exe` | Export metadata, chapters, trims, and packet verification | 99,066,368 bytes |

The local Windows x64 FFmpeg 8.0.1 Essentials tools live under `tools/PreviewCompatibility/` and are ignored by Git. When present there, `REViceEditor.csproj` copies them beside the Debug and Release executable. Native preview and Windows Media Foundation thumbnails can run without the helpers. Compatibility playback requires FFmpeg, and FFprobe provides stream selection and avoids unnecessary retries. Save Video requires both executables beside the running editor.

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
| Adjust | [MainWindow.Adjustments.cs](MainWindow.Adjustments.cs) owns the project-wide `AdjustValues`, binds the ruler, and schedules adjusted preview samples. [Controls/RulerSlider.xaml.cs](Controls/RulerSlider.xaml.cs) separates transient drag previews from committed values. `MainWindow.History.cs` copies the shared values once per snapshot. [Export/AdjustmentFilters.cs](Export/AdjustmentFilters.cs) builds the shared graph. `ExportTools.RenderAdjustedFrameAsync` and `VideoExporter.ConfigureEncoder` run that graph for preview and export. |
| Filters | [MainWindow.Filters.cs](MainWindow.Filters.cs) manages Filter state, native preview effects, paused-frame tile requests, and `IsFilterThumbnailsLoading`. [Controls/FilterPreviewEffect.cs](Controls/FilterPreviewEffect.cs) applies the look to the displayed video. [Export/FilterLooks.cs](Export/FilterLooks.cs) supplies the coefficients for both that effect and the FFmpeg export graph. `ExportTools.RenderCapturedFilterTilesAsync` renders the ten square tiles together from one capture of the paused surface. |
| Crop | [MainWindow.Crop.cs](MainWindow.Crop.cs) connects the tool groups, normalized handle geometry, shared ruler, and Custom Values dialog. [Controls/CropPreviewEffect.cs](Controls/CropPreviewEffect.cs) applies live geometry to the video surface. [Export/CropGeometry.cs](Export/CropGeometry.cs) defines per-clip state, the shared perspective directions, and the export graph. [MainWindow.History.cs](MainWindow.History.cs) includes each clip's crop state in undo snapshots. |
| Save dialog | Done opens `OpenSaveModal` in [MainWindow.xaml.cs](MainWindow.xaml.cs). [MainWindow.Export.cs](MainWindow.Export.cs) implements `InspectExportInputs`, `RefreshExportPlan` (inline stream copy/convert details, audio output format, notices, and estimated size), `OnExportSaveClick` (no secondary approval pop-up; stale-plan guard refreshes if settings drifted), and cancellation. `MainWindow.xaml` contains `SaveVideoModalOverlay`, Original Quality and Custom settings, filename editing, container tabs, plan and size text, and yellow rounded `ProgressBar.ExportProgress`. |
| Export | [Export/ExportTools.cs](Export/ExportTools.cs) probes original sources, defines cuts and packet information, and launches helpers. [Export/ExportPlanner.cs](Export/ExportPlanner.cs) makes per-track copy/conversion, layout, chapter, and size decisions. [Export/VideoExporter.cs](Export/VideoExporter.cs) stages and joins segments, verifies the output, and finalizes the destination. |

## Editing and playback behavior

- Open replaces the sequence and Add appends after Windows validates the candidate. Both use a combined MP4/MKV/MOV picker. Canceling or a failed candidate preserves the edit. Remove selects a neighbor or returns to the empty state. Outside clicks keep clip selection.
- Each clip keeps `TrimStart` and `TrimEnd` in source seconds. Edited playback and export use retained ranges in order. Display layout is a separate coordinate system. The selected strip expands to full source with source-time handles, while unselected strips show retained footage. Selection animates over 160 ms. Handle space and visual gaps add no time.
- The selected strip dims excluded footage within its own eight-DIP clip. The grips use the same outer radius and their outline ends at the grips' inside edges. Full-range grips and outline are gray. A saved trim makes them yellow. Adjacent strips have a nominal ten-DIP seam in the panel color. An unselected outer strip reaches its timeline edge. A trim drag shows source time above the grip. The playhead bubble shows sequence time.
- The 25 ms playback timer projects the active player's source clock onto the edit. The app opens one active player at a time and can stage a paused candidate. Playback advances through retained ranges and stops at the edited end. Play there restarts at the first retained in-point. Space toggles once per key press and respects text input and the Save dialog. A decoder switch can introduce a short preview gap.
- Native playback is tried first unless a multi-audio MP4/MOV needs explicit AAC selection. When Windows cannot decode the file, the helper can remux video with compatible AAC or prepare an H.264 MP4 in `preview-cache/`. The clip owns the disposable copy. Source paths and export remain based on the original. Video-converted clips use the playable file for filmstrip thumbnails.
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

### Earlier update (Empty, image, and video mode UI + Codex bindings)

Files added/changed: `MainWindow.EditorMode.cs` (new), `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.ContextMenus.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.Playback.cs`, `MainWindow.History.cs`, `MainWindow.Export.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

#### Mode bindings and command hooks for Codex (`MainWindow.EditorMode.cs`)

- `EditorMode` enum: `Empty`, `Image`, `Video`.
- `MainWindow.EditorMode` dependency property (default `EditorMode.Empty`), convenience helpers `IsEmptyMode`, `IsImageMode`, `IsVideoMode`, and event `EditorModeChanged` (`Action<EditorMode>?`).
- `SetEditorMode(EditorMode mode, ImageSource? imageSource = null, string? imageSourcePath = null)` switches mode, optionally displays a photo in the existing preview surface, and seeds the default lowercase `_edited` save filename from `imageSourcePath`.
- `SetImageSourcePath(string? path)`, `ShowImagePreview(ImageSource? source)`, `ClearImagePreview()`, `ActiveImageSourcePath`, `SaveImageExtension` (default `"png"`), `DefaultEditedSuffix` (`"_edited"`), and `SaveDialogTitle` (`"Save Image"` in image mode, `"Save Video"` in video mode).
- Command/event hooks:
  - `OpenFileCommand` (`ICommand?`) / `OpenFileRequested` (`EventHandler?`) — fired from `ChooseVideo(append: false)` when wired (falls back to the existing file picker titled `"Open file"`).
  - `SaveImageCommand` (`ICommand?`) / `SaveImageRequested` (`Action<string, string>?` with `(baseFileName, extension)`) — fired from `OnExportSaveClick` in image mode without invoking video export or `ffprobe`.
  - `ConvertFileCommand` (`ICommand?`) / `ConvertFileRequested` (`EventHandler?`) — fired from `MenuConvertClipClipGoButton` via `TriggerConvertFileFromMenu()` (falls back to existing `ClipClipGoLauncher` flow for video clips).

#### UI entry points and copy updates

- **Open / replace actions:** Renamed `OpenVideoButton` to `"Open file"`, general right-click menu entry to `"Open a Different File"`, file picker title (non-append) to `"Open file"`, and replacement pop-up text to `"Opening another file replaces the existing file opened, do you want to proceed?"` with button `"Choose Another File"`.
- **Empty mode:** Added `EmptyEditingPanelHost` / `EmptyEditingPanelText` (`"Open a file to show relevant editing options"`) centered in `FloatingBottomPanel` while hiding `SegmentedMenuTrack` and `ToolPanelsHost`. Updated `EmptyStateLayer` headline (`"Open a file to start editing"`), subtitle (`"Click or drop a file to start the project."`), and tooltip (`"Click or drop a file to open"`) while preserving click and drag-and-drop affordances.
- **Image mode:** Reuses `PopulatedPreviewLayer` / `SamplePreviewImage` (with `AutomationProperties.Name="Image preview"`). Sets `SegmentedMenuTabs.Columns = 3` (`MinWidth = 280`), collapses `TabVideo` and `TabAudioCursorHost`, enables `Adjust`, `Filters`, and `Crop` with `Adjust` selected by default, and hides playback/timeline controls.
- **Video mode:** Shows all five tabs (`Columns = 5`, `MinWidth = 460`) with `Video` selected by default. Added `SegmentedMenuGrid.SizeChanged` (`OnSegmentedMenuGridSizeChanged`) plus post-layout indicator refresh in `ApplyEditorModeLayout` so `SegmentSelectionIndicator` stays sized cleanly when switching between 3-tab and 5-tab modes.
- **Three-dot menu:** Renamed `MenuConvertClipClipGoButton` to `"Convert File Using ClipClipGo"` (enabled when `_selectedClip != null || IsImageMode`). Kept `MenuSaveFrameButton` (`"Save Video Frame as Photo"`) visible and grayed out in image mode (`CanCaptureVideoFrame` returns `false` when `IsImageMode`).
- **Save dialog (`SaveVideoModalOverlay`):** Dynamically sets `SaveModalTitleText` (`"Save Image"` / `"Save Video"`) and `SaveFilenameLabelText` (`"Save image as:"` / `"Save video as:"`). Hides `SaveQualitySelectorBorder`, `SaveCustomOptionsPanel`, `SaveClipClipGoRow`, `SaveEstimatedSizeRow`, `ExportStatusText`, and `ExportOpenLocationButton` in image mode. Keeps editable filename (`SaveFilenameLink` / `SaveFilenameTextBox`) and uses lowercase `_edited` suffix by default for both image and video modes.

#### Build and verification results

- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Layout & theme checks (`obj/ModeUiCheck`):** Verified empty, image, and video modes (including Save dialogs, 3-dot menu copy, replacement pop-up copy, tab visibility/selection, disabled `"Save Video Frame as Photo"` in image mode, lowercase `_edited` defaults, and `SaveImageRequested`) in both **Dark** and **Light** themes — **ALL CHECKS PASSED** (74/74 assertions). Visually inspected all rendered PNG screenshots in `obj/ModeUiCheck/screenshots/` (`empty_dark.png`, `empty_light.png`, `image_dark.png`, `image_light.png`, `image_save_dark.png`, `image_save_light.png`, `video_dark.png`, `video_light.png`, `video_save_dark.png`, `video_save_light.png`), confirming balanced pill indicator sizing in both 3-tab and 5-tab modes after the `SizeChanged` fix.

### Previous update (Replaced REVice Editor branding logo with `image(20261228-143641).webp`)

Files updated: `Assets/Branding/revice-logo.png`, `Assets/Branding/revice-app.ico`, and `HANDOFF.md`. No project code or `.csproj` paths needed changes because both files are already referenced via relative project paths and embedded pack URIs. No installer or shortcut files exist in this project.

Assets regenerated from the newly supplied `1024×1024` artwork (white background removed with smooth color-decontamination alpha matting, trimmed to `514×623`, centered inside a padded `685×685` square canvas preserving exact colors and proportions):
- `Assets/Branding/revice-logo.png` — `512×512` 32-bit ARGB transparent PNG (`154,611` bytes), embedded as a WPF `<Resource>`.
- `Assets/Branding/revice-app.ico` — multi-size 32-bit ARGB PNG-compressed Windows `.ico` (`80,776` bytes) with 7 frames: `16×16`, `24×24`, `32×32`, `48×48`, `64×64`, `128×128`, and `256×256`.

Build & verification results:
- **Clean Release rebuild:** `dotnet build REViceEditor.csproj -c Release --no-restore --no-incremental` — **0 Warning(s), 0 Error(s)**.
- **ICO & executable icon verification:** Confirmed all 7 frames in `Assets/Branding/revice-app.ico` (`16×16` through `256×256` @ 32bpp). Extracted the embedded Win32 icon from `bin/Release/net8.0-windows/REViceEditor.exe` (`32×32`).
- **Running app verification (`RenderCheck.exe`):** Confirmed `MainWindow.Icon` loads from `pack://application:,,,/REViceEditor;component/Assets/Branding/revice-app.ico` (`16×16`) and visually inspected `landing_dark_1120.png` and `landing_light_1120.png` showing the updated logo cleanly rendered with no halo in both themes.

### Previous update (Official REVice Editor branding assets & app icon)

Files added/changed: `Assets/Branding/revice-logo.png` (new), `Assets/Branding/revice-app.ico` (new), `REViceEditor.csproj`, `MainWindow.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added. No installer or shortcut files (`.iss`, `.wxs`, `.lnk`, `.appxmanifest`) exist in this project.

Assets prepared from the supplied `1024×1024` logo (white background removed with smooth color-decontamination alpha matting to eliminate halos on dark mode, trimmed to `514×617`, centered inside a padded `679×679` square canvas preserving exact shape, proportions, and colors):
- `Assets/Branding/revice-logo.png` — `512×512` 32-bit ARGB transparent PNG (`163,251` bytes), embedded as a WPF `<Resource>`.
- `Assets/Branding/revice-app.ico` — multi-size 32-bit ARGB PNG-compressed Windows `.ico` (`88,692` bytes) containing 7 frames: `16×16`, `24×24`, `32×32`, `48×48`, `64×64`, `128×128`, and `256×256`.

Implemented using relative project paths / embedded pack URIs (portable across machines):
- `REViceEditor.csproj`: Added `<ApplicationIcon>Assets\Branding\revice-app.ico</ApplicationIcon>` and embedded both `Assets\Branding\revice-app.ico` and `Assets\Branding\revice-logo.png` as `<Resource>` items.
- `MainWindow.xaml`: Set `Icon="pack://application:,,,/REViceEditor;component/Assets/Branding/revice-app.ico"` on `<Window>` (covers title bar, taskbar, and Alt+Tab). Replaced the empty landing screen's generic `&#xE714;` camera glyph with `<Image Source="pack://application:,,,/REViceEditor;component/Assets/Branding/revice-logo.png" Width="56" Height="56" ... />`. Left the Video tab icon and History per-entry video media-type glyph untouched.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **ICO & executable icon verification:** Parsed `Assets/Branding/revice-app.ico` confirming all 7 frames (`16×16` through `256×256` @ 32bpp). Extracted the embedded Win32 icon directly from `bin/Release/net8.0-windows/REViceEditor.exe` via `System.Drawing.Icon.ExtractAssociatedIcon` (`32×32`) and visually inspected it.
- **Window & in-app logo verification (`RenderCheck.exe`):** Confirmed `MainWindow.Icon` loaded from the embedded `revice-app.ico` pack URI (`16×16`). Visually inspected `landing_dark_1120.png`, `landing_light_1120.png`, `landing_dark_760.png`, and `landing_light_760.png` confirming crisp transparency with no halo in both themes.

### Previous update (Empty timeline alignment, video loading lock, append pause/loader, fixed whole-number Audio volume)

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Playback.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.History.cs`, `MainWindow.ContextMenus.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Empty timeline text alignment (`MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):** Added `EmptyTimelinePlaceholderTransform` to `EmptyTimelinePlaceholderText` and updated `AlignTimelineLoadingDots()` to apply the exact same horizontal offset (`previewCenter.X - timelineCenter.X`) so `"Open a video to preview the timeline"` stays horizontally centered with the playback area text across resizes while preserving its vertical position.
- **Video loading lock (`MainWindow.Playback.cs`, `MainWindow.xaml.cs`, `MainWindow.ContextMenus.cs`):** Added read-only `IsVideoLoading` dependency property and `UpdateVideoLoadingLock()`, active whenever `_candidate != null || _compatiblePreviewJob != null` (first open, replacement, and append). Disables `OpenVideoButton`, `AddVideoButton`, `EmptyStateLayer` click/cursor, drag-and-drop (`OnWindowDragOver`/`OnWindowDrop`), and context-menu entries (`"Open Another Video"`, `"Add a Video to the Right"`). Guards `OnOpenVideoClick`, `OnAddVideoClick`, `OpenAddVideoModal`, `ChooseVideo`, `RequestOpen`, `OnEmptyStateClick`, and `OnEmptyStateKeyDown`. Restores controls appropriate to the current screen on success, failure, or cancellation (`AddVideoButton` stays unavailable when empty), preserving existing clips and edits if a replacement or append fails.
- **Append pause lock & loader (`MainWindow.Playback.cs`):** When `RequestOpen` starts an append (`append && _clips.Count > 0`), it pauses playback immediately on the current frame (`SetPreviewPlaying(false, capturePosition: true)`), sets `_appendLoading = true`, disables `PlayPauseButton`, blocks `SetPreviewPlaying(true)`, and drives `IsPlaybackLoading = true` so `PlaybackLoadingPill` displays the centered three-dot loader over the visible frame underneath. On completion, failure, or cancellation, the loader hides and playback unlocks while remaining paused for manual resume.
- **Fixed whole-number Audio volume & inline editor (`MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.History.cs`):**
  - Locked `AudioVolumeValueHost` to `Width="52" Height="22"` so `AudioMuteButton`, `AudioVolumeSlider`, `AudioVolumeValueHost`, and `AudioChannelGrid` never shift across `0%`, `9%`, `99%`, `100%`, or edit mode.
  - Formatted volume as whole-number percentages (`{Math.Round(...):0}%`) everywhere (`OnAudioVolumeChanged`, Undo/Redo restore, inline editor open/commit).
  - Kept the `%` suffix strictly outside `AudioVolumeTextBox`. Enforced whole-number `0–100` validation on typing (`PreviewTextInput`), paste (`DataObject.Pasting`), and commit (`TryReadWholeVolume`), rejecting decimals, signs, spaces, letters, and out-of-range values.
  - Added non-consuming `PreviewMouseDown` handler (`OnWindowPreviewMouseDownForVolumeEdit`) so clicking anywhere outside `AudioVolumeEditHost` commits a valid value (or restores the previous value if empty/invalid) while letting the clicked control perform its normal action.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` (and dependent `RenderCheck` build) — **0 Warning(s), 0 Error(s)**.
- **Foreground Windows desktop verification (`RenderCheck.exe` + screenshot inspection):**
  - Alignment across widths: `760×560` (`diff=0.50`), `1120×760` (`diff=0.50`), `1440×860` (`diff=0.50`).
  - First-open lock: `IsVideoLoading=True`, `OpenVideoButton`, `AddVideoButton`, and `EmptyStateLayer` disabled; duplicate `RequestOpen` and `OpenAddVideoModal` ignored; controls re-enabled after load.
  - Failed replacement preserved existing clip 1 and recovered `OpenVideoButton`/`AddVideoButton`.
  - Append while playing: paused immediately, disabled `PlayPauseButton`/`OpenVideoButton`/`AddVideoButton`, blocked `SetPreviewPlaying(true)`, showed `PlaybackLoadingPill` over the current frame (`append_loading_overlay.png`), hid loader and re-enabled controls on completion while leaving playback paused. Failed append preserved existing 2 clips and recovered controls.
  - Audio volume: fixed X coordinates verified across `100%`, `99%`, `9%`, `0%`, and edit mode (`audio_edit.png`); fractional `42.6` rounded to `43%`; decimal paste `"12.5"` rejected; `"75"` paste accepted; click-away with `"64"` onto `AudioStereoTab` committed `64%` and selected `Stereo`; empty click-away restored `64%`.

### Previous update (Arrow clip navigation, play-arc speed icon, exact tooltips, joined zoom pill, playback loading indicator)

Files changed: `Themes/Controls.xaml`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Timeline.cs`, `MainWindow.Playback.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Timeline keyboard navigation (`MainWindow.xaml.cs`, `MainWindow.Timeline.cs`):** Added `Key.Left` / `Key.Right` handling on the Video tab (`_activeVisiblePanelIndex == 0`, `ModifierKeys.None`, guarded against text inputs, open menus, and modals) routing to `SelectAdjacentClip(-1 / 1)`. Does not wrap at sequence endpoints, reuses `SelectClip(...)` (updating trim handles), and scrolls the selected clip into view via `EnsureClipVisibleInViewport`. Comma (`,`) and Period (`.`) remain assigned to Previous Frame / Next Frame.
- **Adjust Playback Speed icon (`Themes/Controls.xaml`):** Redrew `Icon.Speedometer` as a WPF vector matching the reference: centered right-pointing play triangle inside a circular ring with one solid right semicircular arc (`12°–168°`) and four separated left arcs (`192°–220.5°`, `234.5°–263°`, `277°–305.5°`, `319.5°–348°`). Shared by both `SpeedToggleButton` and the Timeline context menu's `Change Video Speed` item.
- **Exact frame-step tooltips (`MainWindow.xaml`):** Changed `PreviousFrameButton.ToolTip` to `"Previous frame"` and `NextFrameButton.ToolTip` to `"Next frame"` (shortcuts `,` and `.` remain active).
- **Joined Zoom-out / Zoom-in control (`MainWindow.xaml`):** Combined `ZoomOutButton` (left, `&#xE71F;`) and `ZoomInButton` (right, `&#xE8A3;`) into one joined pill (`ZoomCursorHost`, `Border.DisabledCursorHost`) matching `FrameStepCursorHost`, keeping both halves independently clickable and preserving empty-state normal appearance + `Cursor="No"`. Lower-row button order is `[ ‹ | › ]  [ − | + ]  (speed)  (+)  (trash)` with the scrollbar ending cleanly before the group at `760×560`.
- **Playback loading indicator (`MainWindow.Playback.cs`, `MainWindow.xaml`, `Themes/Controls.xaml`):** Added read-only `IsPlaybackLoading` dependency property computed via `UpdatePlaybackLoadingState()` as `!IsInitialVideoLoading && (_loadingClip != null || _speedPreviewJob != null)`. Displayed `PlaybackLoadingPill` (rounded translucent dark pill wrapping `PlaybackLoadingDots` reusing `Control.LoadingDotsBase`) centered in `PreviewStage` above `PopulatedPreviewLayer`. Hidden on ordinary pause, on initial open (preventing duplicate loaders), when ready (`OnPreviewClipOpened`), and on failure/cancellation/supersede (`OnPreviewClipFailed`, `ReleaseCurrentPlayer`, `CancelCandidate`, `PrepareSpeedPreviewAsync` finally).

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` (and dependent `RenderCheck` build) — **0 Warning(s), 0 Error(s)**.
- **Foreground Windows desktop verification (`RenderCheck.exe` via Win32 `mouse_event`/`keybd_event` + screenshot inspection):**
  - Exact tooltips verified: `"Previous frame"` and `"Next frame"`; `ZoomOutButton` positioned left of `ZoomInButton` inside joined `ZoomCursorHost`.
  - Empty state at `760×560` (Light & Dark): all 6 cursor hosts (`PlayPause`, `FrameStep`, `Zoom`, `Speed`, `AddVideo`, `RemoveVideo`) show `Cursors.No`, all 8 buttons unclickable with `Opacity = 1.0`, clean scrollbar fit.
  - Multi-clip navigation (3 clips: `cfr_clip1.mp4`, `cfr_clip2.mp4`, `vfr_clip.mkv`): `Left Arrow` at clip 1 stays on clip 1; `Right Arrow` steps `1 → 2 → 3`; `Right Arrow` at clip 3 stays on clip 3; `Left Arrow` returns to clip 2; `,`/`.` still step by frame without changing clip selection; zoomed `Left Arrow` scrolls clip 1 back into view (`offset=0.0`); `Right Arrow` blocked while Save modal is open.
  - Joined zoom pill clicks: `Zoom-in` increases `ScrollableWidth > 10`; `Zoom-out` returns to `< 1`.
  - Playback loading indicator: no double loader during initial open (`IsInitialVideoLoading=True`, `IsPlaybackLoading=False`); ordinary pause shows no loader; real slow FFmpeg speed-preview load (`0.25x` on clip 1) showed `PlaybackLoadingDots` (`isLoading=True, vis=Visible`) and hid it once ready (`isLoading=False, vis=Collapsed`); simulated failed `_loadingClip` showed loader while pending and cleared it immediately on failure.
  - Visual screenshots inspected: `empty_light_narrow.png`, `empty_dark_narrow.png`, `loaded_light.png`, `loaded_dark.png`, `menu_timeline_dark.png`, and `playback_loading_dots.png` confirm legible play-arc speed icon, joined zoom pill, clean spacing, and properly padded bouncing three-dot pill.

### Previous update (Frame stepping, joined controls, context menu dividers, Black Point/Speed icons, light scrubber & empty state)

Files changed: `MainWindow.FrameStep.cs` (new), `Export/ExportTools.cs`, `Themes/Theme.Light.xaml`, `Themes/Controls.xaml`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Timeline.cs`, `MainWindow.Thumbnails.cs`, `MainWindow.Playback.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.ContextMenus.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Light-mode scrubber outline removed:** `Brush.PlayheadCapStroke` set to `#00000000` (transparent) in `Themes/Theme.Light.xaml` and `Brush.PlayheadCap` set to `#FFEAB308` to stay crisp and legible over the filmstrip without an outline (dark mode unchanged).
- **Horizontal dividers in all custom right-click menus (`MainWindow.ContextMenus.cs`):** Added `MenuSeparator` (`1px` `Brush.FloatingPanelBorder` line) between related groups in `ShowHistoryContextMenu`, `ShowGeneralContextMenu`, `ShowTimelineContextMenu`, and `ShowToolContextMenu`. Fixed stale menu height measurement on flip/clamp by calling `InvalidateMeasure()` on `ContextMenuItemsPanel` and `ContextMenuCard` before `Measure(...)` (preventing bottom clipping when opening a taller menu after a shorter one).
- **Black Point glyph redesign (`MainWindow.xaml.cs`):** Replaced with a `16×16` white-filled inner circle, `1.5px` ring bound to the parent `RadioButton.Foreground`, and a centered `6.5×6.5` solid black dot — clearly legible in both themes, selected and unselected.
- **Adjust Video Speed icon replacement (`Themes/Controls.xaml`, `MainWindow.xaml`, `MainWindow.ContextMenus.cs`):** Added reusable vector `Icon.Speedometer` (full circular dial, 3 subtle ticks, diagonal needle, center pivot dot) used on both `SpeedToggleButton` and the Timeline menu's `Change Video Speed` item. Aligned `Toggle.TimelineIcon` default foreground to `Brush.TextSecondary` (hover `Brush.TextPrimary`) to match neighboring timeline buttons.
- **Empty-state Video-tab buttons (`Themes/Controls.xaml`):** Removed `Opacity="0.4"` / `Cursor="Arrow"` from `IsEnabled="False"` triggers on `Toggle.PlayPause` and `Toggle.TimelineIcon` so all Video-tab buttons retain normal appearance when empty while remaining unclickable with `Cursor="No"` via `Border.DisabledCursorHost`. Added `FrameStepCursorHost` around the new joined frame-step pill. On populated timelines, `Button.FrameStepSegment` uses a `MultiDataTrigger` (`IsEnabled=False && HasTimelineClips=True`) to subtly dim only the unavailable endpoint direction.
- **Joined frame-step controls & Timeline menu (`MainWindow.xaml`, `Themes/Controls.xaml`, `MainWindow.ContextMenus.cs`):** Added a joined pill immediately left of `ZoomOutButton` with `PreviousFrameButton` (`Icon.ChevronLeft`, tooltip `Previous frame (,)`) and `NextFrameButton` (`Icon.ChevronRight`, tooltip `Next frame (.)`), keeping the scrollbar ending cleanly before the button group even at `760×560`. Added `Previous Frame` and `Next Frame` (using the same chevron icons) to the Timeline right-click menu between `Trim Right` and `Zoom-in`, separated groups (trim / frame-stepping / zoom / history / clip) with 4 dividers, and removed `Save Video Frame as Photo` from the Timeline menu only (retained in the General menu and three-dot menu).
- **VFR-aware frame stepping & shortcuts (`MainWindow.FrameStep.cs`, `Export/ExportTools.cs`, `MainWindow.Playback.cs`, `MainWindow.xaml.cs`, `MainWindow.Timeline.cs`, `MainWindow.Thumbnails.cs`, `MainWindow.MenuAndFrame.cs`):**
  - Added `ExportTools.FfprobeAvailable` and `ExportTools.ProbeVideoFrameTimesAsync` reading `ffprobe` packet `pts_time` (falling back to `dts_time` if needed), normalizing against `format.start_time`, sorting into presentation order, and deduplicating within `1e-5` s. Results are pre-warmed asynchronously in `OnPreviewClipOpened` and cached per `TimelineClip` (canceled/disposed in `DisposeTimelineClip`).
  - Routed toolbar buttons (`OnPreviousFrameClick`/`OnNextFrameClick`), context-menu items, and `,` / `.` shortcuts (`Key.OemComma` / `Key.OemPeriod`, `ModifierKeys.None`, guarded against text inputs, modals, and open menus) through `StepFrame(int direction)`.
  - Pauses playback before stepping, tracks exact stepped `(Clip, Index, EditedTime)` to avoid float round-trip drift during repeated steps (cleared on manual seek/play/trim/speed change), preserves exact source PTS via `_requestedPosition`, maps edited position across clip speed (`FrameEditedTime`), and crosses trimmed clip joins between last retained frame of clip `n` and first retained frame of clip `n+1`.
  - Disables `Previous Frame` at sequence start, `Next Frame` at sequence end, and both on an empty timeline. Calls `ShowTimestampBriefly()` after every successful step to show/update `PlayheadTimestampBubble` and restart its fade timer. Preserves Adjust, Filters, and Crop effects on the displayed frame.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` (and dependent `RenderCheck` build) — **0 Warning(s), 0 Error(s)**.
- **Foreground Windows desktop verification (`RenderCheck.exe` via Win32 `mouse_event`/`keybd_event` + visual screenshot inspection):**
  - Empty state at `760×560` (Light & Dark): all 7 cursor hosts (`PlayPause`, `FrameStep`, `ZoomOut`, `ZoomIn`, `Speed`, `AddVideo`, `RemoveVideo`) report `Cursors.No`; all 8 buttons unclickable with full `Opacity = 1.0` (including inner `Circle` borders on `PlayPauseButton` and `SpeedToggleButton`); `,`/`.` inactive; uniform icon tone and clean scrollbar fit at narrow width.
  - Real VFR fixture (`vfr_clip.mkv`, 7 distinct colored frames with exact PTS `0.000, 0.160, 0.560, 0.640, 1.240, 1.520, 2.000`): Next button → `0.160s`, `.` → `0.560s` (`+0.40s`), `.` → `0.640s` (`+0.08s`), `,` → `0.560s`, Prev button → `0.160s`, Timeline menu `Next Frame` stepped forward; `PreviousFrameButton` disabled at frame 0 and `NextFrameButton` disabled at `2.000s`. Timestamp bubble appeared on every step (`00:00.1` → `00:00.5` → `00:00.6`), stayed readable across repeated steps, and faded to `Collapsed` after stepping stopped.
  - Menus & dividers (visually inspected in Light & Dark): Timeline menu shows `Trim Left | Trim Right | --- | Previous Frame | Next Frame | --- | Zoom-in | Zoom-out | --- | Undo Changes | Redo Changes | --- | Change Video Speed | Add a Video to the Right | Remove Selected Video` (4 dividers, no `Save Video Frame as Photo`, flips upward cleanly with no clipping in Light mode). General menu retains `Save Video Frame as Photo` with 2 dividers. Adjust tool menu has 2 dividers.
  - Visual screenshots inspected: light scrubber cap has no outline and stays legible; Black Point glyph displays white inner circle, contrasting ring, and centered black dot in all 4 combinations (light/dark × selected/unselected); full circular speedometer icon legible at both toolbar and menu sizes.
  - Trimmed clip join (`cfr_clip1.mp4` `[0.30, 0.70]` + `cfr_clip2.mp4` `[0.40, 0.90]`): stepping forward from clip 1's last retained frame landed on `edited=0.400s / srcPos=0.400s` (clip 2 first retained frame); stepping backward returned to `edited=0.300s / srcPos=0.600s` (clip 1 last retained frame).
  - Speed-adjusted clip (`2.0x` on trimmed clip 1): stepping forward 1 source frame (`0.100s`) mapped to `edited=0.050s / srcPos=0.400s`.
  - Shortcut modal guard (Save modal open) and Filter look preservation across frame step passed.

Known frame-accuracy limitations:
- Frame-accurate VFR stepping relies on `ffprobe.exe` beside the executable to read container packet `pts_time`/`dts_time`. If `ffprobe.exe` is missing or cannot parse a file, stepping refuses to approximate VFR with a fixed FPS interval and displays a status notice.
- Verification fixtures were intra-frame (`-g 1`) H.264; on long-GOP inter-frame footage, WPF `MediaElement` seeking can exhibit minor decoder latency or frame-boundary rounding depending on the installed Windows decoder.
- The existing playhead timestamp bubble formats time as `MM:SS.d` (tenths of a second), so stepping between consecutive frames within the same 100 ms bucket updates the preview and scrubber position while showing the same rounded tenth.

### Previous fix (Incomplete Video timeline right-click: filmstrip `RepeatButton` track vs. scrubber `Thumb`)

Files changed: `MainWindow.ContextMenus.cs` and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Root cause confirmed:
- Inside `Themes/Controls.xaml` (`Slider.PlayheadScrubber`), `PlayheadSlider` (`Panel.ZIndex="3"`, `VerticalAlignment="Stretch"`) covers `FilmstripWell`. Its invisible track segments (`Track.DecreaseRepeatButton` and `Track.IncreaseRepeatButton`) are `RepeatButton`s (a subclass of `ButtonBase`), whereas `PlayheadThumb` is a `Thumb` (subclass of `Control`, **not** `ButtonBase`).
- Because the non-tool `ButtonBase` suppression guard ran **before** the `TimelineHost` filmstrip check in `OnWindowPreviewMouseRightButtonUp`, right-clicks directly on the scrubber thumb bypassed the guard and opened the `Timeline` menu, while right-clicks anywhere else on the filmstrip hit the invisible `RepeatButton` track and were swallowed.

Implemented (`MainWindow.ContextMenus.cs`):
- Reordered **Step 2 (Video Timeline Filmstrip)** ahead of the `ButtonBase` / `*CursorHost` suppression guard (**Step 3**) in `OnWindowPreviewMouseRightButtonUp`.
- Combined `inFilmstrip` (visible `FilmstripWell` intersected with `TimelineScrollViewer` viewport) and `onScrubber` (`IsInsideElement(source, PlayheadSlider)` within the visible `TimelineScrollViewer` viewport) so the elevated scrubber cap, invisible `RepeatButton` track, thumbnails, dimming masks, and placeholder areas all route through the **exact same single timeline menu path**.
- Resolves `clip = StripAt(x)` and `sourceTime = Math.Clamp(clip.ShownStart + (x - clip.StripLeft) / SourceStripScale(clip), 0, clip.Duration)` **before** calling `SelectClip(clip)`, then seeks via `SeekPreview(clip.EditedTime(sourceTime))` and calls `ShowTimelineContextMenu(pt, clip, sourceTime)`.
- Kept **Step 3** (`FindAncestor<ButtonBase>(source)` and `FindAncestorByNameSuffix(source, "CursorHost") != null`) immediately afterward so toolbar buttons (enabled or disabled) remain excluded.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` (verified via dependent `RenderCheck` build) — **0 Warning(s), 0 Error(s)**.
- **Foreground Windows desktop real OS right-click test (`RenderCheck.exe` via Win32 `SetCursorPos` + `mouse_event`, with `PlayheadSlider.IsEnabled = true` matching a real loaded clip):**
  - Single clip (`10s`, scrubber at `0.00s`), right-click middle (~`5.00s`) → `playhead=5.00s`, `sliderVal=5.00`, `menuOpen=True`, `kind=Timeline`.
  - Single clip (`10s`, scrubber at `0.00s`), right-click near end (~`8.80s`) → `playhead=8.80s`, `sliderVal=8.80`, `menuOpen=True`, `kind=Timeline`.
  - Left-click seeking (`~2.50s`) → `playhead=2.51s`, `menuOpen=False`.
  - Multi-clip (`2 × 10s`, scrubber at `0.00s`), right-click clip 2 middle (~`15.00s`) → `c2Sel=True`, `playhead=15.00s`, `menuOpen=True`, `kind=Timeline`.
  - Multi-clip (`2 × 10s`, scrubber at `0.00s`), right-click clip 2 near end (~`18.80s`) → `c2Sel=True`, `playhead=18.81s`, `menuOpen=True`, `kind=Timeline`.
  - Zoomed & scrolled (`zoom=2.5`, `offset=1206`), right-click visible clip 2 middle (`wellX=1632`) → `c2Sel=True`, `playhead=13.70s`, `menuOpen=True`, `kind=Timeline`; right-click near end (`wellX=1982`) → `playhead=16.83s`, `menuOpen=True`, `kind=Timeline`.
  - Scrubber cap (`Border` inside `PlayheadThumb`, `inScroll=(227.0,25.0)` after resetting zoom to `1.0` and seeking to `5.0s`) → `menuOpen=True`, `kind=Timeline`. (An earlier test run failed with `src=Grid('TimelineHost')` / `kind=General` solely because `RenderCheck` had not set `PlayheadSlider.IsEnabled = true`, unlike `ApplyStaticPreviewState` in the real app; enabling it confirmed the `Border → PlayheadThumb → PlayheadSlider → TimelineHost` chain routes directly to `Timeline`.)
  - Toolbar button exclusions: right-clicking `PlayPauseButton`, `OpenVideoButton`, `ZoomInButton`, and `ZoomOutButton` each opened **no** menu.

### Previous fix (Video timeline filmstrip right-click & disabled-button CursorHost guard)

Files changed: `MainWindow.ContextMenus.cs` and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Root causes confirmed:
1. **Filmstrip right-click dropped:** Inside `TimelineHost`, `ClipThumbnails` has `IsHitTestVisible="False"` and **`PlayheadSlider`** (`Panel.ZIndex="3"`, `VerticalAlignment="Stretch"`) covers the entire `FilmstripWell`. Right-clicks therefore hit-tested to `PlayheadSlider` (a sibling `Slider`), not a descendant of `FilmstripWell`. The previous `IsInsideElement(source, FilmstripWell)` check returned `false`, and the `FindAncestor<Slider>(source)` suppression rule silently consumed the event.
2. **Disabled button right-click leak (caught during foreground OS verification):** When a button is disabled inside a `*CursorHost` border (e.g., `PlayPauseCursorHost`), WPF hit-tests the `Border` instead of the disabled `ButtonBase`, allowing the General menu to open.

Implemented (`MainWindow.ContextMenus.cs`):
- Hit-test any right-click inside `TimelineHost` against the visible `FilmstripWell` rectangle AND `TimelineScrollViewer` viewport (`[0..ViewportWidth, 0..ViewportHeight]`), while explicitly blocking actual non-tool `ButtonBase` controls and any `*CursorHost` border before timeline/general routing.
- Added `GetUiParent` helper walking `VisualTreeHelper.GetParent` for visuals and `LogicalTreeHelper.GetParent` for content elements.
- Resolve the clicked clip and exact source timestamp (`clip.ShownStart + (x - clip.StripLeft) / SourceStripScale(clip)`, clamped to `[0, clip.Duration]`) **before** calling `SelectClip(clip)`, then seek with `SeekPreview(clip.EditedTime(sourceTime))` and pass that preserved `sourceTime` to `ShowTimelineContextMenu` so `Trim Left` and `Trim Right` use the exact clicked position even when selection shifts the filmstrip.
- Preserved left-click seeking, playhead dragging, trim-handle dragging, toolbar button exclusions, and existing menu animations.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Foreground Windows desktop real OS right-click test (`RenderCheck.exe` via Win32 `SetCursorPos` + `mouse_event`):**
  - Single clip (`10s`): right-click at ~40% → opened `Timeline` menu, playhead seeked to **`4.00s`**, `Trim Left` set `TrimStart = 4.00s`.
  - Multi-clip (`2 × 10s`, clip 1 selected): right-click on clip 2 at ~65% → selected **clip 2**, opened `Timeline` menu, playhead seeked to **`16.50s`**, `Trim Right` set `clip2.TrimEnd = 6.50s`.
  - Zoomed & scrolled (`zoom=2.5`, `offset=1135`, `wellX=1608`, clip 1 selected): right-click visible clip 2 thumbnail → selected **clip 2**, opened `Timeline` menu, playhead seeked to **`13.49s`**.
  - Toolbar button exclusions: right-clicking `PlayPauseButton` (inside `PlayPauseCursorHost`) and `OpenVideoButton` both opened **no** menu (`isOpen=False, kind=None`).

### Latest update (Warning pop-up inset & context-sensitive right-click menus + Set a Custom Value modal)

Files changed: `MainWindow.ContextMenus.cs` (new), `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.History.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Warning pop-ups (`MainWindow.xaml`, `MainWindow.History.cs`):**
  - Widened both `CancelConfirmCard` and `OpenConfirmCard` by `10 px` (`Width="184"`), kept `Padding="10,12,10,12"` (`10 px` button side margins unchanged), and set message `Margin="10,0,10,12"` (`20 px` text side margins → exact `10 px` difference on each side, preserving the `142 px` usable text width and 3-line Cancel wrap: `Are you sure you` / `want to discard your` / `changes?`). Existing animations and dismissal preserved.
- **Shared right-click menu system (`MainWindow.ContextMenus.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`):**
  - Single reusable `ContextMenuOverlay` (`Panel.ZIndex="109"`) styled like `MainMenuCard`, reusing `AnimateConfirmPopupOpen` / `AnimateConfirmPopupClose` (exact three-dot menu open/close timing and easing) on open, action click, outside click, and `Esc`.
  - Flips placement horizontally/vertically near edges to remain inside the visible window.
  - Strict specificity routing: never opens over ordinary `ButtonBase` (including icons/labels), `Slider`, or `ComboBox` controls; excludes Reset buttons and Crop/Rotate group switches; prevents right-click from firing action-only button clicks (`Mirror Video`, `Rotate`); leaves native text-box context menus intact.
  - **History entry menu:** `Open`, `Open File Location`, `Convert File` (ClipClipGO 3-chevron icon; reuses Releases fallback), `Clear from List` (existing removal animation, keeps file on disk).
  - **General menu:** `Open Another Video` (reuses `OpenConfirmOverlay` when clips loaded), `Undo Changes`, `Redo Changes`, `Save Video Frame as Photo`.
  - **Video Timeline menu:** moves scrubber & selects clip under pointer via `StripAt` / `SeekStripPosition` / `SelectClip`, then shows `Trim Left` / `Trim Right` (custom mirrored `|<` and `>|` vector icons), `Zoom-in`, `Zoom-out` (disabled at `MinZoom`), `Undo Changes`, `Redo Changes`, `Change Video Speed`, `Add a Video to the Right`, `Save Video Frame as Photo`, `Remove Selected Video`.
  - **Adjust, Filters, and Crop tool menus:** selects tool before opening, shows `Set a Custom Value`, `Undo Changes`, `Redo Changes`, `Reset to Default` (single-tool undoable reset; Adjust/Filters project-wide, Crop per clip). Disabled `Set a Custom Value` for `ORIGINAL` filter and Crop action buttons (`Mirror Video`, `Rotate`).
- **Set a Custom Value modal (`CustomValueModalOverlay` in `MainWindow.xaml` & `MainWindow.ContextMenus.cs`):**
  - Styled like `AdjustSpeedModalOverlay`/`CustomCropModalOverlay` with small header `"Set a Custom Value"`, bold tool name title (e.g., `"EXPOSURE"`), label (e.g., `"Exposure Value:"` using proper title-casing), numeric `TextBox` prefilled with the tool's default, typed/pasted range validation, `Cancel`/`X`/`Esc` leaving value unchanged, and `Save` committing one undoable change.
  - For Crop aspect-ratio presets, `Set a Custom Value` opens the existing `Use Custom Values` dialog prefilled with the preset's proportions (e.g. `16` × `9` Ratio for `16:9`).

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Verified (`RenderCheck`, Dark & Light themes, screenshots inspected):**
  - Warning pop-ups: `CancelConfirmCard = 184.0`, `OpenConfirmCard = 184.0`, measured `button=11.0px, message=21.0px, diff=10.0px`, exact 3-line Cancel wrap confirmed visually.
  - General menu exact 4 items in order, edge-flip near bottom-right (`left=870, top=559`), `Esc` closing animation dismissal, and zero menus on ordinary buttons (`OpenVideoButton`, `CancelButton`, `DoneButton`, `ThemeToggleButton`, `PlayPauseButton`).
  - History entry menu exact 4 items in order (file stays on disk).
  - Timeline menu exact 10 items in order, custom `|<`/`>|` icons inspected in both Dark & Light themes, `Zoom-out` disabled when fully zoomed out.
  - Adjust/Filters/Crop tool menus exact 4 items in order; `ORIGINAL` filter and `Mirror Video` disable `Set a Custom Value`; `VIVID` enables it; `EXPOSURE` modal prefilled `0` with title `"EXPOSURE"` and label `"Exposure Value:"`, disabled `Save` on `"999"` and `"abc"`, committed `42` with undo entry, and `Reset to Default` reset only Exposure to `0`.
  - Crop `16:9` prefilled `16` × `9` in `Use Custom Values`.

### Latest UI update (Cancel & Open Video warning pop-up refinement)

Files changed: `MainWindow.xaml`, `MainWindow.History.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- Set **both** `CancelConfirmCard` and `OpenConfirmCard` to `Width="174"`, keeping `Padding="10,12,10,12"` (`10 px` button side margins unchanged).
- Increased message text side margins from `2,0,2,12` to `5,0,5,12` so text sits **`5 px` farther from each side** than the action button (`15 px` text side margins vs `10 px` button side margins) while preserving the exact same usable text width (`142 px`).
- Wrapped the Cancel message explicitly as:
  `Are you sure you` / `want to discard your` / `changes?`
- Kept button text at `FontSize="11.5"` and preserved the existing three-dot menu open/close animations (`AnimateConfirmPopupOpen` / `AnimateConfirmPopupClose`).

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Off-screen WPF harness (`RenderCheck`, Dark & Light themes, screenshots inspected):**
  - `CancelConfirmCard = 174.0`, `OpenConfirmCard = 174.0` (identical width).
  - Exact 3-line Cancel message wrap confirmed visually; `Choose Another Video` fits cleanly with balanced padding.
  - Animated close confirmed collapsing both overlays cleanly after the `120 ms` animation.

### Latest update (History relative timestamps, Cancel/Open confirmation pop-ups, paused Adjust preview frame lock)

Files changed: `MainWindow.MenuAndFrame.cs`, `MainWindow.History.cs`, `MainWindow.Playback.cs`, `MainWindow.Adjustments.cs`, `Export/ExportTools.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **History relative timestamps (`MainWindow.MenuAndFrame.cs`):**
  - Replaced `"Open file location"` below each History filename with a smaller, fainter `TextBlock` (`FontSize="10.5"`, `Brush.TextMuted`) displaying the elapsed save time compared to local PC time (rounding down):
    - `< 1m`: `"Just now"`, `1m`: `"A minute ago"`, `2–59m`: `"{n} minutes ago"`, `1h`: `"An hour ago"`, `2–23h`: `"{n} hours ago"`, `1d`: `"A day ago"`, `2–6d`: `"{n} days ago"`, `7–13d`: `"A week ago"`, `14–29d`: `"{n} weeks ago"`, `30–60d`: `"A month ago"`, `> 60d`: local date formatted like `"December 07, 2026"`.
  - Refreshes via `RefreshHistoryTimestamps()` when the three-dot menu or History panel opens and uses **one shared** `DispatcherTimer` (`_historyTimestampTimer`, 15 s interval) that starts in `OpenMainMenu()` and stops immediately in `CloseMainMenu()`.
  - Kept middle-truncated filenames, card file-opening click action, and hover-only `X` removal behavior.
- **Cancel confirmation pop-up (`MainWindow.xaml`, `MainWindow.History.cs`, `MainWindow.xaml.cs`):**
  - Added `_cleanSnapshot` (captured in `ResetHistory()` on fresh open) and `HasUnsavedEdits` (`_clips.Count > 0 && _cleanSnapshot != null && !SnapshotsEqual(CaptureSnapshot(), _cleanSnapshot)`). Playback, seeking, zooming, and clip selection do not count as edits.
  - Clicking `CancelButton` with unsaved edits opens `CancelConfirmOverlay` directly below it (`"Are you sure you want to discard your changes?"` + full-width neutral pill **`Discard Changes`** with red text). Outside click and `Esc` dismiss it and keep edits; `Discard Changes` calls `ClearTimeline()`. With no unsaved edits, `Cancel` clears immediately.
- **Open Video confirmation pop-up (`MainWindow.xaml`, `MainWindow.History.cs`, `MainWindow.Playback.cs`, `MainWindow.xaml.cs`):**
  - When `_clips.Count > 0`, clicking `OpenVideoButton` opens `OpenConfirmOverlay` directly below it (`"Opening another video replaces all timeline clips, do you want to proceed?"` + full-width neutral pill **`Choose Another Video`** with red text). Clicking it opens the existing file picker (replacing only after successful load); outside click and `Esc` leave the timeline intact. Empty timelines open the picker directly.
- **Paused Adjust preview frame lock (`MainWindow.Adjustments.cs`, `Export/ExportTools.cs`):**
  - **Confirmed cause of one-frame advance:** `MainWindow.Adjustments.cs` previously decoded paused Adjust source frames by calling `ExportTools.DecodeAdjustmentSourceFrameAsync` (`ffmpeg -ss <seconds> -i <path> -frames:v 1`). Because FFmpeg `-ss` and WPF `MediaElement` (Windows Media Foundation) can resolve slightly different frames at a timestamp, swapping `_activeClip.View` for `AdjustedPreviewImage` jumped the visible frame.
  - **Fix:** Added `CapturePausedAdjustFrame(clip, seconds)` using `VisualBrush(_activeClip.View)` → `RenderTargetBitmap` (only when `view.Opacity >= 0.99`, preserving uncropped/unfiltered source pixels) and `ExportTools.RenderCapturedAdjustedFrameAsync` (pipes that BMP through `scale=out_color_matrix=bt709:out_range=limited,format=yuv444p,setparams=colorspace=bt709:range=limited` + the shared adjustment graph). The captured frame is stored in `_pausedAdjustSourceFrame` (`IsCaptured: true`) and reused across live dragging, release/snap, and subsequent Adjust changes until the user seeks, changes clips, or resumes playback. FFmpeg `-ss` decode remains only as a fallback when no visible player surface exists.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Verified (`RenderCheck`, Dark & Light themes, screenshots inspected):**
  - All 20 timestamp boundary assertions passed (`0s`/`59s` → `"Just now"`, `60s`/`119s` → `"A minute ago"`, `2m` → `"2 minutes ago"`, `59m 59s` → `"59 minutes ago"`, `1h`/`1h 59m` → `"An hour ago"`, `2h`/`23h 59m` → `"2 hours ago"`/`"23 hours ago"`, `1d` → `"A day ago"`, `2d`/`6d 23h`, `7d`/`13d 23h` → `"A week ago"`, `14d`/`29d 23h` → `"2 weeks ago"`/`"4 weeks ago"`, `30d`/`60d` → `"A month ago"`, Dec 07 2026 → `"December 07, 2026"`).
  - `IsHistoryTimestampTimerRunning`: `false` initially, `true` while menu open, `false` immediately after `CloseMainMenu`.
  - History timestamps visually confirmed in Dark & Light themes (smaller, fainter, readable contrast, no `"Open file location"` link).
  - `OpenConfirmOverlay` and `CancelConfirmOverlay` visually confirmed below their respective buttons in Dark & Light themes; `HasUnsavedEdits` stayed `false` after open and flipped `true` after trim; `Esc` and outside click kept edits intact; `Discard Changes` cleared the timeline.
  - **Foreground Windows desktop paused Adjust check (`numbered_30fps.mp4`, 30 fps `testsrc2`):** before drag (`00:00:02.000`, frame **`60`**, neutral), during drag (`00:00:02.000`, frame **`60`**, visibly brightened Exposure `+65`), and after release (`00:00:02.000`, frame **`60`**, snapped Exposure `+65`) all remained locked to the exact same frame **`60`**.

### Latest update (Close both pop-ups on successful export; keep Save Video open on cancel/failure)

Files changed: `MainWindow.Export.cs` and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **`MainWindow.Export.cs` (`ExportVideoAsync`):**
  - On **any successful export** (both `Save` and `Open ClipClipGO`): `HideExportProgressModal()` runs in `finally`, then `CloseSaveModal()` closes the underlying Save Video dialog.
  - For **`Open ClipClipGO`**: `ClipClipGoLauncher.Launch(...)` is called **after** both pop-ups close, and `SetPreviewStatus("Video saved and ClipClipGO opened.")` (or launch-error message keeping the saved file intact) is displayed on the main editor.
  - For **regular `Save`**: displays `SetPreviewStatus("Video saved.")` without launching ClipClipGO.
  - On **cancel or failure** (`!saved`): only `ExportProgressModalOverlay` is closed in `finally`; `SaveVideoModalOverlay` stays open with the current settings and status/error text in `ExportStatusText` so the user can retry.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Not interactively verified:** end-to-end foreground clicking through the native OS `SaveFileDialog` for all four paths (`Save` success, `Open ClipClipGO` success, cancel, and failure). Control flow verified directly in `MainWindow.Export.cs` (`HideExportProgressModal()` in `finally`, `CloseSaveModal()` after `if (!saved) return;`, `ClipClipGoLauncher.Launch` invoked after `CloseSaveModal()`).

### Latest update (Save Video spacing, dedicated Export Progress pop-up, three-dot menu ClipClipGO action)

Files changed: `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Export.cs`, `MainWindow.MenuAndFrame.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Save Video spacing (`MainWindow.xaml`):**
  - Increased the vertical margin below the `Estimated file size` row (`DockPanel`) from `12` to `26` DIPs (shared by both `Save in Original Quality` and `Custom`).
- **Dedicated Export Progress pop-up (`MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Export.cs`):**
  - Moved `ExportProgress` into a separate modal overlay `ExportProgressModalOverlay` (`Panel.ZIndex="108"`) layered above `SaveVideoModalOverlay`. It has **no `X` button**.
  - Centered bold heading **`Saving Video`**. When started via `Open ClipClipGO`, displays the smaller regular-weight subtitle **`ClipClipGO will open after export`** directly below it; omitted for regular `Save`.
  - Below the rounded yellow progress bar, displays live ETA on the left (`ExportEtaText`) and `Cancel` (`ExportCancelButton`) on the right. `FormatRemainingTime` shows `"Estimating time remaining…"` until `progress >= 0.03` and `elapsed >= 1.5s`, then formats as `"{N} minute(s) remaining..."` or `"{N} second(s) remaining..."`.
  - Shown **only** after validation, ClipClipGO discovery (if applicable), and destination picker confirmation succeed — never when the picker is canceled or ClipClipGO is missing.
  - Strictly modal while visible: outside clicks (`OnExportProgressOverlayClick`) and `Esc` (`OnPreviewKeyDown`) are consumed and do not dismiss it. `Space`, `Ctrl+Z`, and `Ctrl+Y` are also blocked.
  - Clicking `Cancel` disables the button, displays `"Canceling export…"`, cancels `_exportJob`, and keeps the pop-up visible until `VideoExporter.SaveAsync` completes cancellation and partial-file cleanup. ClipClipGO is never launched after cancellation.
  - Automatically dismisses in `finally` on completion: launches ClipClipGO afterward only if started via `Open ClipClipGO`; on failure, closes the progress pop-up and shows the error via `ExportStatusText` in the Save Video dialog.
- **Three-dot menu item (`MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Added **`Convert Video Using ClipClipGo`** (`MenuConvertClipClipGoButton`) directly below `Save Video Frame as Photo`, with a crisp three right-pointing chevron vector icon matching the ClipClipGO logo.
  - Reuses `ClipClipGoLauncher.FindExecutable()`: launches ClipClipGO directly when installed (no export, no video path passed yet), or opens `https://github.com/Gryymme/Clip-Clip-Go/releases` in the default browser when missing.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Off-screen WPF harness (`RenderCheck`, Dark & Light themes, screenshots inspected):**
  - Save Video vertical spacing between `Estimated file size` and `Cancel`/`Save` measured `54.0 px` in both `Save in Original Quality` and `Custom`.
  - Missing ClipClipGO opened `https://github.com/Gryymme/Clip-Clip-Go/releases` and left `ExportProgressModalOverlay` collapsed.
  - Both progress pop-up variants verified visually (regular `Save` hides subtitle; `Open ClipClipGO` shows `"ClipClipGO will open after export"`).
  - `FormatRemainingTime` verified for `"Estimating time remaining…"`, `"30 second(s) remaining..."`, and `"5 minute(s) remaining..."`.
  - No Close/`X` button inside the progress pop-up; outside clicks and `Esc` consumed without dismissing either pop-up; `HideExportProgressModal` collapses the overlay and re-enables `Cancel`.
  - Real mid-export cancellation of `VideoExporter.SaveAsync` threw `OperationCanceledException` and left no destination file and no `.revice-*` staging directory.
  - Three-dot menu `"Convert Video Using ClipClipGo"` verified directly below `Save Video Frame as Photo` with three-chevron icon in both themes; tested both missing (opens exact Releases URL, no export) and installed (direct launch, no export).
- **Not interactively verified:** foreground OS `SaveFileDialog` flow during a live user export.

### Latest update (Automatic output container, simplified Save Video dialog, 8-channel audio mapping, Open ClipClipGO wiring)

Files changed: `Export/ExportPlanner.cs`, `Export/ClipClipGoLauncher.cs` (new), `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Export.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added. ClipClipGO and its installer were left unchanged.

Launch command (from the project root):

```powershell
.\bin\Release\net8.0-windows\REViceEditor.exe
```

Implemented:
- **Automatic output container (`Export/ExportPlanner.cs`):**
  - Added `NormalizeContainer`, `SourceContainer`, and `ChooseContainer(...)` covering `mp4`, `mov`, and `mkv`.
  - **Single clip or shared container:** retains that original container whenever its export plan is unblocked (e.g., compatible MKV exports as `.mkv`, MP4 as `.mp4`, MOV as `.mov`). If blocked (e.g., Custom VP9 on an MP4 source), falls through to candidate scoring (falling back to `mkv`).
  - **Mixed containers:** evaluates `mp4`, `mov`, and `mkv` and ranks by: (1) unblocked, (2) most copied original streams, (3) most preserved original audio channel layouts, (4) retained chapters, (5) preserved rotation metadata, (6) fewest conversions, (7) lossless audio conversion (FLAC in MKV vs AAC), (8) container present among input clips ordered by longest total retained duration, then `mkv` > `mp4` > `mov`.
- **8-channel + stereo `Same as source` audio mapping (`Export/ExportPlanner.cs`):**
  - `AudioLayout` now defaults empty layouts by channel count (`6 => "5.1"`, `8 => "7.1"`), and `Speakers` includes `7.1(wide)`, `7.1(wide-side)`, and `octagonal`.
  - Joining an 8-channel clip with a stereo clip under `Same as source` produces an 8-channel (`7.1`) output using `pan=7.1|FL=FL|FR=FR`, mapping stereo to front left/right and leaving channels 3–8 silent. Explicit `Stereo` (2ch) and `Mono` (1ch) overrides remain honored, and export always reads the original source audio.
- **Simplified Save Video pop-up (`MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Export.cs`):**
  - Removed the manual `MP4`/`MOV`/`MKV` container buttons (`SaveContainerGrid`, `ContainerMp4Tab`, `ContainerMovTab`, `ContainerMkvTab`), the `"Use <file type> to copy streams"` button (`ExportAlternativeButton`), and the technical stream report (`ExportPlanText`).
  - Kept the heading, close `X`, mode tabs (`Save in Original Quality` / `Custom`), editable `"Save video as:"` filename (showing the automatically chosen extension), `Estimated file size` (from the active `ExportPlan`), `Open ClipClipGO` in the same position in both modes (and out of the three-dot menu), and `Cancel` / `Save`.
  - Added a hidden-by-default `Open File Location` button (`ExportOpenLocationButton`) that appears after `Open ClipClipGO` exports a file for manual import or if launching ClipClipGO fails.
  - Internal `ActiveExportPlan` validation remains active; errors/blocking issues surface in `ExportStatusText`.
- **`Open ClipClipGO` launcher (`Export/ClipClipGoLauncher.cs`, `MainWindow.Export.cs`):**
  - `FindExecutable()` checks `HKCU`/`HKLM` `App Paths` and resolves matching Start menu shortcuts (`Programs` and `CommonPrograms`, normalized name `"clipclipgo"`, including `Clip-Clip-Go.lnk`) via `WScript.Shell` COM, verifying `File.Exists` and `.exe`. No hardcoded install paths, no full-drive search, and no caching of missing results so users can install and retry without restarting REVice.
  - **Missing installation:** opens exact URL `https://github.com/Gryymme/Clip-Clip-Go/releases` in the default browser, keeps Save Video and the current edit open, shows no destination picker, and starts no export.
  - **Installed:** exports using the active mode's settings (`Original Quality` or `Custom`) via `ExportVideoAsync(launchClipClipGo: true)` and launches ClipClipGO only after export succeeds. Canceled/failed exports leave ClipClipGO closed. Launch failures keep the saved file and show `Open File Location`. Regular `Save` exports without launching ClipClipGO and closes the dialog.

ClipClipGO 2.2.0 automatic import findings:
- On this machine, `Clip-Clip-Go.lnk` resolves to `C:\Users\ELIJAJAJAH\AppData\Local\Clip-Clip-Go\clip-clip-go.exe` (ClipClipGO 2.2.0, Tauri 2.x). No `App Paths` entry or `clipclipgo://` URI protocol is registered.
- Passing a video path as a positional CLI argument (`clip-clip-go.exe "<video>"`) launches ClipClipGO directly to the **History** screen (`"No saved jobs yet"`) and ignores the file path (verified via UI Automation and window screenshot).
- Therefore, REVice launches ClipClipGO cleanly after export and reveals **Open File Location** for manual import.
- **What ClipClipGO would need for automatic import:** accept a media file path (or `--convert <path>` / `clipclipgo://convert?path=...` protocol) at startup — and via its single-instance handler if already running — then navigate directly to the **Converter** view and queue/load the validated path in the input list.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Verified (automated/off-screen `RenderCheck` + real FFmpeg/FFprobe exports):**
  1. Single `test-720p.mp4`, `.mov`, `.mkv` retained `mp4`, `mov`, `mkv` respectively, exported cleanly with `Converts == false`. `test-720p.mp4` + Custom `VP9` fell back to `mkv`.
  2. Two MP4 clips retained `mp4`. Mixed `Amaze.mkv` (2s trim, TrueHD 7.1 + chapters) + `test-720p.mp4` chose `mkv`; mixed `clip_stereo.mp4` + `clip_stereo.mov` chose `mp4` and exported validly.
  3. 8-channel + stereo joins (`Amaze.mkv` + stereo MP4 → `mkv` FLAC `7.1`, 8ch FLAC MKV + stereo MP4 → `mkv` FLAC `7.1`, 8ch AAC MP4 + stereo MP4 → `mp4` AAC `7.1`): all produced **8 output channels** (`7.1`, 48 kHz); FFmpeg `astats` peak measurements on the stereo section confirmed **`ch1=-28.2 dB`, `ch2=-28.2 dB`**, and **`ch3–ch8=-∞ dB` (silent)**. Explicit `Stereo` produced `2ch`; explicit `Mono` produced `1ch`.
  4. Save Video dialog (Dark & Light, both modes, screenshots inspected): `SaveContainerGrid`, `ContainerMp4Tab`, `ContainerMovTab`, `ContainerMkvTab`, `ExportAlternativeButton`, and `ExportPlanText` confirmed removed; `OpenClipClipGoButton` absent from three-dot menu and shown in the same row in both modes. With `test-720p.mkv` loaded, `SaveFilenameLink` showed `test-720p_Edited.mkv` and `ExportSizeText` matched `ActiveExportPlan.Size` (`About 10.93 MiB`).
  5. Missing-ClipClipGO path verified in both `Original Quality` and `Custom` (using `ExecutableResolverOverride` + `BrowserOpenerOverride`): requested exact URL `https://github.com/Gryymme/Clip-Clip-Go/releases`, kept Save Video open, did not launch ClipClipGO or start export.
  6. Real shortcut discovery (`RenderCheck.exe --find-only` outside sandbox) resolved `Clip-Clip-Go.lnk` to `C:\Users\ELIJAJAJAH\AppData\Local\Clip-Clip-Go\clip-clip-go.exe`.
- **Not interactively verified in this pass:** end-to-end foreground clicking through the native OS `SaveFileDialog` for regular `Save` and `Open ClipClipGO`, launching the default browser on a real click, and simulated launch-failure UI click. (The underlying export pipeline, missing-app guard, URL constant, and discovery were exercised directly.)

### Latest UI update (Three-dot glyph offset, closer ruler default dot, aligned History header & animated pill Clear All)

Files changed: `MainWindow.xaml`, `Controls/RulerSlider.xaml.cs`, `MainWindow.MenuAndFrame.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Three-dot glyph offset (`MainWindow.xaml`):**
  - Added `<TranslateTransform X="-1" Y="-1" />` on the inner three-dot `StackPanel` inside `ThemeToggleButton`. Only the glyph moves `1px` left and `1px` up; the button, hit area, and `MoreMenuUnreadDot` stay unchanged.
- **Closer ruler default-value dot (`Controls/RulerSlider.xaml.cs`):**
  - Moved `_defaultValueDot` from `Canvas.Top="17.5"` to `Canvas.Top="33.0"` (`2.5px` gap above the `12px` resting tick top at `y = 40.0`) with `Panel.SetZIndex(_defaultValueDot, 1)`. Applies identically across **Adjust**, **Filters**, **Crop**, and **Custom Video Speed**, remaining anchored to the default tick and hidden when aligned with the yellow marker.
- **History header alignment (`MainWindow.xaml`):**
  - Changed the header `Grid` margin inside `HistorySubmenuCard` from `2,0,2,8` to `8,0,8,8` so `(N) Saved Items` and `No File Saved` share the exact same left edge as the entry cards (`left=19.0`, `diff=0.0`).
- **Pill-shaped Clear All & simultaneous animated collapse (`MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Styled `HistoryClearAllButton` as a pill (`CornerRadius="12"`, `Padding="10,3"`, `Brush.OpenPillBg`/`Brush.OpenPillBorder`/`Brush.OpenPillHover`).
  - Added `_isClearingHistory` guard and `HistoryEntryVisual` tag record so `OnHistoryClearAllClick` persists the cleared history once via `ClearSavedHistory()`, prevents re-entry from duplicate clicks, keeps files on disk, blurs/fades content (`180ms`) and outlines (`140ms`) across **all cards simultaneously**, smoothly collapses both cards and `HistoryScrollViewer.Height` to `0` (`200ms`), and updates the header to `No File Saved` without a layout jump.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Off-screen WPF harness (`RenderCheck`, Dark & Light themes):**
  - Three-dot glyph transform verified `(-1, -1)`; button and unread badge positions unchanged.
  - History header left edge aligned with entry cards: `'(3) Saved Items' left=19.0, Card left=19.0, diff=0.0`; `'No File Saved' headerLeft=19.0, diff=0.0`.
  - Simultaneous `Clear All` animation verified with 3 entries (including duplicate click mid-flight): `Clear All` disabled immediately, all 3 cards faded identically (`Opacity=0.16` at `100ms`), panel height collapsed smoothly (`231.0` → `103.0` mid-collapse → `51.0` empty), and header switched cleanly to `No File Saved`.
  - Relaunch verified `HistoryEntries.Count == 0` after `Clear All`.
  - Closer default-value dot (`2.5px` gap above resting tick) visually verified in Dark & Light themes across **Custom Video Speed**, **Adjust**, **Filters**, and **Crop**, and hidden when aligned with `1.0x`.

### Latest UI update (Centered three-dot glyph, symmetric History cards & slim overlay scrollbar, live speed readout, ruler default-value dot)

Files changed: `MainWindow.xaml`, `Themes/Controls.xaml`, `MainWindow.MenuAndFrame.cs`, `Controls/RulerSlider.xaml.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Centered three-dot menu icon (`MainWindow.xaml`):**
  - Replaced the `&#xE712;` text glyph inside `ThemeToggleButton` (`34×34`) with a horizontally/vertically centered `StackPanel` of three vector `Ellipse` dots (`3.5×3.5`, `Brush.TextPrimary`, `3px` spacing). `MoreMenuUnreadDot` remains anchored separately as a decorative overlay so it does not shift the dots.
- **Centered History entry cards & overlay vertical scrollbar (`MainWindow.xaml`, `Themes/Controls.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Set `HistoryEntriesPanel` `Margin="0"` and symmetric `entryWrapper` `Margin="8,6,8,2"` in `CreateHistoryEntryElement`.
  - Added `ScrollBar.SleekVertical` (`5px` rounded thumb using `Brush.ScrollbarThumb` / `Brush.ScrollbarThumbHover`) and `ScrollViewer.OverlayVertical` (places `PART_VerticalScrollBar` at `HorizontalAlignment="Right"`, `Margin="0,6,-5,6"` in the outer right gutter). Cards stay identically centered both with and without a scrollbar, long filenames no longer clip, and the overhanging hover `X` does not shift layout.
- **Live speed readout during drag (`MainWindow.MenuAndFrame.cs`):**
  - Subscribed `AdjustSpeedRulerSlider.DragPreviewChanged += OnAdjustSpeedRulerDragPreview`, updating `_draftVideoSpeed` and `AdjustSpeedValueLabel` live on both sides of `1.0x` while dragging (without waiting for release/snap). Preserved inline numeric editing, `Save` (commits to clip), and `Cancel`.
- **Shared ruler default-value dot (`Controls/RulerSlider.xaml.cs`, `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Added `DefaultValue` dependency property (`double`, default `0.0`) and `IsDefaultValueDotVisible` read-only property to `RulerSlider`.
  - Set `DefaultValue="100"` on `FilterIntensitySlider` and `DefaultValue="0"` on `AdjustSpeedRulerSlider` (`1.0x`); `AdjustRulerSlider` and `CropRulerSlider` default to `0.0`.
  - Anchored a decorative `4.5×4.5` `Brush.RulerTickMajor` `Ellipse` (`_defaultValueDot`) inside `RulerTrackCanvas` at `Canvas.Top="17.5"` (clear of `DragValueText` above and `28px` ticks at `y = 24..52`). The dot tracks the default tick as the ruler moves, updates when options/defaults change, hides when aligned with the fixed yellow marker, and reappears when moved away.

Build & verification results:
- **Release build:** `dotnet build REViceEditor.csproj -c Release --no-restore` — **0 Warning(s), 0 Error(s)**.
- **Off-screen WPF harness (`RenderCheck`):** All checks passed and screenshots visually inspected in **Dark** and **Light** themes:
  - `ThemeToggleButton` is `34×34`; three dots are evenly spaced and centered both with and without `MoreMenuUnreadDot`.
  - `HistorySubmenuCard` margins measured `outerW=306.0, innerW=268.0, left=19.0, right=19.0, diff=0.0` in all three states: 2 items (no scrollbar), 2 items (hover `X`), and 8 items (with slim `5px` overlay scrollbar). Long filenames remain unclipped (`...ly.mp4`).
  - `AdjustSpeedModal` (with mock `_selectedClip`): `DefaultValue = 0` (`1.0x`), dot hidden at `1.0x`, live readout updates immediately during drag on both sides (`-4` → `0.6x` with dot visible to the right, `+15` → `2.5x` with dot visible to the left), returns to `1.0x` with dot hidden.
  - Shared ruler dot verified across `Adjust` (`Exposure`/`Contrast`, `DefaultValue = 0`, saved `+25` retains dot at `0` after switching away and back), `Filters` (`Vivid`, `DefaultValue = 100`, hidden at `100`, visible at `85`), and `Crop` (`Straighten`, `DefaultValue = 0`, hidden at `0`, visible at `-12`).
- **Scope note:** Real interactive mouse-drag / live video export checks were not re-run in this UI-focused pass; `RenderCheck` drove the real `RulerSlider.SetSmoothDragValue`, `DragPreviewChanged`, `OpenAdjustSpeedModal`, and `SetActivePanelImmediate` code paths.

### Latest UI update (History hover-only X, non-underlined yellow link, persisted unread dots)

Files changed: `MainWindow.SavedHistory.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **History entries (`MainWindow.MenuAndFrame.cs`):**
  - Overlapping circular **`X`** (`removeBtn`) now starts hidden (`Opacity = 0`, `IsHitTestVisible = false`) and fades in (`110 ms`) strictly while `entryWrapper` is hovered or keyboard-focused. Because `removeBtn` is a child of `entryWrapper`, moving the pointer from the card onto the overlapping `X` keeps it visible and clickable without shifting card contents.
  - Removed the underline from **`Open file location`** while keeping its yellow color (`Brush.TrimActive`) and existing `OpenHistoryEntry(entry, inExplorer: true)` click behavior.
- **Persistent shared unread History indicator (`MainWindow.SavedHistory.cs`, `MainWindow.xaml`):**
  - Added read-only dependency property `HasUnreadHistory` persisted to `save-history-unread.txt` beside `save-history.json` (preserving `save-history.json`'s schema).
  - Bound both decorative yellow dots (`IsHitTestVisible="False"`): `MoreMenuUnreadDot` (top-right of `ThemeToggleButton`) and `MenuHistoryUnreadDot` (upper-right after `"History"` inside `MenuHistoryButton`). Neither dot shifts labels or intercepts clicks.
  - `RecordSuccessfulSave` calls `SetHistoryUnread(true)` (canceled/failed saves leave state unchanged); opening the three-dot menu alone keeps both dots active; opening the History panel (`SetHistorySubmenuOpen(true)`) calls `SetHistoryUnread(false)` and clears both dots.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF verification (`RenderCheck`, Release `REViceEditor.dll`, 9/9 assertions passed):
  - **Passed:** Initially collapsed → `SetHistoryUnread(true)` activates both dots → opening three-dot menu alone keeps both active → relaunch (`new MainWindow()`) without opening History keeps both active → opening History clears both → relaunch keeps both cleared → subsequent save shows both again.
  - **Passed:** Overlapping `X` hidden at rest (`Opacity = 0`, `IsHitTestVisible = false`) and visible/clickable on hover (`Opacity > 0.9`, `IsHitTestVisible = true`).
  - **Passed (visual inspection in dark & light themes):** Both yellow dots in the open three-dot menu, non-underlined yellow `Open file location` link, resting History cards without `X`, and hover state revealing the overlapping `X`.
- **Not live-desktop-tested in this pass:** full real video/photo export triggering `RecordSuccessfulSave` across two OS process launches (the persistence file and `MainWindow` startup load path were exercised directly via simulated relaunches).

### Prior UI update (History header/truncation/overlapping X & Speed ruler v2)

Files changed: `Controls/RulerSlider.xaml.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added. Preserved Codex's existing `OpenHistoryEntry`, `RemoveSavedHistoryEntry`, and `_speedDialogClip` logic.

Implemented & exposed hooks:
- **History pop-up (`HistorySubmenuCard`, `Width="306"`, `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Header row above scroll list: `HistoryHeaderCountText` shows **`(N) Saved Items`** (or **`No File Saved`** when empty); `HistoryClearAllButton` (`Clear All`) is disabled when empty. Exposed `ClearAllHistoryCommand` (`ICommand?`) and `HistoryClearAllRequested` (`EventHandler?`).
  - One-line width-measured middle truncation (`MiddleTruncateFileName`): uses WPF `FormattedText` to preserve the last **2 characters** of the base filename and the **full extension** (e.g. `thisfilenameistoolong.mp4` → `thisfilena...ng.mp4`). Full filename/path kept in `ToolTip` and `AutomationProperties.Name`.
  - Added underlined **`Open file location`** link (`Button.FilenameLink`) directly below the filename, routing to `OpenHistoryEntry(entry, inExplorer: true)`.
  - Replaced hover action icons with a circular **`X`** button (`20×20`, `Margin="0,-7,-7,0"`, `Panel.SetZIndex(removeBtn, 2)`) overlapping the card's top-right corner (lower-left overlaps the card, upper-right sits outside) inside a padded `entryWrapper` so it is never clipped. Clicking triggers the existing 3-stage removal animation and updates the header count / `Clear All` state.
- **Adjust Video Speed dialog (`AdjustSpeedModalOverlay`, `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`, `Controls/RulerSlider.xaml.cs`):**
  - Removed static `0.1x` / `8.0x` labels and added `ShowDragReadout="False"` on `AdjustSpeedRulerSlider` so a **single persistent clickable value** (`AdjustSpeedValueButton` / `AdjustSpeedValueLabel`, e.g. `1.4x`) stays centered above the yellow marker.
  - Clicking opens `AdjustSpeedValueEditHost` (`AdjustSpeedValueTextBox` with `x` outside the field); `Enter` or `LostFocus` commits and fires `AdjustSpeedInlineCommitted` (`Action<double>`), `Esc` cancels edit mode.
  - Updated `AdjustSpeedRulerSlider` to continuous `0.1x` increments (`Minimum="-9"`, `Maximum="70"`, `Value="0"` centered at `1.0x`, `TickSpacing="12"`), with whole numbers (`1.0x`–`8.0x`) and `0.1x` highlighted via `IsMajorTickPredicate` on the shared `RulerSlider`.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF verification (`RenderCheck`, Release `REViceEditor.dll`, 6/6 assertions passed):
  - **Passed:** `MiddleTruncateFileName("thisfilenameistoolong.mp4", ...)` preserves `...ng.mp4`.
  - **Passed:** Header shows `(5) Saved Items` with `Clear All` enabled, and switches to `No File Saved` with `Clear All` disabled after clearing.
  - **Passed:** Speed ruler tick mapping (`-9` → `0.1x`, `0` → `1.0x`, `4` → `1.4x`, `70` → `8.0x`); persistent label displays `1.4x`; inline edit commits `2.5` → `2.5x` (`Value = 15`).
  - **Passed (visual inspection in dark & light themes + `760px` narrow width):** One-line middle truncation, `Open file location` link, unclipped overlapping `X` buttons, empty state, and `Adjust Video Speed` custom ruler with prominent whole-number ticks.

### Antigravity UI update (Adjust Video Speed modal, History panel with staged removal)

Files changed: `Controls/RulerSlider.xaml.cs`, `MainWindow.MenuAndFrame.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, and `HANDOFF.md`. This UI pass included sample History rows. The functional implementation removes those placeholders.

Implemented & exposed Codex hooks:
- **Adjust Video Speed modal (`AdjustSpeedModalOverlay`, `Panel.ZIndex="107"` in `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Clicking `SpeedToggleButton` now leaves `TimelineHorizontalScrollBar` in place and opens **`Adjust Video Speed`** (matching `Save Video` layout, pop-in/fade-out, `X` `"Close"`, backdrop click, and topmost-first `Esc` dismissal).
  - **`Preset Speed`** sliding segmented pill (`AdjustSpeedPresetGrid`, `AdjustSpeedPresetIndicator`) with exact order: **`0.5x`**, **`1.0x`**, **`1.5x`**, **`2.0x`**, **`Custom`**.
  - Selecting **`Custom`** reveals the shared **`RulerSlider`** (`AdjustSpeedRulerSlider`, using new optional `ValueFormatter` property on `RulerSlider`) mapped symmetrically across 19 stops (`-9..+9`): **`0.1x`** far left (`-9`), **`1.0x`** exact visual center (`0`), and **`8.0x`** far right (`+9`). Reuses the ruler's styling, numeric readout, per-tick crossing animation, and snap-on-release.
  - Exposed hooks: `DraftVideoSpeed`, `SelectedSpeedPreset`, `IsAdjustSpeedModalOpen`, `AdjustSpeedSaved` (`Action<double, string>`), `AdjustSpeedCanceled`, `OpenAdjustSpeedModal()`, `CloseAdjustSpeedModal(bool, bool)`, `SpeedFromRulerTick(double)`, `RulerTickFromSpeed(double)`.
- **History panel (`MenuHistoryButton`, `HistorySubmenuCard` in `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Added **`History`** as the **first item** in `MainMenuCard` (clock icon `&#xE81C;` + chevron `›`). Clicking opens a scrollable rounded panel (`Width="292"`, `MaxHeight="340"`) to the right of the menu, clamped within the window when narrow (`Canvas.Left = Math.Min(preferredSubLeft, RootLayout.ActualWidth - 292 - 12)`).
  - Each entry is a separate rounded card button with a video (`&#xE714;`) or photo (`&#xEB9F;`) icon and full filename (with extension) wrapping up to **2 lines** with ellipsis overflow (`TextWrapping="Wrap"`, `TextTrimming="CharacterEllipsis"`, `MaxHeight="32"`).
  - Hover or keyboard focus reveals two separate top-right hit-target buttons: **Show in File Explorer** (`&#xE8DA;`) and **Remove from History** (`&#xE74D;`).
  - Staged removal animation (`AnimateRemoveHistoryEntry`): (1) blur (`0→8`) & fade inner content over `180 ms` leaving only the rounded outline, (2) fade out outline (`140 ms`), (3) collapse height & margin (`180 ms`) and remove the item.
  - Exposed hooks: `HistoryEntryItem` record (`Id`, `FileName`, `FullPath`, `IsVideo`), `HistoryEntries` (`ObservableCollection<HistoryEntryItem>`), `IsHistorySubmenuOpen`, `HistoryEntryOpenRequested`, `HistoryEntryShowInExplorerRequested`, `HistoryEntryRemoved`, `SetHistorySubmenuOpen(bool, bool)`, `EnsureSampleHistoryEntries()`.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF verification (`RenderCheck`, Release `REViceEditor.dll`, 10/10 assertions passed):
  - **Passed:** `SpeedToggleButton` opens `AdjustSpeedModalOverlay` while keeping `TimelineHorizontalScrollBar` visible.
  - **Passed:** Symmetric speed ruler endpoints (`-9` → `0.1x`, `0` → `1.0x`, `+9` → `8.0x`); selecting `Custom` reveals shared ruler centered at `1.0x`.
  - **Passed:** `Save` fires `AdjustSpeedSaved(2.0, "Custom")`; `Esc` closes modal and consumes `e.Handled`.
  - **Passed:** `History` is the first menu item; opens 5 sample entries; stays within `760px` window (`right = 718.0`).
  - **Passed:** Staged removal completes all three stages and fires `HistoryEntryRemoved`.
  - **Passed (visual inspection in dark & light themes):** Adjust Video Speed modal with `Custom` ruler revealed, and History panel (normal dark `1120px` and clamped light `760px`) showing 2-line wrapping and distinct video/photo icons.

### Video Speed dialog and saved-file History

- `MainWindow.MenuAndFrame.cs` initializes a modal draft from the selected clip. The Custom ruler snaps in 0.1× increments from 0.1× to 8.0×, with 1.0× at tick 0. Inline entry can stage values between snap points, retaining up to nine decimal places to match the FFmpeg rate formatter. Enter and clicking away from the field stage valid input, and Esc cancels the inline edit before it dismisses the dialog. Save uses the per-clip speed setter and snapshot history. The dialog replaces the earlier inline Speed row so the scrollbar stays in place.
- `MainWindow.Playback.cs` uses the native player directly from 0.5× through 2×. The Windows decoder did not honor the observed 0.1× request directly. Outside the native range, the existing FFmpeg helper builds a cancellable, reduced-resolution H.264/AAC preview copy. It plays at native 1× and `PreviewPlayback` converts its clock back to source time. The editor keeps up to two such copies in `preview-cache`. Changing clips or rates cancels stale work. The first preview can wait for preparation, with longer clips taking more time. Mono is honored for the proxy and other modes preview in stereo. Trims stay in source time and exports always use the originals.
- `ExportTools.AudioTempoFiltersAsync` shares pitch-preserving audio retiming between preview proxies and export. The packaged helper uses Rubber Band with a short window outside the native range. Builds without that filter use chained `atempo` passes, each within 0.5×–2×. The Save Video plan identifies the required video and audio encoding. Compatible neutral-speed edits can still use stream copy.
- `MainWindow.SavedHistory.cs` saves the full path, type, and UTC save time in `save-history.json` beside the existing local settings in the executable directory. The video and photo success handlers record only finalized saves. Existing records from that file are loaded newest-first, and older records with a path can infer their type. There was no earlier persistent save-record file in the project. History does not look for exports in other folders. Windows opens records through their default viewer, or opens Explorer at the selected file. The existing removal animation runs after the history file has been updated. Removal leaves the media file intact. The settings directory must be writable.

- **Release and startup.** `dotnet build REViceEditor.csproj -c Release --no-restore` passed with 0 warnings and 0 errors. `dotnet run --project ./REViceEditor.csproj -c Release --no-build` opened the editor from the project root.
- **Foreground Speed dialog.** 58 checks passed in `obj/CropVerification/final-speed-dialog.txt`. Covered all presets, the centered tick, mouse-ruler snapping at both limits, Cancel, X, Escape, undo/redo, two clip speeds, preserved scrollbar, source trims, native playback through the two prepared previews, edited-time seeking, and video/photo saves and cancellations. Source-clock samples measured 0.087 s over 0.868 s at 0.1× and 2.921 s over 0.365 s at 8×.
- **Foreground History.** Nine checks passed in `final-saved-history.txt` and two more passed in `final-history-removed.txt`. A new process loaded a saved MKV and PNG in newest-first order. Windows Photos opened the PNG, and Explorer's selection contained that PNG. A temporarily moved MKV produced the missing-file notice. Removing the PNG record animated the row out, and a third launch showed the removal while both files still existed.
- **Export and timing.** `speed-extremes-engine.txt` covers MKV, MP4, and MOV. The 6.250 s plan measured 6.289 s in MKV and 6.271 s in MP4/MOV. MKV chapter boundaries were retimed. The foreground MKV's paired picture and audio cues differed by about 143 ms at 0.1× and 16–18 ms at 8× on a 24 fps pulse chart. The slow cue was within one retimed picture interval, and each decoded tone measured approximately 440.4 Hz from a 440 Hz source. See `final-endpoint-sync.txt`. Preview audio was not separately measured by Windows loopback.

Repeat with the existing local STA harness against Release, staging FFmpeg and FFprobe beside it. Run `dotnet obj/CropVerification/history-final-bin/Verification.dll --speed-dialog --foreground`, then `--saved-history --foreground` and `--history-removed --foreground` in separate processes from the same harness directory. The initial harness run uses fresh local History settings. It uses `rate-first.mp4` and the looped `rate-long.mp4` from the local pulse fixtures. Run the linked console harness under `obj/CropVerification` with `--speed-extremes` for the three containers. Saved fixtures, the harness settings, and verification logs are under the ignored `obj/CropVerification` directory.

### Updated History and Custom speed controls

`ClearSavedHistory` writes an empty history before updating the list. Individual removal writes only the surviving records and updates the count before the row animation. The Open file location link and the main entry button use sibling hit targets. The link selects the file in Explorer, and the entry opens it through the Windows default handler. Both removal operations preserve the saved files.

`CommitAdjustSpeedValueEdit` validates the entire numeric input against 0.1×–8.0× before staging it. The ruler follows typed values between ticks. A subsequent drag snaps to the existing tenth-step scale. Only the dialog's Save commits to the clip.

`dotnet build REViceEditor.csproj -c Release --no-restore` passed with 0 warnings and 0 errors. The foreground harness passed 49 checks in `obj/CropVerification/updated-controls.txt`, including real keyboard input, paste, invalid input on Enter and click-away, exact decimal staging, Esc, ruler endpoints, and Save versus Cancel. It exercised both hit targets, confirmed Windows Explorer selected the real PNG, and checked the immediate count and file survival after the individual X. Separate launches passed 5 checks for the persisted individual removal and immediate Clear All state, and 3 checks for persisted empty History and both files still present. See `history-clear.txt` and `history-empty.txt` in the same directory.

### Antigravity UI update (menu leading icons, dual Redo shortcuts, Video Speed toggle/slider, inline numeric editors)

Files changed: `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`, `MainWindow.xaml.cs`, `Themes/Controls.xaml`, and `HANDOFF.md`. This UI pass added the control and numeric editors. The next section records the functional wiring and supported speed range.

Implemented & exposed Codex hooks:
- **Three-dot menu leading icons & dual Redo shortcut (`MainMenuCard` in `MainWindow.xaml`):**
  - Added leading icons for **Appearance** (`&#xE793;`, half-shaded symbol), **Undo** (`&#xE7A7;`), **Redo** (`&#xE7A6;`), and **Save Video Frame as Photo** (`&#xEB9F;` photo frame with `+` badge overlay).
  - Kept **System**, **Dark**, and **Light** text-only with the existing checkmark (`&#xE73E;`).
  - Widened `MainMenuCard` to `278` (shifting `AppearanceSubmenuCard` to `pt.X + 282`) and showed **`Ctrl+Y / Ctrl+Shift+Z`** in its own right-aligned column beside **Redo**.
- **Video Speed toggle & inline slider (`SpeedToggleButton`, `SpeedSliderRow` in `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Inserted circular `SpeedToggleButton` (`Toggle.TimelineIcon`, matching `28×28` size with highlighted `IsChecked` state) between `ZoomInButton` and `AddVideoButton`.
  - Overlaid `SpeedSliderRow` and `TimelineHorizontalScrollBar` in the same `Grid.Column="0"` slot so toggling Speed on/off never shifts the button group. Includes speedometer icon left, `VideoSpeedSlider` (`Slider.AudioVolume`, `0.25`–`4.0`, default `1.0`), and clickable `VideoSpeedValueText` (`1.00×`) right.
  - Exposed hooks: `IsSpeedControlOpen`, `VideoSpeed`, `ToggleSpeedControl(bool)`, `VideoSpeedChanged`, `VideoSpeedCommitted`, `VideoSpeedCanceled`, `CommitSpeedEdit()`, `CancelSpeedEdit()`.
- **Inline numeric editors for Speed & Audio volume (`MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Clicking `VideoSpeedReadoutButton` opens `VideoSpeedEditHost` (`VideoSpeedTextBox` with `×` outside the editable text).
  - Clicking `AudioVolumeReadoutButton` opens `AudioVolumeEditHost` (`AudioVolumeTextBox` with `%` outside the editable text).
  - `Enter`/focus loss commits; `Esc` cancels and consumes `e.Handled`. Exposed `AudioVolumeCommitted`, `AudioVolumeCanceled`, `CommitAudioVolumeEdit()`, `CancelAudioVolumeEdit()`.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF verification (`RenderCheck`, Release `REViceEditor.dll`, 9/9 assertions passed):
  - **Passed:** `SpeedToggleButton` positioned between `ZoomInButton` and `AddVideoButton`; toggling Speed ON/OFF swaps `TimelineHorizontalScrollBar` ↔ `SpeedSliderRow` with zero button-group shift (`< 0.1 px`).
  - **Passed:** Speed inline editor opens, commits `1.75` → `1.75×`, and fires `VideoSpeedCommitted`.
  - **Passed:** Audio inline editor opens, commits `65`, updates `AudioVolumeSlider.Value`, and fires `AudioVolumeCommitted`.
  - **Passed:** Redo row displays both `Ctrl+Y` and `Ctrl+Shift+Z`.
  - **Passed (visual inspection in dark & light themes + `760px` narrow width):** Video Speed slider ON (`1.00×` dark at `1120px`, `1.75×` light at `760px`), and three-dot menu with leading icons, dual Redo shortcuts, and nested Appearance submenu.

### Per-clip speed, numeric entry, and redo

- **Controls and history.** `MainWindow.MenuAndFrame.cs` wires the Speed slider to the selected clip at 0.50×–2.00×, with 1.00× as neutral. A completed drag or changed numeric value makes one undo entry. The shared numeric parser accepts pasted numbers with the local or invariant decimal separator. It rejects invalid or out-of-range input before updating Speed or project Audio volume (0–100%). Enter or an ordinary focus change commits valid input. Escape restores the displayed committed value. Speed hides the timeline scrollbar in the same slot and restores the saved offset on close. The empty timeline keeps the control unavailable. `MainWindow.xaml.cs` sends Ctrl+Y and Ctrl+Shift+Z to `Redo()` and leaves text-field shortcuts to WPF.
- **Timeline and preview.** `TimelineClip.Speed` lives in `MainWindow.Timeline.cs` and is restored by `MainWindow.History.cs`. `SourceTime` and `EditedTime` map between the source range and the edited timeline. Trim endpoints and thumbnails stay in source time, whereas retained sequence length and filmstrip widths scale with playback rate. `MainWindow.Playback.cs` sets `PreviewPlayback.Speed` through the WPF player for audio and video together, including at joins and on proxy reload. Native preview pitch correction depends on the Windows playback path and was not measured.
- **Export.** `MainWindow.Export.cs` snapshots each original source path, trim, and rate. `ExportPlanner` discloses video and audio encoding when any clip changes speed and keeps normal stream copy available at neutral. Retimed Original Quality uses the existing higher-quality preset and a size range because source average bitrate assumes source cadence. `VideoExporter` trims in source time, rescales video timestamps, and uses FFmpeg `atempo` for pitch-preserving audio. MKV chapters follow the retimed retained sections. Unsupported ancillary track retiming blocks export with the existing preservation message. The MP4/MOV chapter omission notice still applies. There is no additional runtime dependency.

- **Release.** `dotnet build REViceEditor.csproj -c Release --no-restore` passed with 0 warnings and 0 errors.
- **Foreground Windows.** 97 checks passed in `obj/CropVerification/speed--clip-speed.txt`. Covered both physical redo shortcuts, text-local undo, pasted and invalid values, Escape, slider drag history, volume mute and unmute, two clips with independent speeds, scrollbar restoration, edited seeking, the live join, the trim endpoint, and export through the native Save picker. The existing 42 Crop and Adjust Reset checks also passed in `speed--edit-resets.txt`.
- **Automated export and sync.** Four checks passed in `speed-engine.txt`. The 0.5× and 2× clips each retained source 0.25–2.25 s for a planned 5.000 s join. MKV measured 5.020 s and MP4/MOV measured 5.021 s. The MKV carried two retimed chapter intervals. In the foreground MKV, two decoded picture and audio cues differed by 54 ms and 9.7 ms, within one retimed video frame in each section. The two decoded tones measured approximately 440 and 444 Hz from a 440 Hz source. These are fixture measurements of exported timestamps and decoded content, with no Windows audio loopback measurement. See `speed-sync.txt`.

From the root, build the local STA harness with `dotnet build obj/PreviewVerification/Verification.csproj -c Release --no-restore -o obj/CropVerification/ui-bin` and stage the bundled FFmpeg and FFprobe beside it. Run `dotnet obj/CropVerification/ui-bin/Verification.dll --clip-speed --foreground`. The ignored fixtures `rate-first.mp4` and `rate-second.mp4` pair 384×256 H.264 at 24 fps with the existing 440 Hz chart audio, gating the tone around the white-box cue at source 1.00 s. For analysis, run `pwsh -NoProfile -File obj/CropVerification/MeasureSpeed.ps1 mixed-speed.mkv`. The linked console harness under `obj/CropVerification` also supports `--speed-engine` for container and chapter checks.

### Antigravity UI update (loader alignment, Crop Mirror/Rotate actions, three-dot menu, Save Video Frame dialog)

Files changed: `App.xaml.cs`, `MainWindow.MenuAndFrame.cs` (new), `MainWindow.Crop.cs`, `MainWindow.History.cs`, `MainWindow.Playback.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `Themes/Controls.xaml`, and `HANDOFF.md`. This UI pass exposed the hooks. The following section records the functional wiring.

Implemented & exposed Codex hooks:
- **Initial loading indicator horizontal alignment (`AlignTimelineLoadingDots` in `MainWindow.MenuAndFrame.cs`):**
  - Uses `EmptyStateLayer`'s horizontal center as the reference and shifts `EmptyTimelineLoadingDots` via `EmptyTimelineLoadingDotsTransform.X` so both three-dot loaders stay horizontally aligned (`diff = 0.00 px`) while remaining vertically centered in their own areas. Updates on initial load and window resize.
- **Crop `Mirror Video` & `Rotate` actions (`MainWindow.Crop.cs`):**
  - Added two circular `Button.AdjustCircleAction` buttons after `Horizontal` and before the divider in `CropTransformButtonsRow`: **`Mirror Video`** (`CreateMirrorIcon()`, horizontal mirror) and **`Rotate`** (`CreateRotateQuarterTurnIcon()`, counterclockwise quarter-turn). Both keep the current Transform group visible and expose `MirrorVideoCommand`/`MirrorVideoRequested` and `RotateVideoCommand`/`RotateVideoRequested`.
- **Three-dot pop-up menu & nested Appearance panel (`MainWindow.MenuAndFrame.cs`, `App.xaml.cs`, `MainWindow.xaml`):**
  - Replaced the settings gear glyph on `ThemeToggleButton` with the horizontal three-dot glyph (`&#xE712;`, `"More options"`), opening `MainMenuPopupOverlay` directly beneath it with smooth scale+fade entrance/dismissal animations.
  - Items: **Appearance** (nested panel with **System**, **Dark**, **Light** + checkmark bound to `App.CurrentAppearance` / `SetAppearancePreference`), **Undo**, **Redo** (synced with `CanUndo`/`CanRedo` in `MainWindow.History.cs`), and **Save Video Frame as Photo**. Supports outside click and topmost-first `Esc` dismissal (closing the submenu before the main menu).
- **Save Video Frame dialog (`SaveFrameModalOverlay` in `MainWindow.xaml`, `MainWindow.MenuAndFrame.cs`):**
  - Reuses the Save Video modal layout with heading **`Save Video Frame`**, no Original Quality / Custom selector, inline editable filename (`Save frame as:`), sliding **`JPG`** / **`PNG`** format pill (`SaveFrameFormatGrid`), red `Cancel`, yellow `Save`, top-right `X` (`Button.ModalClose`, `"Close"`), and `Esc` dismissal.
  - Exposed hooks: `SaveFrameBaseFileName`, `SaveFrameFormat`, `IsSaveFrameModalOpen`, `SaveFrameCommand`, `SaveFrameRequested` (`Action<string, string>`), `OpenSaveFrameModal()`, `CloseSaveFrameModal(bool)`.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF verification (`RenderCheck`, Release `REViceEditor.dll`, 13/13 assertions passed):
  - **Passed:** Horizontal loader alignment at `1120px` (`551.5` vs `551.5`, `diff = 0.00`) and `760px` (`371.5` vs `371.5`, `diff = 0.00`).
  - **Passed:** Crop Transform row has 5 tools (`Straighten`, `Vertical`, `Horizontal`, `Mirror Video`, `Rotate`) + divider + `Crop` + `Reset`; tooltips/names verified; `MirrorVideoCommand`/`MirrorVideoRequested` and `RotateVideoCommand`/`RotateVideoRequested` fire without switching groups.
  - **Passed:** Three-dot menu opens, Undo/Redo match `CanUndo`/`CanRedo`, Appearance submenu opens with `Dark`/`Light` checkmarks updating live, and `Esc` closes the submenu first.
  - **Passed:** Save Video Frame dialog opens (default `JPG`), switches to `PNG`, and fires `SaveFrameCommand`/`SaveFrameRequested` with `(baseFileName, "PNG")`.
  - **Passed (visual inspection in dark & light themes):** Aligned loaders, Crop Mirror/Rotate icons, and three-dot menu with nested Appearance panel.

### Orientation, Appearance, and Save Video Frame

`ChangeClipOrientation` in `MainWindow.Crop.cs` commits the selected clip's orientation using the existing snapshot history. `CropState` holds counterclockwise quarter turns and a display-horizontal mirror flag. The stored crop stays in pre-orientation coordinates. The overlay maps its rectangle, dimensions, and pointer edits to the oriented picture. Custom pixel dimensions follow the swapped axes. `CropGeometry` supplies the inverse orientation to the live WPF shader and the forward stages to FFmpeg. The existing Straighten and perspective transforms operate in source axes. The retained crop then turns or mirrors as a whole before Filters. Four turns recover the starting transform, even with Mirror active. Crop Reset clears both flags. Neutral geometry can still use passthrough.

The menu uses `Undo`, `Redo`, and the existing history availability in `MainWindow.History.cs`. Appearance remains usable when empty. `App.xaml.cs` stores the selected mode in `appearance.txt` beside `window-state.txt` in the executable directory, which must be writable for persistence. The startup `--theme=light` and `--theme=dark` flags override the saved mode for that launch. System reads Windows' app-theme preference on startup and refreshes on system preference notifications, including `WM_SETTINGCHANGE` through the existing window hook. The checkmark tracks the selected mode.

`OpenSaveFrameModal` in `MainWindow.MenuAndFrame.cs` captures the edited preview before pressing Pause can replace a displayed frame. The frozen bitmap drives both the dialog's background preview and the file writer. Capture uses the fitted picture at visible preview resolution and excludes window matte, crop guides, and overlays. If Adjust is pending, the existing FFmpeg helper processes the captured native pixels without seeking the video. The photo menu requires a ready preview player. Save uses the edited name and the selected format in the Windows destination picker. WPF writes PNG or quality-95 JPEG to a temporary file beside the destination and finalizes it after encoding. Destination-picker Cancel keeps the photo ready to retry. No new runtime dependency.

- **Release.** `dotnet build REViceEditor.csproj -c Release --no-restore` passed with 0 warnings and 0 errors.
- **Foreground orientation and photos.** 51 checks passed in `obj/CropVerification/latest--orientation-photos.txt`. Covered an asymmetric H.264/AAC grid, live playback and pause, four turns, menu Undo/Redo, Crop Reset, the turned guides, a second clip with separate geometry, an edited video export, and photo capture while the 6 fps fixture was playing. Verified both native destination saves, destination-picker cancellation, and dialog cancellation. The decoded 254×318 PNG matched the frozen bitmap exactly. JPEG averaged 1.50 RGB levels of difference out of 255. A second run with a pending Adjust render passed 7 checks in `pending-photo.txt`, including capture while an older grade hid the native layer.
- **Foreground Appearance.** 2 selection and 6 relaunch checks passed in `latest--appearance-select-light.txt` and `latest--appearance-relaunch.txt`. A separate process loaded the selected Light mode and checked its mark in the menu. System picked the Windows preference and refreshed on a simulated `ImmersiveColorSet` message. Dark ignored the same message. The Windows preference itself was not changed during the test.
- **Automated export.** 4 checks passed in `orientation-export.txt`. Decoded asymmetric markers confirmed mirror, turn, and their composition at the expected dimensions, with AAC payloads copied exactly. Neutral orientation allowed passthrough. The foreground combined export measured 256×320 with the expected 4:5 framing and included perspective, Adjust, and Filters. The Crop playback and reset regression modes passed 76 and 42 checks.

To repeat, build the existing STA harness against Release as described in Crop verification, then run `dotnet obj/CropVerification/ui-bin/Verification.dll` separately with `--orientation-photos --foreground`, `--pending-photo --foreground`, `--appearance-select-light --foreground`, and `--appearance-relaunch --foreground`. Run the console harness `obj/CropVerification/bin/Release/net8.0-windows/CropVerification.dll` with `--orientation-export`. The native photo, combined MKV, and logs are under `obj/CropVerification`. Preview-sized photos inherit the player’s color and frame-presentation limits. HDR, rotation metadata on phone recordings, and actual disk-write failures were not exercised in this pass.

### Antigravity UI update (Adjust/Crop Reset buttons & shared ruler trailing drag wave)

Files changed: `Controls/RulerSlider.xaml.cs`, `MainWindow.Crop.cs`, `MainWindow.xaml.cs`, and `HANDOFF.md`. This UI pass added the Reset hooks. The next section records the functional wiring.

Implemented & exposed hooks:
- **Reset buttons & matching dividers:**
  - **Crop (`MainWindow.Crop.cs`):** Added icon-only circular `Reset` button (`CreateCropResetButton`, `Button.AdjustCircleAction`, `ToolTip="Reset"`, `AutomationProperties.Name="Reset crop"`, hover/focus label `"RESET"`) immediately right of the `Crop`/`Rotate` switch in both `CropTransformButtonsRow` (`Horizontal | Crop  Reset`) and `CropPresetsRow` (`Custom | Rotate  Reset`). Existing `1×26` `Brush.AdjustCircleBorder` divider stays between tool options and action buttons. Exposed `ResetCropCommand` (`ICommand?`) and `CropResetRequested` (`EventHandler?`).
  - **Adjust (`MainWindow.xaml.cs`):** Reused `CreateCropGroupDivider(12, 12)` and `CreateResetIcon()` to add the same divider and circular `Reset` button (`AdjustResetButton`, `ToolTip="Reset"`, `AutomationProperties.Name="Reset adjustments"`) after the 14th tool in `AdjustButtonsRow`. Exposed `ResetAdjustCommand` (`ICommand?`) and `AdjustResetRequested` (`EventHandler?`).
- **Shared ruler baseline, marker height, label clearance & trailing wave (`Controls/RulerSlider.xaml`, `Controls/RulerSlider.xaml.cs`, used by Adjust, Filters, and Crop):**
  - **Exact shared baseline (`y = 52` inside unchanged `54px` height):** Extended `CenterMarker` to `Height="28"` with `Margin="0,0,0,2"` (bottom at `y = 52.0`) and aligned every tick and bright overlay to `TickBaselineY = 52.0`.
  - **Per-tick crossing animation (`CrossTick`, `ProcessCrossings`, `OnWaveRendering`, replaces the fixed 6-tick staircase rule):**
    - Every resting tick (including every 10th value-aligned tick) shares `RestingTickHeight = 12.0` and `RestingTickWidth = 1.5`, differing **only in color** (`Brush.RulerTickMajor` vs `Brush.RulerTickMinor`). Stroke thickness stays constant during animation.
    - When a tick crosses the yellow marker (including every intermediate tick skipped in a single fast pointer event), `CrossTick` raises it immediately to full `28px` marker height and bright foreground (`Emphasis = 1.0`) and starts shrinking the previous active tick from its current emphasis over a fixed `SettleDurationSeconds = 0.28` using cubic ease-out (`1 - (1 - p)^3`), returning height and color together to each tick's own resting gray.
    - **Speed-dependent natural shape:** Slow drags allow the previous tick to settle completely before the next crosses; fast drags produce several overlapping shrinking ticks that naturally form a staircase. Holding the mouse still mid-drag keeps the most recent tick at full height without pulsing; releasing settles it with the same `0.28s` ease-out and detaches `CompositionTarget.Rendering` at idle (0% CPU).
  - **Clear gap below numeric label:** Positioned `DragValueText` at `Margin="0,0,0,0"` (`y ≈ 0..16`), leaving ~8 px clearance above `CenterMarker`'s tip (`y = 24`) with zero panel height change.
  - **Marker z-order & strict trailing-side elongation:** `CenterMarker` renders at `Panel.ZIndex="2"` above `RulerTrackCanvas` (`Panel.ZIndex="1"`), so no moving tick can cover it while crossing. Ticks stay at their exact normal height as they approach the marker and begin elongating strictly after passing to the trailing side (`signedTicks > 0` for right trail, `signedTicks < 0` for left trail) with a smooth `0.25`-tick ramp-in.
  - **Screen-movement direction & dual-trail smoothing:** When the tick strip moves **right** (`dx > 0`), the trail appears to the **right** of the marker (`_rightTrailAmp`); when the strip moves **left** (`dx < 0`), the trail appears to the **left** (`_leftTrailAmp`). Independent decaying amplitudes let the old trail fade smoothly as the new one forms on reversal, with smoothed velocity tracking and exponential settle when movement stops (`CompositionTarget.Rendering` detaches at idle for 0% CPU).
  - Zero layout changes, zero brush allocations per frame, and zero delay on pointer tracking, `DragPreviewChanged` live preview updates, or snap-on-release.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF verification (`RenderCheck`, Release `REViceEditor.dll`, 12/12 assertions passed):
  - **Passed:** Adjust (`14 tools | Reset`), Crop Transform (`3 tools | Crop  Reset`), and Crop Aspect-ratio (`18 presets | Rotate  Reset`) layouts, tooltips, and accessible names; `ResetAdjustCommand`/`AdjustResetRequested` and `ResetCropCommand`/`CropResetRequested` fire on click.
  - **Passed:** Strip moving **right** produces a **right** trail (`L=1.00×, R=1.76×` on Adjust; `R=1.72×` quick flick right; `R=1.64×` on Crop); strip moving **left** / reversal produces a **left** trail while the old right trail fades (`L=1.76×, R=1.06×` on Adjust reversal; `L=1.76×` slow drag left on Filters; `L=1.76×` on Crop); ticks settle to resting (`< 0.005`).
  - **Passed:** `DragPreviewChanged` fires immediately with continuous values during drag (`13` events, ending at `-10.0`).
  - **Passed (visual inspection in dark & light themes):** Adjust right trail, left reversal trail, and quick flick right; Crop right trail (dark) and left trail (light).
- **Not live-desktop-tested in this pass:** continuous physical mouse dragging across the ruler at display refresh rate and Codex wiring of actual reset actions.

### Crop and Adjust Reset wiring

`MainWindow.xaml.cs` subscribes to both Reset request events. `ResetTimelineCrops` in `MainWindow.Crop.cs` assigns the default full-frame Crop state to every timeline clip, including clips offscreen. It clears custom dimensions, returns the preset to Free, and zeros Straighten, Vertical, and Horizontal. `ResetAdjustEdits` in `MainWindow.Adjustments.cs` zeros all 14 shared values and cancels any render of the former grade. Both update the current controls and preview in place and use one existing undo snapshot per change. Repeating a reset at its default creates no history entry. Each reset preserves trims, Filters, and audio, as well as the other tool's edits. Export reads the resulting values through the existing planner.

- **Release build.** `dotnet build REViceEditor.csproj -c Release --no-restore` passed with 0 warnings and 0 errors.
- **Foreground resets.** 42 checks passed in `obj/CropVerification/reset--edit-resets.txt`. Tested both Crop buttons with two distinct crops, including Custom and nonzero angles. Tested Adjust Reset with Exposure +35, Saturation −19, and Contrast +18. Verified immediate shader or overlay removal on the active tab, preserved trim, Filter intensity and audio volume, and exact values through Undo and Redo.
- **Foreground ruler.** 27 checks passed in `obj/CropVerification/reset--adjust-paused-drag.txt`. Physical held drags delivered fractional Exposure and Saturation previews with the new animation, including direction reversal. Release snapped and committed once. Escape restored the committed image. This run did not measure animation frame pacing.
- **Export.** With both resets applied and the remaining edits returned to neutral in the harness, Save in Original Quality offered two stream copies. The native Save picker wrote a 6.029 s H.264/AAC MKV from the two 384×256 grid clips. FFprobe SHA-256 hashes matched all 144 video and 284 audio packet payloads from the originals in order. FFmpeg decoded the entire output with `-fps_mode passthrough -enc_time_base:v demux`. The export check covered MKV.

Repeat using the existing local STA harness in `obj/PreviewVerification`. Build with `dotnet build obj/PreviewVerification/Verification.csproj -c Release --no-restore -o obj/CropVerification/ui-bin`, with the packaged FFmpeg and FFprobe helpers beside the harness, then run `dotnet obj/CropVerification/ui-bin/Verification.dll --edit-resets --foreground` and `dotnet obj/CropVerification/ui-bin/Verification.dll --adjust-paused-drag --foreground`. The reset run appends a copy of `obj/CropVerification/asymmetric-grid.mp4` and writes `reset-export.mkv` in that directory. Use `ffprobe -show_packets -show_data_hash sha256` to compare each stream against the original clips.

### Crop tab UI milestone (before media processing)

Files changed: `MainWindow.Crop.cs` (new), `MainWindow.xaml`, `MainWindow.xaml.cs`, `MainWindow.Playback.cs`, `Controls/RulerSlider.xaml.cs`, `Themes/Controls.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added. This pass is **UI-only**; media processing for straighten/perspective/crop/custom values is left for Codex.

Implemented & exposed Codex hooks:
- **Crop tool groups (`MainWindow.Crop.cs`, `CropToolPanel` in `MainWindow.xaml`):**
  - Default group on entering Crop is `CropToolGroup.Transform` with circular icon-only buttons for `STRAIGHTEN` (`−45` to `+45`), `VERTICAL` (`−30` to `+30`), and `HORIZONTAL` (`−30` to `+30`), reusing `RadioButton.AdjustCircle` and the shared `RulerSlider` (`CropRulerSlider`, `ValueSuffix=""` so the drag readout shows plain whole numbers like `-15`, `0`, `15` while preserving ranges, snapping, and degree values).
  - Circular group-switch button (`Button.AdjustCircleAction`, matching `20×20` / `1.6px` stroke line icons) shows a softly rounded standalone **Crop** icon (`CreateCropOnlyIcon()`, action label `"Crop"`) in the Transform group and **two curved clockwise Rotate arrows** with minimalist single-barb arrowheads (`CreateRotateOnlyIcon()`, action label `"Rotate"`) in the Aspect-ratio group. Each is preceded by a subtle decorative `1×26` vertical divider (`CreateCropGroupDivider`, `IsHitTestVisible="False"`, `Brush.AdjustCircleBorder`) that sits between `FloatingPanelBorder` and `RulerTickMajor` in contrast and moves with the row when scrolled. Tooltip and `AutomationProperties.Name` match the action label; hovering or keyboard focus displays `"CROP"` / `"ROTATE"` in `SelectedCropLabel`.
  - Aspect-ratio group (`CropPresetsScrollViewer`, horizontally scrollable via `ScrollViewer.ToolStrip`) uses circular buttons in exact order: `FREE`, `ORIGINAL`, `SQUARE`, `FLAT`, `SCOPE` (inward-curved top/bottom rectangle `Path`), `9:16`, `16:9`, `4:5`, `5:4`, `3:4`, `4:3`, `2:3`, `3:2`, `5:7`, `7:5`, `1:2`, `2:1`, `CUSTOM`, and `Rotate`. Numbered ratios render the ratio text inside the circle and leave `SelectedCropLabel` blank when selected.
- **Preview crop rectangle overlay (`CropPreviewOverlay` in `MainWindow.xaml`):**
  - Apple Photos–style overlay inside `PreviewMediaHost` (`Panel.ZIndex="3"`): seamless outside dimming (`CropShadePath` with `CombinedGeometry` `Exclude`), thin white border + subtle rule-of-thirds guides, 4 high-contrast L-shaped corner grips (`CropHandleTopLeft`/`TopRight`/`BottomLeft`/`BottomRight`), 4 centered midpoint edge grips (`CropHandleTop`/`Bottom`/`Left`/`Right` with tags `"T"`, `"B"`, `"L"`, `"R"`), and `CropMoveThumb`. Visible on the paused preview when in the Crop aspect-ratio group.
- **Custom Values modal (`CustomCropModalOverlay` in `MainWindow.xaml`, `Panel.ZIndex="105"`):**
  - Flat app-styled modal titled `"Use Custom Values"` with `"Units:"` `ComboBox` (`Ratio`, `Pixels`, `Inches`, `Centimeters`), `"Width:"` and `"Height:"` `TextBox` rows, bottom-right `Cancel` and `Save`, top-right overlay `X` (`Button.ModalClose`, `AutomationProperties.Name="Close"`), and topmost-first `Esc` dismissal in `OnPreviewKeyDown`.
- **Exposed state & events for Codex (`MainWindow.Crop.cs`):**
  - Properties: `ActiveCropGroup`, `SelectedCropTransform`, `CropTransformValues`, `StraightenAngle`, `VerticalAngle`, `HorizontalAngle`, `SelectedCropPreset`, `CropRectNormalized`, `CustomCropUnit`, `CustomCropWidthText`, `CustomCropHeightText`, `IsCustomCropModalOpen`.
  - Methods: `SetCropToolGroup(CropToolGroup, bool)`, `UpdatePreviewCropOverlayVisibility()`, `UpdatePreviewCropOverlay()`, `OpenCustomCropModal()`, `CloseCustomCropModal(bool, bool)`.
  - Events: `CropTransformValueChanged`, `CropPresetSelected`, `CropRectChanged`, `CustomCropValuesSaved`, `CustomCropValuesCanceled`.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF visual & automated checks (`RenderCheck`, Release `REViceEditor.dll`, 24/24 assertions passed):
  - **Passed:** Default `Transform` group (`Straighten`, `Vertical`, `Horizontal`, `Crop`), initial hidden ruler & overlay, `−45°..+45°` (Straighten) and `−30°..+30°` (Vertical/Horizontal) ranges, stored angle values.
  - **Passed:** Group switch hover labels (`"CROP"` / `"ROTATE"`), tooltips, and accessible names.
  - **Passed:** Exact 19-button aspect-ratio order, inward-curved `Scope` icon, `16:9` leaving centered label blank, horizontal scrolling at `760px` minimum width.
  - **Passed:** `"Use Custom Values"` modal `Units:` exact order (`Ratio,Pixels,Inches,Centimeters`), `X` accessible name `"Close"`, `Save` hook firing `Pixels:1920x1080`, `Esc` dismissal consuming `e.Handled` and firing `CustomCropValuesCanceled`.
  - **Passed (visual inspection in dark & light themes):** Straighten/Horizontal transform views, Free/16:9 crop rectangle overlay with corner grips clamped inside overlay bounds, 760px scrolled preset strip, and Custom Values modal.
- **Not live-desktop-tested in this pass:** dragging corner/move thumbs interactively with a physical mouse over a real playing/paused video, and physical `Tab` focus traversal across the scrolled aspect-ratio row.

### Prior update (Esc modal order, centered status, timeline animations, playhead overlay, centered thumbnails)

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

- Open ClipClipGO remains a placeholder. There is no project save file or window bounds/position persistence beyond `WindowState` (`window-state.txt`).
- Multi-clip exports require compatible track counts and kinds. Subtitle and attachment timestamp remapping, unverified speaker mappings, and HDR encoding or tone mapping remain unsupported. The planner blocks those cases instead of silently dropping content. Broader codec, container, HDR metadata, and variable timing coverage outside the tested H.264 MKV path remains unverified.
- The current code relies on WPF and Windows codecs for preview seeking and rendering. Cross-clip decoder opening, exact preview frame presentation near edits, performance on a two-vCPU/4 GB runner, and compatibility with other Windows builds remain unverified for the current build. The foreground theme tests use the app's setting. They do not establish live OS theme-change behavior or physical touchpad panning on this pass.

## Project-wide Adjust implementation and verification

`dotnet build REViceEditor.csproj -c Release --no-restore` succeeded with **0 warnings and 0 errors**. The existing FFmpeg helper supplies paused Adjust preview and export filtering. The optional helper packaging, audio channel processing, and original-source preservation rules still apply.

One committed set of `AdjustValues` belongs to the project. Selecting another clip leaves the ruler unchanged. Every clip uses these values, including clips appended later. `EditorSnapshot` copies the adjustment set once and still stores trim bounds independently for each clip. Opening a replacement project or clearing the timeline resets adjustments. Undo of Clear restores the shared settings along with the clips. Moving the ruler previews a transient tick without modifying the project. Release snaps and commits once. Escape cancels the drag. `0` or numpad `0` on the focused ruler resets the selected adjustment as an undoable edit. Zero is neutral for all 14 settings. Sharpness, Definition, and Noise Reduction use 0–100. All other settings use −100–100.

`RulerSlider` signals drag start at mouse capture and sends continuous values while held. `MainWindow.Adjustments.cs` pauses the WPF player at its current position on capture and blocks Play and Space until the gesture ends. The app stays paused on release or cancellation. The paused renderer seeks the original source once and keeps one uncompressed, normalized YUV frame in memory for the current clip and source timestamp. It reapplies the full shared filter graph to that frame, then scales the result for preview. One render can be in flight, with held input sampled at most every 125 ms. Releasing or canceling schedules the exact committed values without waiting for the next sample interval. The paused image is shown directly in the preview area on Adjust. Seeks, clip changes, and playback resume invalidate the cache. WPF owns the timeline clock and audio during ordinary playback, which still uses sampled adjusted frames and discards results more than 550 ms behind the clock. FFmpeg and the Windows player can choose slightly different frames near a timestamp boundary. Long-GOP 4K performance and color-managed/HDR preview remain outside the verified path. Save Video rejects HDR video encoding and discloses allowed encoded output as 8-bit SDR.

The shared order is normalized luma, saturation and vibrance, color balance, spatial noise reduction, local definition, fine sharpening, and vignette. `InspectExportInputs` snapshots the shared graph once and passes it to every retained range. With all values at zero, the graph is empty and compatible passthrough decisions remain available. With Adjust enabled, the joined video lane is encoded to a common format. Compatible audio continues to copy from the original, including TrueHD/Atmos. The inline Save plan identifies Adjust as a reason for encoding and keeps the audio copy decision separate.

| Setting | Representative ruler values | Expected result on the chart |
|---|---:|---|
| Exposure | −75, +75 | Gain on encoded luma above black. Positive values lift midtones more strongly than the lower grays. |
| Highlights | −75, +75 | The upper gray steps respond more strongly than shadows. Positive lifts bright footage and negative lowers it. |
| Shadows | −75, +75 | The lower gray steps respond more strongly than highlights. Positive lifts shadows and negative deepens them. |
| Contrast | −75, +75 | Compresses or expands tones around the midpoint. Watch the dark and bright steps move in opposite directions. |
| Brightness | −75, +75 | Adds or subtracts a similar luma offset across non-clipped steps. Compare against the gain from Exposure. |
| Black Point | −75, +75 | Moves the effective black point. Positive deepens the dark steps and negative lifts them, with much less change near white. |
| Saturation | −75, +75 | Scales chroma, including strongly colored patches. |
| Vibrance | −75, +75 | Uses saturation-sensitive color gain. Compare the response of the muted and strong color patches with Saturation. |
| Warmth | −75, +75 | Negative shifts toward blue, positive toward red/amber. The neutral steps gain a color cast. |
| Tint | −75, +75 | Negative shifts toward green, positive toward magenta. |
| Sharpness | +75 | A narrow 3×3 luma kernel boosts fine edges. |
| Definition | +75 | A wider 11×11 luma kernel boosts local contrast over a broader region. |
| Noise Reduction | +75 | Spatial thresholded smoothing lowers fine variation while preserving stronger outlines. |
| Vignette | −75, +75 | Negative lifts the edge region, positive darkens it, and the center changes less. |

The chart fixture is three seconds of 384×256, 10 fps, lossless H.264 with BT.709 tags and a 440 Hz mono AAC track. The upper half is an eight-step neutral ramp. The lower half has muted and strong color regions plus fine and broad luma detail. Generate it from the root with the staged tool:

```powershell
$dir = 'obj/AdjustVerification'
New-Item -ItemType Directory -Force $dir | Out-Null
$chart = "geq=lum='if(lt(Y,H/2),30+194*floor(8*X/W)/7,128+16*sin(PI*X/16)+7*sin(PI*X/2)*cos(PI*Y/3)+12*sin(PI*Y/28))':cb='128+if(lt(Y,H/2),0,if(lt(X,W/2),12,48))':cr='128+if(lt(Y,H/2),0,if(lt(X,W/2),18,56))'"
& .\tools\PreviewCompatibility\ffmpeg.exe -nostdin -hide_banner -v error -n -filter_threads 2 `
    -f lavfi -i "nullsrc=s=384x256:r=10:d=3,$chart" `
    -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=3' `
    -c:v libx264 -preset veryfast -crf 0 -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 `
    -color_trc bt709 -g 10 -keyint_min 10 -bf 0 -c:a aac -b:a 96k "$dir/chart.mp4"
```

To repeat manually, open the chart and append a second copy. On clip 1, set Exposure to +65. Switch to clip 2 and check the same ruler value and paused effect. Undo to zero and redo to +65, then append a third copy and check that it inherits +65. Trim only clip 3 and check that clip 1 retains its full range. Restore clip 3 to full range, save the MKV join, and compare the three sections against the original chart. Check that the inline plan explains Adjust encoding and compatible untouched audio copies. At all zero, check the plan offers passthrough.

The ignored local harnesses are available in this workspace. With the staged tools beside their executables, `dotnet build obj/PreviewVerification/Verification.csproj -c Release -o obj/AdjustVerification/foreground-bin` builds the STA harness. Run `& ./obj/AdjustVerification/foreground-bin/Verification.exe --adjust-project` for the current three-clip scenario. Confirm the copied `REViceEditor.dll` matches `bin/Release/net8.0-windows/REViceEditor.dll` when reusing a harness directory. The historical filter engine checks live under `obj/AdjustVerification/`.

- `obj/AdjustVerification/project-foreground.txt` records 18 passing checks against the current Release build. The harness set Exposure to +65 on clip 1, checked clip 2, verified shared undo/redo and the neutral passthrough plan, appended clip 3, and verified independent trims. It saved all three clips through Save Video and the Windows picker.
- `obj/AdjustVerification/project-export.txt` records the decoded export checks. The chart region measured mean luma 189.750 in all three sections at 1.1, 4.1, and 7.1 seconds, compared with 115.125 in the unadjusted source. The output lasted 9.029 seconds and all 426 audio packet hashes matched the source repeated three times.
- `obj/AdjustVerification/engine-final.txt` records 97 passing checks. It compares 25 nonzero cases in paused frames and decoded exports, checks the expected directions and tonal regions, verifies all-zero passthrough by packet hash, and covers combined per-clip settings, retained-only exports, and identical audio packets in the full join.
- `obj/AdjustVerification/foreground-final.txt` records 78 passing desktop checks from the initial Adjust milestone. Its per-clip expectations predate the shared project state. Use `--adjust-project` for current state behavior.
- `obj/AdjustVerification/truehd.txt` records a real adjusted MKV export of `Sample-Video/Amaze.mkv` from 0–10.417 s. Its video required encoding and **12,500 retained TrueHD/Atmos audio packets** matched their original payloads in order.

## Independent Adjust Verification

Independent verification was run against the Release build (`dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed, 0 warnings, 0 errors**) using an external STA WPF harness driving the real compiled `REViceEditor.dll` (`MainWindow`, `RequestOpen`, `SelectClip`, `AdjustRulerSlider`, `Undo`/`Redo`, `AdjustmentFilters`, `ExportPlanner`, and `VideoExporter.SaveAsync`) with bundled `tools/PreviewCompatibility/ffmpeg.exe` and `ffprobe.exe`. **No implementation files were modified.**

**Test clips & timestamps (3 distinct 3 s, 384×256, 10 fps lossless H.264 BT.709 + 440 Hz mono AAC clips with identical codec parameters):**
- **Clip 1 (`clip1.mp4`):** 8-step ascending neutral gray ramp (top), muted & strong color patches + fine/broad detail (bottom). Retained `0.5–2.0 s` (`1.5 s`), source sample `1.0 s`, exported sample `0.5 s`. Neutral baseline: `MeanY=120.80`, `Chroma=53.20`, 8-step ramp luma `[14.6, 45.6, 78.6, 110.6, 142.6, 174.6, 207.6, 240.6]`.
- **Clip 2 (`clip2.mp4`):** 8-step descending neutral gray ramp (top), distinct shifted chroma/detail (bottom). Retained `0.5–2.5 s` (`2.0 s`), source sample `1.5 s`, exported sample `2.5 s`. Neutral baseline: `MeanY=124.77`, `Chroma=57.97`, ramp `[240.6, 207.6, 174.6, 142.6, 110.6, 78.6, 45.6, 14.6]`.
- **Clip 3 (`clip3.mp4`):** 8-step ascending ramp `40–220` (top), distinct color/detail pattern (bottom). Retained `0.5–2.0 s` (`1.5 s`), source sample `1.2 s`, exported sample `4.2 s`. Neutral baseline: `MeanY=129.69`, `Chroma=56.98`, ramp `[25.6, 54.6, 85.6, 115.6, 144.6, 174.6, 205.6, 235.6]`.

Each setting was tested individually at `+75` (and `-75` for all 11 signed settings) across Clip 1 → Clip 2 (confirming ruler retention & preview update) → append Clip 3 while active (confirming ruler unchanged & preview inheritance) → export all 3 retained ranges in one MKV → decode all 3 sections → reset to `0` (confirming `AdjustedPreviewImage.Visibility == Collapsed` on all 3 clips).

| Setting | Preview | Export | Evidence or reproduction steps |
|---|---|---|---|
| Exposure | Pass | Pass | `+75`: `c1 ΔY=+75.7`; `-75`: `c1 ΔY=-58.8`. All 3 clips matched in preview & export; returning to `0` cleared preview on all 3 clips. |
| Highlights | Pass | Pass | Fixed 8-step ramp deltas in 3-clip MKV export — `+75` (`c1`: `0, 0, +1, +4, +7, +14, +24, +14`; `c2` mirrored; `c3`: `0, 0, +1, +3, +8, +14, +23, +19`); `-75` (`c1`: `-2, -1, -3, -4, -8, -15, -26, -40`; `c2` mirrored; `c3`: `-1, -1, -3, -5, -9, -15, -25, -37`). Upper steps move far more than shadows; step 7 caps near studio white at `+75`. |
| Shadows | Pass | Pass | Fixed 8-step ramp deltas — `+75` (`c1`: `+35, +22, +12, +7, +3, +1, 0, 0`; `c2` mirrored; `c3`: `+29, +20, +11, +6, +2, +1, 0, 0`); `-75` (`c1`: `-14.6, -23, -14, -8, -5, -2, -1, -2`; `c2` mirrored; `c3`: `-25.6, -21, -13, -7, -3, -2, -2, -1`). Lower steps respond strongly; step 0 hits studio black floor at `-75`. |
| Contrast | Pass | Pass | `+75`: `c1 ΔSpread=+19.2`; `-75`: `c1 ΔSpread=-78.0`. All 3 clips moved in expected opposite directions in preview & export. |
| Brightness | Pass | Pass | `+75`: `c1 ΔY=+32.0`; `-75`: `c1 ΔY=-33.7`. Consistent across all 3 clips in preview & export. |
| Black Point | Pass | Pass | Fixed 8-step ramp deltas — `+75` deepens dark steps (`c1`: `-14.6, -24, -21, -17, -14, -9, -6, -3`; `c2` mirrored; `c3`: `-25.6, -24, -21, -16, -14, -9, -6, -2`); `-75` lifts dark steps (`c1`: `+22, +20, +16, +13, +10, +7, +3, +1`; `c2` mirrored; `c3`: `+21, +19, +15, +13, +9, +7, +3, +1`). |
| Saturation | Pass | Pass | `+75`: `c1 ΔSat=+60.7`; `-75`: `c1 ΔSat=-107.8`. All 3 clips passed preview & export. |
| Vibrance | Pass | Pass | `+75`: `c1 ΔMuted=+26.1, ΔStrong=+64.9`; `-75`: `c1 ΔMuted=-20.9, ΔStrong=-29.6`. All 3 clips passed preview & export. |
| Warmth | Pass | Pass | `+75`: `c1 Δ(R-B)=+30.7`; `-75`: `c1 Δ(R-B)=-28.8`. All 3 clips passed preview & export. |
| Tint | Pass | Pass | `+75`: `c1 Δ(Mag-G)=+18.3`; `-75`: `c1 Δ(Mag-G)=-20.2`. All 3 clips passed preview & export. |
| Sharpness | Pass | Pass | Unsigned (`Minimum=0`). Export `+75`: `c1 FineEdge 13.2 → 18.5`. Scaled preview (`810×540`) `+75`: `FineEdge 8.03 → 11.84` (+47.4%) vs identically scaled neutral preview (`8.03`). All 3 clips passed. *(See minor `RulerSlider.Value` coercion note below.)* |
| Definition | Pass | Pass | Unsigned (`Minimum=0`). Export `+75`: `c1 Broad 14.1 → 16.2`. Scaled preview (`810×540`) `+75`: `Broad 7.80 → 9.90` (+26.9%) vs identically scaled neutral preview (`7.80`). All 3 clips passed. *(See minor `RulerSlider.Value` coercion note below.)* |
| Noise Reduction | Pass | Pass | Unsigned (`Minimum=0`). Export `+75`: `c1 FineVar 41.4 → 7.2` (strong spatial smoothing). All 3 clips passed preview & export. *(See minor `RulerSlider.Value` coercion note below.)* |
| Vignette | Pass | Pass | `+75`: `c1 Δ(Corner-Center)=-56.4` (darkened edges); `-75`: `c1 Δ(Corner-Center)=+47.0` (brightened edges). All 3 clips passed preview & export. |

### Shared State, Regression & Code Findings (For Codex)

- **Combined adjustments (Pass — automated):** Set `EXPOSURE=+35`, `SATURATION=+50`, `WARMTH=+40`, `SHARPNESS=+55`, `VIGNETTE=+45`; switching across Clips 1, 2, and 3 preserved all 5 ruler values and exported cleanly (`exp-combined.mkv`).
- **Undo & Redo (Pass — automated):** Changing `EXPOSURE` from `35` to `80`, running `Undo()` → `35`, `Redo()` → `80`; Clip 3 preview updated (`MeanY=188.26`).
- **All-zero video passthrough (Pass — automated):** `AdjustmentFilters.Build` returns `""` when all settings are `0`. Whole-clip `clip1.mp4` remuxed to MKV preserved all **30/30 video packet SHA-256 hashes identically**. *(Note: trimmed non-keyframe `0.5–2.0 s` cuts with `-g 10` require re-encoding as expected, independent of Adjust.)*
- **Rapid clip switching / adjustment (Pass — automated):** Rapidly toggling `BRIGHTNESS` (`+60` → `-60`) and switching Clips 1 → 3 settled with `_displayedAdjustment.Clip == clip3` and exact `-0.108` (`0.18 × -0.60`) filter string (no stale frame).
- **Finding 1 — Threading assumption in `MainWindow.Adjustments.cs:111`:** `RenderAdjustedPreviewAsync` sets `AdjustedPreviewImage.Source` and `Visibility` directly after `await Task.Delay(90)` / `await Task.Run(...)` without `Dispatcher.InvokeAsync(...)`. Normal `app.Run()` launches work because WPF installs `DispatcherSynchronizationContext`, but an STA host running `Dispatcher.PushFrame` without setting `SynchronizationContext.Current` throws an unobserved `InvalidOperationException` (*"The calling thread cannot access this object because a different thread owns it."*), leaving `_displayedAdjustment` non-null while `AdjustedPreviewImage` stays `Collapsed` with `Source == null` and no error notice.
- **Finding 2 — Minor `RulerSlider.Value` coercion gap (`Controls/RulerSlider.xaml.cs`):** `ValueProperty` has no `CoerceValueCallback`. Interactive mouse drag and keyboard stepping respect `Minimum = 0` for `SHARPNESS`, `DEFINITION`, and `NOISE REDUCTION`, and `OnAdjustValueChanged` clamps `AdjustValues[name]` to `0`, **but** programmatically setting `AdjustRulerSlider.Value = -50` leaves the dependency property at `-50` while the stored value stays `0`.
- **Note on preview scaling (`Export/ExportTools.cs:93`):** `RenderAdjustedFrameAsync` scales frames with `scale=960:540:force_original_aspect_ratio=decrease:reset_sar=1` (upscaling `384×256` sources to `810×540`). Because `AdjustmentFilters` runs *before* scaling, spatial kernel sizes remain accurate relative to export; automated tests comparing pixel-level `FineEdge`/`Broad` should compare preview PNGs against an identically scaled neutral frame.
- **Foreground Windows vs automated checks:** All 14-setting checks above were **automated offscreen STA WPF + real FFmpeg/FFprobe runs** against the compiled Release `REViceEditor.dll`. Interactive foreground desktop mouse-dragging of the ruler, watching visual playback pause/resume notices, and human inspection of real-world camera footage remain unverified in this pass.

## Adjust retest and live ruler preview

Release command `dotnet build REViceEditor.csproj -c Release --no-restore` succeeded with zero warnings and errors. Antigravity's original table reports Pass for all 14 settings in Preview and Export. Its two separate code findings and the foreground drag gap were reproduced with the earlier Release assembly in `obj/AdjustVerification/retest-baseline.txt`.

| Finding | Reproduction and fix | Retest |
|---|---|---|
| Preview publication in an STA host without a synchronization context | The old render set `_displayedAdjustment` before writing the WPF image on the wrong thread. `RenderAdjustedPreviewAsync` now performs decode off the UI thread and dispatches validation, publication, and completion explicitly to the window dispatcher. | Set Exposure from a foreground STA callback with `SynchronizationContext.Current` cleared. The current image was published. |
| Unsigned ruler accepts a negative dependency-property value | Writing −50 left the ruler at −50 while its committed value was zero. `RulerSlider.Value` now coerces writes to the current range and re-coerces on range changes. | The unsigned settings coerce −50 to zero. The signed controls retain the existing range. |
| Continuous ruler movement delays the image and playback shows no effect | The former renderer restarted a 90 ms debounce on each move and hid the adjusted overlay during playback. The ruler now sends the continuous drag value. The preview scheduler samples the latest input, limits work to one FFmpeg frame render, and drops results for obsolete seeks, gesture reversals, or expired playback timestamps. Releasing the ruler renders the snapped value. Cancel returns to the committed value. | Foreground mouse-down sweeps changed rendered pixels in both directions while paused and during playback. The native clock advanced during playback. Release wrote exactly one history entry, and one Undo restored zero. |

### Preview and Export results

Antigravity's exact three files were unavailable in the project. Replacement charts are under `obj/AdjustVerification/retest-fixtures/`. They use the existing 384×256, 10 fps, three-second BT.709 H.264/AAC chart, a flipped hue-shifted chart, and a lower-range hue-shifted chart. The automated retest used Antigravity's retained ranges (`0.5–2.0`, `0.5–2.5`, `0.5–2.0` s) and source/output sample pairs (`1.0/0.5`, `1.5/2.5`, `1.2/4.2` s).

| Scope | Result |
|---|---|
| Preview filters | 75 of 75 sampled frames showed an effect across the three charts. The matrix covers +75 for all 14 settings and −75 for the 11 signed settings. |
| Export filters | 75 of 75 decoded frames showed an effect at the corresponding output timestamps and matched the preview within the comparison tolerance. The largest mean absolute 8-bit RGB difference was 4.39 levels. No adjustment definitions or export order changed. |
| Foreground interaction | `obj/AdjustVerification/retest-foreground-final.txt` records 19 checks. They include held sweeps in both playback states, exact snapping and one-step Undo, cancellation, fractional live values, all three unsigned bounds, no-context publication, and obsolete seek/value rejection. |
| Foreground project sharing | `obj/AdjustVerification/retest-project.txt` records 18 checks, including inheritance on append, shared Undo/Redo, a neutral passthrough plan, and Save Video through the native file picker. `retest-project-frames.txt` confirms equal adjusted luma in all three exported sections. |
| Foreground sample footage | `obj/AdjustVerification/retest-camera.txt` records five checks with the real 1080p `Sample-Video/Natures_Fury.mkv`. The two captured paused frames at 27 s were inspected at Exposure −50 and +50. The native clock and adjusted images also advanced during playback. |

Run `--independent-retest` on the local console harness to repeat the frame matrix and `--adjust-retest` on the STA harness for the desktop sweep. The 150-check matrix is recorded in `obj/AdjustVerification/independent-retest.txt`. The application runs the same FFmpeg filter chain for preview and export. Adjust values remain project-wide. Full-frame-rate adjusted playback, sustained 4K playback under load, and repeats on Antigravity's exact source files remain unverified.

## Paused live preview on Adjust

Release build `dotnet build REViceEditor.csproj -c Release --no-restore` passed with **0 warnings and 0 errors**.

The earlier Release reproduced the reported sequence on `Sample-Video/Natures_Fury.mkv` when the drag started during playback. A held Exposure drag committed its value while Adjust was active. Playback continued, and the preview had no adjusted bitmap at the observation on Adjust. A bitmap was present at the next observation on Video. The tab switch only changes the editing panel. The old release path superseded the live request and still rendered against the advancing playback clock, where results could expire before being shown. The already-paused chart baseline displayed its result on Adjust. See `obj/AdjustVerification/paused-tab-playing-baseline.txt` and `paused-tab-baseline.txt` in the same directory.

`Controls/RulerSlider.xaml.cs` now reports the start of the gesture and sends sub-tick motion to Adjust. `MainWindow.Playback.cs` captures the paused position before requesting a render. `MainWindow.Adjustments.cs` publishes the finished image on the window dispatcher, covers the native surface while the paused result is visible, and rejects obsolete clip, frame, and gesture results. It also restarts an identical request when a seek canceled the preceding one. That case surfaced when redoing a shared adjustment and immediately seeking to the same position.

`Export/ExportTools.cs` stores one uncompressed v308 frame in an in-memory MOV buffer using the existing FFmpeg helper. Each sampled update feeds the cached pixels to FFmpeg and returns an uncompressed BMP for WPF. Preview and export use the same normalization and filter order from `Export/AdjustmentFilters.cs`. No helper or runtime dependency was added.

| Verification | Result |
|---|---|
| Foreground Adjust interaction | 26 checks each on the 384×256 H.264 chart and the 1080p `Sample-Video/Natures_Fury.mkv`. Native mouse input moved the ruler two screen pixels, then swept in both directions while held on Adjust. Screen pixels changed, playback and the playhead stayed paused, Space and the common Play action were blocked, release snapped once, and one undo restored neutral. A held Saturation edit reused the same paused frame and Escape restored the committed result. Logs `obj/AdjustVerification/paused-drag-foreground.txt` and `paused-drag-mkv.txt` in the same directory. |
| Foreground shared settings and export | 19 checks. Clip 2 and newly appended clip 3 inherited Exposure +65, Undo and Redo restored the shared grade, and the zero plan allowed passthrough. All three sections of the MKV saved through the native picker decoded to mean Y 181.149 at 1.1, 4.1, and 7.1 s, versus 120.556 in the original chart. Logs `paused-drag-project.txt` and `paused-drag-project-frames.txt` in the same directory. |
| Foreground playback shortcuts | 45 checks, including Space across tabs, holding Space, restart at the trim start, and modal and filename behavior. Log `paused-drag-space.txt` in the same directory. |
| Previous Adjust regression checks | 20 checks, including unsigned ruler bounds, dispatcher publication without a synchronization context, and rejection of superseded seeks and values. The playback case now expects pause on mouse-down. Log `paused-drag-retained-checks.txt` in the same directory. |
| Automated filter and export matrix | 75 cached preview frames, 75 corresponding decoded export frames, and one direct-versus-cached comparison across all 75. Cached and direct preview pixels matched on the three charts. The largest mean absolute 8-bit RGB difference from the decoded exports was 4.39 levels. Log `paused-drag-frame-matrix.txt` in the same directory. |

To repeat the foreground check manually, open a local clip, start playback, and switch to Adjust. Hold Exposure and move the ruler less than one tick, then sweep in both directions without releasing. Press Space during the hold. Release and verify the image settles to the snapped value at the same paused position. Undo once, then repeat with Saturation and use Escape to cancel. The local STA harness can repeat this with `--adjust-paused-drag` and optionally `--real-mkv`. Run `--adjust-project --foreground` for shared state and Save, or `--space --foreground` for playback shortcuts. Build the harness using the path above and verify its copied app DLL matches the Release build. The ignored console harness command `dotnet run --project obj/AdjustVerification/AdjustVerification.csproj -c Release -- --independent-retest` repeats the frame matrix.

The preview samples held inputs, with a maximum cadence of about eight renders per second and a full-size cached frame of approximately 6 MiB at 1080p. HDR, sustained long-GOP 4K dragging, and playback performance on a low-spec machine were not tested in this pass.

## Project-wide Filters

Release build `dotnet build REViceEditor.csproj -c Release --no-restore` passed with **0 warnings and 0 errors**. Filters use the existing FFmpeg helper. The app adds no runtime dependency or packaged LUT assets.

`MainWindow.Filters.cs` owns the tile strip and coordinates the selected look and remembered 0–100 strengths with the shared preview scheduler in `MainWindow.Adjustments.cs`. Each look starts at 100%. Original hides the ruler. Selection and completed intensity edits are separate undo steps. The same settings apply to every clip, including later appends. Opening a replacement project resets the selection and strengths.

Filter-only history entries restore the saved Filter controls and refresh the current preview. The original full timeline restoration could leave the Windows playback clock parked on the H.264 chart when resuming after Undo and Redo. The foreground reproduction resumed successfully once it reused the existing paused player and frame.

Selecting a look or pressing the intensity ruler pauses playback at the current position. Drag samples use fractional strength, release snaps once, and Escape restores the last committed strength. A user can resume manually after editing. A paused frame from the original source feeds the main preview and the tiles. One background FFmpeg pass applies the committed Adjust grade once, center-crops in display aspect ratio, reduces the image to 96×96, and branches into Original and the nine independent looks at full strength. A look or strength change leaves the tile images intact. Seeking or switching source frames invalidates the batch. The sample-only startup mode retains its bundled UI review tiles.

`Export/FilterLooks.cs` defines the full-strength look in normalized, limited-range YUV and interpolates each channel from the input to the look with strength divided by 100. The graph order is working-format normalization, Adjust, look, and output scaling. `MainWindow.Export.cs` snapshots the graph inputs for every retained range of the original clips. `ExportPlanner` discloses video encoding for active looks. Original and 0% leave compatible video passthrough available, and compatible untouched audio retains its separate copy decision.

| Look | Full-strength effect |
|---|---|
| Original | The frame with its Adjust grade and no look. |
| Vivid | 1.30× chroma, mild contrast, and a midtone lift. |
| Vivid Warm | Vivid curve with 1.28× chroma and an amber shift. |
| Vivid Cool | Vivid curve with 1.28× chroma and a blue shift. |
| Dramatic | Steeper midtones and softer endpoints, with 0.82× chroma. |
| Dramatic Warm | Dramatic curve with 0.85× chroma and an amber shift. |
| Dramatic Cool | Dramatic curve with 0.85× chroma and a blue shift. |
| Mono | Grayscale with a lifted black point and compressed tonal range. |
| Silvertone | Grayscale with deeper shadows, brighter upper midtones, and more contrast than Mono. |
| Noir | Grayscale with the steepest tonal curve and clipped extremes. |

The looks use public Photos examples for visual direction. The displayed Vivid Warm example adds amber to a color scene, and the Photos city-street comparison shows stronger tonal separation in Silvertone. Core Image describes a softer Mono and high-contrast Noir. These references informed the original Windows transforms. Matching iPhone outputs for the editor's source frames were unavailable, so intensity and pixel differences against an iPhone render remain unmeasured. [Apple Photos user guide](https://support.apple.com/en-ie/guide/iphone/iphb08064d57/27/ios/27) · [Photos city-street example](https://www.seabrookphotographyclub.com/uploads/1/4/2/2/142273304/tim_belber_pdf_april_18_2024_presentation.pdf#page=28) · [Apple Core Image Filter Reference](https://developer.apple.com/library/archive/documentation/GraphicsImaging/Reference/CoreImageFilterReference/) · [Adobe’s iPhone filter descriptions](https://www.adobe.com/creativecloud/photography/discover/iphone-camera-filters.html)

### Verification

Logs and fixtures are in `obj/AdjustVerification/` in this workspace.

| Scope | Result |
|---|---|
| Foreground chart and three-clip project | 56 checks with the 384×256 H.264/AAC chart. Exercised all looks and Original in the main preview, same-frame tiles, selecting a filter while playing, manual resume after Undo/Redo, holding and moving the ruler through fractional values, 0%, 80% and 100%, per-look memory, clip replacement, append, and the native Save picker. The final edited join had Vivid Cool at 57%. Log `filters-chart-resume-final.txt`. |
| Foreground representative footage | 48 checks with the 1080p `Sample-Video/Natures_Fury.mkv` and 56 with the local `obj/PreviewVerification/flower.mp4`. Both showed all looks and manual resume. The MKV run verified that rapid seeks update the tiles to the last paused timestamp. Both verified that Adjust refreshes the whole tile strip while retaining the selected look and strength. Logs `filters-camera.txt` and `filters-flower.txt`. |
| Automated tile and export checks | 99 checks. Compared all ten 96×96 tiles against an independently cropped 256×256 source region, verified the shared Adjust grade on Original and Noir tiles, and decoded every look exported at 50% and 100%. The largest mean absolute difference from preview was 3.71 8-bit RGB levels, including three different chart clips trimmed to 1.5 s each with a combined grade. Checked the color and contrast directions, Original and 0% passthrough, and copied AAC packet payloads. Log `filters-engine.txt`. |
| Native-picker export verification | 5 checks on the 9.029 s chart join. At 1.1, 4.1, and 7.1 s, the decoded sections differed from their corresponding previews by mean 2.01, 1.83, and 1.81 8-bit RGB levels. All 426 AAC packet payloads matched the three originals in order. Log `filters-project-output.txt`. |
| Existing Adjust regression check | 26 foreground checks passed for held input, Space blocking, manual resume, snap, undo, and cancellation on Adjust. Log `filters-adjust-regression.txt`. |
| Existing Space shortcut checks | 45 foreground checks passed across tabs, focused controls, trim endpoints, and the Save modal. The keyboard harness needed an initial native click to receive key events on this desktop. The first attempt stopped at the same focus check on both the pre-Filters baseline and the current build. Log `filters-space-after-click.txt`. |

For a manual repeat, open the chart or `Sample-Video/Natures_Fury.mkv`, start playback, enter Filters, and select Vivid. Compare the ten tiles on the resulting paused image. Resume with Space, press the intensity ruler, and move less than a tick before releasing. Undo and redo, set the strength to zero, and confirm the same image as Original. Seek to a different frame, append another clip, and confirm the project selection is retained. Save with a nonzero strength and check the inline video conversion and audio copy plan.

The local foreground harness supports `--filters --chart-resume --foreground`, `--filters --real-mkv --foreground`, and `--filters --real-mp4 --foreground`. Build it from `obj/PreviewVerification/Verification.csproj` as above, stage the existing helpers beside it, and check the copied app DLL against Release. Run `dotnet run --project obj/AdjustVerification/AdjustVerification.csproj -c Release -- --filters` for the matrix or use `--filters-join-output` to check the most recent foreground chart export.

At this milestone, Filter preview used sampled FFmpeg frames. The current native presentation and capture paths are described below. HDR, added Filters coverage in MP4/MOV exports, and sustained 4K performance were not verified in this pass.

## Filters playback and paused-frame refresh

Release build `dotnet build REViceEditor.csproj -c Release --no-restore` passed with **0 warnings and 0 errors**.

- Opening Filters previously requested a separate FFmpeg preview even at Original. Its input seek selected the next decoded frame for between-frame positions. The 6 fps fixture at 1.630 s returned 1.666667 s under FFmpeg, and the native playhead never moved. The tab now keeps the existing video surface and captures that paused presentation for thumbnails.
- The former preview cleared its overlay when Play/Pause changed mode and discarded playback samples once they aged past the native clock tolerance. The native unfiltered surface showed through. The baseline exposed it in 3 of 18 observations on the MP4 and 15 of 18 on `Natures_Fury.mkv`. Both baselines retained the previous tile throughout the playback observations and initially had no filtered overlay after pausing.
- The WPF effect applies each look to the composed preview surface after any Adjust processing. The same effect and intensity stay active during Play and Pause. The WPF player still owns native decoding, audio, timing, and seeking. The look uses the shared preset coefficients in `Export/FilterLooks.cs`. Export continues to apply the look after Adjust from the original source with FFmpeg. Its encoded-YUV rounding and the preview's BT.709 RGB conversion can produce small pixel differences.
- Each paused thumbnail request captures one 96×96 center crop of the video or the completed Adjust surface before the selected look is applied. Original uses that capture directly. One background FFmpeg batch applies the nine full-strength looks to the same captured pixels. A short capture delay lets the paused presentation settle and coalesces rapid seeks. A seek, resume, clip change, or leaving Filters invalidates the request. Only the latest request can publish tiles.

The pixel shader bytecode is an 852-byte WPF resource. Its source is `Controls/FilterPreview.hlsl`. Run `& .\tools\BuildFilterShader.ps1` from the root to regenerate it with Windows `d3dcompiler_47.dll`. The app uses the compiled resource at runtime. No additional runtime helper ships with the app. Adjust playback retains the existing sampled preview path.

### Antigravity binding

`MainWindow.IsFilterThumbnailsLoading` is a public read-only Boolean dependency property. Bind the thumbnail waiting UI to `{Binding IsFilterThumbnailsLoading, RelativeSource={RelativeSource AncestorType=Window}}` inside the editor window. It is true during playback, while the paused frame settles, and while the current batch is pending. It becomes false when the current batch completes or fails. Old tiles are cleared on invalidation. An obsolete batch cannot publish tiles or clear the newer request's waiting state.

The reproduction and retest logs are under `obj/AdjustVerification/`. `filter-playback-baseline.txt` and `filter-playback-mkv-baseline.txt` record the old behavior. The STA harness builds from `obj/PreviewVerification/Verification.csproj` as described above. Run `--filter-playback --foreground` with the 6 fps H.264/AAC `filter-frame-clock.mp4` fixture, or add `--real-mkv` for `Sample-Video/Natures_Fury.mkv`. Both append the existing local `flower.mp4` fixture to cover a playing clip transition.

## Filters thumbnail loading animation

Files changed: `Themes/Controls.xaml`, `MainWindow.Filters.cs`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- Added one reusable `Control.FilterLoadingOverlay` style in `Themes/Controls.xaml` inside `RadioButton.FilterSquare` (above the thumbnail `ContentPresenter` inside the inner `CornerRadius="6"` clip border, and below the `SelectedOutline` overlay so the selection outline remains crisp in both dark and light themes).
- Three centered horizontal dots (`Ellipse`, `Fill="#FFFFFF"`, subtle dark stroke) sit on a `#66000000` rounded scrim (`CornerRadius="6"`) so dots stay readable over both bright and dark images. The overlay is `IsHitTestVisible="False"` and causes no layout shift (`62×62` tiles unchanged).
- Bound `Visibility` directly to `{Binding IsFilterThumbnailsLoading, RelativeSource={RelativeSource AncestorType=Window}}` via `DataTrigger`. A `Trigger` on `IsVisible="True"` starts the looping left-to-right `PulseStoryboard` (`1.05 s`, staggered `0.00 / 0.18 / 0.36 s` `SineEase` scale + opacity pulses) and calls `StopStoryboard` in `ExitActions` when loading finishes, fails, or Filters is hidden.
- Updated `InvalidateFilterTiles(bool clearImages = false)` / `ClearPublishedFilterTiles(bool clearImages = false)` in `MainWindow.Filters.cs` so refreshing during playback, pause, seek, or Adjust changes keeps the last available thumbnail visible underneath while waiting; `ResetProjectFilters()` passes `clearImages: true` so cleared/replaced projects drop old thumbnails.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF visual & real playback lifecycle harness (Release `REViceEditor.dll`, `DispatcherSynchronizationContext`, bundled `ffmpeg.exe`/`ffprobe.exe`):
  - **Passed (visual, dark & light themes + 3× zoom):** `dots_dark_loading.png`, `dots_light_loading.png`, `dots_dark_ready.png`, and `zoom_dots_dark_loading.png` confirm all 10 tiles (including `Original`) display the 3 pulsing dots inside `CornerRadius="6"`, previous thumbnails stay visible underneath, selection outlines remain crisp, `IsHitTestVisible == false`, and tile bounds stay `62×62`.
  - **Passed (real `obj/PlaybackFixtures/test-720p.mp4` lifecycle):** Initial paused batch settled (`10/10` tiles non-null, overlays `Collapsed`). During playback, `IsFilterThumbnailsLoading == true`, all 10 overlays `Visible`, and all 10 previous thumbnails stayed underneath. Immediately after pause, loading remained `true` and overlays `Visible` until the fresh batch completed, then collapsed. Rapid play → pause → play → pause settled cleanly (`10/10` tiles, overlays `Collapsed`). Switching away from Filters while playing set `IsVisible == false` on all 10 overlays (triggering `StopStoryboard`).
- **Not live-desktop-tested in this pass:** subjective smoothness of the looping animation on a physical 60/120 Hz monitor during extended playback, and forced FFmpeg failure during thumbnail generation (verified by code path: `SetFilterThumbnailsLoading(false)` collapses the overlay and leaves existing fallback visible).

| Verification | Result |
|---|---|
| Foreground paused frame, playback, and tiles | 36 checks each on the MP4 and MKV. Opening Filters changed zero of 36 sampled desktop pixels on each clip and preserved the playhead. The look stayed visible through two play/pause cycles and into the appended clip. Tile captures matched the paused surface after each cycle, rapid seeks, and a clip switch. The edited playhead tracked the same native media clock. Logs `filter-playback-final.txt` and `filter-playback-mkv-final.txt`. |
| Native look appearance | 19 foreground checks. Original and all nine looks were distinct on the chart. The largest mean absolute shader-to-FFmpeg tile difference was 1.165 8-bit RGB levels. Log `filter-playback-looks.txt`. |
| Waiting state and failure | A WPF binding observed the waiting state during both play/pause and seek tests. Seven more checks used a harness copy without FFmpeg. Waiting cleared after the thumbnail failure, no old tiles appeared, and the native look remained available. Log `filter-playback-failure.txt`. |
| Shortcut and Adjust regressions | 45 Space shortcut checks and 26 paused Adjust interaction checks passed in the foreground. Logs `filter-playback-space.txt` and `filter-playback-adjust.txt`. |
| Export regression | 99 automated checks passed for the FFmpeg look definitions, the neutral passthrough path, compatible audio preservation, and a combined Adjust and Filters join. The greatest mean RGB difference between the cached preview reference and decoded exports was 3.71 levels. Log `filter-playback-export-regression.txt`. |

Playback timing checks compared the edit clock with the native media clock. They did not measure end-to-end lip sync. HDR rendering and sustained 4K playback were outside this pass.

## Empty timeline and first open

`MainWindow.HasTimelineClips` and `MainWindow.IsInitialVideoLoading` are read-only Boolean dependency properties. Bind them from the editor window, for example `{Binding IsInitialVideoLoading, RelativeSource={RelativeSource AncestorType=Window}}`.

- `HasTimelineClips` becomes true when a ready clip is installed. When the last clip leaves the timeline, the app selects Video immediately and invalidates any pending tab transition. Disabled tabs are also guarded in selection handlers and the programmatic panel entry point.
- `IsInitialVideoLoading` becomes true when a picked or dropped file starts opening into an empty timeline. It stays true through decoder fallback and clears on success, failure, or explicit cancellation. Escape cancels the pending first open. Dismissing the picker leaves the current request alone. A newer valid request inherits the waiting state without a false pulse, and existing candidate and fallback identity checks reject older callbacks.

Release built with zero warnings and errors using `dotnet build REViceEditor.csproj -c Release --no-restore`. The local STA harness passed 24 foreground checks with `--empty-timeline --foreground`. It covered startup, blocked mouse and keyboard tab selection, programmatic tab selection, raised clip-control commands, native picker cancellation, corrupt MP4 failure, and successful first open of `flower.mp4`. It also cleared the timeline from Filters, cleared it during a tab transition, undid Clear, removed the final clip from Audio, injected callbacks from a superseded candidate, and canceled an in-flight open through `ClearTimeline`. A native landing click opened the picker and a simulated WPF file drop exercised the drop handler. The harness observed the loading property transitions directly. Results are recorded in `obj/AdjustVerification/empty-timeline.txt`.

### Empty unavailable cursors, initial-load dots, and bouncing animation

Files changed: `Themes/Controls.xaml`, `MainWindow.xaml`, and `HANDOFF.md`. No new NuGet packages or third-party dependencies were added.

Implemented:
- **Unavailable cursor on empty timeline:** Added hit-testable `Border.DisabledCursorHost` (`Background="Transparent"`, `DataTrigger` on `HasTimelineClips == False` setting `Cursor="No"`) wrapping `TabAudio`, `TabAdjust`, `TabFilters`, `TabCrop`, `PlayPauseButton`, `ZoomOutButton`, `ZoomInButton`, `AddVideoButton`, and `RemoveVideoButton` without altering visuals or enabled states. Normal cursors return automatically when `HasTimelineClips == true`.
- **Single shared bouncing three-dot loader:** Refactored `Control.FilterLoadingOverlay` onto a shared `Control.LoadingDotsBase` style using only `ScaleTransform`, `TranslateTransform` (`Y: 0 → -5 → 0`), and `Opacity` (`0.45 → 1.0 → 0.45`) in a seamless `1.10 s` left-to-right staggered wave (`0.00 / 0.16 / 0.32 s`, `CubicEase EaseOut` up, `SineEase EaseInOut` down). `BeginBounce` starts on `IsVisible == True` and `StopStoryboard` stops it immediately when hidden.
- **Initial-load indicators:** Added `Control.InitialLoadingOverlay` (`BasedOn="{StaticResource Control.LoadingDotsBase}"`, `Background="Transparent"`, theme-aware `Foreground="{DynamicResource Brush.TextPrimary}"`, bound to `IsInitialVideoLoading`) centered inside both `EmptyStateLayer` and `EmptyTimelineLayer`. Existing placeholder content uses `Visibility="Hidden"` (not `Collapsed`) while loading so both areas keep identical dimensions; both loaders disappear when loading succeeds, fails, or is canceled.

Checks actually run:
- `dotnet build REViceEditor.csproj -c Release --no-restore` — **Passed** (`0 Warning(s)`, `0 Error(s)`).
- Offscreen STA WPF visual & real open harness (Release `REViceEditor.dll`, `DispatcherSynchronizationContext`, bundled `ffmpeg.exe`/`ffprobe.exe`):
  - **Passed (empty cursors):** All 9 cursor hosts report `Cursor == Cursors.No` with non-null `Transparent` backgrounds and disabled inner controls when `HasTimelineClips == false`; all 9 revert to normal cursors and enabled controls after `test-720p.mp4` opens.
  - **Passed (initial loading indicators, dark & light themes):** `bounce_init_dark.png` and `bounce_init_light.png` confirm centered white/black bouncing dots in both `EmptyStateLayer` and `EmptyTimelineLayer`, zero dimension shift (`< 0.5 px`), and clean collapse on idle, real `corrupt.mkv` failure, and real `test-720p.mp4` success.
  - **Passed (Filters bounce, dark & light themes):** `bounce_filters_dark.png` and `bounce_filters_light.png` confirm the updated bouncing wave inside the rounded tile bounds with selection outlines visible; hiding Filters sets `IsVisible == false` on all 10 overlays (stopping the storyboard).
- **Not live-desktop-tested in this pass:** physical mouse hover cursor rendering on Windows desktop and subjective 60/120 Hz bounce smoothness on a physical monitor.
## Crop editing and export

Release command `dotnet build REViceEditor.csproj -c Release --no-restore` passed with **0 warnings and 0 errors**. Crop preview uses WPF. Crop export uses the existing FFmpeg helper.

`MainWindow.Crop.cs` wires Antigravity's Transform and Aspect-ratio groups, ruler, crop overlay and Custom Values dialog. Entering Crop selects Transform. The Crop and Rotate buttons switch groups and preserve the edit. The UI follows the clip in the preview. Each `TimelineClip` stores an immutable `CropState` containing the rectangle, aspect-ratio choice, and three transform values. Undo snapshots store each clip's crop state. Adjust and Filters continue to apply project-wide.

Crop and ruler gestures pause playback and leave it paused. The aspect-ratio editor shows the full transformed canvas, with the retained rectangle visible inside the shade. The eight grips and move thumb operate in normalized display-image coordinates, accounting for uniform fit, letterboxing, and window size. Locked corner drags retain the opposite corner. Locked midpoint drags retain the opposite edge and expand or shrink symmetrically across that edge. Free unlocks the current rectangle. Original restores the full source-aspect rectangle. Each completed drag commits one undo step. Live ruler input updates the geometry effect continuously and commits the snapped value. Straighten is −45 to +45 and both perspective axes are −30 to +30.

Ratio, Inches, and Centimeters set proportions. The physical units use no assumed pixel density. Pixels requests whole dimensions within the usable image and centers the rectangle. The dialog checks proposed typing and paste and validates again before saving. Cancel, X, and Escape preserve the saved geometry. An odd-sized pixel crop retains its requested content on an even encoder canvas, with padding on the right or bottom as needed.

`Export/CropGeometry.cs` supplies shared transform parameters for preview and export. The order is Adjust, display-aspect normalization, in-plane Straighten with automatic fill, Vertical keystone, Horizontal keystone, rectangular crop, quarter turns, horizontal mirror, and the project-wide Filters look. Save reads the original source and applies each clip's geometry to its retained range. Geometry changes are disclosed as video encoding. Original Quality uses the largest retained oriented crop as the common output, fitting and padding clips when their shapes differ. Untouched compatible audio keeps its independent copy decision. Neutral geometry retains compatible video passthrough.

### Initial Crop milestone verification

The STA harness accepts `--crop-workflow --foreground` and uses the same Release assembly as the app. The console harness is `obj/CropVerification/CropVerification.csproj`. Stage the existing FFmpeg and FFprobe helpers beside the local harness binaries. Fixtures and logs are under `obj/CropVerification/`. The landscape fixture is the existing 384×256 H.264/AAC chart. The portrait fixture crops a second local chart to 144×256 and carries its original AAC track.

| Scope | Result |
|---|---|
| Foreground Windows | 134 checks passed in `foreground.txt`. Covered all 18 presets, all eight grips with native mouse input in Free and locked modes after resizing, both limits on all three rulers through the WPF ruler API, a native Straighten drag that pauses playback, all four Custom units, invalid typing and paste through WPF input handlers, Cancel/X/Escape, undo/redo, per-clip restoration, and export through the native Save picker. |
| Automated geometry and export | 63 checks passed in `engine.txt`. Covered grip anchoring, bounds and overshoot, both limits of each transform, neutral passthrough, a mixed-orientation 250×184 MKV, preview/export frame differences of 2.29 and 3.26 mean RGB levels at 1.10 and 4.10 s, and compatible AAC payloads in source order. A second join used only two 1.6 s retained ranges and preserved their compatible AAC payloads. A 193×121 Pixels crop used a 194×122 encoder canvas. |
| Foreground export frame comparison | The native-picker export used a 358×256 common canvas. The actual UI preview captures and decoded output sections at 1.10 and 4.10 s measured 55.13 dB and 52.54 dB RGB PSNR after matching size and isolating the portrait content from its padding. See `foreground-comparison.txt`. |
| Foreground regressions | 24 empty-timeline, 26 paused Adjust, and 36 Filter playback checks passed. See `empty-regression.txt`, `adjust-regression.txt`, and `filter-regression.txt`. |

### Crop playback and perspective correction

The baseline Windows run reproduced the flash in both directions. `RefreshAdjustedPreview` used FFmpeg snapshots for geometry and dropped the snapshot whenever playback changed between running and paused, briefly exposing the native video. See `obj/CropVerification/playback-baseline.txt` (6 checks).

`UpdateCropPreviewEffect` now applies geometry to `PreviewMediaHost`, which contains both the live native video and the existing Adjust overlay. The outer `PreviewFilterHost` applies Filters afterward. The same surface renders Crop while playing and paused, with the native media clock and audio. On a clip switch the effect uses the new clip's saved geometry. Crop ruler moves change shader parameters and reuse the displayed frame. They require no FFmpeg preview job or re-encode. Filter tiles capture that same surface below the project-wide look.

In the aspect-ratio editor, Play switches from the full guide canvas to the retained picture. Pause keeps that framing. Press an aspect preset again, or switch to Rotate and back to Crop, to reopen the guides. Vertical positive tilts the picture to face up and negative tilts down. Horizontal positive tilts it to face left and negative tilts right. `CropGeometry` shares the inverse source quadrilaterals between the WPF shader and FFmpeg export. Zero is neutral and Straighten retains its direction.

`Controls/CropPreview.ps` is a 560-byte embedded WPF shader. To rebuild it, run `powershell -NoProfile -ExecutionPolicy Bypass -File tools/BuildFilterShader.ps1 -Shader CropPreview`. There is no new runtime dependency. Existing Adjust playback still uses its sampled preview when nonzero. Perspective is a two-axis keystone correction on a fixed display canvas. The SDR export limitations still apply.

#### Crop playback verification

- **Release build.** `dotnet build REViceEditor.csproj -c Release --no-restore` passed with 0 warnings and 0 errors.
- **Foreground Windows.** 76 checks passed in `final--crop-playback.txt`. Covered live frame changes on the 6 fps H.264/AAC clip, both signs of each geometry tool, Square and 9:16 through Play, Pause and seek, and a Square landscape clip joined to a 2:1 crop of a portrait clip with separate transform values. Verified visible frames across the join and tab switch, Filters tiles from the cropped picture, the live look above geometry, paused Adjust under geometry, and the MKV export through the Windows Save picker.
- **Automated export.** All 19 comparisons in `playback-comparison.txt` passed. The four signed perspective renders had the expected rail widths or heights. The rail bounds in paused WPF and exported frames at 0.65 s differed by 1–3 px on the 384×256 grid. The joined MKV decoded across the cut, had a 256×256 canvas and lasted 6.029 s. The UI and exported pictures at 1.10 s and 4.10 s, after matching the active image bounds and scale, differed by 3.42 and 5.45 mean RGB levels out of 255. The joined AAC packet payloads matched the two source tracks in order. Audio and video packet timestamps at the join were 3.008 and 3.021 s. Audible sync was not independently measured.
- **Regressions.** The existing Crop workflow passed 134 checks in `final--crop-workflow.txt`. The linked geometry/export harness passed 63 checks in `playback-engine.txt`, including neutral passthrough and AAC retention. The foreground Filters playback and paused Adjust harness modes passed 36 and 27 checks, respectively.

From the project root, build the local STA harness with `dotnet build obj/PreviewVerification/Verification.csproj -c Release --no-restore -o obj/CropVerification/ui-bin`. Copy `tools/PreviewCompatibility/ffmpeg.exe` and `ffprobe.exe` into `obj/CropVerification/ui-bin`. Run `dotnet obj/CropVerification/ui-bin/Verification.dll --crop-playback --foreground`, then `dotnet build obj/CropVerification/CropVerification.csproj -c Release --no-restore` and `dotnet obj/CropVerification/bin/Release/net8.0-windows/CropVerification.dll --playback-compare`. The console harness also needs the helpers beside it. Fixtures and logs are local and ignored by Git.

`asymmetric-grid.mp4` is a 384×256 H.264 clip at 24 fps with paired red horizontal rails, paired green vertical rails, a cyan upper-left marker and AAC copied from the existing chart. `playback-portrait.mp4` is the existing portrait chart resized to 360×640 and encoded as H.264 Main with its AAC copied. The older 144×256 portrait fixture produced black native WPF video on this machine even with geometry neutral. The 360×640 fixture rendered in the same player. Long-GOP 4K responsiveness, anamorphic or rotated phone sources, and other decoder-specific limits remain unverified.
