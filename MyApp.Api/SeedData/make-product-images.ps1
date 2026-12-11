param([string]$CatalogPath, [string]$OutDir)
# Draws a simple placeholder picture for every product in demo-catalog.json.
Add-Type -AssemblyName System.Drawing

function Get-Slug([string]$value) {
    # Same rules as MyApp.BLL/Common/SlugHelper.cs
    $sb = New-Object System.Text.StringBuilder
    $dash = $false
    foreach ($c in $value.Trim().ToLowerInvariant().ToCharArray()) {
        if (($c -ge 'a' -and $c -le 'z') -or ($c -ge '0' -and $c -le '9')) { [void]$sb.Append($c); $dash = $false }
        elseif (-not $dash -and $sb.Length -gt 0) { [void]$sb.Append('-'); $dash = $true }
    }
    return $sb.ToString().TrimEnd('-')
}

$catalog = Get-Content -Raw -Encoding UTF8 $CatalogPath | ConvertFrom-Json
New-Item -ItemType Directory -Force $OutDir | Out-Null

# Parent category of every subcategory, and a colour pair per top-level category
$parentOf = @{}
foreach ($top in $catalog.categories) {
    $parentOf[$top.name] = $top.name
    foreach ($child in $top.children) { $parentOf[$child.name] = $top.name }
}
$colors = @{
    'Electronics'       = @('#EEF2FF', '#C7D2FE')
    'Home & Kitchen'    = @('#FDF6EC', '#EBCFA8')
    'Fashion'           = @('#FDF2F8', '#F5C2DD')
    'Sports & Outdoors' = @('#ECFDF3', '#A7E8C3')
    'Books'             = @('#F0F9FF', '#B3DDF5')
}

$size = 640
$dark = [System.Drawing.ColorTranslator]::FromHtml('#18181B')
$muted = [System.Drawing.ColorTranslator]::FromHtml('#52525B')

foreach ($p in $catalog.products) {
    $top = $parentOf[$p.category]
    $pair = $colors[$top]
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'

    # Background gradient
    $rect = New-Object System.Drawing.Rectangle 0, 0, $size, $size
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,
        [System.Drawing.ColorTranslator]::FromHtml($pair[0]), [System.Drawing.ColorTranslator]::FromHtml($pair[1]), 45.0)
    $g.FillRectangle($bg, $rect)

    # Soft decorative circles
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(90, 255, 255, 255))
    $g.FillEllipse($white, 300, -80, 460, 460)
    $g.FillEllipse($white, -120, 400, 320, 320)

    # Category label
    $labelFont = New-Object System.Drawing.Font('Segoe UI Semibold', 15, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $g.DrawString($p.category.ToUpperInvariant(), $labelFont, (New-Object System.Drawing.SolidBrush $muted), 92, 60)

    # Product name, wrapped
    $nameFont = New-Object System.Drawing.Font('Segoe UI', 46, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.LineAlignment = 'Far'
    $g.DrawString($p.name, $nameFont, (New-Object System.Drawing.SolidBrush $dark),
        (New-Object System.Drawing.RectangleF 92, 150, 456, 360), $format)

    # Shop name
    $brandFont = New-Object System.Drawing.Font('Segoe UI', 22, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $g.DrawString('Lumen.', $brandFont, (New-Object System.Drawing.SolidBrush $dark), 92, 556)

    $file = Join-Path $OutDir ((Get-Slug $p.name) + '.png')
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
"Created $($catalog.products.Count) images in $OutDir"

