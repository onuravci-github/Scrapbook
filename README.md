<img src="Assets/Scrapbook-512.png" width="128" alt="Scrapbook icon">

# Scrapbook

**English** · [Türkçe](README.tr.md)

Scrapbook is an infinite-canvas notebook for Windows. Pin notes, lists, photos, voice
recordings, links, files and drawings anywhere on a page, keep a daily diary, and get
reminders from the tray — all stored locally in a single folder you own.

![Scrapbook board](docs/en-board.png)

## Features

- **Infinite canvas:** notes, checklists, headings, photos (polaroid, tape, plain), voice notes, videos, files, link cards with previews, freehand drawing and arrows, areas that group cards.
- **Writing on the page:** press W (or the first button) and write line by line, straight on the ruled lines, without a card; with headings, lists, colors and as many pages of text as you like.
- **Sections and pages** in a leather-cover sidebar; drag to reorder, move pages between sections.
- **Daily diary** with a calendar and a mood for every day.
- **Reminders** (once, daily, weekdays, weekly, monthly) that ring from the tray even when the window is closed.
- **Search** across everything (Ctrl+F), starred cards, recently changed, trash with restore.
- **Themes and backgrounds:** six notebook themes, solid papers, animated and textured backgrounds, lined/grid/dotted patterns.
- **Link preview panel** (Microsoft Edge WebView2) — it is fully shut down when you close it, so it uses no memory afterwards.
- Undo/redo per page, automatic daily backups, export a page as PNG.
- **Optional encryption** of the notebook and its media, and **encrypted backups** to a folder or Google Drive (see below).
- English and Turkish interface (Settings → Language).

![Look panel](docs/en-look.png)

## System requirements

- Windows 10 or 11, 64-bit
- .NET 10 Desktop Runtime (the installer downloads it from Microsoft if it is missing)
- Microsoft Edge WebView2 Runtime for link previews (already part of Windows 11 and up-to-date Windows 10)

Measured memory use (working set, Windows 10, sample notebook):

| State | RAM |
|---|---|
| Running in the tray (window closed) | ~15 MB |
| Window open, idle | ~160 MB |
| Busy (page with 400 cards) | ~250–300 MB |
| Link preview open | +~290 MB in WebView2 processes, released when the preview closes |

## Installation

1. Download `Scrapbook-0.0.5-Setup.exe` from the Releases page and run it. No administrator rights are needed; it installs to `%LOCALAPPDATA%\Programs\Creaps\Scrapbook` and adds a Start menu shortcut (and a desktop shortcut, unless you untick it).
2. The installer is not code-signed, so Windows SmartScreen may say *"Windows protected your PC"*. Click **More info → Run anyway**.
3. Uninstall from *Settings → Apps*. Your notebook is never deleted; settings and cache are removed only if you tick *Also delete my settings and data*.

## Updates

Scrapbook checks GitHub Releases for a new version once a day (you can turn this off in Settings, and *Check for updates* checks right away).
When a new version is out, a small notification shows what's new, with **Update**, **Later** and **Skip this version**.
**Update** downloads the new Setup, verifies its SHA-256, installs it and reopens Scrapbook; your notebook and settings stay as they are.
The check sends only the request itself (no IDs, no usage data).

<img src="docs/en-update.png" width="470" alt="Update notification">

## Scrapbook on a Mac

- Download `Scrapbook-<version>-Mac-arm64.dmg` (Apple Silicon: M1 and later) or `Scrapbook-<version>-Mac-x64.dmg` (Intel) from the Releases page,
  open it and drag Scrapbook to Applications. Needs macOS 14 or later; nothing else has to be installed.
- Scrapbook has no paid Apple certificate yet, so macOS stops it the first time: choose **Done**, then
  **System Settings → Privacy & Security → Open Anyway**. macOS may ask again after an update.
- The notebook is the same on both systems: copy the `Scrapbook` folder from your Documents, or restore a backup, and go on there.
  Typefaces differ a little, because the handwriting fonts belong to each system.
- Shortcuts use ⌘ instead of Ctrl (⌘/ shows them all). With *Keep running in background* on, closing the window leaves
  Scrapbook in the menu bar, so reminders still ring.
- The link preview uses the WebKit that is part of macOS. macOS asks once before Scrapbook may use the microphone for voice notes.
  Sounds in WMA and OGG can't be played on a Mac; the files stay as they are.
- *Remember on this Mac* and the Google sign-in for Drive backups are protected by your Mac's keychain.
- Notebook: `~/Documents/Scrapbook`. Settings: `~/Library/Application Support/Creaps/Scrapbook`. Cache and logs: `~/Library/Caches/Creaps.Scrapbook`.
- The Mac version is in `Mac/` (Avalonia, .NET 10) and uses the same screen files as the Windows one; `Mac/package.sh` builds it on a Mac.

## Where your data lives

