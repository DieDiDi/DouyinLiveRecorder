param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$root = Split-Path -Parent $dir
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires .NET Framework 4.8 x64.' }

# Multi-resolution desktop and notification icon, generated from the same five bars as the wordmark.
Add-Type -AssemblyName System.Drawing
$iconFile = Join-Path $dir 'QingLu.ico'
$entries = @()
foreach ($pixels in @(16,20,24,32,40,48,64,128,256)) {
    $surface = [System.Drawing.Bitmap]::new($pixels, $pixels)
    $paint = [System.Drawing.Graphics]::FromImage($surface)
    $paint.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $paint.ScaleTransform($pixels/40.0, $pixels/40.0)
    $curve = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $curve.AddArc(0, 0, 22, 22, 180, 90)
    $curve.AddArc(18, 0, 22, 22, 270, 90)
    $curve.AddArc(18, 18, 22, 22, 0, 90)
    $curve.AddArc(0, 18, 22, 22, 90, 90)
    $curve.CloseFigure()
    $gradient = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.Rectangle]::new(0,0,40,40),[System.Drawing.Color]::FromArgb(114,139,255),
        [System.Drawing.Color]::FromArgb(57,72,234),[single]57)
    $paint.FillPath($gradient,$curve)
    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White,[single]3.5)
    $pen.StartCap = $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $heights = @(9,18,26,15,8)
    for ($i=0; $i -lt 5; $i++) {
        $x = [single](9+5.5*$i)
        $d = [single](($heights[$i]-3.5)/2)
        $paint.DrawLine($pen, $x, [single](20-$d), $x, [single](20+$d))
    }
    $mem = [System.IO.MemoryStream]::new()
    $surface.Save($mem,[System.Drawing.Imaging.ImageFormat]::Png)
    $entries += [pscustomobject]@{Size=$pixels;Data=$mem.ToArray()}
    $mem.Dispose()
    $pen.Dispose()
    $curve.Dispose()
    $gradient.Dispose()
    $paint.Dispose()
    $surface.Dispose()
}
$writer = [System.IO.BinaryWriter]::new([System.IO.File]::Create($iconFile))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$entries.Length)
    $offset = 6 + 16*$entries.Length
    foreach ($entry in $entries) {
        $writer.Write([byte]($entry.Size%256))
        $writer.Write([byte]($entry.Size%256))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$entry.Data.Length)
        $writer.Write([int]$offset)
        $offset += $entry.Data.Length
    }
    foreach ($entry in $entries) { $writer.Write($entry.Data) }
} finally { $writer.Dispose() }

$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Xaml.dll','System.Windows.Forms.dll','System.Web.Extensions.dll',
    'WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\System.Windows.Shell.dll','WPF\UIAutomationTypes.dll','WPF\UIAutomationProvider.dll')
$flags = @('/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',"/win32icon:$iconFile","/win32manifest:$dir\app.manifest","/resource:$dir\Styles.xaml,Styles.xaml","/resource:$iconFile,QingLu.ico")
foreach ($ref in $refs) {
    if (Test-Path -LiteralPath (Join-Path $fx $ref)) { $flags += "/reference:$fx\$ref" }
}
$files = @(Get-ChildItem -LiteralPath $dir -File -Filter '*.cs' | ForEach-Object { $_.FullName })
if ($OutputDirectory) { $root = $OutputDirectory }
New-Item -ItemType Directory -Path $root -Force | Out-Null
$out = Join-Path $root '轻录直播助手.exe'
& $compiler @flags "/out:$out" @files
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
Write-Output $out
