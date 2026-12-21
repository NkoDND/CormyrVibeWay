$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force -Path dist\CormyrVibeWay | Out-Null
& $compiler /nologo /target:winexe /platform:x64 /warnaserror+ /optimize+ /utf8output /codepage:65001 /reference:System.Management.dll /resource:Cormyr.tsv,Cormyr.tsv /win32icon:CormyrVibeWay.ico /out:dist\CormyrVibeWay\CormyrVibeWay.exe Language.cs Party.cs Leadership.cs LabelWindow.cs Display.cs FontSizes.cs Atlas.cs Travel.cs AtlasView.cs AtlasPaint.cs MapSymbols.cs AtlasWindow.cs Directions.cs LocationSearch.cs Factions.cs Stargates.cs Guidance.cs RouteArrow.cs MapHotkey.cs Portraits.cs MapLegend.cs BossTimers.cs MapEvents.cs PartyPoints.cs EventMarkers.cs Pvp.cs BattlePopup.cs
if ($LASTEXITCODE) { throw 'Build failed' }
& (Join-Path $PSScriptRoot 'package.ps1')
