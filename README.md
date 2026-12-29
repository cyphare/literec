<div align="center">
  <img src="docs/assets/literec-icon.png" alt="LiteRec Icon" width="96" height="96" />
  <h1>LiteRec</h1>
  <p><strong>Ultra-lightweight, zero-dependency, hardware-accelerated screen recorder for Windows (<code>~207 KB .exe</code>) and Android (<code>~133 KB .apk</code>).</strong></p>

  <p>
    <a href="https://github.com/cyphare/literec/releases/latest">
      <img src="https://img.shields.io/github/v/release/cyphare/literec?style=flat-square&color=ef4444&label=Release" alt="Latest Release" />
    </a>
    <a href="https://github.com/cyphare/literec/actions/workflows/build.yml">
      <img src="https://img.shields.io/github/actions/workflow/status/cyphare/literec/build.yml?style=flat-square&label=CI%20Build" alt="CI Build Status" />
    </a>
    <img src="https://img.shields.io/badge/Windows%20x64-~207%20KB%20.exe-2563eb?style=flat-square" alt="Windows Size" />
    <img src="https://img.shields.io/badge/Android%2010%2B-~133%20KB%20.apk-10b981?style=flat-square" alt="Android Size" />
    <img src="https://img.shields.io/badge/Dependencies-Zero-3b82f6?style=flat-square" alt="Zero Dependencies" />
    <a href="LICENSE">
      <img src="https://img.shields.io/badge/License-MIT-94a3b8?style=flat-square" alt="MIT License" />
    </a>
  </p>

  <p>
    <a href="https://github.com/cyphare/literec/releases/latest/download/LiteRec.exe"><strong>Download Windows (.exe)</strong></a> &nbsp;&middot;&nbsp;
    <a href="https://github.com/cyphare/literec/releases/latest/download/LiteRec-android.apk"><strong>Download Android (.apk)</strong></a> &nbsp;&middot;&nbsp;
    <a href="#features">Features</a> &nbsp;&middot;&nbsp;
    <a href="#android-permissions--quick-start">Android Guide</a> &nbsp;&middot;&nbsp;
    <a href="#building-from-source">Build from Source</a>
  </p>
</div>

---

## Screenshots

### Windows Desktop Studio (`~207 KB` Portable `.exe`)

<p align="center">
  <img src="docs/screenshots/studio-main.png" alt="LiteRec Windows Dark Studio" width="840" />
</p>

<p align="center">
  <img src="docs/screenshots/recording-hud.png" alt="LiteRec Windows Floating Capture-Invisible HUD" width="380" />
</p>

<p align="center">
  <em>Windows Studio UI + capture-invisible floating recording HUD (<code>WDA_EXCLUDEFROMCAPTURE</code>).</em>
</p>

### Android Mobile Studio (`~133 KB` Universal `.apk`)

<p align="center">
  <img src="docs/screenshots/android-mobile.png" alt="LiteRec Android Dark Studio and Captures Library" width="840" />
</p>

<p align="center">
  <em>Android 10+ pure-Kotlin native Dark Studio UI, Dual Internal + Mic Audio Mixer, Captures Library, edge-snapping Floating HUD, and Camera2 Facecam PiP.</em>
</p>

---

## Why LiteRec?

Most screen recorders bundle **100–400 MB** of Electron, Chromium, Jetpack Compose, or FFmpeg binaries. **LiteRec** talks directly to native OS multimedia engines on both platforms — **Windows Media Foundation + WASAPI + WPF** on desktop and **MediaProjection + MediaCodec + AudioPlaybackCapture + Camera2** on mobile — delivering every essential recording, overlay, audio mixing, trimming, and GIF export tool in **kilobytes instead of hundreds of megabytes**.

| Capability | LiteRec Windows | LiteRec Android | Typical Recorders |
| :--- | :---: | :---: | :---: |
| **Binary Footprint** | **~207 KB** (`.exe`) | **~133 KB** (`.apk`, universal) | 40 MB – 400+ MB |
| **External Dependencies** | **Zero** (built-in .NET 4.8 + MF) | **Zero** (platform SDK + R8) | FFmpeg / Electron / Compose |
| **Hardware Video Encoding** | H.264 (QuickSync / GPU MFT) | H.264 & H.265 / HEVC (`MediaCodec`) | Often CPU-heavy or bundled |
| **Dual Audio Mixing (System + Mic)** | 48 kHz WASAPI Loopback + Mic | 48 kHz Internal Playback + Mic | Limited or virtual cables |
| **Live Overlays & Facecam PiP** | Invisible HUD, Draw, Clicks, Keys, Webcam | Floating Pill, Draw, Camera2 PiP | Paid or separate apps |
| **Built-in Trimmer & Looping GIF** | Frame Scrubbing Trim + `GIF89a` | Lossless Zero-Reencode Trim + `GIF89a` | External editor required |

