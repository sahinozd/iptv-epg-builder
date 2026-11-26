# Builds the Docker image and puts everything the mini PC needs in dist\epg-builder\
#   pwsh .\pack.ps1            (linux/amd64, for an Intel/AMD mini PC)
#   pwsh .\pack.ps1 -Arm64     (for an ARM board such as a Raspberry Pi)
param([switch]$Arm64)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$platform = if ($Arm64) { 'linux/arm64' } else { 'linux/amd64' }
$out = Join-Path $PSScriptRoot 'dist\epg-builder'

$version = ([xml](Get-Content src\EpgBuilder\EpgBuilder.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$sha = git rev-parse --short HEAD
if (git status --porcelain --untracked-files=no) { $sha = "$sha-dirty" }  # built with uncommitted changes
Write-Host "Building epg-builder:$version ($sha) for $platform ..."
docker build --platform $platform --build-arg GIT_SHA=$sha -t epg-builder:latest -t epg-builder:$version .
if ($LASTEXITCODE -ne 0) { throw 'docker build failed' }

New-Item -ItemType Directory -Force (Join-Path $out 'config') | Out-Null
Write-Host 'Saving image ...'
docker save -o (Join-Path $out 'epg-builder.tar') epg-builder:latest
if ($LASTEXITCODE -ne 0) { throw 'docker save failed' }

Copy-Item deploy\docker-compose.yml (Join-Path $out 'docker-compose.yml') -Force
Copy-Item .env (Join-Path $out '.env') -Force   # contains your provider credentials
$overrides = Join-Path $out 'config\overrides.json'
if (-not (Test-Path $overrides)) { Copy-Item config\overrides.json $overrides }  # never overwrite your edits

Get-ChildItem $out -Recurse -File -Force | Select-Object @{n='File';e={$_.FullName.Substring($out.Length + 1)}}, @{n='MB';e={[math]::Round($_.Length / 1MB, 1)}}
Write-Host "`nCopy the folder $out to the mini PC, then there: docker load -i epg-builder.tar && docker compose up -d"
