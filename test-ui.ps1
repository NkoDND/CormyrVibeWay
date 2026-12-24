$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    New-Item -ItemType Directory -Force -Path bin | Out-Null
    & (Join-Path $PSScriptRoot 'pack-resources.ps1')
    & $compiler /nologo /target:exe /platform:x64 /warnaserror+ /optimize+ /utf8output /codepage:65001 /reference:System.Management.dll /resource:bin\resources\Cormyr.tsv.deflate,Cormyr.tsv.deflate /win32icon:bin\resources\CormyrVibeWay.ico /main:NwnParty.UiChecks /out:bin\UiChecks.exe *.cs tests\UiChecks.cs tests\PaintChecks.cs
    if ($LASTEXITCODE) { throw 'UI test build failed' }
    & .\bin\UiChecks.exe
    if ($LASTEXITCODE) { throw 'UI tests failed' }
} finally { Pop-Location }
