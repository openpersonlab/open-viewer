[CmdletBinding()]
param(
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $root "dist"
}

$cscCandidates = @(
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw ".NET Framework 4.x csc.exe를 찾을 수 없습니다."
}

$frameworkDir = Split-Path -Parent $csc
$wpfDir = Join-Path $frameworkDir "WPF"
$presentationCore = Join-Path $wpfDir "PresentationCore.dll"
$windowsBase = Join-Path $wpfDir "WindowsBase.dll"
if (-not (Test-Path $presentationCore) -or -not (Test-Path $windowsBase)) {
    throw "WPF WIC 참조 어셈블리(PresentationCore.dll / WindowsBase.dll)를 찾을 수 없습니다."
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$objDir = Join-Path $root "obj"
New-Item -ItemType Directory -Force -Path $objDir | Out-Null

# 클린룸 프로그램 아이콘 생성 (멀티 해상도 PNG-in-ICO: 16, 32, 48, 256)
function New-OpenViewerIcon {
    param([string]$IconPath)
    Add-Type -AssemblyName System.Drawing
    $sizes = @(16, 32, 48, 256)
    $pngList = New-Object System.Collections.Generic.List[byte[]]

    foreach ($sz in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $pad = [math]::Max(1, [int][math]::Round($sz * 0.06))
        $w = $sz - ($pad * 2)
        $radius = [math]::Max(2, [int][math]::Round($sz * 0.20))

        $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $radius * 2
        $gp.AddArc($pad, $pad, $d, $d, 180, 90)
        $gp.AddArc($pad + $w - $d, $pad, $d, $d, 270, 90)
        $gp.AddArc($pad + $w - $d, $pad + $w - $d, $d, $d, 0, 90)
        $gp.AddArc($pad, $pad + $w - $d, $d, $d, 90, 90)
        $gp.CloseFigure()

        $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
        $g.FillPath($bgBrush, $gp)

        # 상단 좌우 분할 브랜드 바
        $barH = [math]::Max(2, [int][math]::Round($sz * 0.11))
        $halfW = [int][math]::Floor($w / 2)
        $g.SetClip($gp)
        $bLeft = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 0, 119, 182))
        $bRight = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 41, 182, 246))
        $g.FillRectangle($bLeft, $pad, $pad, $halfW, $barH)
        $g.FillRectangle($bRight, $pad + $halfW, $pad, $w - $halfW, $barH)
        $g.ResetClip()

        # 라이트 카드 외곽 테두리 (#DCE5EF / #0077B6 톤)
        $outerPenW = [math]::Max(1.0, $sz * 0.04)
        $outerPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 196, 213, 229), [float]$outerPenW)
        $g.DrawPath($outerPen, $gp)

        # 내부 사진 프레임과 산/태양 심볼 (밝은 배경용 진한 네이비 프레임 + 브랜드 블루)
        $fx = [int][math]::Round($sz * 0.20)
        $fy = [int][math]::Round($sz * 0.27)
        $fw = $sz - ($fx * 2)
        $fh = [int][math]::Round($sz * 0.53)
        $innerBg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 247, 250))
        $g.FillRectangle($innerBg, $fx, $fy, $fw, $fh)
        $penW = [math]::Max(1.2, $sz * 0.055)
        $framePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 11, 30, 56), [float]$penW)
        $g.DrawRectangle($framePen, $fx, $fy, $fw, $fh)

        # 산 실루엣
        $m1 = @(
            (New-Object System.Drawing.PointF([float]($fx + $fw * 0.06), [float]($fy + $fh * 0.92))),
            (New-Object System.Drawing.PointF([float]($fx + $fw * 0.37), [float]($fy + $fh * 0.42))),
            (New-Object System.Drawing.PointF([float]($fx + $fw * 0.64), [float]($fy + $fh * 0.92)))
        )
        $m2 = @(
            (New-Object System.Drawing.PointF([float]($fx + $fw * 0.44), [float]($fy + $fh * 0.92))),
            (New-Object System.Drawing.PointF([float]($fx + $fw * 0.70), [float]($fy + $fh * 0.52))),
            (New-Object System.Drawing.PointF([float]($fx + $fw * 0.94), [float]($fy + $fh * 0.92)))
        )
        $g.FillPolygon($bLeft, $m1)
        $g.FillPolygon($bRight, $m2)

        # 태양 포인트
        $sunR = [math]::Max(1.5, $sz * 0.075)
        $sunX = [float]($fx + $fw * 0.72 - $sunR)
        $sunY = [float]($fy + $fh * 0.25 - $sunR)
        $sunBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 41, 182, 246))
        $g.FillEllipse($sunBrush, $sunX, $sunY, [float]($sunR * 2), [float]($sunR * 2))

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngList.Add($ms.ToArray())

        $ms.Dispose()
        $sunBrush.Dispose()
        $framePen.Dispose()
        $innerBg.Dispose()
        $outerPen.Dispose()
        $bRight.Dispose()
        $bLeft.Dispose()
        $bgBrush.Dispose()
        $gp.Dispose()
        $g.Dispose()
        $bmp.Dispose()
    }

    $fs = [System.IO.File]::Create($IconPath)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        # ICONDIR header
        $bw.Write([uint16]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]$sizes.Count)

        $offset = 6 + (16 * $sizes.Count)
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $sz = $sizes[$i]
            $bytes = $pngList[$i]
            $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
            $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
            $bw.Write([byte]0)
            $bw.Write([byte]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]32)
            $bw.Write([uint32]$bytes.Length)
            $bw.Write([uint32]$offset)
            $offset += $bytes.Length
        }
        foreach ($bytes in $pngList) {
            $bw.Write($bytes)
        }
    }
    finally {
        $bw.Dispose()
        $fs.Dispose()
    }
}

$iconPath = Join-Path $objDir "OpenViewer.ico"
New-OpenViewerIcon -IconPath $iconPath

$exeName = "OpenViewer.exe"
$exePath = Join-Path $OutDir $exeName
$manifestPath = Join-Path $root "app.manifest"
$srcDir = Join-Path $root "src"
$sources = Get-ChildItem -Path $srcDir -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
if (-not $sources -or $sources.Count -eq 0) {
    throw "src 디렉터리에 컴파일할 .cs 파일이 없습니다."
}

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/utf8output",
    "/langversion:5",
    "/out:$exePath",
    "/win32manifest:$manifestPath",
    "/win32icon:$iconPath",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Xaml.dll",
    "/reference:$presentationCore",
    "/reference:$windowsBase"
) + $sources

Write-Host "[build] 컴파일 중: $exePath"
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe 빌드가 실패했습니다 (종료 코드: $LASTEXITCODE)."
}

$hash = (Get-FileHash -Path $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaPath = Join-Path $OutDir "SHA256.txt"
$shaLine = "$hash  $exeName"
[System.IO.File]::WriteAllText($shaPath, $shaLine + [Environment]::NewLine, (New-Object System.Text.UTF8Encoding($false)))

$sizeKB = [math]::Round((Get-Item $exePath).Length / 1024.0, 1)
Write-Host "[build] 완료: $exePath ($sizeKB KB)"
Write-Host "[build] SHA-256: $shaLine"
