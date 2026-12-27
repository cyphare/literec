<div align="center">
  <img src="docs/assets/literec-icon.png" alt="LiteRec Icon" width="96" height="96" />
  <h1>LiteRec</h1>
  <p><strong>A ~207 KB, zero-dependency, hardware-accelerated Windows screen recorder with every essential pro feature built in.</strong></p>

  <p>
    <a href="https://github.com/cyphare/literec/releases/latest">
      <img src="https://img.shields.io/github/v/release/cyphare/literec?style=flat-square&color=ef4444&label=Release" alt="Latest Release" />
    </a>
    <a href="https://github.com/cyphare/literec/actions/workflows/build.yml">
      <img src="https://img.shields.io/github/actions/workflow/status/cyphare/literec/build.yml?style=flat-square&label=Build" alt="Build Status" />
    </a>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20x64-2563eb?style=flat-square" alt="Platform" />
    <img src="https://img.shields.io/badge/Binary%20Size-~207%20KB-10b981?style=flat-square" alt="Binary Size" />
    <img src="https://img.shields.io/badge/Dependencies-Zero-3b82f6?style=flat-square" alt="Zero Dependencies" />
    <a href="LICENSE">
      <img src="https://img.shields.io/badge/License-MIT-94a3b8?style=flat-square" alt="MIT License" />
    </a>
  </p>

  <p>
    <a href="https://github.com/cyphare/literec/releases/latest"><strong>Download Portable .exe</strong></a> &nbsp;&middot;&nbsp;
    <a href="#features">Features</a> &nbsp;&middot;&nbsp;
    <a href="#global-hotkeys">Hotkeys</a> &nbsp;&middot;&nbsp;
    <a href="#architecture">Architecture</a> &nbsp;&middot;&nbsp;
    <a href="#building-from-source">Build from Source</a>
  </p>
</div>

---

<p align="center">
  <img src="docs/screenshots/studio-main.png" alt="LiteRec Dark Studio Main Window" width="840" />
</p>

<p align="center">
  <em>Main Dark Studio UI — live scaled preview, target selector, dual-stream WASAPI audio mixer, visual overlay toggles, and recent captures library.</em>
</p>

<p align="center">
  <img src="docs/screenshots/recording-hud.png" alt="LiteRec Floating Recording HUD" width="380" />
</p>

<p align="center">
  <em>Capture-invisible floating recording HUD (<code>WDA_EXCLUDEFROMCAPTURE</code>) — always visible to you, never captured in your video.</em>
</p>

---

## Why LiteRec?

Most Windows screen recorders force a trade-off between **heavy 150–400 MB bundles** (Electron, FFmpeg, full broadcast suites) and **barebones capture tools** missing audio mixing, pause/resume, annotations, or trimming.

**LiteRec** compiles directly against native Windows APIs (**Media Foundation**, **WASAPI**, **GDI/DWM**, and **WPF**) into a **single portable `~207 KB` executable** that launches instantaneously on any Windows 10 or Windows 11 PC — no installer, no FFmpeg download, and no runtime setup.

| Capability | LiteRec | Typical Electron / FFmpeg Recorders |
| :--- | :---: | :---: |
| **Disk Footprint** | **~207 KB** (single portable `.exe`) | 120 MB – 400+ MB |
| **External Dependencies** | **None** (uses native Windows APIs) | FFmpeg / Chromium / Python runtime |
| **Hardware H.264 + AAC Encoding** | Native Media Foundation (QuickSync / GPU MFT + fallback) | Requires FFmpeg configuration |
| **Dual Audio (System + Mic Mixer)** | Native 48 kHz WASAPI Loopback + Mic + Live VU Meters | Often requires plugins or virtual cables |
| **Capture-Invisible HUD & Border** | Built-in (`WDA_EXCLUDEFROMCAPTURE`) | Frequently leaks into recordings |
| **Live Screen Drawing & Webcam PiP** | Built-in | Usually separate apps or paid tiers |
| **Built-in MP4 Trimmer & GIF Exporter** | Built-in (frame scrubbing + `GIF89a` loop) | Requires external video editor |

---

## Features