---

## Features

### Windows (`LiteRec.exe`)
- **Flexible Capture Targets**: Full Screen (multi-monitor), Custom Region (crosshair selector with aspect presets `Free / 16:9 / 4:3 / 1:1 / 9:16 / 1280×720 / 800×600`, rule-of-thirds guides, live pixel badge), Specific Window (`DWMWA_EXTENDED_FRAME_BOUNDS` + movement tracking), and Instant PNG + Clipboard Screenshot.
- **Hardware MP4 & Looping GIF**: Native Media Foundation `IMFSinkWriter` H.264 + AAC (160 kbps) with software fallback, plus direct `GIF89a` + `NETSCAPE2.0` recording (`15/24/30/60` FPS, `3/6/12/20` Mbps, optional Auto-Stop timer).
- **Dual-Stream WASAPI Audio Mixer**: Simultaneous System Audio loopback + Microphone with device selectors, live VU meters, `0%–200%` gain sliders, live mic mute, and silence-safe 48 kHz stereo mixing.
- **Tutorial & Zero-Interference UX**: Capture-invisible floating mini-HUD & region border (`WDA_EXCLUDEFROMCAPTURE`), Pause/Resume continuity, live on-screen annotations (`Ctrl+Shift+D`), draggable Webcam PiP, real cursor + halo + click ripples + keystroke OSD, 3-2-1 countdown, global hotkeys, and System Tray.
- **Recent Captures & Editor**: Thumbnails, one-click Copy File to Clipboard (`Ctrl+V` straight into Discord/Slack/GitHub), visual MP4 trimmer with frame scrubbing, and MP4-to-GIF exporter.

### Android (`LiteRec-android.apk`)
- **Hardware Surface Capture (`MediaProjection` + `MediaCodec`)**: Zero-copy GPU-to-encoder pipeline supporting `H.264` or `H.265 / HEVC`, `720p` / `1080p` / `Native` (auto-aligned to even dimensions), `24` / `30` / `60` FPS, `Light / Balanced / High / Ultra` bitrates, and seamless Pause/Resume with IDR sync-frame requests.
- **Internal Audio + Microphone Mixer**: Mixes **Internal Device Audio** (`AudioPlaybackCaptureConfiguration`, Android 10+) and **Microphone** (`AudioRecord`, stereo/mono auto-fallback) into `48 kHz` Stereo AAC (`160 kbps`) with `0%–200%` gain sliders, live VU bars, and live HUD mic mute.
- **Floating Edge HUD, Live Drawing & Camera2 Facecam PiP**:
  - Edge-snapping floating pill with optional auto-collapse to a compact recording dot (`Pause/Resume`, `Stop`, `Draw`, `Mic Mute`, `Facecam`).
  - Full-screen live annotation canvas (`Pen`, `Highlighter`, `Arrow`, `Box`, `Circle`, 5 colors, `Undo`, `Clear`, instant pass-through toggle).
  - Draggable `Camera2` Facecam bubble (tap to flip Front/Back camera, toggle Circle / Rounded Card, cycle S/M/L sizes, or close).
- **Quick Controls & Safety**: Android **Quick Settings Tile** (`TileService`) for 1-tap recording from any app, rich low-priority notification actions (`Pause/Resume`, `Stop & Save`), optional **Shake-to-Stop**, **Screen-Off Auto-Save**, and 3-2-1 countdown.
- **Built-in Library, Lossless Trimmer & GIF Exporter**: Lists captures from `Movies/LiteRec` & `Pictures/LiteRec` via `MediaStore`, instant PNG screenshots, fast zero-reencode lossless MP4 trimming (`MediaExtractor` + `MediaMuxer`), pure-Kotlin `GIF89a` + `NETSCAPE2.0` converter, and Android Share Sheet.

---

## Quick Start & Downloads

