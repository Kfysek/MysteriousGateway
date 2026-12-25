Add-Type -AssemblyName System.Drawing
function New-GatewayArtwork([int]$size){
$base=[Drawing.Bitmap]::new(512,512)
$gr=[Drawing.Graphics]::FromImage($base)
$gr.SmoothingMode='AntiAlias'
$font=[Drawing.FontFamily]::new("Palatino Linotype")
$bg=[Drawing.Drawing2D.GraphicsPath]::new()
$bg.AddPolygon([Drawing.Point[]]@("65,20","447,20","504,78","504,434","447,492","65,492","8,434","8,78"))
$gr.FillPath([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(20,9,10)),$bg)
$glow=[Drawing.Drawing2D.PathGradientBrush]::new($bg)
$glow.CenterColor=[Drawing.Color]::FromArgb(11,99,87)
$glow.SurroundColors=[Drawing.Color[]]@([Drawing.Color]::FromArgb(4,17,21))
$gr.FillPath($glow,$bg)
$gold=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,20),[Drawing.Point]::new(0,492),[Drawing.Color]::FromArgb(255,230,151),[Drawing.Color]::FromArgb(169,89,29))
if($size -gt 20){$gr.DrawPath([Drawing.Pen]::new($gold,12),$bg)}
if($size -ge 40){
foreach($y in 85,427){
$gr.DrawLine([Drawing.Pen]::new($gold,5),92,$y,420,$y)
$gr.TranslateTransform(256,$y);$gr.RotateTransform(45)
$gr.FillRectangle($gold,-17,-17,34,34)
$gr.FillRectangle([Drawing.Brushes]::Turquoise,-8,-8,16,16);$gr.ResetTransform()
}}
$path=[Drawing.Drawing2D.GraphicsPath]::new()
$path.AddString("MG",$font,1,400,[Drawing.Point]::new(0,0),[Drawing.StringFormat]::GenericTypographic)
$r=$path.GetBounds()
$w=if($size -le 20){460}else{434}
$h=if($size -le 20){332}elseif($size -le 32){290}else{244}
$matrix=[Drawing.Drawing2D.Matrix]::new()
$matrix.Translate([single](256-$w/2),[single](256-$h/2))
$matrix.Scale([single]($w/$r.Width),[single]($h/$r.Height))
$matrix.Translate(-$r.X,-$r.Y);$path.Transform($matrix)
$ink=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,120),[Drawing.Point]::new(0,390),[Drawing.Color]::FromArgb(255,249,189),[Drawing.Color]::FromArgb(224,143,45))
if($size -ge 32){
$gr.TranslateTransform(0,8);$gr.DrawPath([Drawing.Pen]::new([Drawing.Color]::FromArgb(29,8,2),15),$path);$gr.ResetTransform()
$gr.DrawPath([Drawing.Pen]::new([Drawing.Color]::FromArgb(255,229,152),5),$path)
}
if($size -le 24){$gr.DrawPath([Drawing.Pen]::new([Drawing.Color]::FromArgb(255,222,127),9),$path)}
$gr.FillPath($ink,$path);$gr.Dispose();return $base
}
$bw=[IO.BinaryWriter]::new([IO.File]::Create("$PWD\Gateway.ico"))
$sizes=16,20,24,32,40,48,64,96,128,256
$bw.Write([uint16]0);$bw.Write([uint16]1);$bw.Write([uint16]$sizes.Count)
$pos=6+16*$sizes.Count;$parts=[Collections.ArrayList]::new()
foreach($n in $sizes){
$base=New-GatewayArtwork $n
$b=[Drawing.Bitmap]::new($n,$n);$g=[Drawing.Graphics]::FromImage($b);$g.InterpolationMode='HighQualityBicubic';$g.PixelOffsetMode='HighQuality';$g.DrawImage($base,0,0,$n,$n);$g.Dispose()
$m=[IO.MemoryStream]::new();$b.Save($m,[Drawing.Imaging.ImageFormat]::Png);$null=$parts.Add($m.ToArray())
if($n -le 32){$b.Save("$PWD\icon-$n.png",[Drawing.Imaging.ImageFormat]::Png)}
if($n -eq 128){$b.Save("$PWD\Gateway.png",[Drawing.Imaging.ImageFormat]::Png)}
$bw.Write([byte]($n%256));$bw.Write([byte]($n%256));$bw.Write([uint16]0);$bw.Write([uint16]1);$bw.Write([uint16]32);$bw.Write([int]$m.Length);$bw.Write([int]$pos);$pos+=$m.Length;$b.Dispose();$m.Dispose();$base.Dispose()
}
foreach($p in $parts){$bw.Write([byte[]]$p)};$bw.Dispose()


