# LiteRec for Android

Ultra-lightweight, zero-dependency native Android screen recorder written in pure Kotlin against platform Android APIs (**no Jetpack Compose, no AndroidX bloat, no bundled FFmpeg `.so` libraries**).

- **Minimum Android Version:** Android 10 (API 29)
- **Target / Compile SDK:** Android 14 (API 34)
- **Architecture:** Universal pure-JVM APK (works natively on `arm64-v8a`, `armeabi-v7a`, `x86_64`, and `x86`)
- **Output Locations:**
  - Screen recordings & trimmed videos → `Movies/LiteRec/`
  - Looping GIF exports & PNG screenshots → `Pictures/LiteRec/`

## Features

- **Hardware MediaCodec Video Encoding**: Records directly from `MediaProjection` + `VirtualDisplay` to a hardware `Surface` (`H.264 / AVC` or `H.265 / HEVC`), supporting `720p`, `1080p`, and `Native` resolutions, `24 / 30 / 60` FPS, and `3 / 6 / 12 / 20 Mbps` presets.
- **Dual-Stream Audio Mixer**: Mixes **Internal Device Audio** (`AudioPlaybackCaptureConfiguration`, Android 10+) and **Microphone** (`AudioRecord`) into `48 kHz` Stereo AAC (`160 kbps`) with `0%–200%` gain sliders, live VU meters, and live mic mute on the floating HUD.
- **Floating Overlays**: Edge-snapping auto-collapsing floating HUD pill (`SYSTEM_ALERT_WINDOW`), 3-2-1 countdown badge, full-screen live annotation canvas (`Pen`, `Highlighter`, `Arrow`, `Box`, `Circle`, 5 colors, `Undo`, `Clear`, pass-through toggle), and draggable `Camera2` Facecam PiP bubble (`Front/Back`, `Circle/Card`, `S/M/L`).
- **Quick Controls**: Android Quick Settings Tile (`TileService`), rich low-priority notification actions (`Pause/Resume`, `Stop & Save`), optional **Shake-to-Stop**, and **Screen-Off Auto-Save**.
- **Built-in Post-Recording Tools**: Recent captures library (`MediaStore`), instant PNG screenshot capture, lossless zero-reencode MP4 trimmer (`MediaExtractor` + `MediaMuxer`), pure-Kotlin `GIF89a` + `NETSCAPE2.0` converter, and Android Share Sheet.

## Permissions Guide

| Permission | Purpose | Required? |
| :--- | :--- | :---: |
| **Screen Capture (`MediaProjection`)** | Prompted by Android each session to record display or capture a screenshot | Required |
| **Microphone (`RECORD_AUDIO`)** | Required by Android to capture Microphone or Internal Playback Audio | Optional (Video-only works without it) |
| **Display Over Other Apps (`SYSTEM_ALERT_WINDOW`)** | Enables Floating HUD Pill, 3-2-1 Countdown, Live Drawing, and Facecam PiP | Optional (Notification & Quick Tile still work) |
| **Camera (`CAMERA`)** | Enables optional draggable Facecam PiP bubble | Optional |
| **Notifications (`POST_NOTIFICATIONS`, Android 13+)** | Shows ongoing recording notification with Pause/Resume/Stop actions | Recommended |

## Building from Source

Requires **JDK 17** and **Android SDK Platform 34**.

```bash
cd android
# Optional: supply custom release signing env vars (otherwise an ephemeral release keystore is auto-generated)
./gradlew testReleaseUnitTest assembleRelease
```

The signed universal release APK is written to:
`android/app/build/outputs/apk/release/app-release.apk`
