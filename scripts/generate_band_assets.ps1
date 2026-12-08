$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;
public static class BandAssets {
    static readonly Color Cyan=Color.FromArgb(0,223,233),Orange=Color.FromArgb(255,157,17);
    public static void Tracks(string dir) {
        Directory.CreateDirectory(dir);
        const float w=471,h=192,r=84,left=12,cy=96;
        for(int row=0;row<2;row++) {
            var points=new List<PointF>();
            // Landscape path, following the upper/lower capsule contour with a gap at each side.
            for(int i=0;i<=80;i++) {
                double a=(row==0?190+i:170-i)*Math.PI/180;
                points.Add(new PointF(left+r+(float)Math.Cos(a)*r,cy+(float)Math.Sin(a)*r));
            }
            points.Add(new PointF(w-left-r,row==0?cy-r:cy+r));
            for(int i=1;i<=80;i++) {
                double a=(row==0?270+i:90-i)*Math.PI/180;
                points.Add(new PointF(w-left-r+(float)Math.Cos(a)*r,cy+(float)Math.Sin(a)*r));
            }
            float length=0;for(int i=1;i<points.Count;i++)length+=Distance(points[i-1],points[i]);
            for(int n=0;n<=100;n++) {
                using(var bitmap=new Bitmap((int)w,(int)h,PixelFormat.Format32bppArgb))
                using(var g=Graphics.FromImage(bitmap))
                using(var dim=new Pen(row==0?Color.FromArgb(7,87,93):Color.FromArgb(112,64,13),15))
                using(var bright=new Pen(row==0?Cyan:Orange,15)) {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    dim.StartCap=dim.EndCap=bright.StartCap=bright.EndCap=LineCap.Round;
                    dim.LineJoin=bright.LineJoin=LineJoin.Round;
                    g.DrawLines(dim,points.ToArray());
                    float remaining=length*n/100;var active=new List<PointF>();active.Add(points[0]);
                    for(int i=1;i<points.Count&&remaining>0;i++){
                        float d=Distance(points[i-1],points[i]);
                        if(d<=remaining){active.Add(points[i]);remaining-=d;}
                        else{float t=remaining/d;active.Add(new PointF(points[i-1].X+(points[i].X-points[i-1].X)*t,points[i-1].Y+(points[i].Y-points[i-1].Y)*t));remaining=0;}
                    }
                    if(n>0&&active.Count>1)g.DrawLines(bright,active.ToArray());
                    bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    bitmap.Save(Path.Combine(dir,(row==0?"five":"week")+n+".png"),ImageFormat.Png);
                }
            }
        }
    }
    static float Distance(PointF a,PointF b){return (float)Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y));}
    public static int Glyph(string dir,string profile,char c,int size,int color) {
        using(var font=new Font("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var measure=new Bitmap(1,1))
        using(var mg=Graphics.FromImage(measure)) {
            var format=(StringFormat)StringFormat.GenericTypographic.Clone();
            format.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces;
            int width=(int)Math.Ceiling(mg.MeasureString(c.ToString(),font,1000,format).Width)+2;
            using(var image=new Bitmap(width,size+10,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(image))
            using(var brush=new SolidBrush(Color.FromArgb(color))) {
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(c.ToString(),font,brush,1,0,format);
                image.RotateFlip(RotateFlipType.Rotate90FlipNone);
                image.Save(Path.Combine(dir,profile+"-"+((int)c).ToString("x")+".png"),ImageFormat.Png);
            }
            format.Dispose();return width;
        }
    }
}
'@
$out=Join-Path $root 'wearable\vela\src\common\display'
[IO.Directory]::CreateDirectory($out)|Out-Null
[BandAssets]::Tracks($out)
$emptyImage=[Drawing.Bitmap]::new(1,1)
try { $emptyImage.Save((Join-Path $out 'empty.png'),[Drawing.Imaging.ImageFormat]::Png) } finally { $emptyImage.Dispose() }
$profiles=@(
 @{name='cyan';size=42;color=[int]0xFF00DFE9},
 @{name='orange';size=42;color=[int]0xFFFF9D11},
 @{name='white';size=20;color=[int]0xFFE9EDEF},
 @{name='grey';size=16;color=[int]0xFFAEB4B9},
 @{name='detail';size=32;color=[int]0xFFFFFFFF},
 @{name='compact';size=24;color=[int]0xFFFFFFFF})
$metrics=[ordered]@{}
foreach($p in $profiles) {
 $widths=[Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
 foreach($c in '0123456789.%/:—-* ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz?'.ToCharArray()) {
  $widths[[string]$c]=[BandAssets]::Glyph($out,$p.name,$c,$p.size,$p.color)
 }
 $metrics[$p.name]=[ordered]@{height=$p.size+10;widths=$widths}
}
$json=$metrics|ConvertTo-Json -Depth 5 -Compress
[IO.File]::WriteAllText((Join-Path $root 'wearable\vela\src\common\glyphs.js'),('module.exports = '+$json+';'),[Text.UTF8Encoding]::new($false))
Write-Output 'Generated native-orientation band display assets.'