| Platform | Download | Requirements |
| :--- | :--- | :--- |
| **Windows 10 / 11 (x64)** | [**`LiteRec.exe`**](https://github.com/cyphare/literec/releases/latest/download/LiteRec.exe) (`~207 KB`) | Windows 10 2004+ / Windows 11 x64 (.NET 4.8 preinstalled) |
| **Android (Universal)** | [**`LiteRec-android.apk`**](https://github.com/cyphare/literec/releases/latest/download/LiteRec-android.apk) (`~133 KB`) | Android 10+ (API 29+), works on all ABIs (`arm64`, `armv7`, `x86_64`) |
| **Checksums** | [**`SHA256SUMS.txt`**](https://github.com/cyphare/literec/releases/latest/download/SHA256SUMS.txt) | Verify integrity of both binaries |

### Windows Global Hotkeys

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + Shift + R` | Start / Stop recording |
| `Ctrl + Shift + P` | Pause / Resume recording |
| `Ctrl + Shift + D` | Toggle live screen drawing / annotation mode |
| `Ctrl + Shift + S` | Capture instant PNG screenshot + copy to clipboard |
| `Ctrl + Z` *(Draw Mode)* | Undo last stroke |
| `Esc` | Cancel region / countdown or exit Draw Mode to click-through |

### Android Permissions & Quick Start

1. Download **`LiteRec-android.apk`** on your phone and install it (enable *Install unknown apps* for your browser/files app if prompted).
2. Open **LiteRec** and tap any amber permission pill at the top to enable optional features:
   - **Audio (`RECORD_AUDIO`)** — enables Internal System Audio + Microphone recording (video-only recording works without it).
   - **Overlay (`SYSTEM_ALERT_WINDOW`)** — enables Floating HUD Pill, 3-2-1 Countdown, Live Screen Drawing, and Facecam PiP (Notification & Quick Settings Tile still work without it).
   - **Camera (`CAMERA`)** — enables the optional draggable Facecam PiP bubble.
   - **Notifications (`POST_NOTIFICATIONS`, Android 13+)** — shows live Pause/Resume/Stop controls in the notification shade.
3. *(Optional)* Pull down Android's Quick Settings panel → **Edit** → drag the **LiteRec** tile into your active tiles for 1-tap recording from anywhere!

> **Android 14+ Foreground Service Safety:** LiteRec dynamically computes its `foregroundServiceType` at runtime (`MEDIA_PROJECTION`, adding `MICROPHONE` or `CAMERA` only when granted and active) and registers `MediaProjection.Callback` before creating any `VirtualDisplay`.

---

## Architecture

```mermaid
flowchart LR
    subgraph Windows["Windows Desktop (~207 KB .exe)"]
        W_CAP["GDI Top-Down DIBSection + Hooks<br/>(Cursor, Halo, Ripples, Keys, Draw, Webcam)"]
        W_AUD["WASAPI Dual Mixer<br/>(Loopback + Mic → 48 kHz PCM)"]
        W_ENC["Media Foundation IMFSinkWriter<br/>(Hardware H.264 + AAC) & GIF89a"]
        W_CAP --> W_ENC
        W_AUD --> W_ENC
    end

    subgraph Android["Android Mobile (~133 KB .apk)"]
        A_CAP["MediaProjection → VirtualDisplay Surface<br/>(+ Floating HUD, Draw Canvas, Camera2 PiP)"]
        A_AUD["AudioPlaybackCapture + MIC<br/>(48 kHz Stereo PCM → Hardware AAC)"]
        A_ENC["MediaCodec (H.264/HEVC) + MediaMuxer<br/>→ MediaStore + Lossless Trim + GIF89a"]
        A_CAP --> A_ENC
        A_AUD --> A_ENC
    end
```

### Repository Structure

```text
literec/
├── src/                      # Windows C# 5.0 WPF + Media Foundation + WASAPI sources (13 files)
├── build.ps1                 # Zero-SDK Windows build script (built-in .NET 4.8 csc.exe)
├── app.manifest              # Windows PerMonitorV2 DPI-awareness manifest
├── android/                  # Self-contained Android Gradle project (pure Kotlin, zero heavy deps)
│   ├── app/src/main/         # HardwareAvRecorder, AudioMixerEngine, Overlays, Services, Dark Studio UI
│   ├── app/src/test/         # JVM JUnit tests (GIF89a LZW round-trip, AudioMixer, FGS/PTS math)
│   └── README.md             # Android-specific guide & build notes
├── docs/                     # App icon PNG & Windows/Android UI screenshots
├── .github/workflows/        # Unified CI & Release pipeline (windows-latest + ubuntu-latest)
├── CHANGELOG.md
├── CONTRIBUTING.md
└── LICENSE                   # MIT
```

---

## Building from Source

### Windows (`dist\LiteRec.exe`)
No Visual Studio or .NET SDK needed — uses the built-in Windows `.NET Framework 4.8` `csc.exe`:

```powershell
git clone https://github.com/cyphare/literec.git
cd literec
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Optional: run the 6-part automated self-test suite
$out = Join-Path $env:TEMP "literec_test.txt"
$p = Start-Process -FilePath ".\dist\LiteRec.exe" -ArgumentList "--selftest" -Wait -PassThru -RedirectStandardOutput $out
Get-Content $out; Remove-Item $out -Force
```

### Android (`android/app/build/outputs/apk/release/app-release.apk`)
Requires **JDK 17** and **Android SDK Platform 34** (auto-generates a release keystore in `app/build/keystore/` if `SIGNING_KEY_STORE_PATH` is unset):

```bash
cd android
./gradlew testReleaseUnitTest assembleRelease
```

---

## Contributing & License

Contributions, bug reports, and feature ideas are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md).

Released under the [MIT License](LICENSE). Copyright © 2026 Arnold ([@cyphare](https://github.com/cyphare)).
