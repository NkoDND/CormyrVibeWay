param([switch]$Separate)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$folder = Join-Path $PSScriptRoot 'dist\CormyrVibeWay'
$zip = Join-Path $PSScriptRoot 'CormyrVibeWay.zip'
if ($Separate) {
    $exe = Get-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\release\CormyrVibeWay.exe')
    $version = $exe.VersionInfo.ProductVersion
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version' }
    $dir = Join-Path $PSScriptRoot "dist\$version"
    $folder = Join-Path $dir 'CormyrVibeWay'
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    Copy-Item -LiteralPath $exe.FullName -Destination $folder
    $zip = Join-Path $dir "CormyrVibeWay-$version.zip"
}
Copy-Item -LiteralPath .\CX-MIT.txt -Destination (Join-Path $folder 'CX-MIT.txt')
$guide = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'INSTRUCTIONS.txt'))
[IO.File]::WriteAllText((Join-Path $folder 'README.txt'), ($guide -replace '\r?\n', [Environment]::NewLine), [Text.UTF8Encoding]::new($true))

# Only the three public files belong in the download, even if dist contains other builds.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files = 'CormyrVibeWay.exe','README.txt','CX-MIT.txt'
$temp = $zip + '.' + [Guid]::NewGuid().ToString('N')
$sevenZip = Join-Path $env:ProgramFiles '7-Zip\7z.exe'
if ($Separate -and (Test-Path -LiteralPath $sevenZip -PathType Leaf)) {
    # Optional multi-pass Deflate. The archive still opens in Windows Explorer.
    Push-Location -LiteralPath $dir
    try {
        $entries = foreach ($name in $files) { "CormyrVibeWay\$name" }
        & $sevenZip a -tzip -mm=Deflate -mx=9 -mfb=258 -mpass=12 -bd $temp @entries | Out-Null
        if ($LASTEXITCODE) { throw 'ZIP compression failed' }
    } finally { Pop-Location }
} else {
    $archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $files) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, (Join-Path $folder $name), "CormyrVibeWay/$name") | Out-Null
        }
    } finally {
        $archive.Dispose()
    }
}
Move-Item -LiteralPath $temp -Destination $zip -Force
Get-Item -LiteralPath $zip
