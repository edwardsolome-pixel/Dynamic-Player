# Changelog

## Unreleased

- The executable is now built as a GUI app (`/target:winexe`), so double-clicking `DynamicPlayer.exe` no longer opens a console and `run.cmd` is no longer needed.
- The tray icon is now created after the message loop starts, so Windows registers it reliably; previously it could silently fail to appear.
- Fixed the first Idle pill being forced to the Windows minimum window size (136×39) at startup instead of the normal Idle size.
- The window now stays hidden until its first frame is sized, so startup no longer flashes a larger pill and then shrinks.
- Progress bar: the compact bar is display-only and advances when the player exposes a duration; the expanded control page shows elapsed / remaining time and supports drag-to-seek (SMTC `TryChangePlaybackPositionAsync`).
- Duration falls back to `MaxSeekTime` when `EndTime - StartTime` is empty. Players that expose no timeline at all (for example NetEase Cloud Music) get an indeterminate bar and disabled seeking instead of a dead bar.
- Seeking is gated on the player's `IsPlaybackPositionEnabled`, sends continuous requests while dragging, and logs a read-back check after the final seek.
- The expanded progress bar is 6px with rounded end caps (was 2px); the elapsed / remaining labels sit next to the bar ends, and the waveform is centered over the remaining-time label.
- The expanded top section is shifted right so the cover's left edge aligns with the elapsed timestamp; title/artist line spacing is tighter.
- The compact cover is 22×22 (was 24×24).
- Covers are now drawn through an anti-aliased rounded path instead of a hard clip, removing the jagged edges.
- The play triangle now has softly rounded corners, matching the previous/next buttons.
- Removed the settings gear from the expanded control page; open settings from the tray menu or `settings.cmd`.
- Autostart now repairs a stale `DynamicPlayer.vbs` in the Startup folder whose target executable no longer exists (for example after the app folder was moved or deleted), instead of failing at login with a Windows Script Host error.
- Expanded play/pause/previous/next controls have slightly more spacing, and the expanded corners are rounder (26px).
- On dark backgrounds the hairline is softer and a symmetric soft glow diffuses outward around the island; the dark-background sampler reads outside the glow so the halo cannot cause flicker.
- The white halo is a very faint 4px falloff; the black halo spans 6px and fades to zero so it has no visible outer edge. Light backgrounds have no hairline; the halo/hairline crossfade over about 130ms when switching between light and dark (background detection runs every 400ms).
- The play triangle corners are rounder (3.4px radius) and the glyph is nudged 3px right for optical centering; the three playback buttons remain centered with equal spacing.
- The 5-bar waveform is now a real-time spectrum: WASAPI loopback captures the output mix (no NAudio and no extra DLL) and five biquad band-pass filters with per-band envelope followers drive the bars. Per-band auto-gain, a contrast curve, faster releases and a slight downward trim exaggerate the motion. The per-session peak meter remains as a fallback when loopback is unavailable and stays unbound while the spectrum works. Measured cost: about +1.2 MB private memory for loopback (+1.7 MB when the session fallback is bound).
- Pausing lets the waveform sink to flat over about 1.5 s instead of disappearing; the auto-gain peaks reset during the fall.
- Track-change cards are now driven by stable SMTC media metadata only: duration and timeline updates while seeking, dragging or buffering no longer count as a new track, and a new metadata key must survive about 0.8 s before the card fires.
- Tracks without cover art (or with an undecodable cover) show a pure black rounded cover tile with a white speaker glyph embedded in the executable; the no-cover waveform is white.
- Settings now include "播放小条不显示进度条": the playing compact pill shrinks to a 72 px cover + waveform and hides the progress bar. The expanded control page keeps its timeline.
- Collapsing from the expanded control page now morphs the cover to the compact cover's size and position in sync with the window. The corner radius follows the shrinking height and only rounds into the capsule over the last 28 px, so the island shrinks directly instead of turning into an oversized capsule first.
- SMTC is polled every 500 ms and position updates are eased between players' one-second samples, so the expanded progress bar moves continuously and play/pause state reacts faster.
- The dark-background white hairline is fainter (outer alpha 82 → 60, inner 26 → 18) while the halo is unchanged.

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
