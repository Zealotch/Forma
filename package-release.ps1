[CmdletBinding()]
param(
    [string]$Version = "0.9.0-beta"
)

$ErrorActionPreference = "Stop"

$Version = $Version.Trim().TrimStart('v', 'V')
if ([string]::IsNullOrWhiteSpace($Version)) {
    throw "Version cannot be empty."
}

$projectPath = Join-Path $PSScriptRoot "src\Forma.App\Forma.App.csproj"
$iconPath = Join-Path $PSScriptRoot "src\Forma.App\Assets\Forma.ico"

if (-not (Test-Path -LiteralPath $projectPath)) {
    throw "Project file not found: $projectPath"
}

if (-not (Test-Path -LiteralPath $iconPath)) {
    throw "Application icon not found: $iconPath"
}

$distDir = Join-Path $PSScriptRoot "dist"
$standaloneDir = Join-Path $distDir "standalone"
$net10Dir = Join-Path $distDir "net10"

$standaloneZip = Join-Path $distDir "Forma-v$Version-win-x64-standalone.zip"
$net10Zip = Join-Path $distDir "Forma-v$Version-win-x64-net10.zip"
$checksumFile = Join-Path $distDir "SHA256SUMS.txt"

if (Test-Path -LiteralPath $distDir) {
    Remove-Item -LiteralPath $distDir -Recurse -Force
}

New-Item -ItemType Directory -Path $distDir -Force | Out-Null

function Publish-Variant {
    param(
        [string]$Label,
        [string]$SelfContained,
        [string]$OutputDir,
        [string]$ZipPath
    )

    Write-Host "Publishing $Label (win-x64, self-contained=$SelfContained)..." -ForegroundColor Cyan
    & dotnet publish $projectPath `
        -c Release `
        -r win-x64 `
        --self-contained $SelfContained `
        -p:PublishSingleFile=false `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $OutputDir

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $Label with exit code $LASTEXITCODE."
    }

    Get-ChildItem -Path $OutputDir -Filter "*.pdb" -Recurse -File -ErrorAction SilentlyContinue |
        Remove-Item -Force

    Copy-Item -LiteralPath $iconPath -Destination (Join-Path $OutputDir "Forma.ico") -Force

    Write-Host "Compressing $Label -> $(Split-Path -Leaf $ZipPath)..." -ForegroundColor Cyan
    Compress-Archive -Path (Join-Path $OutputDir "*") -DestinationPath $ZipPath -Force
}

try {
    Publish-Variant -Label "Standalone" -SelfContained "true" -OutputDir $standaloneDir -ZipPath $standaloneZip
    Publish-Variant -Label "Lightweight (.NET 10)" -SelfContained "false" -OutputDir $net10Dir -ZipPath $net10Zip

    Write-Host "Generating SHA256SUMS.txt..." -ForegroundColor Cyan
    $checksumLines = foreach ($zip in @($standaloneZip, $net10Zip)) {
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $zip)"
    }

    [System.IO.File]::WriteAllLines($checksumFile, [string[]]$checksumLines, (New-Object System.Text.UTF8Encoding($false)))

    Write-Host ""
    Write-Host "Release packages created in: $distDir" -ForegroundColor Green
    Get-ChildItem -LiteralPath $distDir -File | ForEach-Object {
        $sizeMb = [Math]::Round($_.Length / 1MB, 2)
        Write-Host ("  - {0} ({1} MB)" -f $_.Name, $sizeMb)
    }
}
finally {
    foreach ($tempDir in @($standaloneDir, $net10Dir)) {
        if (Test-Path -LiteralPath $tempDir) {
            Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
