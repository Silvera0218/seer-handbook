function Save-WpfClientImage([Windows.Window]$Window,[string]$Path,[Windows.Window]$Overlay) {
    $Window.UpdateLayout()
    $content=$Window.Content
    $margin=$content.Margin
    $width=[int][Math]::Ceiling($content.ActualWidth+$margin.Left+$margin.Right)
    $height=[int][Math]::Ceiling($content.ActualHeight+$margin.Top+$margin.Bottom)
    $rect=[Windows.Rect]::new($margin.Left,$margin.Top,$content.ActualWidth,$content.ActualHeight)
    $frame=[Windows.Media.DrawingVisual]::new()
    $drawing=$frame.RenderOpen()
    try {
        $background=if($Window.Background){$Window.Background}else{[Windows.SystemColors]::WindowBrush}
        $drawing.DrawRectangle($background,$null,[Windows.Rect]::new(0,0,$width,$height))
        $brush=[Windows.Media.VisualBrush]::new($content)
        $brush.ViewboxUnits='Absolute';$brush.Viewbox=$rect
        $drawing.DrawRectangle($brush,$null,$rect)
        if ($Overlay) {
            $Overlay.UpdateLayout()
            $front=$Overlay.Content
            $size=[Windows.Size]::new($front.ActualWidth,$front.ActualHeight)
            $origin=[Windows.Point]::new(0,0)
            $location=$content.PointFromScreen($front.PointToScreen($origin))
            $layer=[Windows.Media.VisualBrush]::new($front)
            $layer.ViewboxUnits='Absolute';$layer.Viewbox=[Windows.Rect]::new($origin,$size)
            $drawing.DrawRectangle($layer,$null,[Windows.Rect]::new($location,$size))
        }
    } finally {$drawing.Close()}
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($frame)
    $rgb=[Windows.Media.Imaging.FormatConvertedBitmap]::new($bitmap,[Windows.Media.PixelFormats]::Bgr24,$null,0)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rgb))
    $file=[IO.File]::Create($Path)
    try {$png.Save($file)} finally {$file.Dispose()}
}
