using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Controls;
using System.Windows.Threading;
using Drawing=System.Drawing;
using Imaging=System.Drawing.Imaging;

namespace Immersion {
    internal partial class Main {
        sealed class MotionTile:IDisposable {
            internal WorkshopItem Item;
            internal Grid Host;
            internal bool Large,Active;
            internal MediaElement Video;
            internal Image Animation,Poster;
            internal Action<string> Status;
            internal TimeSpan Position;
            Drawing.Image gif;
            Drawing.Bitmap buffer;
            Drawing.Graphics graphics;
            MemoryStream gifBytes;
            WriteableBitmap pixels;
            int[] delays;
            int frame;
            long next;
            bool UseGif(){
                if(!String.Equals(Path.GetExtension(Item.Preview),".gif",StringComparison.OrdinalIgnoreCase))return false;
                try{
                    using(var input=SteamWallpaper.LocalFile(Item.Preview,24*1024*1024)){
                        if(input==null)return false;
                        gifBytes=new MemoryStream();input.CopyTo(gifBytes);gifBytes.Position=0;
                    }
                    gif=Drawing.Image.FromStream(gifBytes);
                    int count=gif.GetFrameCount(Imaging.FrameDimension.Time);
                    if(count<2 || count>3000 || gif.Width>4096 || gif.Height>4096){ReleaseGif();return false;}
                    byte[] timing=null;
                    try{timing=gif.GetPropertyItem(0x5100).Value;}catch(ArgumentException){}
                    delays=new int[count];
                    for(int i=0;i<count;i++)
                        delays[i]=timing!=null && timing.Length>=4*i+4?Math.Max(35,Math.Min(5000,BitConverter.ToInt32(timing,4*i)*10)):100;
                    double scale=Math.Min(1.0,(Large?1200.0:384.0)/Math.Max(gif.Width,gif.Height));
                    int w=Math.Max(1,(int)(gif.Width*scale)),h=Math.Max(1,(int)(gif.Height*scale));
                    buffer=new Drawing.Bitmap(w,h,Imaging.PixelFormat.Format32bppPArgb);
                    graphics=Drawing.Graphics.FromImage(buffer);
                    pixels=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
                    Animation=new Image{Source=pixels,Stretch=Large?Stretch.Uniform:Stretch.UniformToFill};
                    Host.Children.Add(Animation);frame=0;next=0;
                    if(Status!=null)Status("动态封面 · GIF");
                    return true;
                }catch(Exception){ReleaseGif();return false;}
            }
            internal void Animate(long now){
                if(gif==null || now<next)return;
                try{
                    gif.SelectActiveFrame(Imaging.FrameDimension.Time,frame);
                    graphics.Clear(Drawing.Color.Transparent);
                    graphics.DrawImage(gif,new Drawing.Rectangle(0,0,buffer.Width,buffer.Height));
                    var bits=buffer.LockBits(new Drawing.Rectangle(0,0,buffer.Width,buffer.Height),Imaging.ImageLockMode.ReadOnly,buffer.PixelFormat);
                    try{pixels.WritePixels(new Int32Rect(0,0,buffer.Width,buffer.Height),bits.Scan0,bits.Stride*buffer.Height,bits.Stride);}
                    finally{buffer.UnlockBits(bits);}
                    next=now+delays[frame];frame=(frame+1)%delays.Length;
                }catch(Exception){ReleaseGif();if(Status!=null)Status("封面预览");}
            }
            void ReleaseGif(){
                if(Animation!=null){Host.Children.Remove(Animation);Animation=null;}
                if(graphics!=null){graphics.Dispose();graphics=null;}
                if(buffer!=null){buffer.Dispose();buffer=null;}
                if(gif!=null){gif.Dispose();gif=null;}
                if(gifBytes!=null){gifBytes.Dispose();gifBytes=null;}
                pixels=null;
            }
            // Browsing is local only, even when the engine is already running.
            internal void Start(){
                if(Active)return;
                Active=true;
                if(!Large && UseGif())return;
                if(Item.VideoPath!=null && File.Exists(Item.VideoPath)){
                    var player=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,
                        Stretch=Large?Stretch.Uniform:Stretch.UniformToFill,Volume=0,IsMuted=true,Opacity=0};
                    Video=player;
                    player.MediaOpened+=delegate{
                        if(Video!=player)return;
                        if(Position>TimeSpan.Zero)player.Position=Position;
                        player.Opacity=1;if(Status!=null)Status("原视频 · 静音循环");
                    };
                    player.MediaEnded+=delegate{
                        if(Video==player){player.Position=TimeSpan.Zero;player.Play();}
                    };
                    player.MediaFailed+=delegate{
                        if(Video!=player)return;
                        StopVideo();
                        if(!UseGif() && Status!=null)Status(Item.Local==null?"无法解码视频 · 显示封面":"视频无法播放");
                    };
                    Host.Children.Add(player);
                    try{player.Source=new Uri(Item.VideoPath);player.Play();return;}
                    catch(Exception){StopVideo();}
                }
                if(Large && UseGif())return;
                if(Status!=null && Item.Local==null)
                    Status(Item.ImagePath!=null?"本地原图":Item.Preview!=null || Item.Thumb!=null?"本地封面":"暂无本地预览");
            }
            void StopVideo(){
                var video=Video;Video=null;
                if(video!=null){Position=video.Position;video.Close();Host.Children.Remove(video);}
            }
            public void Dispose(){
                Active=false;StopVideo();ReleaseGif();
            }
        }

