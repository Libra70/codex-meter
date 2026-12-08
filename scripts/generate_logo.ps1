$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;

public static class MeterLogo {
    static byte[] Png(int size) {
        using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bitmap))
        using (var tile = new GraphicsPath())
        using (var top = new GraphicsPath())
        using (var bottom = new GraphicsPath())
        using (var bg = new SolidBrush(Color.FromArgb(6, 12, 25)))
        using (var cyan = new Pen(Color.FromArgb(0, 223, 233), 4.5f))
        using (var orange = new Pen(Color.FromArgb(255, 157, 17), 4.5f))
        using (var stream = new MemoryStream()) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 48f, size / 48f);
            tile.AddArc(1,1,18,18,180,90); tile.AddLine(10,1,38,1);
            tile.AddArc(29,1,18,18,270,90); tile.AddLine(47,10,47,38);
            tile.AddArc(29,29,18,18,0,90); tile.AddLine(38,47,10,47);
            tile.AddArc(1,29,18,18,90,90); tile.CloseFigure();
            g.FillPath(bg,tile);
            top.AddBezier(6,20,7,15,12,12,19,12); top.AddLine(19,12,29,12); top.AddBezier(29,12,36,12,41,15,42,20);
            bottom.AddBezier(6,28,7,33,12,36,19,36); bottom.AddLine(19,36,29,36); bottom.AddBezier(29,36,36,36,41,33,42,28);
            cyan.StartCap = cyan.EndCap = orange.StartCap = orange.EndCap = LineCap.Round;
            cyan.LineJoin = orange.LineJoin = LineJoin.Round;
            g.DrawPath(cyan,top); g.DrawPath(orange,bottom);
            bitmap.Save(stream,ImageFormat.Png); return stream.ToArray();
        }
    }
    public static void Create(string pngPath, string icoPath) {
        File.WriteAllBytes(pngPath,Png(192));
        int[] sizes = {16,24,32,48,64,128,256};
        var images = new List<byte[]>();
        foreach (int size in sizes) images.Add(Png(size));
        using (var output = new BinaryWriter(File.Create(icoPath))) {
            output.Write((ushort)0); output.Write((ushort)1); output.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++) {
                byte dim = (byte)(sizes[i] == 256 ? 0 : sizes[i]);
                output.Write(dim); output.Write(dim); output.Write((byte)0); output.Write((byte)0);
                output.Write((ushort)1); output.Write((ushort)32); output.Write(images[i].Length); output.Write(offset);
                offset += images[i].Length;
            }
            foreach (var bytes in images) output.Write(bytes);
        }
    }
}
'@
$assets = Join-Path $root 'src\Quota.Desktop\Assets'
New-Item -ItemType Directory -Path $assets -Force | Out-Null
[MeterLogo]::Create((Join-Path $root 'wearable\vela\src\common\icon.png'), (Join-Path $assets 'CodexMeter.ico'))
Write-Output 'Created consistent app, tray and band icons.'
