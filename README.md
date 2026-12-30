# FFG Live

**Windows x64 · 4.0 beta 1 · English / Italiano**  
[Windows beta downloads](https://github.com/FFGTESTBETA/FFG-live/releases) · [Guida italiana](docs/ITALIANO.md) · [Test results](docs/TESTS.md) · [Troubleshooting](#troubleshooting)

FFG Live experiments with frame interpolation for games that have no built-in frame generation. It captures one foreground window, estimates motion between consecutive images and draws intermediate frames in a click-through overlay. It uses Windows Graphics Capture and Direct3D 11. It does not need game files, engine motion vectors, a vendor-specific AI model or a network connection.

**This is a test build.** The renderer and synthetic demo passed local checks on one RTX 5070. Windows denied external capture and global shortcut registration in the build environment. Live gameplay on this version, including results on older GPUs, still needs independent verification. No game or GPU family is certified.

![A synthetic city pan at 12.5 source frames per second on the left and 4x interpolation on the right](art/compare.gif)

*Offline GPU render with equal playback speed. The GIF contains 120 frames and loops every 2.4 seconds. Browser playback varies. This is a visual example, not a game benchmark.*

## Start here

1. Use a Windows 10 version 2004 or later / Windows 11 x64 PC with .NET Framework 4.8, a Direct3D feature level 11_0 device and an interactive desktop. These are targets, not a tested hardware matrix.
2. Extract a release and launch `FFG-Live.exe` as a standard user, or [build it locally](#build). The beta binary is unsigned. Review the source if you are unsure.
3. Choose **2×** and **Balanced**. On a constrained GPU start with **Light**. Click **Run demo**. Space toggles the comparison and Esc closes it. This demo uses generated pixels and never captures another app.
4. Choose a single-player game in windowed or borderless mode. Disable any other frame interpolation for a clean comparison. Try a stable 30 FPS on a 60 Hz display or 60 FPS on a 120 Hz display. Leave some GPU capacity free.
5. Close the demo. Focus the game and press **Ctrl + F8**. Alternatively, click **Start in 5 s** and switch to the game. The window in front when the countdown ends is the capture target. **Stop** cancels the countdown.
6. Press **Ctrl + F9** or switch away from the game to stop. The dashboard reports captured frames and successful presentation submissions per second. These rates are not measurements of frames shown on the monitor.

![English dashboard](art/preview-en.png)

## Controls

| Action | Key or setting |
| --- | --- |
| Start on the foreground window | Ctrl + F8 |
| Stop the session | Ctrl + F9 or Alt + Tab |
| Compare during capture | Ctrl + F5 |
| Decrease or increase RGB gain | Ctrl + F6 / Ctrl + F7 |
| No global keys available | Set options before starting, use the five-second timer and Alt + Tab |
| Demo only | Space to compare, Esc to close |

The left side of the comparison shows the earlier captured image without gain. The right side shows FFG output. Capture itself can change colors, so check against the game with FFG stopped as well.

## Pick a profile

| Profile | Motion grid | Tradeoff |
| --- | --- | --- |
| Light | 16 × 16 px | Fewer searches, coarser boundaries. Start here on older hardware. |
| Balanced | 8 × 8 px | Adds local refinement and a horizontal sweep. Default for general use. |
| Detail | 8 × 8 px | Adds vertical searches and fractional sampling. More GPU work. Can soften fine detail. |

**2×, 3× and 4×** request one, two or three intermediate phases. **20× MEME** is a stress experiment. Start with the demo. The scheduler skips overdue phases. The target ceiling reduces the number of phases to a whole-number multiplier for the estimated capture interval. It never throttles the game or drops base frames to enforce a strict cap. For example, 60 FPS at a ceiling of 144 selects up to 2×, not 144 FPS.

The renderer waits for a second image. That costs approximately one source interval plus capture, GPU and presentation time. It cannot improve simulation speed or input responsiveness. Fast cameras, transparent surfaces, thin objects and changing HUD text can show trails, judder or doubled edges. A dedicated in-engine solution can use information this overlay cannot see.

## Troubleshooting

| Symptom | First check |
| --- | --- |
| Access denied or 0x80070005 | Check whether Windows permits capture. If the application or policy blocks capture, stop. The timer only replaces a shortcut. |
| Black screen, freeze or missing frames | Alt + Tab to stop. Avoid exclusive fullscreen. Some games pause rendering when covered or block overlays. |
| Low base FPS | Try Light at 2×, reduce resolution and leave GPU headroom. Compare with FFG off. |
| Colors too bright | Use 100% gain first. Try the experimental HDR option only on an HDR desktop. Standard mode uses BGRA8, HDR requests FP16. |
| Shortcut conflict | Close duplicate instances or use the countdown. The optional comparison and gain keys can be unavailable independently. |
| Capture stops after moving or resizing | Refocus the game and start again. Focus loss, geometry changes and prolonged inactivity stop the session. |

Avoid competitive games unless you have checked their overlay rules. FFG does not inject DLLs or read game memory. This does not guarantee anti-cheat compatibility. Protected content, exclusive fullscreen and bypassing capture restrictions are outside the project scope.

## Build

On a Windows x64 desktop open Command Prompt in the repository root and run

```bat
build.cmd
dist\FFG-Live.exe
```

The script uses the .NET Framework 64-bit C# compiler, installed Windows Runtime metadata and the included icon. No package restore or administrator rights are needed. The shader is embedded at build time and compiled by the system D3D compiler when a session starts. The executable runs without loose shader files. If the system metadata or compiler is missing, the script stops.

- [Rendering and motion estimation](src/Interpolation.hlsl)
- [D3D11 resources and presentation](src/GraphicsEngine.cs)
- [Target window, capture and frame scheduling](src/LiveSession.cs)
- [Dashboard and shortcuts](src/Dashboard.cs)
- [Synthetic demo](src/Demo.cs)
- [Local checks](tests/Probe.cs)

For optional demo regeneration, run `art\render.cmd` from the repository root. It creates `dist\compare.gif` using the same shader. The GIF is a synthetic illustration.

## Testing and privacy

No telemetry, online service or video recording is implemented. Diagnostic commands write local text reports when requested. Review them before sharing. The preview command only exports the dashboard. [Test instructions and results](docs/TESTS.md) include all known failures and a compatibility checklist.

Please report game mode, GPU, Windows build, refresh rate, base FPS, profile and any visual problems. Do not upload personal screenshots, private messages, account identifiers or complete system logs.

## License

FFG Live is distributed under the [GNU General Public License v3.0](LICENSE).


