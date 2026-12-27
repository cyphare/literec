# Contributing to LiteRec

Thank you for your interest in contributing to **LiteRec**!

## Core Design Principles

1. **Stay Featherweight & Zero-Dependency**: LiteRec must remain a single, small, portable Windows x64 executable with zero external DLLs, NuGet packages, or bundled binaries (no FFmpeg, Electron, or external runtimes).
2. **C# 5.0 Compatibility (Important)**: `build.ps1` compiles using the built-in Windows `.NET Framework 4.8` compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`), which supports **C# 5.0** syntax so any Windows user can build from source without installing Visual Studio or a .NET SDK.
   - Avoid C# 6+ syntax: no `$"..."` interpolated strings (use `string.Format`), no `?.` null-conditional operator, no `nameof(...)`, no inline `out int x`, no expression-bodied members (`=>`), no auto-property initializers, no `using var`, and no `is Type name` pattern matching.
3. **Strict Resource Cleanup**: Always pair GDI allocations (`CreateDIBSection`, `GetIconInfo`'s `hbmMask`/`hbmColor`, `CopyIcon`, `GetDC`) and COM objects (`Marshal.ReleaseComObject`) with deterministic cleanup in `finally` blocks.
4. **COM Interop Safety**: Every `[ComImport]` method returning `int` (`HRESULT`) in `src/NativeInterop.cs` must be annotated with `[PreserveSig]`.

## Local Development Workflow

1. Fork the repository and create a feature branch:
   ```bash
   git checkout -b feat/my-improvement
   ```
2. Make your changes inside `src/`.
3. Build the executable:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
4. Verify with the built-in end-to-end self-test suite:
   ```powershell
   $out = Join-Path $env:TEMP "literec_test.txt"
   $p = Start-Process -FilePath ".\dist\LiteRec.exe" -ArgumentList "--selftest" -Wait -PassThru -RedirectStandardOutput $out
   Get-Content $out; Remove-Item $out -Force
   Write-Host "ExitCode=$($p.ExitCode)"
   ```
   Ensure all 6 checks report `[PASS]` and `ExitCode=0`.
5. Launch `dist\LiteRec.exe` manually to verify UI layout and responsiveness (including on `1366×768` and high-DPI displays).
6. Commit your changes clearly and open a Pull Request.

## Reporting Bugs

Please use the [Bug Report](.github/ISSUE_TEMPLATE/bug_report.md) template and include your Windows build (`winver`), display resolution/DPI scaling, GPU, and audio device details.
