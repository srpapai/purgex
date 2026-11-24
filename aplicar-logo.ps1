param(
    [string]$Source = "$env:USERPROFILE\Downloads\Gemini_Generated_Image_4jberc4jberc4jbe.jpg"
)

# Gera as logos do PURGEX a partir da imagem nova: fundo claro removido, fundo transparente.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$dir = Split-Path -Parent $PSCommandPath
$assets = Join-Path $dir "Assets"
if (-not (Test-Path $assets)) { New-Item -ItemType Directory -Path $assets | Out-Null }
if (-not (Test-Path $Source)) { throw "Imagem nao encontrada: $Source" }

function Resize-Image([System.Drawing.Image]$img, [int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.DrawImage($img, (New-Object System.Drawing.Rectangle(0, 0, $size, $size)))
    $g.Dispose()
    return $bmp
}

function Remove-LightBackground([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width; $h = $bmp.Height
    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $flags = [System.Drawing.Imaging.ImageLockMode]::ReadWrite
    $fmt = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
    $data = $bmp.LockBits($rect, $flags, $fmt)
    $bytes = New-Object byte[] ($data.Stride * $h)
    [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length)

    for ($y = 0; $y -lt $h; $y++) {
        $row = $y * $data.Stride
        for ($x = 0; $x -lt $w; $x++) {
            $i = $row + $x * 4
            $b = $bytes[$i]; $g = $bytes[$i + 1]; $r = $bytes[$i + 2]
            $mx = [Math]::Max($r, [Math]::Max($g, $b))
            $mn = [Math]::Min($r, [Math]::Min($g, $b))
            $sat = $mx - $mn
            $lum = ($r + $g + $b) / 3.0
            $a = 255
            if ($sat -lt 50 -and $lum -gt 205) {
                $a = 0
            } elseif ($sat -lt 50 -and $lum -gt 180) {
                # Borda suave entre o fundo claro e a arte
                $a = [int](255 * (205 - $lum) / 25.0)
                if ($a -lt 0) { $a = 0 }
                if ($a -gt 255) { $a = 255 }
            }
            $bytes[$i + 3] = [byte]$a
        }
    }
    [Runtime.InteropServices.Marshal]::Copy($bytes, 0, $data.Scan0, $bytes.Length)
    $bmp.UnlockBits($data)
}

function Save-Png([System.Drawing.Bitmap]$bmp, [string]$path) {
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
}

# 1) Reduz para 1024 e recorta o fundo
$original = [System.Drawing.Bitmap]::FromFile($Source)
$base = Resize-Image $original 1024
$original.Dispose()
Remove-LightBackground $base

# 2) PNGs usados pelo WPF
$logo = Resize-Image $base 256
Save-Png $logo (Join-Path $assets "logo.png")
Save-Png $logo (Join-Path $assets "logo-dark.png")
$badge = Resize-Image $base 128
Save-Png $badge (Join-Path $assets "logo-badge.png")

# Prévia para conferencia
Save-Png $logo (Join-Path $dir "logo-sem-fundo.png")

# 3) ICO com varios tamanhos (PNG comprimido, aceito no Windows 10/11)
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngs = @()
foreach ($s in $sizes) {
    $small = Resize-Image $base $s
    $ms = New-Object System.IO.MemoryStream
    $small.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += ,$ms.ToArray()
    $ms.Dispose()
    $small.Dispose()
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([uint16]0)          # reservado
$bw.Write([uint16]1)          # tipo: icone
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($k = 0; $k -lt $sizes.Count; $k++) {
    $s = $sizes[$k]
    $bw.Write([byte]$(if ($s -eq 256) { 0 } else { $s }))  # largura
    $bw.Write([byte]$(if ($s -eq 256) { 0 } else { $s }))  # altura
    $bw.Write([byte]0)                                     # cores
    $bw.Write([byte]0)                                     # reservado
    $bw.Write([uint16]1)                                   # planos
    $bw.Write([uint16]32)                                  # bits por pixel
    $bw.Write([uint32]$pngs[$k].Length)
    $bw.Write([uint32]$offset)
    $offset += $pngs[$k].Length
}
foreach ($png in $pngs) { $bw.Write($png) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets "app.ico"), $out.ToArray())
$bw.Dispose(); $out.Dispose()

$base.Dispose(); $logo.Dispose(); $badge.Dispose()
Write-Host "Logo aplicada: logo.png, logo-dark.png (256), logo-badge.png (128), app.ico (7 tamanhos)."
