# Compare a locally compiled 1.12.1 build to the original distribution.
# Reads the two files as data. Neither executable is loaded or run.
param(
    [Parameter(Mandatory=$true)][string]$ReleaseExe,
    [string]$LocalExe = (Join-Path $PSScriptRoot 'dist\CormyrVibeWay\CormyrVibeWay.exe')
)
$ErrorActionPreference = 'Stop'
$original = (Resolve-Path -LiteralPath $ReleaseExe).ProviderPath
$built = (Resolve-Path -LiteralPath $LocalExe).ProviderPath
if ($original -eq $built) { throw 'Supply two different files.' }
$known = 'CD3CF21DFEDA92679E8B25C5D007FC88B23498CE965589214335D6D9B19040D1'
if ((Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash -ne $known) {
    throw 'The supplied distribution file does not match the recorded 1.12.1 SHA-256.'
}
if ((Get-Item -LiteralPath $built).Length -ne 332800) {
    throw 'Local file size differs. Check the source, compiler version and build flags.'
}
$a = [IO.File]::ReadAllBytes($original)
$b = [IO.File]::ReadAllBytes($built)
# These offsets are specific to the pinned 1.12.1 binary and compiler layout.
# Check that each embedded module GUID is also the GUID in its generated type name.
$stamp = [BitConverter]::ToInt32($a,60) + 8
$guidAt = 244940
$textAt = 213378
$prefix = '<PrivateImplementationDetails>{'
foreach ($bytes in @($a,$b)) {
    $id = [Guid]::new([byte[]]$bytes[$guidAt..($guidAt+15)])
    $expected = $prefix + $id.ToString('D').ToUpperInvariant() + '}'
    if ([Text.Encoding]::ASCII.GetString($bytes,($textAt-$prefix.Length),$expected.Length) -cne $expected) {
        throw 'Generated type name and module ID do not match the expected format.'
    }
}
for ($i=0; $i -lt $a.Length; $i++) {
    if ($a[$i] -eq $b[$i]) { continue }
    if ($i -ge $stamp -and $i -lt ($stamp+4)) { continue }
    if ($i -ge $guidAt -and $i -lt ($guidAt+16)) { continue }
    if ($i -ge $textAt -and $i -lt ($textAt+36)) { continue }
    throw "Unexpected difference at byte $i. Check the compiler and review the build."
}
Write-Output 'Match outside the PE timestamp and the binary and text copies of the module ID.'
