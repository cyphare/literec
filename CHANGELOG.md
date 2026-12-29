# Changelog

All notable changes to **LiteRec** (Windows & Android) will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-29

### Added — Windows (`LiteRec.exe`, ~207 KB)
- **Single-Binary Portable Windows App**: Zero external DLLs or FFmpeg dependencies, compiled natively for Windows 10/11 x64 with `PerMonitorV2` DPI awareness.
- **Capture Modes**: Full Screen (multi-monitor), Custom Region (crosshair selector with aspect presets, rule-of-thirds guides, and live pixel readout), Specific Window (DWM extended frame bounds + movement tracking), and Instant PNG + Clipboard Screenshot.
- **Hardware-Accelerated MP4 & Animated GIF**: Windows Media Foundation `IMFSinkWriter` H.264 + AAC (160 kbps) encoding with software fallback, plus standards-compliant looping `GIF89a` (`NETSCAPE2.0` + centisecond GCE delays).
- **Dual-Stream WASAPI Audio Mixer**: Simultaneous System Audio loopback and Microphone recording with device selectors, live VU peak meters, `0%–200%` gain sliders, arbitrary format resampling, and silence-safe 48 kHz stereo mixing.
- **Tutorial & Live Recording Tools**: Capture-invisible floating mini-HUD & region frame (`WDA_EXCLUDEFROMCAPTURE`), Pause/Resume continuity, live on-screen annotations (`Ctrl+Shift+D`), draggable Webcam PiP, cursor/halo/click ripples/keystroke OSD, 3-2-1 countdown, auto-stop timer, global hotkeys, and System Tray controls.
- **Post-Recording Library & Built-in Trimmer**: Thumbnails, clipboard file sharing (`Ctrl+V`), visual MP4 trimmer with frame scrubbing, MP4-to-GIF exporter, and `--selftest` automated verification suite.

### Added — Android (`LiteRec-android.apk`, Android 10+ / API 29+)
- **Ultra-Light Native Kotlin Universal APK**: Zero Jetpack Compose / AndroidX / FFmpeg bloat — pure Android platform SDK dark-studio UI minified with R8 and signed (v1/v2/v3).
- **Hardware Surface Video Encoding**: `MediaProjection` + `VirtualDisplay` → `MediaCodec` (`H.264` / `HEVC`), supporting `720p` / `1080p` / `Native`, `24` / `30` / `60` FPS, `3` / `6` / `12` / `20` Mbps presets, seamless Pause/Resume with keyframe sync requests, and `MediaStore` (`Movies/LiteRec`) publishing.
- **Dual-Stream Internal + Mic Audio Mixer**: `AudioPlaybackCaptureConfiguration` + `AudioRecord` mixed synchronously into `48 kHz` Stereo AAC (`160 kbps`) with `0%–200%` gain sliders, live VU meters, and live HUD mic mute.
- **Floating Overlays & Quick Controls**: Edge-snapping auto-collapsing floating HUD pill, 3-2-1 countdown badge, live full-screen annotation overlay (`Pen`, `Highlighter`, `Arrow`, `Box`, `Circle`, 5 colors, `Undo`, `Clear`), draggable `Camera2` Facecam PiP bubble, Quick Settings Tile (`TileService`), rich notification actions, Shake-to-Stop, and Screen-Off Auto-Save.
- **Built-in Post-Recording Tools**: Instant PNG screenshot capture (`Pictures/LiteRec`), MediaStore captures library, fast lossless zero-reencode MP4 trimmer (`MediaExtractor` + `MediaMuxer`), pure-Kotlin `GIF89a` + `NETSCAPE2.0` converter, and Android Share Sheet.
- **Automated Verification**: JVM JUnit tests covering LZW `GIF89a` encoding (decoded via `ImageIO`), stereo PCM audio mixing & clamping, even-dimension scaling, pause/resume PTS math, and Android 14 dynamic `foregroundServiceType` guards.