        Grid workshopOverlay;
        ScrollViewer workshopViewport;
        MotionTile fullTile;
        readonly List<MotionTile> tiles=new List<MotionTile>();
        DispatcherTimer motionClock;
        long nextVisibility;
        static long NowMs(){return System.Diagnostics.Stopwatch.GetTimestamp()/(System.Diagnostics.Stopwatch.Frequency/1000);}
        void AttachLive(WorkshopItem item,Grid grid,bool large,Image poster=null){
            var host=new Grid{ClipToBounds=true,IsHitTestVisible=false};
            grid.Children.Add(host);
            var tile=new MotionTile{Host=host,Item=item,Large=large,Poster=poster};
            if(large)fullTile=tile;else tiles.Add(tile);
            if(motionClock!=null)return;
            motionClock=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(33)};
            motionClock.Tick+=delegate{UpdateMotion();};
            motionClock.Start();nextVisibility=0;
            if(workshopViewport!=null)workshopViewport.ScrollChanged+=WorkshopScroll;
        }
        void WorkshopScroll(object sender,ScrollChangedEventArgs e){nextVisibility=0;UpdateMotion();}
        void UpdateMotion(){
            if(closing || page!=1 || motionClock==null)return;
            long now=NowMs();
            bool visible=IsVisible && WindowState!=WindowState.Minimized && preferences==null;
            if(now>=nextVisibility){
                nextVisibility=now+125;
                var clip=new Rect(0,0,ActualWidth,ActualHeight);
                if(workshopOverlay==null && workshopViewport!=null && workshopViewport.IsLoaded)
                    clip=new Rect(workshopViewport.TranslatePoint(new Point(),this),workshopViewport.RenderSize);
                if(fullTile!=null)UpdateTile(fullTile,visible,clip);
                else foreach(var tile in tiles)UpdateTile(tile,visible,clip);
            }
            if(fullTile!=null)fullTile.Animate(now);
            else foreach(var tile in tiles)tile.Animate(now);
        }
        void UpdateTile(MotionTile tile,bool visible,Rect clip){
            bool valid=visible && tile.Host.IsLoaded && tile.Host.IsVisible && tile.Item.Rating==VisibleRating;
            Rect area=valid?new Rect(tile.Host.TranslatePoint(new Point(),this),tile.Host.RenderSize):Rect.Empty;
            // Prefetch still covers within one row. Playback stays inside the visible rectangle.
            if(valid && tile.Poster!=null && area.Bottom>=clip.Top-220 && area.Top<=clip.Bottom+220){
                var poster=tile.Poster;tile.Poster=null;
                if(tile.Item.Thumb==null && tile.Item.Preview!=null)LoadWorkshopImage(tile.Item,poster,400);
            }
            var intersection=Rect.Intersect(area,clip);
            if(intersection.IsEmpty || intersection.Height<2 || intersection.Width<2){
                if(tile.Active)tile.Dispose();
                return;
            }
            if(!tile.Active)tile.Start();
        }
        void ClearWorkshopMedia(){
            if(motionClock!=null){motionClock.Stop();motionClock=null;}
            if(workshopViewport!=null)workshopViewport.ScrollChanged-=WorkshopScroll;
            workshopViewport=null;
            foreach(var tile in tiles)tile.Dispose();
            tiles.Clear();
            if(workshopOverlay!=null)DismissWorkshop();
        }
        void DismissWorkshop(){
            if(workshopOverlay==null)return;
            if(fullTile!=null){
                fullTile.Dispose();
                foreach(var tile in tiles)if(tile.Item==fullTile.Item)tile.Position=fullTile.Position;
                fullTile=null;
            }
            root.Children.Remove(workshopOverlay);workshopOverlay=null;
            top.Effect=body.Effect=null;top.IsEnabled=body.IsEnabled=true;AllowDrop=true;
            nextVisibility=0;
            if(favoritesChanged && workshopViewport!=null && !closing){
                double offset=workshopViewport.VerticalOffset;
                favoritesChanged=false;Draw();
                if(workshopViewport!=null)workshopViewport.ScrollToVerticalOffset(offset);
            }
            favoritesChanged=false;
            if(workshopDirty && workshopViewport!=null)QueueWorkshopRefresh();
        }
        bool favoritesChanged;
        void LocalPreview(Scene local){
            WorkshopPreview(new WorkshopItem{Local=local,Title=local.Title,Type=local.Category,
                VideoPath=local.Video?local.FileName:null,Rating=WorkshopRating.Everyone});
        }
        Button FavoriteButton(WorkshopItem item){
            var button=RoundButton(heart,"收藏",34,17,delegate{});
            UI.Space(button,0,0,10);
            Func<bool> starred=()=>item.Local!=null?item.Local.Starred:lib.WorkshopStars.Contains(item.Id);
            Action paint=delegate{
                bool on=starred();
                var icon=Glyph(heart,18,on?"#FFACCC":"#FFFFFF");
                if(on)icon.Fill=UI.B("#FFACCC");
                button.Content=icon;button.ToolTip=on?"取消收藏":"加入收藏";
                System.Windows.Automation.AutomationProperties.SetName(button,(string)button.ToolTip);
            };
            button.Click+=delegate{
                bool on=!starred();
                if(item.Local!=null)item.Local.Starred=on;
                else if(on)lib.WorkshopStars.Add(item.Id);
                else lib.WorkshopStars.Remove(item.Id);
                Save();paint();favoritesChanged=true;
            };
            paint();return button;
        }
        void WorkshopPreview(WorkshopItem item){
            if(page!=1 || item.Rating!=VisibleRating || (item.Local==null && !workshop.Contains(item)) || workshopOverlay!=null)return;
            TimeSpan resume=TimeSpan.Zero;
            foreach(var tile in tiles){tile.Dispose();if(tile.Item==item)resume=tile.Position;}
            top.IsEnabled=body.IsEnabled=false;AllowDrop=false;
            body.Effect=new BlurEffect{Radius=15,RenderingBias=RenderingBias.Performance};
            top.Effect=new BlurEffect{Radius=10};
            workshopOverlay=new Grid{Background=UI.B("#89071125")};
            workshopOverlay.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.OriginalSource==workshopOverlay){e.Handled=true;DismissWorkshop();}
            };
            var glass=WidgetGlass(920,560,28,false);
            glass.Margin=new Thickness(38,28,38,28);
            glass.Children.Add(new Border{CornerRadius=new CornerRadius(28),
                Background=Gradient(120,"#64253A56","#86203555","#7040355E")});
            var layout=new DockPanel{Margin=new Thickness(18,10,18,18)};
            var header=new DockPanel{Height=53,Margin=new Thickness(8,0,0,5)};
            var close=RoundButton("M5 5 L19 19 M19 5 L5 19","关闭预览",34,13,DismissWorkshop);
            DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            var status=UI.T(item.Info,12,"#D4EAFF");
            var favorite=FavoriteButton(item);
            DockPanel.SetDock(favorite,Dock.Right);header.Children.Add(favorite);
            var applyButton=WorkshopAction(item,status);
            DockPanel.SetDock(applyButton,Dock.Right);header.Children.Add(applyButton);UI.Space(status,14,0,18);
            DockPanel.SetDock(status,Dock.Right);header.Children.Add(status);
            header.Children.Add(UI.T(item.Title,18,"#FFFFFF",true));
            DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);
            var area=new Grid{Background=UI.B("#9F091427"),ClipToBounds=true};
            UI.Round(area,14);
            var image=new Image{Source=item.Thumb,Stretch=Stretch.Uniform};area.Children.Add(image);
            if(item.Local!=null && !item.Local.Video){
                try{image.Source=item.Local.Load(1920);}catch{status.Text="图片不可用";}
            }else if(item.ImagePath!=null)LoadWorkshopImage(new WorkshopItem{Preview=item.ImagePath},image,1920);
            else if(item.Preview!=null)LoadWorkshopImage(item,image,1050);
            AttachLive(item,area,true);
            fullTile.Position=resume;fullTile.Status=delegate(string message){status.Text=message;};
            layout.Children.Add(area);glass.Children.Add(layout);workshopOverlay.Children.Add(glass);
            root.Children.Add(workshopOverlay);
            KeyboardNavigation.SetTabNavigation(workshopOverlay,KeyboardNavigationMode.Cycle);
            close.Focus();UI.Fade(workshopOverlay);nextVisibility=0;
        }
    }
}
