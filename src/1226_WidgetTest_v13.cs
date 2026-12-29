using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Immersion {
    internal partial class Main {
        void WidgetTests(string folder){
            if(tools.Clock.Topmost || !tools.Island.Topmost || tools.Dock.Topmost)
                throw new Exception("Clock and Dock must stay behind apps, with the island above them");
            var lines=TimedLines.Parse("[offset:+100]\n[00:01.23][00:03.120]A\n[00:02.000]B\n[00:04.00]");
            if(lines.At(1130)!="A" || lines.At(1129)!="" || lines.At(2500)!="B" || lines.At(3020)!="A" ||
               lines.At(3900)!="" || lines.At(2200)!="B")throw new Exception("LRC timing");
            string path=Path.Combine(folder,"Lyrics");Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path,"海边电台.lrc"),"[00:00.00]A\n[00:12.34]当前同步歌词示例");
            var music=tools.Island;
            var example=new Track{Source="cloudmusic",Title="海边电台",Artist="沉浸",Timed=true,
                Duration=195000,Position=75000,Rate=0,Playing=true,Cover=lib.Items[2].Load(520)};
            music.SetTrack(example);
            if(music.Caption!="当前同步歌词示例")throw new Exception("LRC mapping");
            tools.Clock.Update(new DateTime(2026,12,26,10,08,32));
            tools.Clock.UpdateLayout();music.UpdateLayout();
            var previewFrame=new RenderTargetBitmap(720,456,96,96,PixelFormats.Pbgra32);
            var draw=new DrawingVisual();
            using(var dc=draw.RenderOpen()){
                dc.DrawImage(lib.Items[1].Load(900),new Rect(-45,0,810,456));
                dc.DrawRectangle(UI.B("#4006172B"),null,new Rect(0,0,720,456));
                dc.DrawRectangle(new VisualBrush(music.Surface){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(18,18,390,78)},null,new Rect(165,62,390,78));
                dc.DrawRectangle(new VisualBrush(tools.Clock.Surface){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(18,18,400,190)},null,new Rect(160,184,400,190));
            }
            previewFrame.Render(draw);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(previewFrame));
            using(var file=File.Create(Path.Combine(folder,"1226_Widgets_v13.png")))encoder.Save(file);
            example.Position=200;music.RenderProgress();
            if(music.Caption!="A")throw new Exception("seek");
            music.SetTrack(new Track{Source="cloudmusic",Title="B",Line="Live"});
            if(music.Caption!="Live")throw new Exception("stale lyrics");
            music.SetTrack(null);music.UpdateLayout();
            if(music.Surface.ActualWidth!=156)throw new Exception("idle");
        }
        internal async Task CarouselTest(string folder){
            bool savedFx=lib.Effects;
            lib.Effects=false;index=0;Go(0);UpdateLayout();
            if(preview.Children.Count!=1)throw new Exception("Disabled effects created an overlay");
            var image=preview.Children[0];
            preview.SetEffects(true);UpdateLayout();await Task.Delay(80);
            var live=(Fireflies)preview.Children[1];
            if(!live.Animating || !live.IsVisible)throw new Exception("Live effects did not start");
            for(int i=0;i<5;i++){
                preview.SetEffects(false);
                if(live.Animating || live.IsVisible)throw new Exception("Live effects did not stop");
                preview.SetEffects(true);
                if(!live.Animating || preview.Children.Count!=2 || preview.Children[0]!=image ||
                    preview.Children[1]!=live)throw new Exception("Live effects replaced the image or layer");
            }
            preview.Play(false);preview.SetEffects(false);preview.SetEffects(true);
            if(live.Animating)throw new Exception("Live effects ignored pause");
            preview.Play(true);preview.SetEffects(false);
            if(live.Animating || live.IsVisible)throw new Exception("Effects still visible");
            File.WriteAllText(Path.Combine(folder,"1226_LiveStars_v13.txt"),"PASS: immediate on/off, reuse image and stars, pause and resume");
            lib.Effects=true;Go(0);UpdateLayout();await Task.Delay(120);
            var lights=(Fireflies)preview.Children[1];
            if(!lights.Animating || VisualTreeHelper.GetChildrenCount(lights)!=89)
                throw new Exception("Expected 88 stars and one meteor");
            preview.Play(false);
            if(lights.Animating)throw new Exception("Effects active during pause");
            preview.Play(true);
            if(!lights.Animating)throw new Exception("Effects failed to resume");
            Go(ToolsPage);
            if(lights.Animating)throw new Exception("Effects active after leaving home");
            lib.Effects=savedFx;
            Go(0);Move(-1);UpdateLayout();
            if(preview.ActualHeight<530 || cycle.Interval.TotalMilliseconds!=5000)throw new Exception("home size/interval");
            var log=new System.Collections.Generic.List<string>();
            var time=System.Diagnostics.Stopwatch.StartNew();
            int previous=index;
            while(log.Count<2 && time.ElapsedMilliseconds<12500){
                await Task.Delay(15);
                if(previous==index)continue;
                if(index!=(previous+1)%12)throw new Exception("rotation order");
                previous=index;
                log.Add(time.ElapsedMilliseconds+","+index);
            }
            if(log.Count<2 || time.ElapsedMilliseconds<9700)throw new Exception("rotation");
            paused=true;await Task.Delay(5300);
            if(index!=previous)throw new Exception("pause");
            Go(ToolsPage);await Task.Delay(610);if(cycle.IsEnabled || index!=previous)throw new Exception("page leave");
            Go(0);if(!cycle.IsEnabled || paused)throw new Exception("return to home");Go(ToolsPage);
            File.WriteAllLines(Path.Combine(folder,"1226_cycle_v13.csv"),log);
        }
    }
}
