# REVice Editor

REVice Editor is a lightweight Windows video editor for trimming, joining, and fine-tuning clips, designed as a Windows equivalent to the built-in video editor in Apple Photos.

## Open and edit videos

- **Open a video** with the file picker, click the empty preview to browse, or drop a video onto it. Use **Add Video** to append clips one at a time through the picker or drop area. After [registering Open with](#add-to-file-explorers-open-with-menu), you can also open a video from File Explorer in its own REVice window.
- **Edit the timeline.** Select or remove clips, drag either trim handle, and play the retained ranges in sequence. Filmstrip thumbnails help you find a moment. Click or drag to scrub, zoom and pan the timeline, or step to the previous or next frame. Undo and redo edit changes. **Cancel** asks before discarding a populated timeline.
- **Set playback speed per clip.** Use the timeline speed control or choose **Change Video Speed** from the timeline context menu for presets and custom speeds from 0.1× to 8×. Playback and export use the edited speed.

## Fine-tune picture and sound

| Tool | Scope | What you can change |
| --- | --- | --- |
| Audio | Whole project | Volume from 0% to 100%, mute, and **Same as source**, **Stereo**, or **Mono** channel modes. Applies to preview and export. |
| Adjust | Whole project | Exposure, Highlights, Shadows, Contrast, Brightness, Black Point, Saturation, Vibrance, Warmth, Tint, Sharpness, Definition, Noise Reduction, and Vignette. |
| Filters | Whole project | **Original** plus Vivid and Dramatic looks in standard, warm, and cool variants, and Mono, Silvertone, and Noir. Set the selected look's intensity from 0% to 100%. |
| Crop | Per clip | Move and resize the crop with Free, Original, Square, Flat, Scope, and portrait or landscape aspect-ratio presets. Enter custom ratios or pixel dimensions, or use inches or centimeters to set proportions. Straighten, adjust vertical and horizontal perspective, mirror horizontally, or rotate in 90° steps. |

## Save and share

Choose **Done** to open **Save Video**.

- **Original Quality** copies compatible original video and audio streams where the edits, trim points, and output format allow it. REVice re-encodes streams when required by the edit or by compatibility. **Custom** lets you choose resolution, frame rate, quality, and video codec, with a compatible video copy option.
- REVice selects the output container automatically from MP4, MKV, and MOV. The save dialog shows the estimated file size and any conversion or preservation notices. Export shows progress and a remaining-time estimate, with a **Cancel** button. The export reads the original sources and leaves them intact.
- Use **Save Video Frame as Photo** to save the displayed frame as JPG or PNG. **History** keeps a list of saved videos and photos. Open an item or show it in File Explorer. Clearing the list leaves saved files on disk.

Use the three-dot menu to switch between **System**, **Light**, and **Dark** appearance. Right-click the preview, timeline, tools, or a History item for relevant actions such as trimming to the playhead, entering a custom value, resetting a tool, or revealing a saved file.

### ClipClipGO

- **Save Video → Open ClipClipGO** uses the current save settings and hands off the finished export once saving succeeds. A launch error offers **Open File Location**.
- **Three-dot menu → Convert Video Using ClipClipGo** hands off the selected clip's original file directly, even in a multi-clip timeline.
- Both actions use the `--convert` launch option with the file path. Automatic import requires a ClipClipGO build that handles that option. Version 2.2.0 was observed opening with an empty Converter.
- If ClipClipGO is missing, both actions open its Releases page before any destination picker or export starts. [ClipClipGO Releases](https://github.com/Gryymme/Clip-Clip-Go/releases)

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Space` | Play or pause |
| `,` / `.` | Previous or next frame |
| `←` / `→` | Select the previous or next clip in the Video tab |
| `Ctrl+Z` | Undo |
| `Ctrl+Y` or `Ctrl+Shift+Z` | Redo |
| `Esc` | Dismiss a menu or confirmation, or cancel an in-progress first open. Use the export progress dialog's **Cancel** button to stop an export. |

## Install and run

To get started from this repository, build from source using the steps below. If you already have a built copy, keep its files together and run `REViceEditor.exe` on Windows with the matching-architecture **.NET 8 Desktop Runtime** installed. The app has been verified on Windows 11 x64. [.NET 8 downloads](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)

### Media support and helpers

REVice opens local **MP4**, **MKV**, and **MOV** files. The extension identifies the container. Playback also depends on the video and audio codecs inside it and the decoders available in Windows. H.264 with AAC is a good starting point. Formats such as HEVC, AV1, and ProRes may need a temporary H.264 preview. Preview copies are separate from the source footage.

Some joins are blocked when the clips have different numbers or kinds of tracks. HDR footage can be copied when compatible, but edits that require HDR re-encoding or tone mapping can block export.

For video export and the full editing workflow, get `ffmpeg.exe` and `ffprobe.exe` from a Windows FFmpeg build. FFmpeg provides compatibility previews, Adjust processing, and converted audio and speed previews. FFprobe supplies media information and frame timestamps for exact stepping. Save Video requires both. Place them next to `REViceEditor.exe`, or in `tools\PreviewCompatibility\` before building so the project copies them into the build output. The helpers are supplied separately from the repository and the standard publish output. [FFmpeg downloads](https://ffmpeg.org/download.html#build-windows)

### Build from source

Install the **.NET 8 SDK** on Windows, then run these PowerShell commands from the repository root. The main WPF project has no third-party NuGet dependencies.

```powershell
dotnet restore .\REViceEditor.csproj
dotnet build .\REViceEditor.csproj -c Release --no-restore
dotnet run --project .\REViceEditor.csproj -c Release --no-build
```

The executable is at `bin\Release\net8.0-windows\REViceEditor.exe`. The build includes the Manrope font and copies its [SIL Open Font License](Assets/Fonts/OFL.txt). For a separate folder you can copy to another PC, publish after the Release build and add the media helpers to that folder.

```powershell
dotnet publish .\REViceEditor.csproj -c Release --no-build --no-restore -o .\obj\Publish
```

### Add to File Explorer's Open with menu

After building, run the [per-user registration script](tools/Register-OpenWith.ps1) from the repository root.

```powershell
.\tools\Register-OpenWith.ps1
```

Right-click an MP4, MKV, or MOV in Explorer and choose REVice from **Open with**. The script leaves your default video apps unchanged. For a relocated or published build, pass `-EditorPath 'C:\path\to\REViceEditor.exe'`. To remove the registration, run `.\tools\Register-OpenWith.ps1 -Remove`.

See [HANDOFF.md](HANDOFF.md) for the implementation map, compatibility details, and verification results.
