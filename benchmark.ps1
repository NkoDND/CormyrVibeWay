param([string]$Baseline)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'bin')
$test = Join-Path $PSScriptRoot 'tests\Performance.cs'
$flags = '/nologo','/target:exe','/platform:x64','/warnaserror+','/optimize+','/utf8output','/codepage:65001',
    '/reference:System.Management.dll','/resource:Cormyr.tsv,Cormyr.tsv','/main:NwnParty.AtlasView'

function Measure-AtlasDrawing([string]$source, [string]$name) {
    $out = Join-Path $bin.FullName "$name.exe"
    Push-Location -LiteralPath $source
    try {
        $options = $flags
        # Match the repaint strategy of each release, including a recent baseline.
        $view = [IO.File]::ReadAllText((Join-Path $PWD 'AtlasView.cs'))
        if ($view.Contains('PointerDamage(')) { $options += '/define:PARTIAL_SCROLL' }
        elseif (!$view.Contains('HoverDamage(')) { $options += '/define:BASELINE' }
        if ($view.Contains('SetHiddenSteps(')) { $options += '/define:STEPS_BUTTON' }
        & $compiler @options /out:"$out" *.cs $test
        if ($LASTEXITCODE) { throw 'Benchmark build failed' }
        Write-Output "$name ($source)"
        & $out | Tee-Object -FilePath (Join-Path $bin.FullName "$name.txt")
        if ($LASTEXITCODE) { throw 'Benchmark failed' }
    } finally { Pop-Location }
}

if ($Baseline) { Measure-AtlasDrawing $Baseline 'Baseline' }
Measure-AtlasDrawing $PSScriptRoot 'Current'
