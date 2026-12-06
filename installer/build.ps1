# Builds release\PerfLoop-Setup-<ver>.exe (needs Inno Setup 6) and release\PerfLoop-portable.zip
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$rel = Join-Path $root 'release'
if (Test-Path $rel) { Remove-Item $rel -Recurse -Force }
dotnet publish "$root\src\PerfLoop.App\PerfLoop.App.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true -o "$rel\app"
if ($LASTEXITCODE) { throw 'publish failed' }
Copy-Item "$root\NOTICE.md","$root\PRIVACY.md","$root\README.md" "$rel\app"
Compress-Archive -Path "$rel\app\*" -DestinationPath "$rel\PerfLoop-portable.zip"
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found: winget install JRSoftware.InnoSetup' }
& $iscc "$PSScriptRoot\PerfLoop.iss"
if ($LASTEXITCODE) { throw 'installer build failed' }
Get-ChildItem $rel -File | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
