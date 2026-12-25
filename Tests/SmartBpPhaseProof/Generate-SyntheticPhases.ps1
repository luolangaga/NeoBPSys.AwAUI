Add-Type -AssemblyName System.Drawing
$dest=$args[0]
New-Item -ItemType Directory -Force $dest|Out-Null
function Make($name,$phase,$side,$top,$labels,$ids,$labelY=815) {
 $bitmap=[System.Drawing.Bitmap]::new(1660,934)
 $g=[System.Drawing.Graphics]::FromImage($bitmap)
 $g.Clear([System.Drawing.Color]::White)
 $g.TextRenderingHint=[System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
 $font=[System.Drawing.Font]::new('Microsoft YaHei UI',40,[System.Drawing.FontStyle]::Regular,[System.Drawing.GraphicsUnit]::Pixel)
 $idFont=[System.Drawing.Font]::new('Segoe UI',30,[System.Drawing.FontStyle]::Regular,[System.Drawing.GraphicsUnit]::Pixel)
 $format=[System.Drawing.StringFormat]::new();$format.Alignment=[System.Drawing.StringAlignment]::Center
 function Put($text,$center,$y,$f=$font){if(![string]::IsNullOrEmpty($text)){$g.DrawString($text,$f,[System.Drawing.Brushes]::Black,[System.Drawing.PointF]::new([float]$center,[float]$y),$format)}}
 $cx=if($side -eq 'right'){1245}else{390};Put $phase $cx 210;Put $top 830 66
 foreach($box in $labels){Put $box[1] $box[0] $labelY}
 foreach($box in $ids){Put $box[1] $box[0] ($labelY+55) $idFont}
 $bitmap.Save((Join-Path $dest ($name+'.png')),[System.Drawing.Imaging.ImageFormat]::Png)
 $format.Dispose();$font.Dispose();$idFont.Dispose();$g.Dispose();$bitmap.Dispose()
}
Make 'ban-hun' '禁用监管者' 'left' '' @(@(321,'红蝶'),@(483,'杰克')) @() 420
Make 'pick-sur' '选择求生者' 'left' '' @(@(132,'记者'),@(312,'画家'),@(492,'魔术师'),@(670,'调香师')) @(@(132,'Alpha'),@(312,'Bravo'),@(492,'Charlie'),@(670,'Delta')) 750
Make 'pick-sur-partial' '选择求生者' 'left' '' (,@(492,'魔术师')) @() 750
Make 'pick-hun' '选择监管者' 'right' '' (,@(1260,'红夫人')) (,@(1260,'Hunter')) 750
Make 'distribution' '求生者选择角色中' 'left' '' @(@(132,'记者'),@(312,'画家'),@(492,'魔术师'),@(670,'调香师')) @(@(132,'Bravo'),@(312,'Alpha'),@(492,'Charlie'),@(670,'Delta')) 750
Make 'talent-sur' '选择天赋中' 'left' '求生者天赋特质调整' @(@(132,'记者'),@(312,'画家'),@(492,'魔术师'),@(670,'调香师')) @(@(132,'Alpha'),@(312,'Bravo'),@(492,'Charlie'),@(670,'Delta')) 750
Make 'talent-hun' '选择天赋中' 'right' '监管者天赋特质调整' (,@(1260,'红夫人')) (,@(1260,'Hunter')) 750
Make 'rules' '屏蔽求生者' 'right' '查看禁选顺序' (,@(934,'记者')) @() 400
Make 'post' '' 'right' '对局中' (,@(934,'记者')) @() 400
Make 'map' '' 'left' '地图选择' (,@(934,'记者')) @() 400
Make 'swap' '' 'left' '阵营互换' (,@(934,'记者')) @() 400
Make 'waiting' '等待中' 'right' '' (,@(934,'记者')) @() 400

Make 'ban-hun-original-labels' '屏蔽监管者' 'left' '' @(@(321,'梦之女巫'),@(483,'女王蜂')) @() 420

Make 'ban-hun-confirmable' '禁用监管者' 'left' '' @(@(321,'梦之女巫'),@(483,'红夫人')) @() 420

Make 'ban-hun-distinct' '禁用监管者' 'left' '' @(@(321,'小丑'),@(483,'红夫人')) @() 420

Make 'ban-hun-reversed' '禁用监管者' 'left' '' @(@(321,'红夫人'),@(483,'梦之女巫')) @() 420
