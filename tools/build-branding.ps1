#Requires -Version 7
param([switch]$IconsOnly)
# Export vector artwork measured in the supplied 1254 × 1254 reference's coordinate system.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase,PresentationFramework
$dir=Join-Path (Split-Path $PSScriptRoot) 'src\UTA\Assets\Branding'
[void][IO.Directory]::CreateDirectory($dir)
$mint='#65F6BF'
$teal='#29B493'
$navy='#050B19'
$light='M406.1 322 C486 383.1 556 384.2 624 328 C670 290 711 235 741.6 183.3 C752 287 733 377 675.3 449.4 Q656 464 642.7 481.6 L642.7 382.3 Q675 383 699.3 410.2 C697.5 367.6 668 332.8 626.3 330.8 L626.3 465.8 C606.2 455.7 579.6 472.3 567.4 498 C558.2 518.2 561.9 541.2 580.7 548.4 C501.5 596 445.5 656 403.4 730 C375 598 401.1 513.3 477.8 437.3 Z'
$deep='M642.65 481 Q656 463 675.3 449 C752.8 388.8 816.8 347.8 873.5 243.7 C895.4 371 877.3 468.8 799.1 537.8 L866 646.9 C782.5 581.2 701.7 590.1 626.6 662 C594.5 693.1 565.5 732.6 542.3 775.9 C534.4 685.2 551.7 612.8 590.1 549.6 C615.5 549.6 645.2 516.1 642.65 481 Z'
$word='M459.2 890.2 H476.8 V930 C476.8 944 482.9 949.5 495.4 949.5 C508.5 949.5 514.2 943.8 514.2 930 V890.2 H531.9 V930 C531.9 952.9 519 962.8 495.4 962.8 C472.1 962.8 459.2 953 459.2 930 Z M598.2 890.2 H666.8 V902.7 H641.5 V961.8 H623.8 V902.7 H598.2 Z M717.9 961.8 L751.7 890.2 H770.9 L804.1 961.8 H784.8 L777.9 945 H744.2 L736.9 961.8 Z M749.1 933.2 H773 L761.3 905.3 Z'
$culture=[Globalization.CultureInfo]::InvariantCulture
$type=[Windows.Media.Typeface]::new('Segoe UI')
$slogan=[Windows.Media.FormattedText]::new('Every moment has a rhythm.',$culture,[Windows.FlowDirection]::LeftToRight,$type,44,[Windows.Media.Brushes]::White,1.0)
$geo=$slogan.BuildGeometry([Windows.Point]::new(0,0))
$geo.Transform=[Windows.Media.MatrixTransform]::new(617/$geo.Bounds.Width,0,0,39/$geo.Bounds.Height,318.5-$geo.Bounds.X*617/$geo.Bounds.Width,1025-$geo.Bounds.Y*39/$geo.Bounds.Height)
$tag=$geo.GetOutlinedPathGeometry().ToString($culture) -replace '^F[01]\s*',''
$paths=@(@($teal,$deep),@($mint,$light),@('#FFFFFF',$word),@($mint,$tag))
function Write-UtaAsset([string]$name,[int]$size,[int]$side,[int]$originX,[int]$originY,[int]$count,[bool]$dark=$false,[bool]$svg=$true) {
    $art=[Windows.Media.DrawingVisual]::new()
    $dc=$art.RenderOpen()
    $k=$size/$side
    $dc.PushTransform([Windows.Media.MatrixTransform]::new($k,0,0,$k,-$originX*$k,-$originY*$k))
    $xml="<svg xmlns='http://www.w3.org/2000/svg' viewBox='$originX $originY $side $side'><title>UTA</title>"
    if($dark){
        $dc.DrawRectangle([Windows.Media.BrushConverter]::new().ConvertFromString($navy),$null,[Windows.Rect]::new(0,0,$side,$side))
        $xml+="<rect width='$side' height='$side' fill='$navy'/>"
    }
    for($i=0;$i -lt $count;$i++){
        $color,$d=$paths[$i]
        $dc.DrawGeometry([Windows.Media.BrushConverter]::new().ConvertFromString($color),$null,[Windows.Media.Geometry]::Parse($d))
        $xml+="<path fill='$color' fill-rule='evenodd' d='$d'/>"
    }
    $dc.Pop()
    $dc.Close()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($art)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $mem=[IO.MemoryStream]::new()
    $encoder.Save($mem)
    $data=$mem.ToArray()
    $mem.Dispose()
    if ($svg) {
        [IO.File]::WriteAllText("$dir\$name.svg",$xml+'</svg>')
        [IO.File]::WriteAllBytes("$dir\$name.png",$data)
    } else { return ,$data }
}
if(!$IconsOnly){
Write-UtaAsset 'UTA-Symbol' 2048 600 337 180 2
Write-UtaAsset 'UTA-Full' 2400 1254 0 0 4
Write-UtaAsset 'UTA-Dark' 2400 1254 0 0 4 $true
Write-UtaAsset 'UTA-Mark' 256 600 337 180 2
}

# Application identity is independent of the user's in-app color preference.
$paths=@(@('#FFFFFF',$deep),@('#F43F5E',$light))
Write-UtaAsset 'UTA-Genesis' 256 600 337 180 2
$sizes=16,24,32,48,64,128,256
$ms=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($ms)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
$images=[Collections.Generic.List[byte[]]]::new()
foreach ($s in $sizes) {
    $data=Write-UtaAsset '' $s 600 337 180 2 $false $false
    $images.Add($data)
    $writer.Write([byte]($s%256));$writer.Write([byte]($s%256))
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32)
    $writer.Write([int]$data.Length);$writer.Write([int]$offset)
    $offset+=$data.Length
}
foreach ($image in $images){$writer.Write($image)}
$writer.Flush()
[IO.File]::WriteAllBytes("$dir\UTA.ico",$ms.ToArray())
$writer.Dispose()
