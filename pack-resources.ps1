# Build-time compression only. Keep the editable TSV and ICO intact.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$target = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'bin\resources')
$data = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'Cormyr.tsv'))
$out = [IO.File]::Create((Join-Path $target.FullName 'Cormyr.tsv.deflate'))
try {
    $deflate = [IO.Compression.DeflateStream]::new($out,[IO.Compression.CompressionLevel]::Optimal)
    try { $deflate.Write($data,0,$data.Length) } finally { $deflate.Dispose() }
} finally { $out.Dispose() }

# Windows ICO supports PNG payloads. Pack only the source's 32-bit BGRA
# frames, with no scaling or palette change. Leave any other encoding alone.
$ico = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'CormyrVibeWay.ico'))
$count = [BitConverter]::ToUInt16($ico,4)
$packed = [IO.MemoryStream]::new()
try {
    $packed.Write($ico,0,(6+16*$count))
    for ($i=0; $i -lt $count; $i++) {
        $entry = 6+16*$i
        $start = [BitConverter]::ToInt32($ico,($entry+12))
        $length = [BitConverter]::ToInt32($ico,($entry+8))
        $width = [int]$ico[$entry]
        $height = [int]$ico[$entry+1]
        $pos = [int]$packed.Position
        if ($width -gt 0 -and $height -gt 0 -and [BitConverter]::ToInt32($ico,$start) -eq 40 -and
            [BitConverter]::ToInt16($ico,($start+14)) -eq 32 -and [BitConverter]::ToInt32($ico,($start+16)) -eq 0 -and
            [BitConverter]::ToInt32($ico,($start+4)) -eq $width -and [BitConverter]::ToInt32($ico,($start+8)) -eq (2*$height)) {
            $format = [Drawing.Imaging.PixelFormat]::Format32bppArgb
            $image = [Drawing.Bitmap]::new($width,$height,$format)
            try {
                $area = [Drawing.Rectangle]::new(0,0,$width,$height)
                $bits = $image.LockBits($area,[Drawing.Imaging.ImageLockMode]::WriteOnly,$format)
                try {
                    for ($y=0; $y -lt $height; $y++) {
                        $offset = $start+40+($height-1-$y)*4*$width
                        [Runtime.InteropServices.Marshal]::Copy($ico,$offset,[IntPtr]::Add($bits.Scan0,($y*$bits.Stride)),(4*$width))
                    }
                } finally { $image.UnlockBits($bits) }
                $png = [IO.MemoryStream]::new()
                try {
                    $image.Save($png,[Drawing.Imaging.ImageFormat]::Png)
                    if ($png.Length -lt $length) { $png.WriteTo($packed) }
                } finally { $png.Dispose() }
            } finally { $image.Dispose() }
        }
        if ($packed.Position -eq $pos) { $packed.Write($ico,$start,$length) }
        $end = $packed.Position
        $packed.Position = $entry+8
        $packed.Write([BitConverter]::GetBytes([int]($end-$pos)),0,4)
        $packed.Write([BitConverter]::GetBytes($pos),0,4)
        $packed.Position = $end
    }
    [IO.File]::WriteAllBytes((Join-Path $target.FullName 'CormyrVibeWay.ico'),$packed.ToArray())
} finally { $packed.Dispose() }
