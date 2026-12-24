param([switch]$Separate)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& (Join-Path $PSScriptRoot 'pack-resources.ps1')
$output = if ($Separate) { 'bin\release' } else { 'dist\CormyrVibeWay' }
New-Item -ItemType Directory -Force -Path $output | Out-Null
& $compiler /nologo /target:winexe /platform:x64 /warnaserror+ /optimize+ /utf8output /codepage:65001 /reference:System.Management.dll /resource:bin\resources\Cormyr.tsv.deflate,Cormyr.tsv.deflate /win32icon:bin\resources\CormyrVibeWay.ico /out:"$output\CormyrVibeWay.exe" AtlasStyle.cs AtlasChrome.cs DialogStyle.cs Language.cs Party.cs Leadership.cs LabelWindow.cs Display.cs FontSizes.cs Atlas.cs Travel.cs RouteChoices.cs AtlasView.cs AtlasPaint.cs MapSymbols.cs AtlasWindow.cs Directions.cs LocationSearch.cs Factions.cs Stargates.cs Guidance.cs RouteArrow.cs MapHotkey.cs Portraits.cs MapLegend.cs BossTimers.cs MapEvents.cs PartyPoints.cs EventMarkers.cs Pvp.cs BattlePopup.cs
if ($LASTEXITCODE) { throw 'Build failed' }
& (Join-Path $PSScriptRoot 'package.ps1') -Separate:$Separate
