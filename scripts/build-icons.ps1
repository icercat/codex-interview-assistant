param([string]$Source = (Join-Path $PSScriptRoot '../assets/brand/logo.png'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$taskDirectory = Split-Path (Resolve-Path -LiteralPath $Source) -Parent
$taskImage = [System.Drawing.Image]::FromFile((Resolve-Path -LiteralPath $Source))
$taskSizes = @(16,24,32,48,64,128,256)
$taskPngs = [System.Collections.Generic.List[byte[]]]::new()
try {
    foreach ($taskSize in $taskSizes) {
        $taskBitmap = [System.Drawing.Bitmap]::new($taskSize,$taskSize,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $taskDraw = [System.Drawing.Graphics]::FromImage($taskBitmap)
        $taskDraw.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $taskDraw.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $taskDraw.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $taskMemory = [System.IO.MemoryStream]::new()
        try {
            $taskDraw.DrawImage($taskImage,[System.Drawing.Rectangle]::new(0,0,$taskSize,$taskSize))
            $taskBitmap.Save($taskMemory,[System.Drawing.Imaging.ImageFormat]::Png)
            $taskPngs.Add($taskMemory.ToArray())
            if ($taskSize -eq 256) { $taskBitmap.Save((Join-Path $taskDirectory 'logo-256.png'),[System.Drawing.Imaging.ImageFormat]::Png) }
        } finally { $taskMemory.Dispose(); $taskDraw.Dispose(); $taskBitmap.Dispose() }
    }
} finally { $taskImage.Dispose() }
$taskIco = [System.IO.MemoryStream]::new()
$taskWriter = [System.IO.BinaryWriter]::new($taskIco)
try {
    $taskWriter.Write([uint16]0); $taskWriter.Write([uint16]1); $taskWriter.Write([uint16]$taskSizes.Count)
    $taskOffset = 6 + 16 * $taskSizes.Count
    for ($taskIndex=0; $taskIndex -lt $taskSizes.Count; $taskIndex++) {
        $taskDimension = if ($taskSizes[$taskIndex] -eq 256) { 0 } else { $taskSizes[$taskIndex] }
        $taskWriter.Write([byte]$taskDimension); $taskWriter.Write([byte]$taskDimension)
        $taskWriter.Write([byte]0); $taskWriter.Write([byte]0); $taskWriter.Write([uint16]1); $taskWriter.Write([uint16]32)
        $taskWriter.Write([uint32]$taskPngs[$taskIndex].Length); $taskWriter.Write([uint32]$taskOffset)
        $taskOffset += $taskPngs[$taskIndex].Length
    }
    foreach ($taskPng in $taskPngs) { $taskWriter.Write([byte[]]$taskPng) }
    [IO.File]::WriteAllBytes((Join-Path $taskDirectory 'app.ico'),$taskIco.ToArray())
} finally { $taskWriter.Dispose(); $taskIco.Dispose() }
