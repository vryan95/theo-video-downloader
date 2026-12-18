# Theo – Video Downloader

A simple, senior-friendly desktop app for downloading online videos (or just their audio), built with
[Avalonia](https://avaloniaui.net) on .NET and powered by [yt-dlp](https://github.com/yt-dlp/yt-dlp).
Runs on Windows, macOS and Linux. Available in English and Dutch.

**Three steps:** paste the link → choose *Video* or *Audio only* → press **Download**.
When it's done: **Play** or **Open folder**.

A sidebar on the left opens the other screens:

- **Download**: the three steps above. While something is downloading, the button becomes
  *Add to waiting list*, so more links can be queued.
- **Waiting list**: what is downloading now, and what is waiting (each can be removed).
  The menu item shows how many are waiting.
- **Help**: how to copy a link, step by step
- **History**: the last 50 downloads, kept between sessions, with Play / Open folder / Download again.
- **Settings**

Progress of the current download stays visible on every screen (bottom of the sidebar).

## Features

- Large text and buttons, high contrast, plain-language status ("About 1 minute left").
  Text size can be increased further in Settings.
- Copied a link? It's filled in automatically when the app gets focus.
- **Help: "How do I copy a link?"**, in the sidebar, next to the link box, and as a tip on first start.
  It asks where the video is (website / YouTube / email or message) and then shows one step per screen,
  each with a simple drawing. While the help is open, the app checks what was copied each time you switch
  back: "It worked!" plus a **Use this link** button, or a gentle "not a link yet".
- Links can also be dragged onto the window.
- **Notifications:** when a download finishes while you're in another program, a system notification appears.
  Clicking it opens the file manager with the file selected. Windows 10/11 (toast) and Linux
  (freedesktop notifications; file selection via `org.freedesktop.FileManager1`). Not yet on macOS.
  Can be switched off in Settings.
- Friendly error messages, with technical details available for helpers.
- **Auto-updates**
  - *yt-dlp* is downloaded and updated from its latest GitHub release on each start.
  - *The app itself* updates from this repository's latest GitHub release (via [Velopack](https://velopack.io)).
    Updates download quietly and install when the app is closed, so nobody gets interrupted.
- Helper programs are installed automatically when they're missing: **ffmpeg** on Windows (for MP3 conversion and HD video)
  and **Deno** (a JavaScript runtime yt-dlp needs for YouTube) if neither Deno nor Node.js is installed.
- Videos are saved to the computer's **Videos** folder (Movies on macOS) and audio to its **Music** folder,
  where media players look first; both can be changed in Settings.
- Light and dark mode (follows the computer by default), both checked for high contrast.
- Settings (applied immediately): language, text size, appearance, video and audio folders, video quality and file type,
  audio format, subtitles, cover art, playlists, auto-update toggles, extra yt-dlp options.

Settings and helper programs are stored in the per-user app data folder
(`%LOCALAPPDATA%\VideoDownloader`, `~/Library/Application Support/VideoDownloader`, or `~/.local/share/VideoDownloader`).

## Development

Requires the .NET 11 SDK. Building on Windows (or with `-r win-x64`) targets
`net11.0-windows10.0.19041.0`, which is needed for Windows toast notifications.

```sh
dotnet run --project src/VideoDownloader
dotnet test                                   # unit + headless UI tests
RUN_INTEGRATION=1 dotnet test                 # also downloads a real video (~15 s)
RUN_DESKTOP=1 dotnet test                     # Linux: sends a real desktop notification
SCREENSHOT_DIR=/tmp/shots dotnet test         # render every screen to PNG, in each language
```

### Project layout

```
src/VideoDownloader/
  Assets/Lang/*.json      UI strings, one file per language
  Localization/           Localizer + {l:Tr Key} XAML markup extension
  Services/               ToolManager (yt-dlp/ffmpeg/deno), DownloadService, AppUpdater, settings
  ViewModels/ Views/      MVVM (CommunityToolkit.Mvvm)
tests/VideoDownloader.Tests/
```

### Adding a language

1. Copy `src/VideoDownloader/Assets/Lang/en.json` to e.g. `de.json` and translate the values.
2. Add `new("de", "Deutsch")` to `Localizer.Available`.
3. `dotnet test` checks that every language has the same keys.

## Releasing

1. On GitHub, open **Actions → Release → Run workflow**, type the version (e.g. `1.2.0`) and press **Run workflow**.
   Use a version like `1.2.0-beta.1` for a test version (marked as pre-release).
   Tick "Also build for Mac" only once Mac builds are signed. Pushing a tag (`git tag v1.2.0 && git push origin v1.2.0`)
   also works and always includes Mac.
2. The workflow runs the tests, builds all platforms at the same time, and creates a **draft** release.
3. Check the draft on the Releases page, then press **Publish release**. Installed copies only update after that.

From the command line: `gh workflow run release.yml -f version=1.2.0`.

The workflow (`.github/workflows/release.yml`) produces, per platform (win-x64, linux-x64, and optionally osx-arm64 and osx-x64):
a Setup installer / AppImage / .pkg, a portable build, and the Velopack update packages that
installed copies use for self-updating. Only installed copies auto-update; `dotnet run` builds skip it.

The update source is set by the `UpdateRepository` property in `VideoDownloader.csproj`
(CI passes the repository it runs in).

### Code signing

Releases are unsigned for now. Windows SmartScreen and macOS Gatekeeper will warn on first launch.
For senior users this is a real hurdle, so before a wide release add signing to `vpk pack`
(`--signParams` / Azure Trusted Signing on Windows; `--signAppIdentity`, `--signInstallIdentity` and `--notaryProfile` on macOS).
