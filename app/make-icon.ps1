# Draws app/aio.ico (three stacked cards). Run again only if the design changes.
Add-Type -AssemblyName System.Drawing
$images = foreach ($size in 16, 24, 32, 48, 64, 256) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $u = $size / 100.0
    $i = 0
    foreach ($colour in '#1D9E75', '#D85A30', '#534AB7') {
        $x = (6 + 13 * $i) * $u; $y = (2 + 13 * $i) * $u; $w = 62 * $u; $h = 70 * $u; $r = 16 * $u
        $card = [Drawing.Drawing2D.GraphicsPath]::new()
        $card.AddArc($x, $y, $r, $r, 180, 90); $card.AddArc($x + $w - $r, $y, $r, $r, 270, 90)
        $card.AddArc($x + $w - $r, $y + $h - $r, $r, $r, 0, 90); $card.AddArc($x, $y + $h - $r, $r, $r, 90, 90)
        $card.CloseFigure()
        $g.FillPath([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($colour)), $card)
        $i++
    }
    if ($size -ge 32) { # text is unreadable any smaller
        $font = [Drawing.Font]::new('Segoe UI', [single](23 * $u), [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
        $format = [Drawing.StringFormat]::new()
        $format.Alignment = 'Center'; $format.LineAlignment = 'Center'
        $g.DrawString('AIO', $font, [Drawing.Brushes]::White, [Drawing.RectangleF]::new(32 * $u, 28 * $u, 62 * $u, 70 * $u), $format)
    }
    $g.Dispose()
    if ($size -eq 256) { $bitmap.Save("$PSScriptRoot\..\docs\logo.png") } # for the README
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , @($size, $stream.ToArray())
}
# ICO = header, one 16-byte entry per image, then the PNG bytes
$file = [IO.File]::Create("$PSScriptRoot\aio.ico")
$out = [IO.BinaryWriter]::new($file)
$out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $size, $bytes = $image
    $out.Write([byte]($size % 256)); $out.Write([byte]($size % 256)); $out.Write([byte]0); $out.Write([byte]0)
    $out.Write([uint16]1); $out.Write([uint16]32); $out.Write([uint32]$bytes.Length); $out.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($image in $images) { $out.Write([byte[]]$image[1]) }
$out.Dispose()
