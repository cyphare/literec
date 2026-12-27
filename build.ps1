$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcDir = Join-Path $Root "src"
$AssetsDir = Join-Path $Root "assets"
$DistDir = Join-Path $Root "dist"
$IconPath = Join-Path $AssetsDir "literec.ico"
$ManifestPath = Join-Path $Root "app.manifest"
$OutExe = Join-Path $DistDir "LiteRec.exe"

New-Item -ItemType Directory -Force -Path $AssetsDir | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

# 1. Generate multi-resolution PNG-compressed ICO (16, 32, 48, 256)
Add-Type -AssemblyName System.Drawing

function New-IconPngBytes([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [Math]::Max(1, [int]($size * 0.06))
    $w = $size - ($pad * 2)
    $r = [Math]::Max(3, [int]($w * 0.24))

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, $r * 2, $r * 2, 180, 90)
    $path.AddArc($pad + $w - $r * 2, $pad, $r * 2, $r * 2, 270, 90)
    $path.AddArc($pad + $w - $r * 2, $pad + $w - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc($pad, $pad + $w - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()

    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.Point(0, 0)),
        (New-Object System.Drawing.Point($size, $size)),
        [System.Drawing.Color]::FromArgb(255, 22, 30, 48),
        [System.Drawing.Color]::FromArgb(255, 11, 15, 23)
    )
    $g.FillPath($bgBrush, $path)

    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 48, 63, 94), [Math]::Max(1.0, $size * 0.035))
    $g.DrawPath($borderPen, $path)

    # Outer soft red halo ring
    $ringSize = [int]($size * 0.56)
    $ringPos = [int](($size - $ringSize) / 2)
    $haloBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(72, 239, 68, 68))
    $g.FillEllipse($haloBrush, $ringPos, $ringPos, $ringSize, $ringSize)

    # Crisp red record dot
    $dotSize = [int]($size * 0.36)
    $dotPos = [int](($size - $dotSize) / 2)
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 239, 68, 68))
    $g.FillEllipse($dotBrush, $dotPos, $dotPos, $dotSize, $dotSize)

    # Specular highlight
    if ($size -ge 32) {
        $hiSize = [Math]::Max(2, [int]($dotSize * 0.28))
        $hiBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(140, 255, 255, 255))
        $g.FillEllipse($hiBrush, [int]($dotPos + $dotSize * 0.22), [int]($dotPos + $dotSize * 0.18), $hiSize, $hiSize)
        $hiBrush.Dispose()
    }

    $dotBrush.Dispose()
    $haloBrush.Dispose()
    $borderPen.Dispose()
    $bgBrush.Dispose()
    $path.Dispose()
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $bytes = $ms.ToArray()
    $ms.Dispose()
    return ,$bytes
}

$sizes = @(16, 32, 48, 256)
$pngs = @()
foreach ($sz in $sizes) {
    $pngs += ,(New-IconPngBytes $sz)
}

$icoStream = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($icoStream)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $data = $pngs[$i]
    $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($dimByte)
    $bw.Write($dimByte)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngs[$i])
}
$bw.Flush()
[System.IO.File]::WriteAllBytes($IconPath, $icoStream.ToArray())
$bw.Dispose()
$icoStream.Dispose()
Write-Host "Generated icon: $IconPath"

# 2. Compile C# 5.0 WPF x64 native executable
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$csFiles = Get-ChildItem -Path $SrcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
if ($csFiles.Count -eq 0) {
    throw "No .cs source files found in $SrcDir"
}

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/out:$OutExe",
    "/win32icon:$IconPath",
    "/win32manifest:$ManifestPath",
    "/r:System.dll",
    "/r:System.Core.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Xaml.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll"
) + $csFiles

Write-Host "Compiling $($csFiles.Count) C# source files..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

$fi = Get-Item $OutExe
Write-Host ("Build succeeded: {0} ({1:N0} bytes / {2:N1} KB)" -f $fi.FullName, $fi.Length, ($fi.Length / 1024.0))
