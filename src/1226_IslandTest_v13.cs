using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Immersion {
    internal partial class Main {
        internal async Task CheckIsland(string folder){
            tools.ToggleMusic();
            try{await tools.Island.EdgeTest(folder);}
            finally{tools.ToggleMusic();}
        }
    }
    internal sealed partial class MusicPill {
        internal async Task EdgeTest(string folder){
            var paused=new Track{Title="A",Source="cloudmusic.exe",Playing=false};
            foreach(var source in new[]{"QQMusic","KuGou","Spotify","msedge","chrome","firefox","VLC","AudioApp"}){
                var fallback=NowPlaying.UseFallback(paused,source);
                if(!fallback.Playing || fallback.Source!=source || !fallback.SourceOnly)throw new Exception("source "+source);
                if(NowPlaying.UseFallback(fallback,"another")!=fallback)throw new Exception("metadata priority");
            }
            AttachEdge();
            var song=new Track{Source="Spotify",Playing=true,Title="海边电台",Artist="沉浸",Position=75000,Duration=195000,
                Timed=true,Rate=0,Cover=new Scene{Id=3}.Load(520)};
            SetTrack(song);UpdateLayout();
            Follow(120,5,1,false);
            if(raised || position.Y!=Lip-HostHeight)throw new Exception("edge triggered far away");
            var image=new Scene{Id=2}.Load(780);
            var canvas=new DrawingVisual();
            var stage=(FrameworkElement)Content;
            var hidden=SnapshotStage(stage);
            var pixels=new byte[426*4*(int)HostHeight];
            hidden.CopyPixels(pixels,426*4,0);
            if(pixels[213*4+3]==0)throw new Exception("top edge missing");
            for(int i=426*4*(int)Lip+3;i<pixels.Length;i+=4)
                if(pixels[i]>0)throw new Exception("hidden glass extends below top lip");
            Follow(62,21,100,false);
            await Task.Delay(130);
            if(!raised || position.Y<=Lip-HostHeight || position.Y>targetY)throw new Exception("edge reveal");
            await Task.Delay(340);
            for(int ms=200;ms<=3000;ms+=40)Follow(120,54,ms,false);
            if(!raised || Math.Abs(position.Y-targetY)>1)throw new Exception("hover over title");
            var shown=SnapshotStage(stage);
            Follow(320,180,3980,false);
            if(!raised)throw new Exception("hid early");
            Follow(320,180,4050,false);
            if(raised)throw new Exception("did not hide");
            await Task.Delay(165);
            double before=position.Y;
            Follow(0,3,4100,false);
            if(!raised || Math.Abs(position.Y-before)>2)throw new Exception("reversal jump");
            await Task.Delay(410);
            Follow(330,140,5200,false);await Task.Delay(470);
            if(raised || Math.Abs(position.Y+HostHeight-Lip)>1)throw new Exception("lip size");
            Announce();if(!raised)throw new Exception("source announcement");
            Follow(310,130,elapsed.ElapsedMilliseconds+2700,false);
            if(raised)throw new Exception("announcement stayed open");
            using(var dc=canvas.RenderOpen()){
                for(int i=0;i<2;i++){
                    int y=i*206;
                    dc.PushClip(new RectangleGeometry(new Rect(0,y,660,202)));
                    dc.DrawImage(image,new Rect(-60,y-166,780,439));
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(110,7,13,34)),null,new Rect(0,y,660,202));
                    var text=new FormattedText(i==0?"01    收起":"02    靠近后展开",System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                        FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),15,Brushes.White,1.0);
                    dc.DrawText(text,new Point(26,y+151));
                    dc.DrawImage(i==0?hidden:shown,new Rect(117,y,426,HostHeight));
                    dc.Pop();
                }
            }
            var bitmap=new RenderTargetBitmap(660,408,96,96,PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(Path.Combine(folder,"1226_Island_v13.png")))png.Save(file);
            File.WriteAllText(Path.Combine(folder,"1226_EdgeTest_v13.txt"),"PASS: sources, lip, reveal, hold, leave delay, reverse, hide, announce");
        }
        static RenderTargetBitmap SnapshotStage(FrameworkElement stage){
            stage.UpdateLayout();
            var image=new RenderTargetBitmap(426,(int)HostHeight,96,96,PixelFormats.Pbgra32);
            image.Render(stage);return image;
        }
    }
}