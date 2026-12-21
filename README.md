# REVice Editor (UI-Only First Version)

Lightweight native Windows WPF/XAML video editor shell with a flat, floating-panel design, live Windows Dark/Light system theme support, and bundled **Manrope** typography (SIL Open Font License).

This build is **UI-only** using local sample data. Media playback, seeking, actual trimming, file opening, and saving/export are left unwired for Codex.

## Prerequisites

- **OS:** Windows 10/11
- **SDK:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`net8.0-windows`)
  - Installed machine-wide via `winget install --id Microsoft.DotNet.SDK.8 --exact` (outside the project folder).
- **External UI packages:** None (zero third-party NuGet dependencies).
- **Bundled font:** `Assets/Fonts/Manrope-*.ttf` (Regular, Medium, SemiBold, Bold) + `Assets/Fonts/OFL.txt` (SIL Open Font License), embedded locally so the project transfers offline.

## Run & Preview States

```powershell
dotnet build

# Follow Windows system app theme (populated sample)
dotnet run --no-build

# Explicit theme previews for review
dotnet run --no-build -- --theme=dark
dotnet run --no-build -- --theme=light

# Empty state
dotnet run --no-build -- --empty
```

## UI Features Included

- **Floating top action pills (no full-width bar):** Text-only `Open video` (top-left), red `Cancel` and yellow `Done` (top-right).
- **Floating rounded bottom panel:** Sits above the bottom edge with visible side and bottom margins and internal padding.
- **Segmented editing menu:** Pill-shaped menu centered above the timeline with `Video`, `Audio`, `Adjust`, `Filters`, and `Crop` (icon left of label, `Video` selected by default) and a single rounded selection indicator that slides smoothly across full-width clickable segments.
- **Timeline & independent controls:**
  - Gray `Play/Pause` button immediately left of the timeline.
  - Draggable playhead scrubber (`PlayheadSlider`) with an elevated top cap above the filmstrip so it stays grabbable even when aligned with a trim handle.
  - Small floating timestamp bubble above the playhead **shown only while dragging** and hidden immediately on drag end or cancel (`Escape` / lost capture).
  - Left and right trim handles starting at the first (`0.0`) and last (`1.0`) points, independently draggable, clamped within bounds, non-crossing.
  - Both handles and trim outline stay **gray** when the full range is selected, turn **yellow** as soon as either handle moves away from its endpoint, and return to **gray** when both return to their original endpoints.
- **System theme support:** Automatically follows `AppsUseLightTheme` (`#000000` background / `#161618` panel in Dark mode; `#FFFFFF` background / `#F2F2F7` panel in Light mode) and updates live on `SystemEvents.UserPreferenceChanged`.

## Codex Handoff — Attachment Points

| Feature | Control / Property |
|---|---|
| Open video / Cancel / Done | `OpenVideoButton`, `CancelButton`, `DoneButton` |
| Active editing section | `SelectedSection`, `TabVideo`–`TabCrop` |
| Preview surface | `PopulatedPreviewLayer`, `PreviewMediaHost` (replace `SamplePreviewImage`, keeping `Stretch="Uniform"`) |
| Empty state | `EmptyStateLayer`, `EmptyTimelineLayer` |
| Play / Pause | `PlayPauseButton` |
| Playhead scrubber | `PlayheadSlider` (`Minimum="0"`, `Maximum` = duration seconds, `Value` `TwoWay` = position seconds) |
| Trim range | `TrimStartRatio`, `TrimEndRatio`, `SetTrimRange(start, end)`, `TrimStartHandle`, `TrimEndHandle` |
| Filmstrip | `FilmstripThumbnails` (replace static sample images with generated thumbnails) |
