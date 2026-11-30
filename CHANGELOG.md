# Changelog

## v0.1.0 — 2026-11-30

Initial portable Windows release.

- SMTC media monitoring: title, artist, album art, playback state, timeline and controls.
- Four-state island: Idle, Compact, Expanded and Track Change.
- Accent color from the cover; gray-white waveform for monochrome / low-saturation covers.
- Horizontal track-change flip card, automatic return to the previous view.
- Expand/collapse with a fade-through-black transition; per-pixel alpha layered window.
- Control page typography, marquee for long titles, time labels aligned with the progress bar.
- Settings window: track-change card, dark-background hairline, start with Windows.
- Single-instance mutex.
- Portable release: no installer and no Start Menu; tray menu only Settings / Exit.
- App and tray icon: dark tile, white island capsule, blue waveform accent.
- Play triangle narrowed; autostart now writes a Startup-folder `DynamicPlayer.vbs` instead of the Run key, with a manual fallback message if the policy denies it.
