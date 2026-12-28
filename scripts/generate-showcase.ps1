[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$rawMainPath = Join-Path $repoRoot "docs\screenshots\raw\main-ui-raw.png"
$rawMenuPath = Join-Path $repoRoot "docs\screenshots\raw\context-menu-raw.png"
$outMainPath = Join-Path $repoRoot "docs\screenshots\main-ui.png"
$outMenuPath = Join-Path $repoRoot "docs\screenshots\context-menu.png"

foreach ($required in @($rawMainPath, $rawMenuPath)) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "Required raw screenshot not found: $required"
    }
}

function Find-HeadlessBrowser {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Microsoft\Edge\Application\msedge.exe"),
        (Join-Path $env:ProgramFiles "Microsoft\Edge\Application\msedge.exe"),
        (Join-Path $env:ProgramFiles "Google\Chrome\Application\chrome.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Google\Chrome\Application\chrome.exe")
    )

    foreach ($candidate in $candidates) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate)) {
            return $candidate
        }
    }

    foreach ($cmdName in @("msedge", "chrome")) {
        $cmd = Get-Command $cmdName -ErrorAction SilentlyContinue
        if ($cmd -and (Test-Path -LiteralPath $cmd.Source)) {
            return $cmd.Source
        }
    }

    throw "Neither Microsoft Edge (msedge.exe) nor Google Chrome (chrome.exe) was found."
}

$browserPath = Find-HeadlessBrowser
Write-Host "Using headless browser: $browserPath" -ForegroundColor Cyan

$mainB64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($rawMainPath))
$menuB64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($rawMenuPath))

