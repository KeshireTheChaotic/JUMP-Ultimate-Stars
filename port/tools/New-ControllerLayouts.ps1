# Rebuild the embedded F1 layouts. Each archive member is a top-down BGRA image
# (width and height as two little-endian Int32 values followed by the pixels).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$path = Join-Path $PSScriptRoot '../src/Jus.Host/controller-layouts.pack'
$file = [IO.File]::Create($path)
$zip = [IO.Compression.ZipArchive]::new($file, [IO.Compression.ZipArchiveMode]::Create)
function New-LayoutBrush($color) {
    [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml("#$color"))
}
function Write-LayoutLabel($label,$x,$y,$color,$size) {
    $font = [Drawing.Font]::new('Segoe UI', $size, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
    $brush = New-LayoutBrush $color
    $g.DrawString($label,$font,$brush,[Drawing.PointF]::new($x,$y),$align)
    $brush.Dispose()
    $font.Dispose()
}
$align = [Drawing.StringFormat]::new()
$align.Alignment = $align.LineAlignment = [Drawing.StringAlignment]::Center
foreach ($family in 'Nintendo','Xbox','PlayStation') {
    $bmp = [Drawing.Bitmap]::new(112,78)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([Drawing.ColorTranslator]::FromHtml('#172232'))
    $edge = New-LayoutBrush '526980'
    $dark = New-LayoutBrush '101824'
    $light = New-LayoutBrush 'AFC2D4'
    $g.FillEllipse($edge,0,12,54,62)
    $g.FillEllipse($edge,58,12,54,62)
    $g.FillRectangle($edge,26,12,60,42)
    $g.FillEllipse($dark,3,15,48,56)
    $g.FillEllipse($dark,61,15,48,56)
    $g.FillRectangle($dark,26,15,60,36)
    $g.FillRectangle($light,10,37,28,10)
    $g.FillRectangle($light,19,28,10,28)
    $g.FillEllipse($edge,20,38,8,8)
    $g.FillRectangle($edge,44,32,9,4)
    $g.FillRectangle($edge,59,32,9,4)
    $labels = switch ($family) {
        Nintendo { 'B','A','Y','X','L','R' }
        Xbox { 'A','B','X','Y','LB','RB' }
        PlayStation { 'Cross','Circle','Square','Triangle','L1','R1' }
    }
    Write-LayoutLabel $labels[4] 24 5 'B9DEFF' 10
    Write-LayoutLabel $labels[5] 88 5 'B9DEFF' 10
    for ($i=0; $i -lt 4; $i++) {
        $x = @(86,101,71,86)[$i]
        $y = @(57,42,42,27)[$i]
        $color = if ($family -eq 'Xbox') { @('8DE868','FF7969','56BFFF','FFD268')[$i] }
            elseif ($family -eq 'PlayStation') { @('86B7FF','FF8A88','EE97CE','66E5BB')[$i] }
            else { 'EDF4FF' }
        $g.FillEllipse($edge,$x-9,$y-9,18,18)
        $g.FillEllipse($dark,$x-8,$y-8,16,16)
        if ($family -eq 'PlayStation') {
            $pen = [Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml("#$color"),1.6)
            switch ($i) {
                0 { $g.DrawLine($pen,$x-4,$y-4,$x+4,$y+4); $g.DrawLine($pen,$x+4,$y-4,$x-4,$y+4) }
                1 { $g.DrawEllipse($pen,$x-4,$y-4,8,8) }
                2 { $g.DrawRectangle($pen,$x-4,$y-4,8,8) }
                3 { $g.DrawPolygon($pen,[Drawing.Point[]]@([Drawing.Point]::new($x,$y-5),[Drawing.Point]::new($x+5,$y+4),[Drawing.Point]::new($x-5,$y+4))) }
            }
            $pen.Dispose()
        } else { Write-LayoutLabel $labels[$i] $x $y $color 11 }
    }
    $g.Dispose()
    $entry = $zip.CreateEntry("$family.bgra")
    $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
    $out = [IO.BinaryWriter]::new($entry.Open())
    $out.Write($bmp.Width)
    $out.Write($bmp.Height)
    for ($y=0; $y -lt $bmp.Height; $y++) {
        for ($x=0; $x -lt $bmp.Width; $x++) { $out.Write($bmp.GetPixel($x,$y).ToArgb()) }
    }
    $out.Dispose()
    $edge.Dispose()
    $dark.Dispose()
    $light.Dispose()
    $bmp.Dispose()
}
$align.Dispose()
$zip.Dispose()
$file.Dispose()
