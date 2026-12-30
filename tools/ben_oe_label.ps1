# Generate the alpha mask for an Options label. Unity reads rows bottom-up.
# ben_oe_label.ps1                                 writes Models/BenOE.label
# ben_oe_label.ps1 'Clever Granny' Granny.label 768  writes Models/Granny.label
param([string]$Text = 'ben OE', [string]$File = 'BenOE.label', [int]$Width = 384)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$image = [Drawing.Bitmap]::new($Width, 128)
$graphics = [Drawing.Graphics]::FromImage($image)
$font = [Drawing.Font]::new('Times New Roman', 112, [Drawing.FontStyle]::Italic, [Drawing.GraphicsUnit]::Pixel)
$format = [Drawing.StringFormat]::GenericTypographic
try {
    $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $format.Alignment = $format.LineAlignment = [Drawing.StringAlignment]::Center
    $format.FormatFlags = $format.FormatFlags -bor [Drawing.StringFormatFlags]::NoWrap
    $graphics.DrawString($Text, $font, [Drawing.Brushes]::White, [Drawing.PointF]::new($Width / 2,64), $format)
    $pixels = [byte[]]::new($image.Width * $image.Height)
    $index = 0
    for ($y = $image.Height - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $image.Width; $x++) {
            $pixels[$index++] = $image.GetPixel($x, $y).A
        }
    }
    if ($pixels -notcontains 255) { throw 'Empty Options label' }
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot "../Models/$File"), $pixels)
} finally {
    $format.Dispose()
    $font.Dispose()
    $graphics.Dispose()
    $image.Dispose()
}
