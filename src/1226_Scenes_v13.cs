using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Immersion {
    internal class Scene {
        internal WorkshopItem Origin;
        public int Id;
        public string FileName, Title, Category;
        public bool Video, Starred;
        BitmapSource thumb;
        Task<BitmapSource> loadingThumb;
        static readonly System.Threading.SemaphoreSlim decoders=new System.Threading.SemaphoreSlim(2);
        BitmapSource showcase;
        WeakReference<BitmapSource> fullImage;
        internal BitmapSource QuickView(){
            lock(this){
                if(showcase==null)showcase=Load(1440);
                return showcase;
            }
        }
        internal void ReleasePreview(bool releaseThumbnail=true){
            System.Threading.Interlocked.Exchange(ref showcase,null);
            if(releaseThumbnail){thumb=null;loadingThumb=null;}
        }
        // UI-thread cache. Only the decode runs on a worker. Re-entering a tab shares the same job.
        internal BitmapSource Thumbnail {get{return thumb;}}
        internal Task<BitmapSource> LoadThumbnail(System.Threading.CancellationToken lifetime){
            if(thumb!=null)return Task.FromResult(thumb);
            if(loadingThumb==null)loadingThumb=DecodeThumbnail(lifetime);
            return loadingThumb;
        }
        async Task<BitmapSource> DecodeThumbnail(System.Threading.CancellationToken lifetime){
            await decoders.WaitAsync(lifetime);
            try{
                var image=await Task.Run(()=>Decode(520),lifetime);
                lifetime.ThrowIfCancellationRequested();
                return thumb=image;
            }finally{
                decoders.Release();
                if(!lifetime.IsCancellationRequested)loadingThumb=null;
            }
        }
        public string Key { get { return Id>0 ? "@"+Id : FileName; } }
        internal string Credit,PhotoSize;
        internal string Resolution {get{return PhotoSize ?? (Id>0?"2560 × 1440":Video?"静音循环":"原图预览");}}
        public string Info { get { return Credit ?? (Video ? "本地视频" : Id>0 ? "2560 × 1440   ·   动态壁纸" : "本地图片"); } }
        public BitmapSource Load(int width) {
            if(width==520 && thumb!=null)return thumb;
            var image=Decode(width);
            if(width==520)thumb=image;
            return image;
        }
        BitmapSource Decode(int width){
            // Reuse the frozen full-size preview without retaining a whole gallery in memory.
            BitmapSource ready;
            if(width==2560 && fullImage!=null && fullImage.TryGetTarget(out ready))return ready;
            using(Stream stream=Id>0 ? Assembly.GetExecutingAssembly().GetManifestResourceStream("scene"+Id)
                                     : File.OpenRead(FileName)) {
                var bmp=new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption=BitmapCacheOption.OnLoad;
                // Preserve detail when a wide panorama fills a 16:10 desktop.
                if(Id==9 || Id==11)bmp.DecodePixelHeight=width*5/8;
                else bmp.DecodePixelWidth=width;
                bmp.StreamSource=stream;
                bmp.EndInit();
                bmp.Freeze();
                if(width==2560)fullImage=new WeakReference<BitmapSource>(bmp);
                return bmp;
            }
        }
    }

    internal class Library {
        internal string EngineHomeId;
        internal readonly HashSet<string> WorkshopStars=new HashSet<string>();
        internal readonly HashSet<string> MutedWorkshop=new HashSet<string>();
        public readonly List<Scene> Items=new List<Scene>();
        public readonly List<string> Apps=new List<string>();
        public readonly string Folder;
        public bool Effects=true;
        internal int DockAlign; // -1 left, 0 center, 1 right
        internal bool DockLocked,ClockLocked;
        // Null coordinates follow the preset alignment and taskbar instead of a fixed pixel offset.
        internal double? DockX,DockY,ClockX,ClockY;
        static double? Coordinate(string line){
            double value;
            if(double.TryParse(line.Substring(line.IndexOf('=')+1),NumberStyles.Float,
                CultureInfo.InvariantCulture,out value) && Math.Abs(value)<1000000)return value;
            return null;
        }
        static void WriteCoordinate(List<string> lines,string key,double? value){
            if(value.HasValue)lines.Add(key+"="+value.Value.ToString("R",CultureInfo.InvariantCulture));
        }
        public string Warning;
        internal readonly LoginState Login=new LoginState();
        public Library(string folder,bool background=false) {
            Folder=folder;
            string[] names={"月台以北","极光入海","落日来信","风帆与远山","星环引力","潮汐","暮色绸缎","蓝调弧光"};
            for(int i=0;i<names.Length;i++) Items.Add(new Scene{Id=i+1,Title=names[i],Category=i<4?"风景":i==4?"星空":"抽象"});
            Items.Add(new Scene{Id=9,Title="雪山落日",Category="风景",PhotoSize="11102 × 3274",Credit="NPS / Jacob W. Frank · 公有领域"});
            Items.Add(new Scene{Id=10,Title="挪威极光",Category="风景",PhotoSize="5059 × 3373",Credit="Johannes Groll · CC0"});
            Items.Add(new Scene{Id=11,Title="纳米比亚沙丘",Category="风景",PhotoSize="6418 × 3503",Credit="Diego Delso · CC BY-SA 4.0"});
            Items.Add(new Scene{Id=12,Title="老挝云海",Category="风景",PhotoSize="6129 × 4086",Credit="Basile Morin · CC BY-SA 4.0"});
            try {
                string path=Path.Combine(Folder,"library.txt");
                if(!File.Exists(path)) return;
                foreach(string line in File.ReadAllLines(path)) {
                    if(line.Length<2) continue;
                    string s=line.Substring(1);
                    if(line[0]=='H' && s.Length<=20 && s.All(c=>c>='0' && c<='9'))EngineHomeId=s;
                    if(line[0]=='W' && s.Length<=20 && s.All(c=>c>='0' && c<='9'))WorkshopStars.Add(s);
                    if(line[0]=='M' && s.Length<=20 && s.All(c=>c>='0' && c<='9'))MutedWorkshop.Add(s);
                    if(line[0]=='F') {
                        var entry=Items.FirstOrDefault(t=>t.Key==s);
                        if(entry!=null)entry.Starred=true;
                    }
                    if(line[0]=='@') Login.Read(s);
                    if(line[0]=='L') Import(s,background);
                    if(line[0]=='A' && ValidApp(s) && (background || File.Exists(s)) &&
                       !Apps.Contains(s,StringComparer.OrdinalIgnoreCase)) Apps.Add(s);

                    if(line=="-fx") Effects=false;
                    if(line=="dock-left")DockAlign=-1;
                    if(line=="dock-right")DockAlign=1;
                    if(line=="dock-locked")DockLocked=true;
                    if(line=="clock-locked")ClockLocked=true;
                    if(line.StartsWith("dock-x=",StringComparison.Ordinal))DockX=Coordinate(line);
                    if(line.StartsWith("dock-y=",StringComparison.Ordinal))DockY=Coordinate(line);
                    if(line.StartsWith("clock-x=",StringComparison.Ordinal))ClockX=Coordinate(line);
                    if(line.StartsWith("clock-y=",StringComparison.Ordinal))ClockY=Coordinate(line);
                }
            } catch(Exception) {Warning="有些本地项目读取失败，请检查文件路径。";}
        }
        public static bool ValidApp(string path) {
            return String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase) || DesktopShortcuts.IsLink(path);
        }
        public Scene Import(string path,bool deferCheck=false) {
            if(!deferCheck && !File.Exists(path))return null;
            string ext=Path.GetExtension(path).ToLowerInvariant();
            bool video=new[]{".mp4",".wmv",".m4v"}.Contains(ext);
            if(!video && !new[]{".jpg",".jpeg",".png",".bmp"}.Contains(ext))return null;
            var found=Items.FirstOrDefault(t=>String.Equals(t.FileName,path,StringComparison.OrdinalIgnoreCase));
            if(found!=null)return found;
            var item=new Scene{FileName=path,Title=Path.GetFileNameWithoutExtension(path),Video=video,Category=video?"视频":"图片"};
            if(!video && !deferCheck)item.Load(180);
            Items.Add(item);
            return item;
        }
        public void Save() {
            var lines=new List<string>();
            foreach(var scene in Items) {
                if(scene.Id==0)lines.Add("L"+scene.FileName);
                if(scene.Starred)lines.Add("F"+scene.Key);
            }
            if(!String.IsNullOrEmpty(EngineHomeId))lines.Add("H"+EngineHomeId);
            lines.AddRange(WorkshopStars.OrderBy(id=>id).Select(id=>"W"+id));
            lines.AddRange(MutedWorkshop.OrderBy(id=>id).Select(id=>"M"+id));
            lines.AddRange(Apps.Select(a=>"A"+a));

            if(!Effects)lines.Add("-fx");
            if(DockAlign!=0)lines.Add(DockAlign<0?"dock-left":"dock-right");
            if(DockLocked)lines.Add("dock-locked");
            if(ClockLocked)lines.Add("clock-locked");
            WriteCoordinate(lines,"dock-x",DockX);
            WriteCoordinate(lines,"dock-y",DockY);
            WriteCoordinate(lines,"clock-x",ClockX);
            WriteCoordinate(lines,"clock-y",ClockY);
            Login.Write(lines);
            Directory.CreateDirectory(Folder);
            string file=Path.Combine(Folder,"library.txt");
            string tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            File.WriteAllLines(tmp,lines,Encoding.UTF8);
            if(File.Exists(file))File.Replace(tmp,file,null); else File.Move(tmp,file);
        }
    }

    // Move the existing visuals without invalidating the entire overlay.
    internal sealed class Fireflies : FrameworkElement {
        sealed class Star {
            internal readonly DrawingVisual Sprite=new DrawingVisual();
            internal readonly double X,Y,Speed,Radius;
            internal int Level=-1;
            internal Star(Random random){
                X=random.NextDouble();Y=random.NextDouble();
                Speed=.009+.02*random.NextDouble();Radius=.45+random.NextDouble()*1.6;
            }
        }
        readonly Star[] stars=new Star[88];
        readonly VisualCollection visuals;
        readonly DrawingVisual meteor=new DrawingVisual();
        static readonly Brush[] colors=MakeColors();
        static readonly Pen trail=MakeTrail();
        readonly System.Diagnostics.Stopwatch watch=new System.Diagnostics.Stopwatch();
        bool requested=true,subscribed;
        internal bool Animating {get{return subscribed;}}
        double nextFrame;
        static Brush[] MakeColors(){
            var palette=new Brush[12];
            for(int i=0;i<palette.Length;i++){
                palette[i]=new SolidColorBrush(Color.FromArgb((byte)(i*20),239,248,255));
                palette[i].Freeze();
            }
            return palette;
        }
        static Pen MakeTrail(){
            var pen=new Pen(new LinearGradientBrush(Colors.White,Colors.Transparent,315),1.5);
            pen.Freeze();return pen;
        }
        public Fireflies(){
            visuals=new VisualCollection(this);
            IsHitTestVisible=false;
            var random=new Random(37);
            for(int i=0;i<stars.Length;i++){
                stars[i]=new Star(random);
                visuals.Add(stars[i].Sprite);
            }
            visuals.Add(meteor);
            Loaded+=delegate{Sync(true);};
            Unloaded+=delegate{Sync(false);};
            IsVisibleChanged+=delegate{Sync(IsLoaded);};
        }
        protected override int VisualChildrenCount{get{return visuals.Count;}}
        protected override Visual GetVisualChild(int index){return visuals[index];}
        public void Play(bool on){requested=on;Sync(IsLoaded);}
        void Sync(bool loaded){
            bool active=loaded && requested && IsVisible;
            if(active==subscribed)return;
            subscribed=active;
            if(active){
                watch.Start();nextFrame=0;
                CompositionTarget.Rendering+=RenderFrame;
            }else{
                CompositionTarget.Rendering-=RenderFrame;
                watch.Stop();
            }
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo info){
            base.OnRenderSizeChanged(info);
            using(var dc=meteor.RenderOpen())
                dc.DrawLine(trail,new Point(),new Point(ActualWidth*.095,-ActualHeight*.09));
            Paint(watch.Elapsed.TotalSeconds);
        }
        void RenderFrame(object sender,EventArgs args){
            if(!subscribed)return;
            double t=watch.Elapsed.TotalSeconds;
            if(t+.001<nextFrame)return;
            // Cap high-refresh displays. A long frame skips ahead in real time.
            const double interval=1.0/60;
            nextFrame+=interval;
            if(nextFrame<=t)nextFrame=t+interval;
            Paint(t);
        }
        void Paint(double t){
            double width=ActualWidth,height=ActualHeight;
            if(width<=0 || height<=0)return;
            for(int i=0;i<stars.Length;i++){
                Star s=stars[i];
                double x=(s.X+t*.002+Math.Sin(t*.33+i)*.012)%1;
                double y=1-((s.Y+t*s.Speed)%1);
                s.Sprite.Offset=new Vector(x*width,y*height);
                int level=(int)(6+5*Math.Sin(i+t*(.7+s.Y)));
                if(level==s.Level)continue;
                s.Level=level;
                using(var dc=s.Sprite.RenderOpen()){
                    dc.DrawEllipse(colors[level/4],null,new Point(),s.Radius*2.4,s.Radius*2.4);
                    dc.DrawEllipse(colors[level],null,new Point(),s.Radius,s.Radius);
                }
            }
            double phase=t%8/1.45;
            if(phase<1){
                meteor.Offset=new Vector((.92-.38*phase)*width,(.04+.36*phase)*height);
                meteor.Opacity=Math.Sin(phase*Math.PI)*.86;
            }else if(meteor.Opacity!=0)meteor.Opacity=0;
        }
    }

    internal class Player : Grid, IDisposable {
        MediaElement video;
        readonly TaskCompletionSource<bool> videoReady;
        internal Task<bool> VideoReady {get{return videoReady==null?Task.FromResult(true):videoReady.Task;}}
        public int Loops { get; private set; }
        Fireflies lights;
        readonly bool supportsLights;
        bool stopped,playing=true;
        readonly bool desktopVideo;
        // Compute the crop from the final desktop viewport, not from the decoder's
        // initial size or the thumbnail. WPF uses logical units for both axes.
        internal static Rect CenterCover(Size viewport,double width,double height){
            if(width<=0 || height<=0 || viewport.Width<=0 || viewport.Height<=0)
                return new Rect(viewport);
            double factor=Math.Max(viewport.Width/width,viewport.Height/height);
            double w=width*factor,h=height*factor;
            return new Rect((viewport.Width-w)/2,(viewport.Height-h)/2,w,h);
        }
        protected override Size MeasureOverride(Size available){
            if(!desktopVideo || video==null || stopped ||
               Double.IsInfinity(available.Width) || Double.IsInfinity(available.Height))
                return base.MeasureOverride(available);
            video.Measure(CenterCover(available,video.NaturalVideoWidth,video.NaturalVideoHeight).Size);
            return available;
        }
        protected override Size ArrangeOverride(Size finalSize){
            if(!desktopVideo || video==null || stopped)return base.ArrangeOverride(finalSize);
            video.Arrange(CenterCover(finalSize,video.NaturalVideoWidth,video.NaturalVideoHeight));
            return finalSize;
        }
        public Player(Scene scene,bool effects,Action<string> error,bool quick=false,bool desktop=false) {
            desktopVideo=desktop && scene.Video;
            ClipToBounds=true;
            Background=Brushes.Black;
            if(scene.Video) {
                video=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.UniformToFill,IsMuted=true};
                videoReady=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                if(desktopVideo){
                    video.HorizontalAlignment=HorizontalAlignment.Stretch;
                    video.VerticalAlignment=VerticalAlignment.Stretch;
                    video.Stretch=Stretch.Fill;
                }
                video.MediaOpened+=delegate{
                    if(desktopVideo && !stopped){InvalidateMeasure();InvalidateArrange();}
                    videoReady.TrySetResult(true);
                };
                video.MediaEnded+=delegate {if(!stopped){Loops++;video.Position=TimeSpan.Zero;if(playing)video.Play();}};
                video.MediaFailed+=delegate {videoReady.TrySetResult(false);if(!stopped)error("视频解码失败，请换用 H.264 编码的 MP4。");};
                Children.Add(video);
                video.Source=new Uri(scene.FileName);
                video.Play();
            } else {
                var photo=new Image{Source=quick?scene.QuickView():scene.Load(2560),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.UniformToFill};
                Children.Add(photo);
                
                supportsLights=scene.Id>0;
                SetEffects(effects);
            }
        }
        internal void SetEffects(bool enabled){
            if(stopped || !supportsLights)return;
            if(lights==null){
                if(!enabled)return;
                lights=new Fireflies();
                Children.Add(lights);
            }
            lights.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
            lights.Play(enabled && playing);
        }
        internal void SetSound(bool enabled){
            if(video!=null && !stopped)video.IsMuted=!enabled;
        }
        internal void Crossfade(Scene scene){
            var old=(Image)Children[0];
            var photo=new Image{Source=scene.QuickView(),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.UniformToFill};
            Children.Insert(1,photo);
            var fade=new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(185));
            fade.Completed+=delegate{if(!stopped)Children.Remove(old);};
            photo.BeginAnimation(OpacityProperty,fade);
        }
        internal void Park(){
            if(video!=null)video.UnloadedBehavior=MediaState.Manual;
            Play(false);
        }
        public void Play(bool play){
            playing=play;
            if(lights!=null)lights.Play(play && lights.Visibility==Visibility.Visible);
            if(video!=null){if(play)video.Play();else video.Pause();}
        }
        public void Dispose() {
            stopped=true;
            Play(false);
            if(video!=null){videoReady.TrySetResult(false);video.Close();}
            Children.Clear();
        }
    }
}

