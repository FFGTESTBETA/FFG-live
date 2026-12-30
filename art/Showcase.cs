using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Offline illustration for the project page. The left panel holds each
// source frame, the right reads the three intermediate images from D3D11.
// Windows GDI+ handles LZW and palette encoding on individual frames.
static class Showcase
{
    const int W=360, H=200;
    static readonly byte[] bg = new byte[W*H*4];

    static void Background()
    {
        using (var map = new Bitmap(W,H))
        using (var g = Graphics.FromImage(map))
        using (var ink = new SolidBrush(Color.FromArgb(25,27,64)))
        using (var block = new SolidBrush(Color.FromArgb(48,46,87)))
        using (var line = new SolidBrush(Color.FromArgb(182,245,89)))
        using (var sun = new SolidBrush(Color.FromArgb(255,230,167)))
        {
            for (int i=0;i<24;i++)
            {
                ink.Color=Color.FromArgb(45+9*i,39+4*i,106+2*i);
                g.FillRectangle(ink,0,i*7,W,7);
            }
            g.FillEllipse(sun,230,27,92,92);
            var rng = new Random(98);
            for (int i=0;i<W;i+=12)
            {
                int y=rng.Next(66,111);
                g.FillRectangle(block,i,y,12,H-y);
            }
            ink.Color=Color.FromArgb(24,25,48);
            for (int i=0;i<W;i+=24)
            {
                int y=rng.Next(80,140);
                g.FillRectangle(ink,i,y,24,H-y);
                for (int j=y+5;j<144;j+=8)
                    if(rng.Next(3)>0)g.FillRectangle(Brushes.LightSteelBlue,i+5,j,9,2);
            }
            ink.Color=Color.FromArgb(11,14,25);
            g.FillRectangle(ink,0,147,W,53);
            g.FillRectangle(line,0,147,W,3);
            for (int i=0;i<W;i+=60) g.FillRectangle(Brushes.White,i+4,174,28,3);
            var r=map.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(r.Scan0,bg,0,bg.Length);
            map.UnlockBits(r);
        }
    }

    static byte[] Source(int n)
    {
        byte[] data = new byte[bg.Length];
        for (int y=0;y<H;y++)
        {
            int row=y*W*4, offset=n*(y<147?12:24)%W*4;
            Buffer.BlockCopy(bg,row+offset,data,row,W*4-offset);
            Buffer.BlockCopy(bg,row,data,row+W*4-offset,offset);
        }
        return data;
    }

    static void Plot(Bitmap dest, int x, byte[] pixels)
    {
        var info=dest.LockBits(new Rectangle(x,67,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        for(int y=0;y<H;y++) Marshal.Copy(pixels,y*W*4,info.Scan0+y*info.Stride,W*4);
        dest.UnlockBits(info);
    }

    // Preserve flat colours instead of applying the default web palette.
    static readonly System.Collections.Generic.Dictionary<int,byte> colors =
        new System.Collections.Generic.Dictionary<int,byte>();
    static readonly Color[] entries = new Color[256];
    static int used;
    static Bitmap Quantize(Bitmap source)
    {
        int w=source.Width, h=source.Height;
        var pixels=new int[w*h];
        var bytes=new byte[w*h];
        var rect=new Rectangle(0,0,w,h);
        var map=source.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        Marshal.Copy(map.Scan0,pixels,0,pixels.Length);
        source.UnlockBits(map);
        // Reserve exact entries for the skyline before text antialiasing.
        for(int pass=0;pass<2;pass++)
        for(int i=pass==0?67*w:0; i<(pass==0?267*w:w*h); i++)
        {
            int rgb=pixels[i];
            byte index;
            if(!colors.TryGetValue(rgb,out index))
            {
                Color c=Color.FromArgb(rgb);
                if(used<256){index=(byte)used;entries[used++]=c;}
                else
                {
                    int best=int.MaxValue;
                    for(int j=0;j<used;j++){
                        int r=c.R-entries[j].R,g=c.G-entries[j].G,b=c.B-entries[j].B;
                        int d=r*r+g*g+b*b;
                        if(d<best){best=d;index=(byte)j;}
                    }
                }
                colors.Add(rgb,index);
            }
            bytes[i]=index;
        }
        var result=new Bitmap(w,h,PixelFormat.Format8bppIndexed);
        var palette=result.Palette;
        Array.Copy(entries,palette.Entries,used);
        result.Palette=palette;
        map=result.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format8bppIndexed);
        Marshal.Copy(bytes,0,map.Scan0,bytes.Length);
        result.UnlockBits(map);
        return result;
    }

    static void Frame(BinaryWriter writer, Bitmap bitmap, bool first)
    {
        byte[] bytes;
        using (var stream=new MemoryStream())
        {
            using(var indexed=Quantize(bitmap)) indexed.Save(stream,ImageFormat.Gif);
            bytes=stream.ToArray();
        }
        int packed=bytes[10], palette=3*(2<<(packed&7));
        if((packed&128)==0)throw new InvalidDataException("Global palette expected.");
        int pos=13+palette;
        while(bytes[pos]==33)
        {
            pos+=2;
            while(bytes[pos]!=0)pos+=1+bytes[pos];
            pos++;
        }
        if(bytes[pos]!=44 || (bytes[pos+9]&128)!=0) throw new InvalidDataException("Expected one GIF image.");
        if(first)
        {
            writer.Write(Encoding.ASCII.GetBytes("GIF89a"));
            writer.Write(bytes,6,7+palette);
            writer.Write(new byte[]{33,255,11});
            writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
            writer.Write(new byte[]{3,1,0,0,0});
        }
        writer.Write(new byte[]{33,249,4,4,2,0,0,0});
        writer.Write(bytes,pos,9);
        writer.Write((byte)(128|(packed&7)|(bytes[pos+9]&64)));
        writer.Write(bytes,13,palette);
        writer.Write(bytes,pos+10,bytes.Length-pos-11);
    }

    [STAThread] static void Main()
    {
        Background();
        using(var surface=new Form())
        using(var renderer=new GraphicsEngine())
        using(var wide=new Bitmap(768,312))
        using(var title=new Font("Segoe UI",18,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var small=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var lime=new SolidBrush(Color.FromArgb(185,248,99)))
        using(var writer=new BinaryWriter(new FileStream("dist/compare.gif",FileMode.Create,FileAccess.Write)))
        {
            renderer.Init(surface.Handle,W,H);
            using(var g=Graphics.FromImage(wide))
            {
                g.Clear(Color.FromArgb(14,18,24));
                g.DrawString("SOURCE    /    12.5 FPS",title,Brushes.White,15,20);
                g.DrawString("FFG LIVE    /    4×",title,lime,391,20);
                g.DrawString("Synthetic scene    •    Offline render    •    Same playback speed on both sides",small,Brushes.LightSteelBlue,14,279);
            }
            byte[] previous=Source(0);
            renderer.Synthetic(previous,true);
            for (int n=1;n<=30;n++)
            {
                byte[] current=Source(n);
                renderer.Synthetic(current,false);
                Plot(wide,16,previous);
                for (int k=0;k<4;k++)
                {
                    Plot(wide,392,renderer.ReadSynthetic(k*.25f));
                    Frame(writer,wide,n==1 && k==0);
                }
                previous=current;
            }
            writer.Write((byte)59);
        }
    }
}
