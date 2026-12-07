<#
  PerfLoop one-line installer.

  Run in PowerShell:
      irm https://raw.githubusercontent.com/p00pz/perfloop/main/install.ps1 | iex

  What it does (read it - it is short):
    1. asks GitHub for the latest PerfLoop release
    2. downloads the installer to your temp folder
    3. checks its SHA-256 against the checksum published with the release
    4. starts the normal installer (Windows will ask for administrator rights)
  It changes nothing else on your PC.

  Optional: -Portable gets the zip (no install, extracts to Documents\PerfLoop) instead. A pipe into iex cannot pass it, so use:
      & ([scriptblock]::Create((irm https://raw.githubusercontent.com/p00pz/perfloop/main/install.ps1))) -Portable
#>
param([switch]$Portable)

$ErrorActionPreference = 'Stop'
$ProgressPreference    = 'SilentlyContinue'      # makes Invoke-WebRequest much faster in Windows PowerShell 5.1
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$repo = 'p00pz/perfloop'

function Say($m, $c = 'Cyan') { Write-Host $m -ForegroundColor $c }

try {
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'PerfLoop needs 64-bit Windows 10 or 11.' }

    Say "`n  PerfLoop - find what slows your games, fix it safely, prove it worked`n" 'White'
    Say '  Looking for the latest release...'
    $rel = Invoke-RestMethod "https://api.github.com/repos/$repo/releases/latest" -Headers @{ 'User-Agent' = 'PerfLoop-installer' }

    $want  = if ($Portable) { '*portable.zip' } else { '*Setup*.exe' }
    $asset = $rel.assets | Where-Object { $_.name -like $want } | Select-Object -First 1
    if (-not $asset) { throw "Could not find a download in release $($rel.tag_name)." }
    $sums  = $rel.assets | Where-Object { $_.name -eq 'SHA256SUMS.txt' } | Select-Object -First 1
    # never install what cannot be verified: a release without its checksum file stops here, before anything is downloaded
    if (-not $sums) { throw "Release $($rel.tag_name) has no SHA256SUMS.txt, so the download cannot be verified. Nothing was downloaded or installed." }

    $dir  = Join-Path $env:TEMP 'PerfLoop-download'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $file = Join-Path $dir $asset.name
    Say ("  Downloading {0} ({1:N1} MB)..." -f $asset.name, ($asset.size / 1MB))
    Invoke-WebRequest $asset.browser_download_url -OutFile $file -UseBasicParsing

    $line = (Invoke-RestMethod $sums.browser_download_url -Headers @{ 'User-Agent' = 'PerfLoop-installer' }) -split "`n" |
            Where-Object { $_ -match [regex]::Escape($asset.name) } | Select-Object -First 1
    if (-not $line) { Remove-Item $file -Force; throw "SHA256SUMS.txt has no entry for $($asset.name). Nothing was installed." }
    $expected = ($line -split '\s+')[0].Trim().ToLower()
    $actual   = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
    if ($expected -ne $actual) { Remove-Item $file -Force; throw 'Checksum mismatch - the download was corrupted or tampered with. Nothing was installed.' }
    Say '  Checksum OK (SHA-256 matches the published value).' 'Green'

    if ($Portable) {
        $target = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PerfLoop'
        Expand-Archive $file -DestinationPath $target -Force
        Say "`n  Done. Extracted to: $target" 'Green'
        Say '  Right-click PerfLoop.exe > Run as administrator (it needs admin to read sensors and change settings).'
    } else {
        Say '  Starting the installer (accept the Windows administrator prompt)...'
        Start-Process $file -Wait
        Say "`n  Done. Open PerfLoop from the Start menu or desktop." 'Green'
    }
}
catch {
    Write-Host "`n  Could not finish: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "  You can always download manually: https://github.com/$repo/releases/latest" -ForegroundColor Yellow
}
