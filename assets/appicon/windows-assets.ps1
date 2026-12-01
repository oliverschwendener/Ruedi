# Builds the Windows app assets (src/Ruedi/Assets) from one icon variant: the .ico for the exe, tray and windows,
# and the MSIX logos (taskbar/Start/tile sizes) the package manifest points to.
# Usage: pwsh assets/appicon/windows-assets.ps1 [-Variant dark-transparent|light-transparent|dark|light]
param([string]$Variant = 'dark-transparent')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$src = Join-Path $PSScriptRoot $Variant
$out = Join-Path $PSScriptRoot '..\..\src\Ruedi\Assets' | Resolve-Path
$master = [System.Drawing.Image]::FromFile((Join-Path $src 'png\ruedi-1024.png'))

# Draws the icon at $size px, centred on a transparent $w×$h canvas.
function Save-Logo([string]$name, [int]$w, [int]$h, [int]$size) {
    $bmp = [System.Drawing.Bitmap]::new($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($master, [int](($w - $size) / 2), [int](($h - $size) / 2), $size, $size)
    $bmp.Save((Join-Path $out $name), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

Get-ChildItem $out -File | Where-Object Extension -in '.png', '.ico' | Remove-Item
Copy-Item (Join-Path $src 'ruedi.ico') (Join-Path $out 'AppIcon.ico')
# Tray icons, one per taskbar theme: the keycap takes the taskbar's own theme (dark on dark, light on light).
Copy-Item (Join-Path $PSScriptRoot 'light-transparent\ruedi.ico') (Join-Path $out 'TrayIcon.LightTaskbar.ico')
Copy-Item (Join-Path $PSScriptRoot 'dark-transparent\ruedi.ico') (Join-Path $out 'TrayIcon.DarkTaskbar.ico')

# Taskbar, Start, Alt+Tab, search: exact sizes, plain and unplated (no tile behind the icon).
foreach ($s in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    $png = Join-Path $src "png\ruedi-$s.png"
    foreach ($suffix in '', '_altform-unplated', '_altform-lightunplated') {
        Copy-Item $png (Join-Path $out "Square44x44Logo.targetsize-$s$suffix.png")
    }
}
# Scaled logos: 44×44 fills its square; tiles, splash and wide logo get the icon at two thirds of their height.
foreach ($scale in @{ n = 100; f = 1.0 }, @{ n = 125; f = 1.25 }, @{ n = 150; f = 1.5 }, @{ n = 200; f = 2.0 }, @{ n = 400; f = 4.0 }) {
    $f = $scale.f; $n = $scale.n
    Save-Logo "Square44x44Logo.scale-$n.png" (44 * $f) (44 * $f) (44 * $f)
    Save-Logo "Square150x150Logo.scale-$n.png" (150 * $f) (150 * $f) (100 * $f)
    Save-Logo "Wide310x150Logo.scale-$n.png" (310 * $f) (150 * $f) (100 * $f)
    Save-Logo "LockScreenLogo.scale-$n.png" (24 * $f) (24 * $f) (24 * $f)
    Save-Logo "StoreLogo.scale-$n.png" (50 * $f) (50 * $f) (50 * $f)
    Save-Logo "SplashScreen.scale-$n.png" (620 * $f) (300 * $f) (200 * $f)
}
$master.Dispose()
Write-Host "Wrote $Variant assets to $out"
