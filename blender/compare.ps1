$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$dir=(Resolve-Path renders).Path
$ref=[Drawing.Image]::FromFile('D:\下载\桌宠图片_参考视频和需求说明\桌宠图片和参考视频\02_认可的底图.png')
$grid=[Drawing.Bitmap]::new(2232,2088)
$g=[Drawing.Graphics]::FromImage($grid)
$g.Clear([Drawing.Color]::FromArgb(232,235,241))
$cmp=[Drawing.Bitmap]::new(2232,696)
$c=[Drawing.Graphics]::FromImage($cmp)
$c.Clear($ref.GetPixel(20,20))
$c.DrawImage($ref,0,0,744,696)
foreach($i in 0..8){
 $p=[Drawing.Image]::FromFile("$dir/$i.png")
 $g.DrawImage($p,[int](744*($i%3)),[int](696*[math]::Floor($i/3)),744,696)
 if(!$i){
 $c.DrawImage($p,744,0,744,696)
 $c.DrawImage($cmp,[Drawing.Rectangle]::new(1488,0,744,696),0,0,744,696,[Drawing.GraphicsUnit]::Pixel)
 $cm=[Drawing.Imaging.ColorMatrix]::new()
 $cm.Matrix33=0.5
 $a=[Drawing.Imaging.ImageAttributes]::new()
 $a.SetColorMatrix($cm)
 $crop=$cmp.Clone([Drawing.Rectangle]::new(744,0,744,696),$cmp.PixelFormat)
 $c.DrawImage($crop,[Drawing.Rectangle]::new(1488,0,744,696),0,0,744,696,[Drawing.GraphicsUnit]::Pixel,$a)
 }
 $p.Dispose()
}
$grid.Save("$dir/nine_views.png")
$cmp.Save("$dir/front_compare.png")
$grid.GetThumbnailImage(960,898,$null,[intptr]::Zero).Save("$dir/check.png")
$cmp.GetThumbnailImage(960,299,$null,[intptr]::Zero).Save("$dir/compare.png")

