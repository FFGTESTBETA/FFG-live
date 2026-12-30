# Verification notes · 4.0 beta 1

The renderer and the capture path have separate tests. One can succeed while the other fails.

## Reproduce locally

Build with `build.cmd`. In an interactive Windows desktop session, open a writable folder containing the executable. Use the following commands in Command Prompt. Text reports in that folder are replaced on repeat runs.

```bat
start /wait "" FFG-Live.exe --self-test
type FFG-self-test.txt
start /wait "" FFG-Live.exe --ui-test
type FFG-ui-test.txt
start /wait "" FFG-Live.exe --capture-test
type FFG-capture-test.txt
```

The first command tests rendering and scheduling. The second briefly opens the dashboard and demo and tries to register shortcuts. Read any SKIP lines. The last command attempts to capture five frames of its own generated test window. It does not select a game or the desktop. Exit code 0 means the executed checks passed, 1 indicates a failure, and 2 means the report could not be written. The capture test can fail on a restricted desktop even if the demo works.

## Local results

One Windows x64 environment, RTX 5070, driver 621.47. No game benchmark was performed.

| Check | Result |
| --- | --- |
| Scheduler order for 2×, 3×, 4× and 20×, deadline skips and ceiling | Pass |
| All three SDR profiles, original pixels and 80% split gain | Pass |
| Dashboard, timer cancellation, demo drawing and stopping | Pass |
| Global hotkey registration | Skipped after Windows error 5 |
| Test window capture | Failed, Windows access denied 0x80070005 |
| FP16 initialization | Pass. HDR output colors unverified |
| External overlay, real game performance and latency | Unverified |

### Reconstruction error

Mean absolute error in 8-bit intensity units over three intermediate images at 640 × 360. Lower is better. The source is grayscale with a stationary cross. Hold repeats the first image. No gameplay, optical tracking hardware or display measurements were involved.

| Pattern | Hold | Light | Balanced | Detail |
| --- | ---: | ---: | ---: | ---: |
| 8 px horizontal pan | 7.8453 | 1.2849 | 0.1676 | 0.5287 |
| 16 px moving disk | 1.3096 | 0.1871 | 0.1364 | 0.1712 |
| 12 px vertical pan | 12.6443 | 3.0288 | 1.2792 | 1.0128 |
| Cut after halfway | 70.7363 | 0.0008 | 0.0001 | 0.0001 |

The cut matches the algorithm's nearest-frame threshold by construction. Detail was better on the vertical test and worse on the horizontal one. The static cross remained unchanged in these tests. This gives no guarantee for animated HUD elements. Values can differ across devices.

## Compatibility report protocol

1. Note the game build, Windows version, GPU, driver, native resolution, refresh rate and HDR state. Never include your account name or device identifiers.
2. In an offline scene, use a repeatable camera path and disable other interpolation. Record the game's base rate with FFG stopped.
3. Try 2× Balanced with headroom. Check Ctrl + F9 and Alt + Tab before extended play. If hotkeys are unavailable, try the countdown and verify focus loss.
4. Compare the same path for at least 30 seconds. Look at HUD text, moving edges, occlusions, reflections and sudden cuts. Record captured/s and submitted/s separately from measured visible FPS.
5. Stop, resize the game and start again. Report crashes, black windows, changes to input response or unexplained color shifts. If capture is blocked, stop there.

On a contribution or bug report, include the exact beta version and which steps succeeded. No private game recordings are needed.

