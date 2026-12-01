# Dynamic Player v0.1.0

A tiny portable Dynamic Island for Windows that follows your music.

## Download

- Asset: `DynamicPlayer-v0.1.0-win-x64.zip`
- Extract it anywhere and double-click `DynamicPlayer.exe`.
- No installer, no Start Menu shortcut, no background service.

## Highlights

- SMTC media monitoring with album art, title, artist and timeline.
- Real-time 5-band waveform driven by the system audio (WASAPI loopback), with a session-peak fallback and a smooth sink to flat when playback pauses.
- Stable track-change detection: seeking or dragging a video timeline no longer flips the card.
- A black / white speaker placeholder for tracks without cover art, including a white no-cover waveform.
- Optional compact mode without the progress bar: the playing pill shrinks to just the cover and waveform.
- Smoother control-page collapse: the cover shrinks with the island, the corners stay proportional until the pill is small, and SMTC progress is interpolated between one-second updates.
- Four-state island: compact, expanded, idle and track-change card.
- Horizontal cover flip and a fade-through-black expand/collapse transition.
- Previous / play-pause / next controls.
- Settings: track-change card, dark-background hairline, start with Windows.
- Single instance; low-footprint WinForms app.
- New app/tray icon and GitHub banner.
- Narrower play triangle; autostart writes the Startup folder (not the Run key), with a clear fallback if policy blocks it.

## Requirements

- Windows 10 / 11 x64
- .NET Framework 4.8 (included with current Windows 10/11)

## Tray

Right-click the black/white waveform tray icon for **Settings…** and **Exit**.
Double-click to show/hide. If Windows hides the icon, use the `^` chevron or
`settings.cmd`.

## Known limitations

- Portable only: Windows Settings → Apps has no entry; delete the folder to remove.
- NetEase Cloud Music may not expose a timeline through SMTC.
- Drag-to-move and full multi-monitor DPI handling are not implemented yet.
- The tray icon depends on Explorer; restricted sessions may not show it.

## Credits

Uiverse `tame-snake-32` play/pause toggle, MIT, by bbaginuk. See
`THIRD-PARTY-NOTICES.md`.
