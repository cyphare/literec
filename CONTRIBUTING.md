# Contributing to LiteRec

Thank you for your interest in contributing to **LiteRec**!

## Core Design Principles

1. **Stay Featherweight & Zero-Dependency**:
   - **Windows (`src/`)**: Must remain a single portable x64 `.exe` (< 500 KB) with zero external DLLs, NuGet packages, or bundled FFmpeg/Electron binaries.
   - **Android (`android/`)**: Must remain a pure-Kotlin native platform SDK universal `.apk` (< 1 MB) with zero Compose, AndroidX, or native `.so` bloat.
2. **Windows C# 5.0 Compatibility**: `build.ps1` compiles with built-in `.NET Framework 4.8` `csc.exe`, which targets **C# 5.0** so anyone on Windows can build with zero SDK installation. Avoid C# 6+ syntax (`$""`, `?.`, `nameof`, inline `out int`, expression-bodied members, auto-property initializers, `using var`, `is Type x`).
3. **Android 10–14+ Safety**:
   - Always call `Service.startForeground(id, notif, types)` **before** `getMediaProjection(...)`.
   - Always register `MediaProjection.Callback` **before** `createVirtualDisplay(...)`.
   - Compute dynamic `foregroundServiceType` via `FgsTypeHelper.computeServiceTypes(...)` so ungranted `RECORD_AUDIO` or `CAMERA` permissions never throw a `SecurityException` on Android 14+.
4. **Strict Resource Cleanup**: Always release GDI handles, COM objects (`[PreserveSig]` required on all `[ComImport]` methods returning `HRESULT`), `MediaCodec`, `VirtualDisplay`, `CameraDevice`, and `AudioRecord` deterministically.

## Local Development Workflow

### Windows
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
$out = Join-Path $env:TEMP "literec_test.txt"
$p = Start-Process -FilePath ".\dist\LiteRec.exe" -ArgumentList "--selftest" -Wait -PassThru -RedirectStandardOutput $out
Get-Content $out; Remove-Item $out -Force
```

### Android
```bash
cd android
./gradlew testReleaseUnitTest assembleRelease
```

## Reporting Bugs

Use the [Bug Report](.github/ISSUE_TEMPLATE/bug_report.md) template and include your platform (Windows build or Android version/device), display resolution, and reproduction steps.
