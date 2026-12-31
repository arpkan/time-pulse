# Draws every logo size the MSIX package needs from the same shapes as assets\timepulse.svg.
# If that SVG changes, change the shapes here too. Uses WPF only, no extra tools.
param(
    [Parameter(Mandatory)][string]$OutDir,
    [string]$StoreListingDir = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName PresentationCore, WindowsBase

function New-Gradient([object[]]$Stops) {
    $brush = New-Object System.Windows.Media.LinearGradientBrush
    $brush.StartPoint = New-Object System.Windows.Point 0, 0
    $brush.EndPoint = New-Object System.Windows.Point 1, 1
    foreach ($s in $Stops) {
        $color = [System.Windows.Media.ColorConverter]::ConvertFromString($s[0])
        $brush.GradientStops.Add((New-Object System.Windows.Media.GradientStop $color, $s[1]))
    }
    return $brush
}

function New-RoundPen([string]$Color, [double]$Width) {
    $brush = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString($Color))
    $pen = New-Object System.Windows.Media.Pen $brush, $Width
    $pen.StartLineCap = $pen.EndLineCap = [System.Windows.Media.PenLineCap]::Round
    $pen.LineJoin = [System.Windows.Media.PenLineJoin]::Round
    return $pen
}

$backBrush = New-Gradient @(@("#FFFBBF24", 0.0), @("#FFF97316", 0.55), @("#FFEC4899", 1.0))
$glassBrush = New-Gradient @(@("#F2FFFFFF", 0.0), @("#D1FEF3C7", 1.0))
$dotBrush = New-Object System.Windows.Media.SolidColorBrush ([System.Windows.Media.ColorConverter]::ConvertFromString("#FFF97316"))

# Canvas is $Size x $Size pixels; the 96x96 artwork is centered at $Fill of that size.
function Save-Logo([string]$Path, [int]$Size, [double]$Fill = 1.0) {
    $visual = New-Object System.Windows.Media.DrawingVisual
    $dc = $visual.RenderOpen()
    $scale = $Size * $Fill / 96.0
    $offset = $Size * (1 - $Fill) / 2.0
    $dc.PushTransform((New-Object System.Windows.Media.MatrixTransform $scale, 0, 0, $scale, $offset, $offset))
    $center = New-Object System.Windows.Point 45.5, 55
    $dc.DrawRoundedRectangle($backBrush, $null, (New-Object System.Windows.Rect 26, 10, 63, 62), 19, 19)
    $dc.DrawRoundedRectangle($glassBrush, (New-RoundPen "#EBFFFFFF" 2.2), (New-Object System.Windows.Rect 9, 23, 73, 64), 18, 18)
    $dc.DrawEllipse($null, (New-RoundPen "#380F172A" 4.5), $center, 20, 20)
    $dc.DrawGeometry($null, (New-RoundPen "#FF0284C7" 4.8), [System.Windows.Media.Geometry]::Parse("M45.5,35 A20,20 0 1 1 28,65"))
    $dc.DrawGeometry($null, (New-RoundPen "#FF0F172A" 4.6), [System.Windows.Media.Geometry]::Parse("M45.5,55 L45.5,43 M45.5,55 L55,59"))
    $dc.DrawEllipse($dotBrush, $null, $center, 3.4, 3.4)
    $dc.Close()

    $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $Size, $Size, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [System.IO.File]::Create($Path)
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
}

$OutDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# Sizes from Microsoft Learn, "Construct your Windows app's icon".
$scaled = @(
    @{ Name = "Square44x44Logo";   Fill = 1.0;  Sizes = @{ 100 = 44;  125 = 55;  150 = 66;  200 = 88;  400 = 176 } },
    @{ Name = "Square150x150Logo"; Fill = 0.62; Sizes = @{ 100 = 150; 125 = 188; 150 = 225; 200 = 300; 400 = 600 } },
    @{ Name = "StoreLogo";         Fill = 1.0;  Sizes = @{ 100 = 50;  125 = 63;  150 = 75;  200 = 100; 400 = 200 } }
)
foreach ($logo in $scaled) {
    foreach ($entry in $logo.Sizes.GetEnumerator()) {
        Save-Logo (Join-Path $OutDir "$($logo.Name).scale-$($entry.Key).png") $entry.Value $logo.Fill
    }
}

# Taskbar, Start and search icons. The unplated copies stop Windows drawing a plate behind the icon.
foreach ($size in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    $plain = Join-Path $OutDir "Square44x44Logo.targetsize-$size.png"
    Save-Logo $plain $size
    Copy-Item $plain (Join-Path $OutDir "Square44x44Logo.targetsize-${size}_altform-unplated.png") -Force
    Copy-Item $plain (Join-Path $OutDir "Square44x44Logo.targetsize-${size}_altform-lightunplated.png") -Force
}

if ($StoreListingDir) {
    $StoreListingDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($StoreListingDir)
    New-Item -ItemType Directory -Path $StoreListingDir -Force | Out-Null
    Save-Logo (Join-Path $StoreListingDir "TimePulse-store-icon-300x300.png") 300
}
