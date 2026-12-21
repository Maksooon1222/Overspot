# Overspot

**English** • [Русский](README.ru.md)

Overspot is an unofficial floating Windows controller for the Spotify desktop app. Play, pause, skip, seek, and adjust Spotify’s local volume without switching windows.

[Download the latest Windows release](https://github.com/Maksooon1222/Overspot/releases/latest)

## Quick start for 0.9.2

1. Under **Assets** on the release page, download `Overspot-0.9.2.exe`. The **Source code** archives aren’t the Windows app.
2. If an older copy is running, quit it from the Windows system tray. Run the new EXE directly. There’s nothing to extract.
3. Start a track in the Spotify desktop app.

Playback and volume don’t require an API connection. See the [Spotify setup and language guide](https://github.com/Maksooon1222/Overspot/blob/v0.9.2/Overspot-0.9.2-Spotify-RU-EN.md#en) for favorites, playlists, and changing the interface language.

---

## Archived documentation: 0.5.2

Everything below applies to [Overspot 0.5.2](https://github.com/Maksooon1222/Overspot/releases/tag/v0.5.2), which was distributed as a ZIP.

### Requirements

- Windows 10 version 1809 or later, or Windows 11 (x64).
- The Spotify desktop app. Spotify in your browser is not supported.
- The .NET Desktop Runtime is bundled. Overspot does not require administrator rights, Spotify credentials, OAuth, or the Spotify Web API.

### Quick start

1. Under **Assets** on the release page, download `Overspot-0.5.2-win-x64.zip`. The files labeled **Source code** are not the Windows build.
2. Extract the ZIP to a folder you want to keep, then run `Overspot.exe`. The executable is unsigned. `SHA256.txt` contains its checksum.
3. The island appears near the top of your screen. Start a track in the Spotify desktop app, or use the Spotify logo in Overspot to open it.
4. Click the cover or title to expand the island. Drag the same area to move it. Click the up arrow to collapse it. Clicking the background, artwork, or text while expanded does not collapse it.

### Updating an existing copy

Quit Overspot completely from its system tray menu before replacing the executable. Quitting versions 0.5.0 and 0.6.0 can also close Spotify. Extract the new build into the previous folder and replace the executable. Your position, scale, shortcut, and other settings are stored separately and remain intact. If the old process is still running in the tray, launching again can bring up the old version.

### Controls

In-app menu names are shown in Russian where useful so you can find them in the current build.

| Action | What to do |
|---|---|
| Hide or show Overspot | Press `Ctrl + Alt + O` or click the tray icon. The `−` button hides the overlay. |
| Open settings | Right-click the island or its system tray icon. |
| Open or minimize Spotify | Click the Spotify logo to launch or focus the desktop app. Click it again to minimize the active Spotify window. |
| Adjust or mute Spotify | Use the volume slider below the playback buttons. Click the speaker icon to mute or unmute. |
| Open the color and opacity panel | In the expanded card, click the half-filled circle to the left of `−`. Click it again to close the panel. |
| Match the artwork color | In the palette, choose **Фон по обложке**. |
| Pick a custom color | Right-click → **Оформление → Цвет фона → Другой цвет…**. |
| Read a long title | Hover over the text. |
| Seek | Drag the white dot above the playback buttons and release at the time you want. |
| Control playback from the tray | Right-click the system tray icon and choose an available command. |
| Change the show/hide shortcut | Use **Показать или скрыть** and choose another shortcut if the current key combination is taken. |
| Change scale, opacity, or animations | Open **Оформление**. |
| Change the startup mode or start with Windows | Open **При запуске**. Compact mode is the default; automatic startup is off by default. |
| Recover a misplaced overlay | Restart Overspot, or choose **Оформление → Вернуть в центр сверху** and show it from the tray. |
| Quit Overspot and Spotify | Click `×` or choose **Закрыть Overspot и Spotify**. |

#### Closing and minimizing

`×` closes both Overspot and the local Spotify app, even if Spotify was started separately. Overspot first requests a normal window close. If the same Spotify process is still in the tray after 2.5 seconds with no visible main window, Overspot attempts to terminate it. If it cannot identify the window or lacks permission, Spotify may stay open. Use `−` to hide Overspot and keep the music playing. The up arrow returns to compact mode.

#### Sliders and seeking

Click any point on the volume or opacity scale and keep dragging without releasing the mouse. Dragging beyond the ends stops at the minimum or maximum.

During playback the seek bar updates about every 33 ms and the time display shows whole seconds. Overspot estimates the time locally between Spotify updates, defaults to 1× if no speed is reported, and smooths small corrections. The display stops advancing when paused.

Drag the white dot or start anywhere on the seek bar. A preview time appears on the left; the seek command is sent when you release. If the track changes mid-drag, the seek is canceled. A bar without a white dot is read-only: Spotify has not allowed seeking or has not provided a usable range.

#### Music indicator

The four bars next to the artist in compact mode respond to Spotify’s audio level in Windows. Overspot does not record audio. The bars turn into a pause icon when paused. The cover and background stay still. Buttons press in and spring back slightly. Turning off **Оформление → Анимации** disables that feedback and the music indicator animation.

#### Windows volume

The 0–100% slider changes Spotify’s local Windows audio session through Core Audio, not Spotify’s own slider, the master volume, other apps, or remote Spotify Connect devices. Muting with the speaker button or the Windows mixer dims and disables the slider until you unmute. Setting the slider to 0% without muting does not disable it.

If the slider is missing, start a track in Spotify on this PC and leave the island expanded for a couple of seconds. Overspot hides volume control when it cannot identify a suitable session, when several inactive outputs are ambiguous, or when multiple processes share a session.

#### Appearance

Enable **Фон по обложке** in the palette or **Оформление** menu to match the artwork. Overspot extracts the main color locally, darkens it for readability, and blends to it when the track changes. Different tracks using the same artwork have the same color. With animations off, the color changes immediately.

Artwork colors are off by default. If artwork is missing or the option is turned off, the manually selected color returns. Picking another color or resetting appearance turns off artwork colors. Opacity is independent.

There are eight built-in colors. Graphite has a subtle artwork tint. Opacity ranges from 0 to 90% and affects only the background. Text, cover art, and controls stay bright. Changes are applied immediately and saved locally. The circular reset arrow restores graphite at 12%.

### Troubleshooting

- **No music or cover:** Start a track in the Spotify desktop app. A browser tab is not a supported Spotify session, and other apps do not receive Spotify commands. If access to Windows’ media session is lost temporarily, Overspot retries after 10 seconds. A musical note replaces missing artwork.
- **A button or the timeline is unavailable:** The controls reflect what the current Spotify session supports. Seeking requires `IsPlaybackPositionEnabled` and a usable time range. The timeline is hidden when the duration is unknown.
- **The overlay is not visible in a game:** It sits above ordinary Windows windows. Visibility on the Windows secure desktop or over exclusive fullscreen games is not guaranteed. The translucent look does not use desktop blur.

### Settings and diagnostics

Settings are stored in `%LOCALAPPDATA%\Overspot`. Quit Overspot before editing `settings.json` manually. `Hotkey` accepts a shortcut such as `Ctrl+Shift+F8` using Ctrl, Alt, Shift, Win, and Windows Forms key names. For a nonstandard Spotify installation, set `SpotifyPath`, for example to `"D:\\Apps\\Spotify\\Spotify.exe"` in JSON. This is a fallback; Overspot prefers an open window, the registered Spotify protocol, or the standard installation. There is no startup path picker.

Errors are written locally to the rotating `overspot.log`. Automatic startup uses the `Overspot` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. If you move the EXE, re-enable automatic startup if you use it. To uninstall, turn off automatic startup, quit Overspot, and remove the application folder. You can also delete the settings folder if you no longer need it.

### Building and verification

See [DEVELOPMENT.md](DEVELOPMENT.md) for build notes and the `Tests/` directory for the test scripts. The self-contained x64 release was built on Linux. At release, 142 automated logic and layout checks passed and the Windows GUI x64 executable format was verified. Those checks did not include an end-to-end Windows run with Spotify or measure startup speed or memory use. The first launch can take longer while the bundled native .NET libraries are extracted.

Overspot is an independent project and is not affiliated with Spotify.