| What | Where |
|---|---|
| Notebook (your document: `notebook.json`, `media`, daily `backups`) | `Documents\Scrapbook` |
| Settings (`settings.json`) | `%APPDATA%\Creaps\Scrapbook` |
| Cache and logs (WebView2, `logs\scrapbook.log`) | `%LOCALAPPDATA%\Creaps\Scrapbook` |

Coming from the older *Defter* app? On first start Scrapbook copies `Documents\Defter` to `Documents\Scrapbook` and `%APPDATA%\Defter` to `%APPDATA%\Creaps\Scrapbook`, converting file names and ids to the new ones. The old folders are left untouched.
"Start with Windows" adds `Creaps.Scrapbook` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`; turning it off (or uninstalling) removes it.

## Encryption and backups

Settings → *Encryption and backup*.

- **Encrypt notebook (optional):** the notebook and every photo, recording and file in it are encrypted on disk with
  AES-256-GCM. Your password goes through PBKDF2-SHA256 (600 000 iterations, random salt) and unlocks a random data key,
  so changing the password is instant. Scrapbook asks for the password when it starts; *Remember on this PC* keeps the
  key protected by Windows (DPAPI, your user account only).
- **Recovery code:** shown once when you turn encryption on. If you forget your password, it is the only way in —
  write it down. Turning encryption on or off converts the files one by one (encrypt, verify, replace); if it is
  interrupted, nothing is lost and it continues the next time.
- **Backups** are single `.scrapbook-backup` files, **always encrypted** (with the notebook password, or with a separate
  backup password when the notebook itself is not encrypted). Photos are scaled down to 2560 px; videos are left out
  unless you include them. Destinations: a folder of your choice and/or **Google Drive**. Automatic ("Regular", on by
  default): on open, on close and every 10 minutes (or 30 min / 1 hour), only when something changed. Kept: the last
  10, one per day for 14 days and one per week for 8 weeks. *Restore* saves a copy of the current notebook first.
- **Google Drive:** you sign in with Google in your browser. Scrapbook asks only for the `drive.file` permission, so it
  can see only the files it created itself (its "Creaps Scrapbook" folder), nothing else in your Drive. The sign-in is
  kept protected by Windows; *Disconnect* revokes it. Your backups are encrypted before they leave your PC.
- [Privacy policy](https://onuravci-github.github.io/privacy.html)

## Building from source

Requirements: .NET 10 SDK; for the installer, `creaps-pack.exe` from the [Creaps Installer](https://github.com/onuravci-github/CreapsInstaller) (`..\CreapsInstaller\Dist\creaps-pack.exe`, or set `CREAPS_PACK`).

- `Build.cmd` — double-click to build. Output: `App\Scrapbook.exe`, log: `build.log`. Works even while the app is running.
- `Package.cmd` — builds a release and creates `Dist\Scrapbook-0.0.5-Setup.exe` and its `.sha256` (log: `package.log`). The installer settings are in `Installer\manifest.json`.

Or from a terminal: `dotnet publish Scrapbook.csproj -c Release -o App`.

**Google Drive backup in your own build.** The OAuth client is never in the repository. At build time
`GoogleClient.targets` reads a Google "Desktop app" client file from the `CREAPS_GOOGLE_OAUTH` environment variable
(full path) or from `..\_Brand\client_secret_*.json`, and embeds it into the build (a generated file under `obj\`).
Without one, the app builds fine and the Google Drive option is simply hidden. To make your own client:
1. In the [Google Cloud console](https://console.cloud.google.com/), create a project and enable the **Google Drive API**.
2. Configure the OAuth consent screen and add the scope `https://www.googleapis.com/auth/drive.file`.
3. Create credentials → *OAuth client ID* → application type **Desktop app**, download the JSON.
4. Set `CREAPS_GOOGLE_OAUTH` to that file's path and build. Never commit the file (`.gitignore` and the
   `.githooks/pre-commit` check refuse it; enable the hook with `git config core.hooksPath .githooks`).
UI texts are in `Localization\Strings.en.txt` and `Strings.tr.txt`.

## Third-party components

- [NAudio](https://github.com/naudio/NAudio) — MIT License
- [Emoji.Wpf](https://github.com/samhocevar/emoji.wpf) — WTFPL (includes Typography, MIT)
- [Microsoft Edge WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) — Microsoft BSD-style license
- .NET — MIT License

The Mac version contains, instead of the first three:

- .NET runtime — MIT License
- [Avalonia](https://github.com/AvaloniaUI/Avalonia), with Avalonia.Controls.WebView — MIT License
- [SkiaSharp and HarfBuzzSharp](https://github.com/mono/SkiaSharp) — MIT License
- [Inter](https://github.com/rsms/inter), the interface font — SIL Open Font License 1.1

## License

Copyright © 2026 Onur AVCI (Creaps). All rights reserved. See [LICENSE](LICENSE) — please ask for permission before using it.
