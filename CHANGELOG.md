# Changelog

All notable changes to **LiteRec** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-27

### Added
- **Single-Binary Portable Windows App (`~207 KB`)**: Zero external DLLs or FFmpeg dependencies, compiled natively for Windows 10/11 x64 with `PerMonitorV2` DPI awareness.
- **Capture Modes**: Full Screen (multi-monitor), Custom Region (crosshair selector with aspect presets, rule-of-thirds guides, and live pixel readout), Specific Window (DWM extended frame bounds + movement tracking), and Instant PNG + Clipboard Screenshot.
- **Hardware-Accelerated MP4 & Animated GIF**: Windows Media Foundation `IMFSinkWriter` H.264 + AAC (160 kbps) encoding with software fallback, plus standards-compliant looping `GIF89a` (`NETSCAPE2.0` + centisecond GCE delays).
- **Dual-Stream WASAPI Audio Mixer**: Simultaneous System Audio loopback and Microphone recording with device selectors, live VU peak meters, `0%–200%` gain sliders, arbitrary format resampling, and silence-safe 48 kHz stereo mixing.
- **Tutorial & Live Recording Tools**:
  - Capture-invisible floating mini-HUD and region border (`WDA_EXCLUDEFROMCAPTURE`).
  - Seamless Pause/Resume with continuous A/V timestamps.
  - Live On-Screen Annotation overlay (Pen, Highlighter, Arrow, Rectangle, Ellipse, 5 colors, Undo, Clear All) with capture-invisible toolbar and click-through toggle.
  - Draggable Webcam Picture-in-Picture (Circle / Rounded Card, S/M/L sizes, horizontal mirror).
  - Real Windows cursor rendering, cursor halo spotlight, left/right animated click ripples, and keystroke shortcut OSD.
  - 3-2-1 countdown, auto-stop timer, global hotkeys, and System Tray controls.
- **Post-Recording Library & Built-in Trimmer**: Auto-probed thumbnails, clipboard file sharing (`Ctrl+V`), visual MP4 trimmer with frame scrubbing, and MP4-to-GIF exporter.
- **Automated Verification (`--selftest`)**: End-to-end CLI self-test validating hardware discovery, full-screen MP4+AAC capture, pause/resume continuity, MP4 trimming, GIF structure, and screenshots.