### Flexible Capture Targets
- **Full Screen** — Record your primary monitor or switch between any connected display in multi-monitor setups, backed by a low-overhead live preview.
- **Custom Region** — Dimmed crosshair selection overlay with live pixel dimensions, rule-of-thirds guides, drag-to-move box, and one-click aspect/size presets (`Free`, `16:9`, `4:3`, `1:1`, `9:16`, `1280×720`, `800×600`).
- **Specific Window** — Visual window picker with live thumbnails; uses `DWMWA_EXTENDED_FRAME_BOUNDS` to exclude invisible Windows drop shadows and dynamically tracks window movement.
- **Instant Screenshot** — One-click or hotkey capture of the active target straight to PNG **and** the Windows Clipboard.

### Hardware-Accelerated Video & Looping GIF
- **MP4 (H.264 + AAC 160 kbps)** — Encoded natively via Windows Media Foundation `IMFSinkWriter` with hardware transform acceleration (`MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS`) and automatic software MFT fallback.
- **Direct Animated GIF & MP4-to-GIF** — Native standards-compliant `GIF89a` writer injecting `NETSCAPE2.0` infinite looping and accurate centisecond Graphic Control Extension delays.
- **Fine-Grained Output Controls** — Choose `15`, `24`, `30`, or `60` FPS; `Light` (3 Mbps), `Balanced` (6 Mbps), `High` (12 Mbps), or `Ultra` (20 Mbps) bitrate presets; and optional **Auto-Stop** timers (`1` to `60` minutes).
- **Seamless Pause & Resume** — Subtracts paused intervals from the monotonic A/V clock and flushes audio ring buffers while paused so resumed footage stays tightly lip-synced without timestamp jumps.

### Dual-Stream WASAPI Audio Engine
- **System Audio (Desktop / Speaker Loopback)** + **Microphone Input** recorded simultaneously or independently.
- **Device Selectors, Live VU Level Meters & `0%–200%` Gain Sliders** active even while idle so you can check levels before hitting Record.
- **Silence-Safe Synchronous 48 kHz Stereo Mixer** — Handles arbitrary device mix formats (IEEE Float 32-bit, PCM 16/24/32-bit, mono/stereo/multichannel, 44.1/48/96 kHz resampling) and pads loopback underflows with silence when no desktop audio is playing so A/V sync never stalls.

### Tutorial Overlays, Webcam PiP & Live Screen Drawing
- **Real Windows Cursor + Optional Halo** — Draws the exact OS pointer icon (arrow, I-beam, hand, resize) at its true hotspot with leak-free GDI cleanup, plus an optional translucent spotlight ring.
- **Animated Mouse Click Ripples** — Distinct coral-red (left-click) and electric-blue (right-click) ease-out ripple animations composited synchronously into frames.
- **Keystroke / Shortcut OSD** — Clean auto-fading dark pill displaying pressed combos like `Ctrl + Shift + P` or `Alt + Tab`.
- **Draggable Webcam Picture-in-Picture (PiP)** — Streams live video via Media Foundation `IMFSourceReader`; right-click the bubble to toggle **Circle / Rounded Card**, **Small / Medium / Large** size, or **Mirror Horizontal**, and drag it anywhere mid-recording.
- **Live On-Screen Annotation (`Ctrl+Shift+D`)** — Draw live during recording with **Pen**, **Highlighter**, **Arrow**, **Rectangle**, and **Ellipse** across 5 high-contrast colors with `Ctrl+Z` Undo and Clear All. The tool palette is marked `WDA_EXCLUDEFROMCAPTURE` so only your drawings appear in the recording, and exiting Draw Mode restores full click-through to your apps.

### Zero-Interference Workflow & Built-in Library
- **Capture-Invisible Floating HUD & Region Frame** — Uses `SetWindowDisplayAffinity(..., WDA_EXCLUDEFROMCAPTURE)` so you always see the timer, FPS, controls, and capture boundaries without polluting the video.
- **Optional 3-2-1 Countdown** (excluded from capture, press `Esc` to cancel) and **Hide Main Window on Record** + **System Tray** icon and context menu.
- **Recent Captures Library** — Auto-probed thumbnails, format badges (`MP4`/`GIF`/`PNG`), dimensions, duration, file size, one-click **Play**, **Copy File to Clipboard** (paste directly into Discord, Slack, Teams, or GitHub), **Show in Explorer**, **Delete**, and a **Visual MP4 Trimmer & GIF Exporter** with frame-accurate scrubbing.

