# 生成五款图标（icons\*.ico）和说明文档里的图片（docs\icon.png、docs\icons.png）。
# 图形是本项目原创的矢量图，定义就在下面；改完后运行一次本脚本，再运行 build.ps1。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$root = Split-Path $PSScriptRoot

# ---------- 画图用的小函数，画布为 256 x 256 ----------
function Lin($a,$b){ "<LinearGradientBrush StartPoint='0,0' EndPoint='0,1'><GradientStop Color='$a' Offset='0'/><GradientStop Color='$b' Offset='1'/></LinearGradientBrush>" }
function Rad($a,$b,$c){ "<RadialGradientBrush GradientOrigin='0.38,0.3' Center='0.5,0.5' RadiusX='0.6' RadiusY='0.6'><GradientStop Color='$a' Offset='0'/><GradientStop Color='$b' Offset='0.55'/><GradientStop Color='$c' Offset='1'/></RadialGradientBrush>" }
function Box($x,$y,$w,$h,$r,$fill){ "<Rectangle Canvas.Left='$x' Canvas.Top='$y' Width='$w' Height='$h' RadiusX='$r' RadiusY='$r'><Rectangle.Fill>$fill</Rectangle.Fill></Rectangle>" }
function Dot($cx,$cy,$r,$fill){ "<Ellipse Canvas.Left='$($cx-$r)' Canvas.Top='$($cy-$r)' Width='$(2*$r)' Height='$(2*$r)'><Ellipse.Fill>$fill</Ellipse.Fill></Ellipse>" }
function P($d,$fill,$extra=''){ "<Path Data='$d' Fill='$fill' $extra/>" }
$eye='M26,132 C66,68 190,68 230,132 C190,196 66,196 26,132 Z'

# ---------- 图标 ----------
$icons=[ordered]@{
Eye = (Box 8 8 240 240 54 (Lin '#21406E' '#0A1428'))+(P $eye '#0B1830' "Stroke='#F2C14E' StrokeThickness='15' StrokeLineJoin='Round'")+(Dot 128 132 43 (Rad '#B8FBFF' '#35B9F1' '#0F5FB0'))+(P 'M128,96 L141,132 L128,168 L115,132 Z' '#071225')+(Dot 113 116 7 "<SolidColorBrush Color='White'/>")+(P 'M128,30 L136,62 L120,62 Z M72,44 L90,70 L76,78 Z M184,44 L180,78 L166,70 Z' '#F2C14E')
Wolf = (Box 8 8 240 240 54 (Lin '#2C6E8F' '#0D2238'))+(P 'M50,32 L102,80 L128,74 L128,226 L104,198 L68,164 L40,122 Z' '#F1F6FA')+(P 'M206,32 L154,80 L128,74 L128,226 L152,198 L188,164 L216,122 Z' '#C3D3E0')+(P 'M62,60 L90,86 L64,104 Z M194,60 L166,86 L192,104 Z' '#4B6A84')+(P 'M40,122 L82,150 L104,198 L68,164 Z M216,122 L174,150 L152,198 L188,164 Z' '#7F9BB2')+(P 'M70,118 L114,138 L104,150 L82,144 Z M186,118 L142,138 L152,150 L174,144 Z' '#0E2A42')+(P 'M80,126 L108,139 L102,145 L86,141 Z M176,126 L148,139 L154,145 L170,141 Z' '#3FE3FF')+(P 'M108,188 L148,188 L128,214 Z' '#12263A')+(P 'M128,82 L140,104 L128,126 L116,104 Z' '#F2B632')
Orb = (Box 8 8 240 240 54 (Lin '#5B3A9B' '#1C1040'))+(P 'M72,186 L184,186 L204,226 L52,226 Z' '#F0BC48')+(P 'M72,186 L184,186 L190,198 L66,198 Z' '#B97A1C')+(Dot 128 112 80 "<SolidColorBrush Color='#F0BC48'/>")+(Dot 128 112 72 (Rad '#D6F7FF' '#4F9CF0' '#2A2A8C'))+(P 'M68,151 L104,104 L124,130 L146,92 L188,151 A72,72 0 0 1 68,151 Z' '#1B2466')+(P 'M104,104 L115,118 L104,124 L94,117 Z M146,92 L158,110 L146,116 L136,109 Z' '#E8F6FF')+(P 'M100,52 L106,69 L123,75 L106,81 L100,98 L94,81 L77,75 L94,69 Z' '#FFFFFF')
Keycap = (Box 10 14 236 232 50 (Lin '#2B4C86' '#12233F'))+(Box 30 18 196 184 40 (Lin '#5FA3EE' '#2F67BF'))+(P 'M46,110 C76,60 180,60 210,110 C180,160 76,160 46,110 Z' '#FFFFFF')+(Dot 128 110 35 "<SolidColorBrush Color='#F0A92B'/>")+(Dot 128 110 17 "<SolidColorBrush Color='#12233F'/>")+(Dot 118 99 7 "<SolidColorBrush Color='White'/>")
Bolt = (Box 8 8 240 240 54 (Lin '#B33A2B' '#4A0F16'))+(P 'M88,36 L208,36 L190,80 L130,80 L122,108 L176,108 L160,148 L134,148 L72,228 L92,154 L54,154 Z' '#F6C548' "Stroke='#3A0A10' StrokeThickness='8' StrokeLineJoin='Round'")
}

