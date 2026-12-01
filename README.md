# Dynamic Player

<p align="center">
  <img src="assets/logo-1024.png" width="112" alt="Dynamic Player icon">
</p>

<p align="center"><strong>A tiny Dynamic Island for Windows that follows your music.</strong></p>

<p align="center">
  <a href="dist/DynamicPlayer-v0.1.0-win-x64.zip">Download</a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#build-from-source">Build</a> ·
  <a href="#known-limitations">Known limitations</a>
</p>

![Dynamic Player banner](assets/banner.png)

Dynamic Player is a portable Windows widget that reads the current media session through SMTC (System Media Transport Controls) and shows it as a small, always-on-top dynamic island. It also controls play/pause, previous and next, and shows a track-change card with the album art.

This is the **C# WinForms** release. It is **portable**: there is **no installer and no Start Menu shortcut**. Extract the zip, double-click `DynamicPlayer.exe`, and use the island and the tray menu.

## Features

- Four states: Idle 72×24, Compact 200×32 (72×32 when the progress bar is hidden), Expanded 300×150, Track Change 236×270.
- Album art, accent color, and a live 5-band waveform driven by WASAPI loopback (with a session-peak fallback and a smooth sink to flat when playback pauses), plus elapsed / remaining time.
- Tracks without cover art show a black tile with a white speaker glyph and a white waveform.
- Horizontal track-change card with the cover flip animation.
- Expand / collapse with a fade-through-black transition and per-pixel alpha edges.
- Control page: previous / play-pause / next.
- Options: track-change card, dark-background hairline, hide the compact progress bar (cover + waveform only), start with Windows.
- Single instance; no duplicate islands.
- Portable: no installer, no Start Menu, no background service.
- Tray menu only: **Settings…** and **Exit** (double-click toggles the island).

## Screenshots

| Compact | Expanded |
| --- | --- |
| ![Compact](screenshots/compact.png) | ![Expanded](screenshots/expanded.png) |

| Track change | Settings |
| --- | --- |
| ![Track change](screenshots/trackchange.png) | ![Settings](screenshots/settings.png) |

## Quick start

1. Download `DynamicPlayer-v0.1.0-win-x64.zip` from the [dist folder](dist/DynamicPlayer-v0.1.0-win-x64.zip).
2. Extract it to a writable folder. Paths with spaces or Chinese characters are fine.
3. Double-click `DynamicPlayer.exe`. The island appears at the top of the primary screen.
4. Right-click the **black / white waveform tray icon** → **Settings…** or **Exit**.
   - If Windows hides it, click the `^` chevron in the notification area.
   - In Windows 11, pin it via **Taskbar settings → Other system tray icons**.
5. If the tray is unavailable (for example inside a restricted session), use `settings.cmd`.

### Requirements

- Windows 10 / 11, x64.
- .NET Framework 4.8 (included with current Windows 10/11).
- WebView2 is **not** required for this WinForms release.

### NetEase Cloud Music (optional)

The waveform needs no plugin: it listens to the system output, so it works with NetEase Cloud Music as-is. NetEase's native SMTC still exposes no timeline, so the elapsed / remaining labels show `--:--` and seeking stays disabled until a timeline is supplied. The community workaround is **BetterNCM + InfLink-rs**. Dynamic Player does **not** bundle, install or modify NetEase; these are third-party tools that patch the client and may break after a NetEase update. Tested locally with BetterNCMII 1.3.4 and InfLink-rs 3.4.0.