$sharedCss = @'
    * { box-sizing: border-box; margin: 0; padding: 0; }
    html, body {
      width: 1280px;
      height: 800px;
      overflow: hidden;
      font-family: "Segoe UI Variable Display", "Segoe UI", system-ui, -apple-system, sans-serif;
      color: #F8FAFC;
      -webkit-font-smoothing: antialiased;
    }
    .canvas {
      position: relative;
      width: 1280px;
      height: 800px;
      background: linear-gradient(145deg, #090D16 0%, #0F172A 52%, #0B1120 100%);
      display: flex;
      flex-direction: column;
      align-items: center;
      padding: 36px 48px 34px;
      overflow: hidden;
    }
    .canvas::before {
      content: "";
      position: absolute;
      inset: 0;
      background-image: radial-gradient(rgba(255, 255, 255, 0.04) 1px, transparent 1px);
      background-size: 24px 24px;
      pointer-events: none;
    }
    .canvas::after {
      content: "";
      position: absolute;
      inset: 0;
      border: 1px solid rgba(255, 255, 255, 0.08);
      pointer-events: none;
    }
    .glow-primary {
      position: absolute;
      width: 780px;
      height: 480px;
      top: 210px;
      left: 50%;
      transform: translateX(-50%);
      background: radial-gradient(ellipse at center, rgba(59, 130, 246, 0.24) 0%, rgba(14, 165, 233, 0.12) 45%, transparent 74%);
      filter: blur(18px);
      pointer-events: none;
    }
    .glow-accent {
      position: absolute;
      width: 460px;
      height: 300px;
      top: 120px;
      right: 140px;
      background: radial-gradient(ellipse at center, rgba(14, 165, 233, 0.14) 0%, transparent 72%);
      filter: blur(22px);
      pointer-events: none;
    }
    .header {
      position: relative;
      z-index: 2;
      text-align: center;
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 9px;
      margin-bottom: 26px;
    }
    .pill {
      display: inline-flex;
      align-items: center;
      gap: 7px;
      padding: 5px 14px;
      border-radius: 999px;
      background: rgba(59, 130, 246, 0.14);
      border: 1px solid rgba(56, 189, 248, 0.30);
      color: #7DD3FC;
      font-size: 11.5px;
      font-weight: 700;
      letter-spacing: 0.13em;
      text-transform: uppercase;
    }
    .pill-dot {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: #38BDF8;
      box-shadow: 0 0 8px rgba(56, 189, 248, 0.85);
    }
    h1 {
      font-size: 30px;
      font-weight: 700;
      letter-spacing: -0.02em;
      line-height: 1.18;
      color: #F8FAFC;
    }
    .subtitle {
      font-size: 15.5px;
      font-weight: 400;
      color: #94A3B8;
      line-height: 1.4;
    }
'@

$mainHtml = @"
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <style>
$sharedCss
    .stage {
      position: relative;
      z-index: 2;
      flex: 1;
      display: flex;
      align-items: center;
      justify-content: center;
      width: 100%;
    }
    .window-frame {
      width: 820px;
      overflow: hidden;
      border-radius: 12px;
      border: 1px solid rgba(255, 255, 255, 0.14);
      background: #1C1C1C;
      box-shadow:
        0 34px 76px rgba(0, 0, 0, 0.66),
        0 10px 26px rgba(0, 0, 0, 0.45),
        0 0 0 1px rgba(56, 189, 248, 0.08);
    }
    .window-frame img {
      display: block;
      width: 827px;
      height: auto;
      margin-right: -7px;
    }
  </style>
</head>
<body>
  <div class="canvas">
    <div class="glow-primary"></div>
    <div class="glow-accent"></div>
    <div class="header">
      <div class="pill"><span class="pill-dot"></span>MODERN FLUENT UI</div>
      <h1>Clean, Zero-Bloat Conversion Workspace</h1>
      <p class="subtitle">Drag &amp; drop files, pick a preset, and monitor parallel queue progress in real time.</p>
    </div>
    <div class="stage">
      <div class="window-frame">
        <img src="data:image/png;base64,$mainB64" alt="Forma Main UI" />
      </div>
    </div>
  </div>
</body>
</html>
"@

$menuHtml = @"
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <style>
$sharedCss
    .stage {
      position: relative;
      z-index: 2;
      flex: 1;
      width: 100%;
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: 22px;
    }
    .explorer-panel {
      position: relative;
      padding: 22px 30px 26px;
      border-radius: 16px;
      background: linear-gradient(180deg, rgba(17, 24, 39, 0.72) 0%, rgba(11, 17, 32, 0.86) 100%);
      border: 1px solid rgba(255, 255, 255, 0.10);
      box-shadow:
        0 30px 70px rgba(0, 0, 0, 0.58),
        inset 0 1px 0 rgba(255, 255, 255, 0.06);
      display: flex;
      flex-direction: column;
      align-items: flex-start;
      gap: 14px;
    }
    .explorer-bar {
      width: 100%;
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding-bottom: 10px;
      border-bottom: 1px solid rgba(255, 255, 255, 0.07);
      font-size: 12.5px;
      color: #94A3B8;
    }
    .file-pill {
      display: inline-flex;
      align-items: center;
      gap: 8px;
      padding: 4px 11px;
      border-radius: 7px;
      background: rgba(59, 130, 246, 0.16);
      border: 1px solid rgba(56, 189, 248, 0.28);
      color: #E2E8F0;
      font-weight: 600;
      font-size: 12.5px;
    }
    .file-badge {
      font-size: 10px;
      font-weight: 700;
      padding: 2px 6px;
      border-radius: 4px;
      background: rgba(14, 165, 233, 0.25);
      color: #7DD3FC;
      letter-spacing: 0.05em;
    }
    .hint-text {
      font-size: 12px;
      color: #64748B;
      letter-spacing: 0.02em;
    }
    .menu-frame {
      position: relative;
      width: 780px;
      height: 408px;
      border-radius: 10px;
      overflow: hidden;
      border: 1px solid rgba(255, 255, 255, 0.14);
      background: #1B1B1B;
      box-shadow:
        0 24px 52px rgba(0, 0, 0, 0.72),
        0 6px 18px rgba(0, 0, 0, 0.45);
    }
    .menu-frame img {
      display: block;
      width: 780px;
      height: 408px;
      image-rendering: -webkit-optimize-contrast;
    }
    .dim-others {
      position: absolute;
      left: 0;
      top: 52px;
      width: 528px;
      height: 356px;
      background: linear-gradient(180deg, rgba(9, 13, 22, 0.42) 0%, rgba(9, 13, 22, 0.62) 100%);
      pointer-events: none;
    }
    .focus-trigger {
      position: absolute;
      left: 2px;
      top: 2px;
      width: 524px;
      height: 48px;
      border-radius: 7px;
      border: 1.5px solid rgba(56, 189, 248, 0.58);
      box-shadow: 0 0 18px rgba(56, 189, 248, 0.22);
      pointer-events: none;
    }
    .focus-submenu {
      position: absolute;
      left: 530px;
      top: 2px;
      width: 248px;
      height: 404px;
      border-radius: 7px;
      border: 1.5px solid rgba(56, 189, 248, 0.55);
      box-shadow: 0 0 22px rgba(56, 189, 248, 0.18);
      pointer-events: none;
    }
    .chips {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 12px;
    }
    .chip {
      padding: 7px 15px;
      border-radius: 999px;
      background: rgba(255, 255, 255, 0.045);
      border: 1px solid rgba(255, 255, 255, 0.10);
      color: #CBD5E1;
      font-size: 13px;
      font-weight: 500;
      letter-spacing: 0.01em;
    }
  </style>
</head>
<body>
  <div class="canvas">
    <div class="glow-primary"></div>
    <div class="glow-accent"></div>
    <div class="header">
      <div class="pill"><span class="pill-dot"></span>NATIVE EXPLORER INTEGRATION</div>
      <h1>Smart Right-Click Context Menu</h1>
      <p class="subtitle">Flat 1-hover presets for single-category files &mdash; installed in HKCU with zero admin rights.</p>
    </div>
    <div class="stage">
      <div class="explorer-panel">
        <div class="explorer-bar">
          <div class="file-pill"><span class="file-badge">IMG</span> product-shot.png</div>
          <div class="hint-text">Windows Explorer &bull; Right-click &rarr; Forma</div>
        </div>
        <div class="menu-frame">
          <img src="data:image/png;base64,$menuB64" alt="Forma Context Menu" />
          <div class="dim-others"></div>
          <div class="focus-trigger"></div>
          <div class="focus-submenu"></div>
        </div>
      </div>
      <div class="chips">
        <div class="chip">No Explorer Crash Risk</div>
        <div class="chip">HKCU Per-User</div>
        <div class="chip">Smart Flat Submenus</div>
      </div>
    </div>
  </div>
</body>
</html>
"@

$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("Forma_Showcase_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

function Render-Card {
    param(
        [string]$HtmlContent,
        [string]$HtmlFileName,
        [string]$OutputPngPath
    )

    $htmlPath = Join-Path $tempDir $HtmlFileName
    $userDataDir = Join-Path $tempDir ("profile_" + [Guid]::NewGuid().ToString("N"))
    [System.IO.File]::WriteAllText($htmlPath, $HtmlContent, (New-Object System.Text.UTF8Encoding($false)))

    $fileUri = ([System.Uri]$htmlPath).AbsoluteUri
    Write-Host "Rendering -> $(Split-Path -Leaf $OutputPngPath)..." -ForegroundColor Cyan

    $argsList = @(
        "--headless=new",
        "--disable-gpu",
        "--no-first-run",
        "--no-default-browser-check",
        "--user-data-dir=`"$userDataDir`"",
        "--window-size=1280,800",
        "--force-device-scale-factor=1",
        "--hide-scrollbars",
        "--virtual-time-budget=2000",
        "--screenshot=`"$OutputPngPath`"",
        "`"$fileUri`""
    )

    $proc = Start-Process -FilePath $browserPath -ArgumentList $argsList -NoNewWindow -Wait -PassThru
    if ($proc.ExitCode -ne 0) {
        throw "Headless browser failed with exit code $($proc.ExitCode) for $OutputPngPath"
    }

    if (-not (Test-Path -LiteralPath $OutputPngPath)) {
        throw "Screenshot was not created: $OutputPngPath"
    }
}

try {
    Render-Card -HtmlContent $mainHtml -HtmlFileName "main-ui.html" -OutputPngPath $outMainPath
    Render-Card -HtmlContent $menuHtml -HtmlFileName "context-menu.html" -OutputPngPath $outMenuPath

    Add-Type -AssemblyName System.Drawing
    foreach ($out in @($outMainPath, $outMenuPath)) {
        $img = [System.Drawing.Image]::FromFile($out)
        try {
            $w = $img.Width
            $h = $img.Height
            $sizeKb = [Math]::Round((Get-Item -LiteralPath $out).Length / 1KB, 1)
            Write-Host ("Verified {0}: {1}x{2} ({3} KB)" -f (Split-Path -Leaf $out), $w, $h, $sizeKb) -ForegroundColor Green
            if ($w -ne 1280 -or $h -ne 800) {
                throw "Unexpected dimensions for ${out}: ${w}x${h} (expected 1280x800)."
            }
        }
        finally {
            $img.Dispose()
        }
    }
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
