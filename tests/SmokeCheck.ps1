[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$buildScript = Join-Path $root "build.ps1"
$distDir = Join-Path $root "dist"
$exeName = "OpenViewer.exe"
$exePath = Join-Path $distDir $exeName
$shaPath = Join-Path $distDir "SHA256.txt"

$passed = 0
function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) {
        throw "[FAIL] $Message"
    }
    $script:passed++
    Write-Host "  [PASS] $Message"
}

Write-Host "=== 1. 프로덕션 빌드 및 SHA-256 무결성 검증 ==="
& powershell -NoProfile -ExecutionPolicy Bypass -File $buildScript
if ($LASTEXITCODE -ne 0) { throw "build.ps1 실행 실패" }

Assert-True (Test-Path $exePath) "dist\OpenViewer.exe 생성 확인"
Assert-True (Test-Path $shaPath) "dist\SHA256.txt 생성 확인"

$exeSizeKB = [math]::Round((Get-Item $exePath).Length / 1024.0, 1)
Assert-True ($exeSizeKB -gt 20 -and $exeSizeKB -le 500) "단일 실행 파일 경량 크기 확인 ($exeSizeKB KB <= 500 KB)"

$actualHash = (Get-FileHash -Path $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaContent = (Get-Content -Path $shaPath -Raw).Trim()
Assert-True ($shaContent -eq "$actualHash  $exeName") "SHA256.txt 해시 무결성 일치"

Write-Host ""
Write-Host "=== 2. 핵심 모듈 자동 회귀 검증 (프로덕션 어셈블리 로드) ==="
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.Application]::EnableVisualStyles()

$asm = [System.Reflection.Assembly]::LoadFrom($exePath)
$tEngine = $asm.GetType("OpenViewer.ImageEngine")
$tCache = $asm.GetType("OpenViewer.ImageCache")
$tSettings = $asm.GetType("OpenViewer.AppSettings")
$tBatchOpt = $asm.GetType("OpenViewer.BatchOptions")
$tThemeMode = $asm.GetType("OpenViewer.ThemeMode")
$tWheelMode = $asm.GetType("OpenViewer.WheelMode")
$tResizeMode = $asm.GetType("OpenViewer.BatchResizeMode")
$tMainForm = $asm.GetType("OpenViewer.MainForm")
$tBatchForm = $asm.GetType("OpenViewer.BatchForm")
$tSettingsDlg = $asm.GetType("OpenViewer.SettingsDialog")
$tResizeDlg = $asm.GetType("OpenViewer.ResizeDialog")
$tPalette = $asm.GetType("OpenViewer.ThemePalette")
$tAssoc = $asm.GetType("OpenViewer.FileAssocHelper")

# FileAssocHelper.RefreshRegisteredPathIfNeeded 안전 가드 확인 (비존재 경로 -> false 반환)
Assert-True ($tAssoc::RefreshRegisteredPathIfNeeded("") -eq $false) "FileAssocHelper.RefreshRegisteredPathIfNeeded 빈 경로 안전 처리"
Assert-True ($tAssoc::RefreshRegisteredPathIfNeeded("Z:\nonexistent_openviewer.exe") -eq $false) "FileAssocHelper.RefreshRegisteredPathIfNeeded 미존재 경로 안전 처리"

$tmpRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("OpenViewer_Smoke_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmpRoot | Out-Null

function New-SolidPng {
    param([string]$Path, [int]$W, [int]$H, [System.Drawing.Color]$Color)
    $b = New-Object System.Drawing.Bitmap($W, $H)
    $g = [System.Drawing.Graphics]::FromImage($b)
    $g.Clear($Color)
    $g.Dispose()
    $b.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $b.Dispose()
}

function New-ExifJpeg {
    param([string]$Path, [int]$W, [int]$H, [uint16]$Orientation, [bool]$AddGps)
    $b = New-Object System.Drawing.Bitmap($W, $H)
    $g = [System.Drawing.Graphics]::FromImage($b)
    $g.Clear([System.Drawing.Color]::FromArgb(40, 50, 60))
    # 좌상단 빨강 사각형(회전 위치 검증용 마커)
    $br = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 240, 20, 20))
    $g.FillRectangle($br, 0, 0, 20, 20)
    $br.Dispose()
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $b.Dispose()

    # PropertyItem 템플릿 생성 (비공개 생성자 리플렉션)
    $piCtor = [System.Drawing.Imaging.PropertyItem].GetConstructor(
        [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::NonPublic,
        $null, [Type[]]@(), $null)

    $ms.Position = 0
    $jpgImg = [System.Drawing.Image]::FromStream($ms)

    $piOrient = $piCtor.Invoke(@())
    $piOrient.Id = 0x0112
    $piOrient.Type = 3
    $piOrient.Value = [BitConverter]::GetBytes([uint16]$Orientation)
    $piOrient.Len = $piOrient.Value.Length
    $jpgImg.SetPropertyItem($piOrient)

    if ($AddGps) {
        $piMake = $piCtor.Invoke(@())
        $piMake.Id = 0x010F
        $piMake.Type = 2
        $piMake.Value = [System.Text.Encoding]::ASCII.GetBytes("TestCam`0")
        $piMake.Len = $piMake.Value.Length
        $jpgImg.SetPropertyItem($piMake)

        $piGpsRef = $piCtor.Invoke(@())
        $piGpsRef.Id = 0x0001
        $piGpsRef.Type = 2
        $piGpsRef.Value = [System.Text.Encoding]::ASCII.GetBytes("N`0")
        $piGpsRef.Len = $piGpsRef.Value.Length
        $jpgImg.SetPropertyItem($piGpsRef)
    }

    $jpgImg.Save($Path, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $jpgImg.Dispose()
    $ms.Dispose()
}

function New-AnimatedGif2Frames {
    param([string]$Path)
    # 최소 유효 2프레임 GIF89a (2x2 픽셀, 프레임1=빨강, 프레임2=파랑)
    [byte[]]$gifBytes = @(
        0x47,0x49,0x46,0x38,0x39,0x61, # GIF89a
        0x02,0x00,0x02,0x00,           # 2x2
        0x91,0x00,0x00,                # GCT flag, 4 colors
        0xFF,0x00,0x00,                # Color 0: Red
        0x00,0x00,0xFF,                # Color 1: Blue
        0x00,0xFF,0x00,                # Color 2: Green
        0xFF,0xFF,0xFF,                # Color 3: White
        # Netscape 2.0 loop extension
        0x21,0xFF,0x0B,0x4E,0x45,0x54,0x53,0x43,0x41,0x50,0x45,0x32,0x2E,0x30,
        0x03,0x01,0x00,0x00,0x00,
        # Frame 1 GCE (100ms)
        0x21,0xF9,0x04,0x04,0x0A,0x00,0x00,0x00,
        # Frame 1 Image Descriptor (0,0,2x2)
        0x2C,0x00,0x00,0x00,0x00,0x02,0x00,0x02,0x00,0x00,
        0x02,0x02,0x44,0x01,0x00,
        # Frame 2 GCE (100ms)
        0x21,0xF9,0x04,0x04,0x0A,0x00,0x00,0x00,
        # Frame 2 Image Descriptor (0,0,2x2)
        0x2C,0x00,0x00,0x00,0x00,0x02,0x00,0x02,0x00,0x00,
        0x02,0x02,0x4C,0x01,0x00,
        # Trailer
        0x3B
    )
    [System.IO.File]::WriteAllBytes($Path, $gifBytes)
}

try {
    # 2-1. 자연 정렬 및 폴더 탐색
    $sortDir = Join-Path $tmpRoot "sort"
    New-Item -ItemType Directory -Force -Path $sortDir | Out-Null
    foreach ($n in @("10.png", "2.png", "1.png", "20.png")) {
        New-SolidPng -Path (Join-Path $sortDir $n) -W 32 -H 32 -Color ([System.Drawing.Color]::SteelBlue)
    }
    Set-Content -Path (Join-Path $sortDir "notes.txt") -Value "ignore"
    $listed = $tEngine::ListFolderImages($sortDir)
    $names = @($listed | ForEach-Object { [System.IO.Path]::GetFileName($_) })
    Assert-True (($names -join ",") -eq "1.png,2.png,10.png,20.png") "자연 정렬(1, 2, 10, 20) 및 비이미지 제외 정확성"

    # 2-2. EXIF Orientation (90°/180°/270°) 자동 회전 정확성
    $exifDir = Join-Path $tmpRoot "exif"
    New-Item -ItemType Directory -Force -Path $exifDir | Out-Null
    $p90 = Join-Path $exifDir "rot90.jpg"
    $p180 = Join-Path $exifDir "rot180.jpg"
    $p270 = Join-Path $exifDir "rot270.jpg"
    New-ExifJpeg -Path $p90 -W 80 -H 40 -Orientation 6 -AddGps $true
    New-ExifJpeg -Path $p180 -W 80 -H 40 -Orientation 3 -AddGps $false
    New-ExifJpeg -Path $p270 -W 80 -H 40 -Orientation 8 -AddGps $false

    $img90 = $tEngine::LoadImage($p90)
    try {
        Assert-True (-not $img90.IsError -and $img90.Image.Width -eq 40 -and $img90.Image.Height -eq 80) "EXIF Orientation 6 (90° CW) 해상도 회전(80x40 -> 40x80)"
        $px = ([System.Drawing.Bitmap]$img90.Image).GetPixel(35, 5)
        Assert-True ($px.R -gt 180 -and $px.B -lt 80) "EXIF Orientation 6 픽셀 방향 정확성(우상단 마커)"
        Assert-True ($img90.Meta.HasGps -and $img90.Meta.CameraModel -eq "TestCam") "EXIF GPS/카메라 메타데이터 추출"
    } finally { $img90.Dispose() }

    $img180 = $tEngine::LoadImage($p180)
    try {
        Assert-True (-not $img180.IsError -and $img180.Image.Width -eq 80 -and $img180.Image.Height -eq 40) "EXIF Orientation 3 (180°) 해상도 유지"
        $px = ([System.Drawing.Bitmap]$img180.Image).GetPixel(75, 35)
        Assert-True ($px.R -gt 180 -and $px.B -lt 80) "EXIF Orientation 3 픽셀 방향 정확성(우하단 마커)"
    } finally { $img180.Dispose() }

    $img270 = $tEngine::LoadImage($p270)
    try {
        Assert-True (-not $img270.IsError -and $img270.Image.Width -eq 40 -and $img270.Image.Height -eq 80) "EXIF Orientation 8 (270° CW) 해상도 회전(80x40 -> 40x80)"
        $px = ([System.Drawing.Bitmap]$img270.Image).GetPixel(5, 75)
        Assert-True ($px.R -gt 180 -and $px.B -lt 80) "EXIF Orientation 8 픽셀 방향 정확성(좌하단 마커)"
    } finally { $img270.Dispose() }

    # 2-3. 움직이는 GIF 멀티프레임 로드 및 리소스 해제 + 캐시 상한 검증
    $gifPath = Join-Path $tmpRoot "anim.gif"
    New-AnimatedGif2Frames -Path $gifPath
    $gifLoaded = $tEngine::LoadImage($gifPath)
    try {
        Assert-True (-not $gifLoaded.IsError -and $gifLoaded.Meta.IsAnimated -and $gifLoaded.Meta.FrameCount -eq 2) "움직이는 GIF 2프레임 로드 확인"
        # 원본 파일 잠금 없음 검증 (읽기/쓰기 오픈 가능)
        $fsCheck = [System.IO.File]::Open($gifPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        $fsCheck.Dispose()
        Assert-True $true "애니메이션 GIF 로드 중 원본 파일 미잠금 확인"
    } finally { $gifLoaded.Dispose() }

    # WIC 경로 (멀티 해상도 ICO + 손상된 HEIC 안전 실패 처리)
    $icoPath = Join-Path $root "obj\OpenViewer.ico"
    if (Test-Path $icoPath) {
        $icoLoaded = $tEngine::LoadImage($icoPath)
        try {
            Assert-True (-not $icoLoaded.IsError -and $icoLoaded.Image.Width -eq 256 -and $icoLoaded.Meta.DecodedViaWic) "Windows WIC 디코더 고해상도 ICO(256px) 로드"
        } finally { $icoLoaded.Dispose() }
    }
    $badHeic = Join-Path $tmpRoot "broken.heic"
    [System.IO.File]::WriteAllBytes($badHeic, [byte[]]@(0,1,2,3,4,5,6,7))
    $heicLoaded = $tEngine::LoadImage($badHeic)
    try {
        Assert-True ($heicLoaded.IsError -and $heicLoaded.ErrorMessage.Contains("HEIC")) "HEIC 디코딩 실패 시 크래시 없이 명확한 코덱 안내 반환"
    } finally { $heicLoaded.Dispose() }

    # LRU 캐시 상한(4장) 및 자동 축출/Dispose 확인
    $cache = [Activator]::CreateInstance($tCache, @(4))
    try {
        $extra5 = Join-Path $sortDir "30.png"
        New-SolidPng -Path $extra5 -W 32 -H 32 -Color ([System.Drawing.Color]::DarkGreen)
        foreach ($f in @("1.png","2.png","10.png","20.png","30.png")) {
            $null = $cache.GetOrLoad((Join-Path $sortDir $f))
        }
        Assert-True ($cache.Count -le 4) "메모리 캐시 상한(<=4장) 및 자동 축출 유지"
    } finally { $cache.Dispose() }

    # 2-4. 단일 사진 편집(자르기·회전·반전·리사이즈) + Undo 복원
    $editSrc = New-Object System.Drawing.Bitmap(200, 100)
    try {
        $cropped = $tEngine::CropBitmap($editSrc, (New-Object System.Drawing.Rectangle(20, 10, 80, 50)))
        Assert-True ($cropped.Width -eq 80 -and $cropped.Height -eq 50) "단일 편집: 자르기(80x50) 정확성"
        $rot = $tEngine::RotateFlipBitmap($cropped, [System.Drawing.RotateFlipType]::Rotate90FlipNone)
        Assert-True ($rot.Width -eq 50 -and $rot.Height -eq 80) "단일 편집: 90° 회전(50x80) 정확성"
        $flipped = $tEngine::RotateFlipBitmap($rot, [System.Drawing.RotateFlipType]::RotateNoneFlipX)
        Assert-True ($flipped.Width -eq 50 -and $flipped.Height -eq 80) "단일 편집: 좌우 반전 정확성"
        $resized = $tEngine::ResizeBitmap($flipped, 25, 40)
        Assert-True ($resized.Width -eq 25 -and $resized.Height -eq 40) "단일 편집: 크기 조절(25x40) 정확성"
        $cropped.Dispose(); $rot.Dispose(); $flipped.Dispose(); $resized.Dispose()
    } finally { $editSrc.Dispose() }

    # MainForm Ctrl+Z Undo 실제 검증
    $mfUndo = [Activator]::CreateInstance($tMainForm, @($null))
    try {
        $mfUndo.OpenPath((Join-Path $sortDir "1.png"))
        $rotMethod = $tMainForm.GetMethod("ApplyRotateFlip", [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::NonPublic)
        $activeMethod = $tMainForm.GetMethod("GetActiveImage", [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::NonPublic)
        # 200x100 테스트 파일로 회전->Undo 확인
        $rectPng = Join-Path $tmpRoot "rect_undo.png"
        New-SolidPng -Path $rectPng -W 200 -H 100 -Color ([System.Drawing.Color]::Navy)
        $mfUndo.OpenPath($rectPng)
        $rotMethod.Invoke($mfUndo, @([System.Drawing.RotateFlipType]::Rotate90FlipNone))
        $afterRot = $activeMethod.Invoke($mfUndo, @())
        Assert-True ($afterRot.Width -eq 100 -and $afterRot.Height -eq 200) "MainForm 회전 편집 적용(200x100 -> 100x200)"
        $mfUndo.UndoEdit()
        $afterUndo = $activeMethod.Invoke($mfUndo, @())
        Assert-True ($afterUndo.Width -eq 200 -and $afterUndo.Height -eq 100) "MainForm Ctrl+Z 되돌리기 원본 복원(200x100)"
        # 다크/라이트 원클릭 전환 반복 안정성 검증
        $toggleMethod = $tMainForm.GetMethod("ToggleLightDarkTheme", [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::NonPublic)
        $toggleMethod.Invoke($mfUndo, @())
        $toggleMethod.Invoke($mfUndo, @())
        Assert-True $true "MainForm 다크/라이트 원클릭 테마 전환 안정성"
    } finally { $mfUndo.Dispose() }

    # 2-5. 일괄 변환 (리사이즈 + 확대방지 + JPG 압축 + 이름 변경 + EXIF/GPS 제거 + 원본 보호)
    $batchDir = Join-Path $tmpRoot "batch"
    New-Item -ItemType Directory -Force -Path $batchDir | Out-Null
    $bLarge = Join-Path $batchDir "big.jpg"
    $bSmall = Join-Path $batchDir "small.jpg"
    New-ExifJpeg -Path $bLarge -W 1600 -H 1000 -Orientation 1 -AddGps $true
    New-ExifJpeg -Path $bSmall -W 400 -H 300 -Orientation 1 -AddGps $true
    $origLargeHash = (Get-FileHash -Path $bLarge -Algorithm SHA256).Hash
    $origSmallHash = (Get-FileHash -Path $bSmall -Algorithm SHA256).Hash

    $opt = [Activator]::CreateInstance($tBatchOpt)
    $opt.ResizeMode = [Enum]::Parse($tResizeMode, "MaxLongEdge")
    $opt.MaxLongEdge = 800
    $opt.NoUpscale = $true
    $opt.OutputFormat = "JPG"
    $opt.JpegQuality = 75
    $opt.RenameEnabled = $true
    $opt.RenamePrefix = "현장사진_"
    $opt.RenameStartNumber = 1
    $opt.StripExif = $true
    $opt.UseSubfolder = $true
    $opt.SubfolderName = "변환결과"

    $listType = [System.Collections.Generic.List[string]]
    $srcList = New-Object $listType
    $srcList.Add($bLarge)
    $srcList.Add($bSmall)

    $summary = $tEngine::RunBatch($srcList, $opt, $null, $null)
    Assert-True ($summary.SuccessCount -eq 2 -and $summary.FailedCount -eq 0) "일괄 변환 2장 모두 성공"

    $out1 = Join-Path $batchDir "변환결과\현장사진_001.jpg"
    $out2 = Join-Path $batchDir "변환결과\현장사진_002.jpg"
    Assert-True ((Test-Path $out1) -and (Test-Path $out2)) "일괄 변환 하위 폴더(변환결과\) 및 접두사+순번 파일명 생성"

    $chk1 = [System.Drawing.Image]::FromFile($out1)
    try {
        Assert-True ($chk1.Width -eq 800 -and $chk1.Height -eq 500) "일괄 리사이즈 긴 변 최대 800px 비율 유지(1600x1000 -> 800x500)"
        $exifLeft1 = @($chk1.PropertyIdList | Where-Object { $_ -ne 0x5090 -and $_ -ne 0x5091 })
        Assert-True ($exifLeft1.Count -eq 0) "일괄 변환 EXIF/GPS 개인정보 완전 제거 확인"
    } finally { $chk1.Dispose() }

    $chk2 = [System.Drawing.Image]::FromFile($out2)
    try {
        Assert-True ($chk2.Width -eq 400 -and $chk2.Height -eq 300) "일괄 리사이즈 확대 방지(400x300 유지)"
        $exifLeft2 = @($chk2.PropertyIdList | Where-Object { $_ -ne 0x5090 -and $_ -ne 0x5091 })
        Assert-True ($exifLeft2.Count -eq 0) "일괄 변환 두 번째 파일 EXIF/GPS 제거 확인"
    } finally { $chk2.Dispose() }

    Assert-True (((Get-FileHash -Path $bLarge -Algorithm SHA256).Hash -eq $origLargeHash) -and
                 ((Get-FileHash -Path $bSmall -Algorithm SHA256).Hash -eq $origSmallHash)) "일괄 변환 원본 파일 100% 미손상 보호 확인"

    # 2-6. 설정 기본값(라이트) 및 INI 왕복 저장
    $iniFile = Join-Path $tmpRoot "test.ini"
    $sDefault = [Activator]::CreateInstance($tSettings)
    Assert-True ($sDefault.Theme.ToString() -eq "Light") "기본 테마 Light 설정 확인"

    $s1 = [Activator]::CreateInstance($tSettings)
    $s1.Theme = [Enum]::Parse($tThemeMode, "Dark")
    $s1.WheelBehavior = [Enum]::Parse($tWheelMode, "Navigate")
    $s1.EscClosesWindow = $true
    $s1.ShowFilmstrip = $true
    $s1.BatchMaxLongEdge = 1280
    $s1.BatchJpegQuality = 72
    $s1.BatchRenameEnabled = $true
    $s1.BatchRenamePrefix = "출장_"
    $s1.BatchRenameStartNumber = 15
    $s1.Save($iniFile)

    $s2 = $tSettings::Load($iniFile)
    Assert-True (
        $s2.Theme.ToString() -eq "Dark" -and
        $s2.WheelBehavior.ToString() -eq "Navigate" -and
        $s2.EscClosesWindow -eq $true -and
        $s2.ShowFilmstrip -eq $true -and
        $s2.BatchMaxLongEdge -eq 1280 -and
        $s2.BatchJpegQuality -eq 72 -and
        $s2.BatchRenameEnabled -eq $true -and
        $s2.BatchRenamePrefix -eq "출장_" -and
        $s2.BatchRenameStartNumber -eq 15
    ) "설정 INI 왕복 저장·복원 무결성"

    # 2-7. 100% / 125% / 150% DPI 폼 레이아웃 경계 검증
    foreach ($scale in @(1.0, 1.25, 1.5)) {
        $pct = [int]($scale * 100)
        $mf = New-Object OpenViewer.MainForm("")
        $bf = New-Object OpenViewer.BatchForm($s1, $iniFile, $srcList)
        $sd = New-Object OpenViewer.SettingsDialog($s1, $iniFile)
        $rd = New-Object OpenViewer.ResizeDialog(1920, 1080, $tPalette::Dark)
        try {
            foreach ($form in @($mf, $bf, $sd, $rd)) {
                $form.CreateControl()
                if ($scale -ne 1.0) {
                    $form.Scale((New-Object System.Drawing.SizeF([float]$scale, [float]$scale)))
                }
                $form.PerformLayout()
                Assert-True ($form.ClientSize.Width -gt 200 -and $form.ClientSize.Height -gt 150) "DPI ${pct}% $($form.GetType().Name) 유효 클라이언트 영역"
                foreach ($c in $form.Controls) {
                    if ($c.Visible) {
                        Assert-True ($c.Width -ge 0 -and $c.Height -ge 0 -and $c.Right -le ($form.ClientSize.Width + 2)) "DPI ${pct}% $($form.GetType().Name) 최상위 컨트롤 경계 정상"
                    }
                }
            }
        } finally {
            $mf.Dispose(); $bf.Dispose(); $sd.Dispose(); $rd.Dispose()
        }
    }
}
finally {
    if (Test-Path $tmpRoot) {
        Remove-Item -Path $tmpRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host ""
Write-Host "=== 3. 오프라인 · 프라이버시 정적 스캔 ==="
$srcFiles = Get-ChildItem -Path (Join-Path $root "src") -Filter "*.cs"
$forbiddenNetApi = @(
    "HttpClient", "WebClient", "WebRequest", "HttpWebRequest",
    "TcpClient", "UdpClient", "System\.Net\.Sockets"
)
$forbiddenPrivacy = @(
    "C:\\Users\\", "D:\\열린", "설계부"
)
$allowedManualUrl = "https://openpersonlab.com/tool?id=openviewer"

$netHits = @()
$urlHits = @()
$privHits = @()
foreach ($f in $srcFiles) {
    $text = Get-Content -Path $f.FullName -Raw
    foreach ($pat in $forbiddenNetApi) {
        if ($text -match $pat) { $netHits += "$($f.Name):$pat" }
    }
    foreach ($m in [regex]::Matches($text, 'https?://[^\s"''<>]+')) {
        if (-not ($f.Name -eq "Dialogs.cs" -and $m.Value -eq $allowedManualUrl)) {
            $urlHits += "$($f.Name):$($m.Value)"
        }
    }
    foreach ($pat in $forbiddenPrivacy) {
        if ($text -match $pat) { $privHits += "$($f.Name):$pat" }
    }
}
Assert-True ($netHits.Count -eq 0) "백그라운드 네트워크 API 호출 0건 ($($netHits -join ', '))"
Assert-True ($urlHits.Count -eq 0) "수동 안내 링크 외 외부 URL 0건 ($($urlHits -join ', '))"
Assert-True ($privHits.Count -eq 0) "하드코딩 개인/업무 경로 0건 ($($privHits -join ', '))"

$dialogsSrc = Get-Content -Path (Join-Path (Join-Path $root "src") "Dialogs.cs") -Raw
Assert-True ($dialogsSrc.Contains($allowedManualUrl)) "설정 창 수동 최신 버전 확인 링크 존재 확인"

# UI 파일 내 개발자 용어 미노출 및 RegisteredApplications 정식 등록 확인
$uiFiles = @("MainForm.cs", "Dialogs.cs", "BatchForm.cs", "CanvasControl.cs")
$jargonHits = @()
foreach ($uf in $uiFiles) {
    $txt = Get-Content -Path (Join-Path (Join-Path $root "src") $uf) -Raw
    foreach ($jp in @("HKCU\\Software\\Classes", "관리자 권한 불필요")) {
        if ($txt -match $jp) { $jargonHits += "$uf`:$jp" }
    }
}
Assert-True ($jargonHits.Count -eq 0) "UI 화면 개발자·레지스트리 용어 0건 ($($jargonHits -join ', '))"

$assocSrc = Get-Content -Path (Join-Path (Join-Path $root "src") "FileAssocHelper.cs") -Raw
Assert-True ($assocSrc.Contains("RegisteredApplications") -and $assocSrc.Contains("FileAssociations") -and $assocSrc.Contains("ms-settings:defaultapps")) "Windows 기본 앱 정식 등록(RegisteredApplications + Capabilities) 및 설정 열기 구현 확인"

Write-Host ""
Write-Host "=========================================="
Write-Host "모든 SmokeCheck 검증 통과! (총 $passed 개 항목)"
Write-Host "=========================================="
