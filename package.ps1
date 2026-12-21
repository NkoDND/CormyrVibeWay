$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$folder = Join-Path $PSScriptRoot 'dist\CormyrVibeWay'
Copy-Item -LiteralPath .\CX-MIT.txt -Destination (Join-Path $folder 'CX-MIT.txt')
$guide = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'INSTRUCTIONS.txt'))
[IO.File]::WriteAllText((Join-Path $folder 'README.txt'), ($guide -replace '\r?\n', [Environment]::NewLine), [Text.UTF8Encoding]::new($true))

# Only the three public files belong in the download, even if dist contains other builds.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files = 'CormyrVibeWay.exe','README.txt','CX-MIT.txt'
$zip = Join-Path $PSScriptRoot 'CormyrVibeWay.zip'
$temp = $zip + '.' + [Guid]::NewGuid().ToString('N')
$archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($name in $files) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, (Join-Path $folder $name), "CormyrVibeWay/$name") | Out-Null
    }
} finally {
    $archive.Dispose()
}
Move-Item -LiteralPath $temp -Destination $zip -Force
Get-Item -LiteralPath $zip
