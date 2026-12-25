[CmdletBinding()]
param(
    [string]$TargetDir = "C:\Apps\Forma",
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"

$projectPath = Join-Path $PSScriptRoot "src\Forma.App\Forma.App.csproj"
if (-not (Test-Path -LiteralPath $projectPath)) {
    throw "Project file not found: $projectPath"
}

$stagingDir = Join-Path ([System.IO.Path]::GetTempPath()) ("Forma_Publish_" + [Guid]::NewGuid().ToString("N"))

try {
    Write-Host "Publishing Forma (Release, win-x64) to staging..." -ForegroundColor Cyan
    & dotnet publish $projectPath -c Release -r win-x64 --self-contained false -o $stagingDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }

    $running = @(Get-Process -Name "Forma" -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        Write-Host "Stopping running Forma instance(s)..." -ForegroundColor Yellow
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue

        $deadline = (Get-Date).AddSeconds(5)
        while ((Get-Process -Name "Forma" -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
            Start-Sleep -Milliseconds 150
        }

        if (Get-Process -Name "Forma" -ErrorAction SilentlyContinue) {
            throw "Failed to stop running Forma process before syncing files."
        }

        Start-Sleep -Milliseconds 200
    }

    if (-not (Test-Path -LiteralPath $TargetDir)) {
        New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
    }

    Write-Host "Syncing files to $TargetDir..." -ForegroundColor Cyan
    & robocopy $stagingDir $TargetDir /MIR /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) {
        throw "robocopy failed with exit code $LASTEXITCODE."
    }

    Write-Host "Deploy complete: $TargetDir" -ForegroundColor Green

    if (-not $NoLaunch) {
        $exePath = Join-Path $TargetDir "Forma.exe"
        if (Test-Path -LiteralPath $exePath) {
            Start-Process -FilePath $exePath
        }
    }
}
finally {
    if (Test-Path -LiteralPath $stagingDir) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