# 小尺寸下细节会糊，“先知之眼”单独用简化、加亮的版本。
$small = @{
Eye = (Box 8 8 240 240 54 (Lin '#3F78C4' '#1B3768'))+(P 'M22,128 C64,44 192,44 234,128 C192,212 64,212 22,128 Z' '#0B1830' "Stroke='#FFD15C' StrokeThickness='24' StrokeLineJoin='Round'")+(Dot 128 128 46 "<SolidColorBrush Color='#4FD0FF'/>")+(P 'M128,90 L143,128 L128,166 L113,128 Z' '#071225')
}

function Draw($body, [int]$width, [int]$height, [int]$canvasWidth) {
    $v = [Windows.Markup.XamlReader]::Parse("<Viewbox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='$width' Height='$height'><Canvas Width='$canvasWidth' Height='256'>$body</Canvas></Viewbox>")
    $s = New-Object Windows.Size $width, $height
    $v.Measure($s); $v.Arrange((New-Object Windows.Rect $s)); $v.UpdateLayout()
    $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $width, $height, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $b.Render($v)
    return $b
}

function Png($bitmap) {
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $m = New-Object IO.MemoryStream
    $e.Save($m)
    return , $m.ToArray()
}

# ICO 里的传统位图：信息头 + 自下而上的 BGRA 像素 + 全 0 的遮罩。
function Dib($bitmap, [int]$n) {
    $c = New-Object Windows.Media.Imaging.FormatConvertedBitmap $bitmap, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $px = New-Object byte[] ($n * $n * 4)
    $c.CopyPixels($px, $n * 4, 0)
    $m = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $m
    $mask = [int][Math]::Floor(($n + 31) / 32) * 4 * $n
    $w.Write([int]40); $w.Write([int]$n); $w.Write([int](2 * $n)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]($px.Length + $mask)); 1..4 | ForEach-Object { $w.Write([int]0) }
    for ($y = $n - 1; $y -ge 0; $y--) { $w.Write($px, $y * $n * 4, $n * 4) }
    $w.Write((New-Object byte[] $mask))
    return , $m.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
foreach ($k in $icons.Keys) {
    $images = @()
    foreach ($n in $sizes) {
        $body = if ($n -le 24 -and $small[$k]) { $small[$k] } else { $icons[$k] }
        $b = Draw $body $n $n 256
        if ($n -eq 256) { $images += , (Png $b) } else { $images += , (Dib $b $n) }
    }
    $m = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $m
    $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $d = [byte]($sizes[$i] % 256) # 256 按格式写成 0
        $w.Write($d); $w.Write($d); $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]32)
        $w.Write([int]$images[$i].Length); $w.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($i in $images) { $w.Write([byte[]]$i) }
    [IO.File]::WriteAllBytes("$PSScriptRoot\$k.ico", $m.ToArray())
}

$row = ''; $x = 0
foreach ($k in $icons.Keys) { $row += "<Canvas Canvas.Left='$x'>$($icons[$k])</Canvas>"; $x += 288 }
New-Item -ItemType Directory -Force "$root\docs" | Out-Null
[IO.File]::WriteAllBytes("$root\docs\icon.png", (Png (Draw $icons['Eye'] 256 256 256)))
[IO.File]::WriteAllBytes("$root\docs\icons.png", (Png (Draw $row (($x - 32) / 2) 128 ($x - 32))))
Write-Host "已生成 $($icons.Count) 款图标"
