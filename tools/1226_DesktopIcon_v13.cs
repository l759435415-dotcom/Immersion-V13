// Rebuild the desktop artwork without external image tools.
using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class DesktopIcon {
    static Color C(string c){return (Color)ColorConverter.ConvertFromString("#"+c);}
    static LinearGradientBrush Linear(double degrees,params string[] colors){
        var b=new LinearGradientBrush(Colors.Transparent,Colors.Transparent,degrees);
        b.GradientStops.Clear();
        for(int i=0;i<colors.Length;i++)b.GradientStops.Add(new GradientStop(C(colors[i]),(double)i/(colors.Length-1)));
        return b;
    }
    static Pen Stroke(Brush ink,double width){
        return new Pen(ink,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
    }
    static DrawingVisual Artwork(bool small){
        var visual=new DrawingVisual();
        using(var d=visual.RenderOpen()){
            // Open outline and a separate curling wave, with no background tile.
            var mountain=Geometry.Parse("M22 189 L109 48 C120 29 136 29 147 48 L231 183 Q251 216 211 216 L77 216");
            var wave=Geometry.Parse("M42 158 C79 130 101 138 128 152 C159 169 185 173 211 153");
            double weight=small?35:31;
            var form=Geometry.Combine(mountain.GetWidenedPathGeometry(Stroke(Brushes.Black,weight)),
                wave.GetWidenedPathGeometry(Stroke(Brushes.Black,weight-2)),GeometryCombineMode.Union,null);
            if(!small){
                d.PushTransform(new TranslateTransform(0,3));
                d.DrawGeometry(new SolidColorBrush(C("4B2E2875")),null,form);
                d.Pop();
            }
            var rainbow=Linear(32,"03DFCC","09C7FF","3969FA","8B3BFF","F259B3");
            d.DrawGeometry(rainbow,null,form);
            if(!small){
                d.PushClip(form);
                // Narrow light edge only on the upper side of the ribbon.
                d.PushTransform(new TranslateTransform(0,2));
                d.DrawGeometry(null,new Pen(Linear(80,"91FFFFFF","2508F8FF","45FFF3FD"),2),form);
                d.Pop();
                d.Pop();
            }
        }
        return visual;
    }
    static byte[] Render(int size){
        var image=new RenderTargetBitmap(size*4,size*4,96.0*size/64,96.0*size/64,PixelFormats.Pbgra32);
        image.Render(Artwork(size<=32));
        var big=new byte[size*size*64];image.CopyPixels(big,size*16,0);
        var pixels=new byte[size*size*4];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            int p=(y*size+x)*4;
            for(int i=3;i>=0;i--){
                int sum=0;
                for(int dy=0;dy<4;dy++)for(int dx=0;dx<4;dx++)
                    sum+=big[((4*y+dy)*size*4+4*x+dx)*4+i];
                int a=i==3?255:pixels[p+3];
                pixels[p+i]=(byte)(a==0?0:Math.Min(255,(sum*255+a*8)/(a*16)));
            }
        }
        using(var buffer=new MemoryStream()){
            if(size==256){
                var frame=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(frame));png.Save(buffer);
            }else{
                var writer=new BinaryWriter(buffer);
                writer.Write(40);writer.Write(size);writer.Write(size*2);
                writer.Write((short)1);writer.Write((short)32);writer.Write(0);writer.Write(pixels.Length);
                writer.Write(new byte[16]);
                for(int y=size-1;y>=0;y--)writer.Write(pixels,y*size*4,size*4);
                var mask=new byte[((size+31)/32)*4*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                    if(pixels[((size-1-y)*size+x)*4+3]==0)mask[y*((size+31)/32)*4+x/8]|=(byte)(128>>(x%8));
                writer.Write(mask);
            }
            return buffer.ToArray();
        }
    }
    [STAThread] static void Main(string[] args){
        var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
        var images=Array.ConvertAll(sizes,Render);
        using(var file=new BinaryWriter(File.Create(args[0]+".ico"))){
            file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                file.Write((byte)sizes[i]);file.Write((byte)sizes[i]);file.Write((short)0);
                file.Write((short)1);file.Write((short)32);
                file.Write(images[i].Length);file.Write(offset);offset+=images[i].Length;
            }
            foreach(var image in images)file.Write(image);
        }
        File.WriteAllBytes(args[0]+".png",images[images.Length-1]);
    }
}