---

## Quick Start

1. Download **`LiteRec.exe`** from the [**Latest Release**](https://github.com/cyphare/literec/releases/latest).
2. Double-click `LiteRec.exe` — no installation required.
3. Pick your capture target (`Full Screen`, `Region`, or `Window`), toggle audio/overlays, and click **Start Rec** (or press `Ctrl + Shift + R`).

> **Windows SmartScreen Note:** Because `LiteRec.exe` is an unsigned open-source portable binary, Windows Defender SmartScreen may display a prompt on first launch. Click **More info → Run anyway**, verify the file against `SHA256SUMS.txt`, or compile it yourself in ~1 second from source using `build.ps1`.

---

## Global Hotkeys

Hotkeys work system-wide even when LiteRec is hidden or minimized to the System Tray:

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + Shift + R` | Start / Stop recording |
| `Ctrl + Shift + P` | Pause / Resume recording |
| `Ctrl + Shift + D` | Toggle live screen drawing / annotation mode |
| `Ctrl + Shift + S` | Capture instant PNG screenshot + copy to clipboard |
| `Ctrl + Z` *(in Draw Mode)* | Undo last annotation stroke |
| `Esc` *(in Region / Draw / Countdown)* | Cancel selection, exit Draw Mode to click-through, or abort countdown |

---

## System Requirements

- **OS:** Windows 10 (version 2004 / Build 19041 or newer) or Windows 11 — **64-bit (`x64`)**
- **Runtime:** .NET Framework 4.8 *(preinstalled out of the box on Windows 10/11)*
- **Hardware:** Any GPU with Media Foundation H.264 hardware MFT (Intel QuickSync, AMD VCE/VCN, NVIDIA NVENC) or automatic CPU fallback

---

## Architecture

LiteRec avoids heavy wrappers by talking directly to core Windows subsystems through hand-verified `[ComImport]` / `[PreserveSig]` interop and zero-allocation capture buffers:

```mermaid
flowchart LR
    subgraph Capture["Capture & Input Layer"]
        GDI["Top-Down GDI DIBSection<br/>(BitBlt + DWM Bounds)"]
        HOOK["InputOverlayTracker<br/>(Cursor, Halo, Click Ripples, Key OSD)"]
        WASAPI["WASAPI AudioEngine<br/>(Loopback + Mic Ring Buffers → 48 kHz Stereo)"]
        CAM["WebcamOverlayWindow<br/>(MF SourceReader PiP)"]
        DRAW["AnnotationOverlayWindow<br/>(Live Canvas + Invisible Palette)"]
    end

    subgraph Engine["Recording & Post-Processing"]
        REC["RecordingEngine<br/>(Monotonic Clock + Pause/Resume Sync)"]
        MF["Media Foundation IMFSinkWriter<br/>(Hardware H.264 + AAC 160 kbps)"]
        GIF["AnimatedGifWriter<br/>(GIF89a + NETSCAPE2.0 + GCE)"]
        TOOLS["MediaTools<br/>(IMFSourceReader Probe, Trim, MP4→GIF)"]
    end

    GDI --> REC
    HOOK --> REC
    WASAPI --> REC
    CAM -. "Desktop Composition" .-> GDI
    DRAW -. "Desktop Composition" .-> GDI
    REC --> MF
    REC --> GIF
    MF --> TOOLS
    TOOLS --> GIF
```

### Source Layout

| File | Responsibility |
| :--- | :--- |
| [`src/Program.cs`](src/Program.cs) | `[STAThread]` entry point, DPI awareness, Media Foundation lifecycle, WPF app startup, and `--selftest` CLI verification suite |
| [`src/NativeInterop.cs`](src/NativeInterop.cs) | Win32, GDI, DWM, hooks, hotkeys, WASAPI, and Media Foundation COM interfaces (`[PreserveSig]`) and GUIDs |
| [`src/RecordingEngine.cs`](src/RecordingEngine.cs) | Reusable top-down `DIBSection` capture, `IMFSinkWriter` hardware H.264/AAC pipeline, direct GIF capture, pause/resume clock, screenshots |
| [`src/AudioEngine.cs`](src/AudioEngine.cs) | WASAPI endpoint enumeration, loopback + mic capture threads, float resampling, live VU meters, and silence-safe 48 kHz stereo mixer |
| [`src/InputOverlayTracker.cs`](src/InputOverlayTracker.cs) | Low-level mouse/keyboard hooks and frame compositor for real cursor icon, cursor halo, click ripples, and keystroke OSD |
| [`src/GifWriter.cs`](src/GifWriter.cs) | Standards-compliant looping `GIF89a` muxer (`NETSCAPE2.0` + centisecond Graphic Control Extensions) |
| [`src/MediaTools.cs`](src/MediaTools.cs) | `IMFSourceReader` metadata prober, thumbnailer, frame scrubber, frame-accurate MP4 trimmer, and MP4-to-GIF converter |
| [`src/MainWindow.cs`](src/MainWindow.cs) | Compact dark-studio two-column WPF UI, live zero-allocation scaled preview, recent captures library, system tray, and global hotkeys |
| [`src/Overlays.cs`](src/Overlays.cs) | `RegionSelectorWindow`, `WindowPickerDialog`, `RegionBorderWindow`, `CountdownOverlayWindow`, `AnnotationOverlayWindow`, `RecordingHudWindow` |
| [`src/WebcamOverlayWindow.cs`](src/WebcamOverlayWindow.cs) | Floating draggable Media Foundation webcam PiP bubble with shape, size, and mirror controls |
| [`src/TrimDialogWindow.cs`](src/TrimDialogWindow.cs) | Visual MP4 trimmer and GIF export dialog with debounced live frame scrubbing |
| [`src/ThemeAndIcons.cs`](src/ThemeAndIcons.cs) | Dark studio WPF control templates and crisp vector `Path` icon factory |
| [`src/AppSettings.cs`](src/AppSettings.cs) | Portable `literec.ini` persistence (falls back to `%APPDATA%\LiteRec\literec.ini` if read-only) |
| [`build.ps1`](build.ps1) & [`app.manifest`](app.manifest) | Generates multi-resolution `.ico` and compiles all sources via built-in `.NET Framework 4.8` `csc.exe` with `PerMonitorV2` DPI manifest |

---

## Building from Source

No Visual Studio, .NET SDK, or NuGet packages are required — Windows 10 and 11 already include the 64-bit `csc.exe` compiler and WPF assemblies.

```powershell
git clone https://github.com/cyphare/literec.git
cd literec
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This generates `assets\literec.ico` and compiles the standalone executable to **`dist\LiteRec.exe`** in ~1 second.

### Running the Built-in Automated Self-Test

LiteRec ships with an end-to-end integration test switch (`--selftest`) that exercises device enumeration, real full-screen H.264+AAC recording, pause/resume timestamp continuity, MP4 trimming, MP4-to-GIF and direct GIF encoding, and PNG screenshots:

```powershell
$p = Start-Process -FilePath ".\dist\LiteRec.exe" -ArgumentList "--selftest" -Wait -PassThru -NoNewWindow
Write-Host "ExitCode=$($p.ExitCode)"
```

---

## Portable Configuration

LiteRec stores settings in **`literec.ini`** next to `LiteRec.exe` (making it USB-portable), falling back to `%APPDATA%\LiteRec\literec.ini` if placed in a read-only folder such as `Program Files`. By default, recordings and screenshots are saved to `%USERPROFILE%\Videos\LiteRec`.

---

## Contributing

Contributions, bug reports, and feature ideas are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request — in particular, note that the project intentionally targets built-in **C# 5.0 (`csc.exe`)** so anyone on Windows can build from source with zero SDK installs.

## License

Released under the [MIT License](LICENSE). Copyright © 2026 Arnold ([@cyphare](https://github.com/cyphare)).