- BetterNCM: [github.com/std-microblock/BetterNCM](https://github.com/std-microblock/BetterNCM) (installer: [BetterNCM-Installer releases](https://github.com/std-microblock/BetterNCM-Installer/releases/latest))
- InfLink-rs: [github.com/apoint123/InfLink-rs](https://github.com/apoint123/InfLink-rs) (install it from the BetterNCM plugin store, or drop the `.plugin` into the plugin folder)

### Controls

- Left-click the island: expand / collapse.
- Right-click the island: preview the track-change card.
- Expanded page: previous / play-pause / next.
- Compact progress bar: display only (moves when the player exposes a duration).
- Expanded progress bar: shows elapsed / remaining time; drag to seek when the player exposes a timeline and position control. Dragging sends continuous seek requests, then a final seek and a read-back check.
- Tray: right-click for Settings / Exit; double-click to show/hide.

## Build from source

No Visual Studio and no Rust toolchain are required. The build uses the .NET Framework compiler that ships with Windows.

```bat
prototype\build-app.cmd
```

The script builds `Windows.dll` (the WinRT facade) if needed, then `DynamicPlayer.exe` with the app icon from `assets\app.ico`.

Manual command:

```bat
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set WINMD=%WINDIR%\System32\WinMetadata

%CSC% /nologo /target:library /out:prototype\Windows.dll ^
  /reference:"%FW%\System.Runtime.dll" ^
  /reference:"%WINMD%\Windows.Foundation.winmd" ^
  /reference:"%WINMD%\Windows.Storage.winmd" ^
  prototype\WindowsFacade.cs

%CSC% /nologo /target:winexe /out:prototype\DynamicPlayer.exe ^
  /reference:"%FW%\System.dll" ^
  /reference:"%FW%\System.Core.dll" ^
  /reference:"%FW%\System.Drawing.dll" ^
  /reference:"%FW%\System.Windows.Forms.dll" ^
  /reference:"%FW%\System.Runtime.dll" ^
  /reference:"%FW%\System.Runtime.WindowsRuntime.dll" ^
  /reference:prototype\Windows.dll ^
  /reference:"%WINMD%\Windows.Foundation.winmd" ^
  /reference:"%WINMD%\Windows.Media.winmd" ^
  /reference:"%WINMD%\Windows.Storage.winmd" ^
  /win32icon:assets\app.ico ^
  prototype\DynamicPlayerWinForms.cs
```

## Known limitations

- This release is **portable**, not an installed app. Windows Settings → Apps will not list it; remove it by exiting and deleting the folder.
- NetEase Cloud Music exposes no timeline through SMTC (start / end / position / minSeek / maxSeek are all zero, and position control is disabled). For that source the expanded page shows `--:--`, the compact bar uses an indeterminate animation, and seeking is disabled. The community workaround is BetterNCM + the InfLink-rs plugin, which publishes real progress to SMTC.
- Some players advertise a timeline but ignore external seek requests (Apple Music for Windows appears to behave this way). The app logs a `Seek verify` read-back so this is visible in `prototype.log`; the player's own UI may still be the only way to seek there.
- Browser sessions (Bilibili, Edge, etc.) expose cover, duration and progress.
- The waveform spectrum is captured from the default output device, so other sounds playing at the same time (games, videos, notifications) also move it. If loopback cannot start (for example an exclusive-mode output), the app falls back to the player's session peak and then to a synthetic animation.
- Drag-to-move is not implemented yet.
- Multi-monitor / per-monitor DPI is not fully handled.
- The tray icon depends on Explorer; in restricted or non-interactive sessions it may not register. Use `settings.cmd`.
- Autostart writes a `DynamicPlayer.vbs` into the current user's Startup folder. If a policy also blocks that folder, the app shows a manual `shell:startup` instruction instead of the old Run-key error.
- The full-screen click-catcher consumes the first click outside the expanded panel (it intentionally closes the panel).

## Project layout

```
assets/                  Logo, banner, app.ico
prototype/               C# WinForms source and runtime scripts
screenshots/             Release screenshots
dist/                    Portable release zip
tools/make_logo.py       Regenerates the logo PNG / ICO / banner
.github/workflows/       Windows CI build
```

## Credits

- The play/pause toggle animation is adapted from [Uiverse `tame-snake-32`](https://uiverse.io/bbaginuk/tame-snake-32) by **bbaginuk** (MIT; Copyright (c) catraco (Catraco), bbaginuk). The credit is kept in the source and the design HTML.
- The original visual direction was derived from the project's reference board.
- Fonts: system Segoe UI / Microsoft YaHei UI.

## License

MIT. See [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
