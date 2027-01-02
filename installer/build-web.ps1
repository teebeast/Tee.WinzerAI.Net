<#
Baut die Browser-Fassung von WinzerAI:
  artifacts\publish\web\wwwroot\          statische Dateien für jeden Webserver, auch in einem Unterordner
  artifacts\WinzerAI-<version>-web.zip    dasselbe gepackt

Aufruf:  pwsh installer\build-web.ps1      (Tests laufen in build.ps1 und in der CI)

Braucht die Workload wasm-tools: dotnet workload install wasm-tools
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
Write-Host "WinzerAI $version für den Browser"

$publish = Join-Path $root 'artifacts\publish\web'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish src/Winzer.Web -c Release -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Veröffentlichen fehlgeschlagen.' }

$site = Join-Path $publish 'wwwroot'
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $site 'LICENSE.txt')
& (Join-Path $root 'tools\third-party-notices.ps1') -WebAssets (Join-Path $root 'src\Winzer.Web\obj\project.assets.json') -WebRoot $site -Out (Join-Path $site 'THIRD-PARTY-NOTICES.txt')

$zip = Join-Path $root "artifacts\WinzerAI-$version-web.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $site '*') -DestinationPath $zip
Write-Host ("{0}  {1:N0} MB" -f $zip, ((Get-Item $zip).Length / 1MB))
