# Simple Audio Switcher

A tiny Windows tray app: give each speaker or headset its own hotkey, press it, and all sound
(games, music, and Discord when its output is set to "Default") moves to that device.

- One hotkey per device, set in a simple window (double-click the tray icon).
- Remembers devices by name as well as Windows ID, so hotkeys survive a wireless headset
  reconnecting or a USB port change.
- Shows a small popup that never steals focus from a game.
- Settings live in `%AppData%\SimpleAudioSwitcher\hotkeys.txt`.

Built by GitHub Actions (`.github/workflows/build.yml`); the exe is published to the
`simple-switcher-build` branch.
