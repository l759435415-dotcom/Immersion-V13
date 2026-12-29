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
            internal Action<bool> SoundReady;
            internal bool HasAudio;
            internal TimeSpan Position;
            Drawing.Image gif;
            Drawing.Bitmap buffer;
            Drawing.Graphics graphics;
            MemoryStream gifBytes;
            WriteableBitmap pixels;
            int[] delays;
            int frame;
            long next;
            Image backdrop;
            bool fillGif;
            void UpdateGifFit(){
                Animation.Stretch=fillGif?Stretch.UniformToFill:Stretch.Uniform;
                backdrop.Visibility=fillGif?Visibility.Hidden:Visibility.Visible;
                Host.ToolTip=fillGif?"点击查看完整画面":"点击铺满预览框";
            }
            void ToggleGifFit(object sender,MouseButtonEventArgs e){
                if(Animation==null || backdrop==null)return;
                fillGif=!fillGif;UpdateGifFit();e.Handled=true;
            }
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
                    Animation=new Image{Source=pixels,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Large?Stretch.Uniform:Stretch.UniformToFill};
                    if(Large){
                        // Use one decoded canvas for both layers, including partial GIF frames.
                        backdrop=new Image{Source=pixels,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.UniformToFill,
                            Opacity=.63,Effect=new BlurEffect{Radius=35,RenderingBias=RenderingBias.Performance},
                            RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(1.1,1.1)};
                        Host.Background=UI.B("#101829");
                        Host.Children.Add(backdrop);
                        Host.IsHitTestVisible=true;Host.Cursor=Cursors.Hand;
                        Host.MouseLeftButtonUp+=ToggleGifFit;
                        UpdateGifFit();
                    }
                    Host.Children.Add(Animation);frame=0;next=0;
                    if(Status!=null)Status("动态封面 · GIF");
                    return true;
                }catch(Exception){ReleaseGif();return false;}
            }
            internal bool HasGif {get{return gif!=null;}}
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
                if(backdrop!=null){
                    Host.MouseLeftButtonUp-=ToggleGifFit;
                    Host.Background=null;Host.ToolTip=null;Host.Cursor=null;Host.IsHitTestVisible=false;
                    Host.Children.Remove(backdrop);backdrop=null;
                }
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
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Large?Stretch.Uniform:Stretch.UniformToFill,Volume=0,IsMuted=true,Opacity=0};
                    Video=player;
                    player.MediaOpened+=delegate{
                        if(Video!=player)return;
                        if(Position>TimeSpan.Zero)player.Position=Position;
                        player.Opacity=1;
                        if(SoundReady!=null)SoundReady(player.HasAudio);
                        else if(Status!=null)Status("原视频 · 静音循环");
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
                if(Large && Item.ImagePath==null && UseGif())return;
                if(Status!=null && Item.Local==null)
                    Status(Item.ImagePath!=null?"本地原图":Item.Preview!=null || Item.Thumb!=null?"本地封面":"暂无本地预览");
            }
            void StopVideo(){
                var video=Video;Video=null;
                if(video!=null){
                    video.IsMuted=true;
                    Position=video.Position;video.Close();Host.Children.Remove(video);
                    if(SoundReady!=null)SoundReady(false);
                }
            }
            internal MediaElement DetachMutedPreview(){
                // Leaving the list discards its position. Reading Position from a decoder
                // that is still opening can block the dispatcher for every visible card.
                var video=Video;
                if(Large || video==null)return null;
                Video=null;Active=false;
                video.UnloadedBehavior=MediaState.Manual;
                Host.Children.Remove(video);
                return video;
            }
            public void Dispose(){
                Active=false;StopVideo();ReleaseGif();
            }
        }

        Grid workshopOverlay;
        Fireflies previewStars;
        ScrollViewer workshopViewport;
        MotionTile fullTile;
        readonly List<MotionTile> tiles=new List<MotionTile>();
        readonly List<MotionTile> animatedTiles=new List<MotionTile>();
        DispatcherTimer motionClock;
        long nextVisibility,allowTilePlayback;
        int startsRemaining;
        bool playbackPending;
        readonly Queue<MediaElement> retiringPlayers=new Queue<MediaElement>();
        bool retiring;
        void ReleasePlayers(){
            if(closing || !IsVisible){
                while(retiringPlayers.Count>0)retiringPlayers.Dequeue().Close();
                return;
            }
            if(retiring || retiringPlayers.Count==0)return;
            retiring=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                retiring=false;
                if(retiringPlayers.Count>0)retiringPlayers.Dequeue().Close();
                ReleasePlayers();
            }));
        }
        bool scrollQueued,tilesVisible;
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
            // Draw the cards immediately. A passing click need not open a dozen decoders.
            allowTilePlayback=NowMs()+140;
            if(workshopViewport!=null)workshopViewport.ScrollChanged+=WorkshopScroll;
        }
        void WorkshopScroll(object sender,ScrollChangedEventArgs e){
            if(scrollQueued || fullTile!=null)return;
            // Scroll and layout can both report changes in one frame. Inspect the final viewport once.
            scrollQueued=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                scrollQueued=false;
                if(motionClock!=null && workshopViewport==sender && fullTile==null){
                    nextVisibility=0;UpdateMotion();
                }
            }));
        }
        void UpdateMotion(){
            if(closing || page!=1 || motionClock==null)return;
            long now=NowMs();
            bool visible=IsVisible && WindowState!=WindowState.Minimized && preferences==null;
            if(previewStars!=null)previewStars.Play(visible);
            if(visible!=tilesVisible || now>=nextVisibility){
                tilesVisible=visible;
                playbackPending=false;
                startsRemaining=now>=allowTilePlayback?2:0;
                nextVisibility=now+500;
                var clip=new Rect(0,0,ActualWidth,ActualHeight);
                if(workshopOverlay==null && workshopViewport!=null && workshopViewport.IsLoaded)
                    clip=new Rect(workshopViewport.TranslatePoint(new Point(),this),workshopViewport.RenderSize);
                animatedTiles.Clear();
                if(fullTile!=null)UpdateTile(fullTile,visible,clip);
                else foreach(var tile in tiles){
                    UpdateTile(tile,visible,clip);
                    if(tile.HasGif)animatedTiles.Add(tile);
                }
            }
            if(WindowState==WindowState.Minimized){motionClock.Stop();return;}
            if(!motionClock.IsEnabled)motionClock.Start();
            if(fullTile!=null)fullTile.Animate(now);
            else foreach(var tile in animatedTiles)tile.Animate(now);
            // MP4s use their own clock. Only GIF frames need a fast dispatcher tick.
            bool gif=fullTile!=null?fullTile.HasGif:animatedTiles.Count!=0;
            var interval=TimeSpan.FromMilliseconds(playbackPending?24:gif?33:125);
            if(motionClock.Interval!=interval)motionClock.Interval=interval;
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
            if(tile.Active)return;
            if(!tile.Large && (tile.Item.VideoPath!=null ||
                String.Equals(Path.GetExtension(tile.Item.Preview),".gif",StringComparison.OrdinalIgnoreCase))){
                if(startsRemaining==0){
                    playbackPending=true;
                    nextVisibility=Math.Min(nextVisibility,Math.Max(allowTilePlayback,NowMs()+16));
                    return;
                }
                startsRemaining--;
            }
            tile.Start();
        }
        void ClearWorkshopMedia(){
            if(motionClock!=null){motionClock.Stop();motionClock=null;}
            if(workshopViewport!=null)workshopViewport.ScrollChanged-=WorkshopScroll;
            workshopViewport=null;
            foreach(var tile in tiles){
                var video=tile.DetachMutedPreview();
                if(video!=null)retiringPlayers.Enqueue(video);
                tile.Dispose();
            }
            ReleasePlayers();
            tiles.Clear();animatedTiles.Clear();
            if(workshopOverlay!=null)DismissWorkshop();
        }
        void DismissWorkshop(){
            if(workshopOverlay==null)return;
            if(previewStars!=null){previewStars.Play(false);previewStars=null;}
            if(fullTile!=null){
                fullTile.Dispose();
                foreach(var tile in tiles)if(tile.Item==fullTile.Item)tile.Position=fullTile.Position;
                fullTile=null;
            }
            root.Children.Remove(workshopOverlay);workshopOverlay=null;
            top.Effect=body.Effect=null;top.IsEnabled=body.IsEnabled=true;AllowDrop=true;
            nextVisibility=0;
            if(workshopDirty && workshopViewport!=null)QueueWorkshopRefresh();
            if(motionRedraw)Dispatcher.BeginInvoke(new Action(RefreshMotionList));
        }
        static WorkshopItem LocalItem(Scene local){
            return new WorkshopItem{Local=local,Title=local.Title,Type=local.Category,
                VideoPath=local.Video?local.FileName:null,Rating=WorkshopRating.Everyone};
        }
        void LocalPreview(Scene local){WorkshopPreview(LocalItem(local));}
        void SetFavorite(WorkshopItem item,bool on){
            if(item.Local!=null)item.Local.Starred=on;
            else if(on)lib.WorkshopStars.Add(item.Id);
            else lib.WorkshopStars.Remove(item.Id);
        }
        Button FavoriteButton(WorkshopItem item,TextBlock status){
            var overlay=workshopOverlay;
            bool on=item.Local!=null?item.Local.Starred:lib.WorkshopStars.Contains(item.Id);
            var label=on?"取消收藏":"加入收藏";
            var button=RoundButton(heart,label,34,17,delegate{
                if(closing || workshopOverlay!=overlay)return;
                bool addLocal=!on && item.Local!=null && !lib.Items.Contains(item.Local);
                if(addLocal)lib.Items.Add(item.Local);
                SetFavorite(item,!on);
                if(!Save()){
                    SetFavorite(item,on);
                    if(addLocal)lib.Items.Remove(item.Local);
                    if(fullTile!=null)fullTile.Status=null;
                    status.Text="收藏未保存，请检查文件夹写入权限后重试";
                    return;
                }
                double offset=workshopViewport==null?0:workshopViewport.VerticalOffset;
                DismissWorkshop();
                Draw();
                if(workshopViewport!=null)workshopViewport.ScrollToVerticalOffset(offset);
            });
            UI.Space(button,0,0,10);
            var icon=Glyph(heart,18,on?"#FFACCC":"#FFFFFF");
            if(on)icon.Fill=UI.B("#FFACCC");
            button.Content=icon;
            System.Windows.Automation.AutomationProperties.SetName(button,label);
            return button;
        }
        // The list and homepage are always silent. A large preview takes priority
        // over the desktop until it closes, stops or is minimized.
        void SyncWorkshopSound(){
            var tile=fullTile;
            bool previewing=tile!=null && tile.HasAudio && tile.Video!=null;
            if(desktop!=null){
                bool enable=!previewing && applied!=null && applied.Video && applied.Origin!=null &&
                            !lib.MutedWorkshop.Contains(applied.Origin.Id);
                desktop.SetSound(enable);
            }
            if(previewing){
                tile.Video.Volume=.5;
                tile.Video.IsMuted=lib.MutedWorkshop.Contains(tile.Item.Id);
            }
        }
        void AddSoundControl(DockPanel header,TextBlock status,MotionTile tile){
            var id=tile.Item.Id;
            var button=RoundButton(heart,"壁纸原声",34,17,delegate{});
            UI.Space(button,0,0,10);
            DockPanel.SetDock(button,Dock.Right);
            header.Children.Insert(2,button);
            Action paint=delegate{
                bool muted=lib.MutedWorkshop.Contains(id);
                string tip=!tile.HasAudio?"未检测到音轨":muted?"开启壁纸原声":"静音";
                string path="M2 9 L6 9 L11 4 L11 20 L6 15 L2 15 Z M15 8 Q19 12 15 16 M18 5 Q25 12 18 19";
                if(muted || !tile.HasAudio)path+=" M2 2 L22 22";
                button.Content=Glyph(path,18);
                button.IsEnabled=tile.HasAudio;
                button.Opacity=tile.HasAudio?1:.48;
                button.ToolTip=tip;
                ToolTipService.SetShowOnDisabled(button,true);
                System.Windows.Automation.AutomationProperties.SetName(button,tip);
                if(tile.HasAudio)status.Text=muted?"原视频 · 已静音":"原视频 · 原声";
                else if(tile.Video!=null)status.Text="原视频 · 无音轨";
            };
            tile.SoundReady=delegate(bool available){
                if(fullTile!=tile)return;
                tile.HasAudio=available;
                SyncWorkshopSound();paint();
            };
            button.Click+=delegate{
                if(fullTile!=tile || !tile.HasAudio)return;
                if(!lib.MutedWorkshop.Remove(id))lib.MutedWorkshop.Add(id);
                SyncWorkshopSound();paint();Save();
            };
            paint();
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
            var favorite=FavoriteButton(item,status);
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
                if(item.Local.Id>0 && lib.Effects && image.Source!=null){
                    var stars=previewStars=new Fireflies{ClipToBounds=true};
                    image.SizeChanged+=delegate{
                        stars.Width=image.ActualWidth;stars.Height=image.ActualHeight;
                    };
                    area.Children.Add(stars);
                }
            }else if(item.ImagePath!=null)LoadWorkshopImage(new WorkshopItem{Preview=item.ImagePath},image,1920);
            else if(item.Preview!=null)LoadWorkshopImage(item,image,1050);
            AttachLive(item,area,true);
            fullTile.Position=resume;fullTile.Status=delegate(string message){status.Text=message;};
            if(item.Local==null && item.VideoPath!=null)AddSoundControl(header,status,fullTile);
            layout.Children.Add(area);glass.Children.Add(layout);workshopOverlay.Children.Add(glass);
            root.Children.Add(workshopOverlay);
            KeyboardNavigation.SetTabNavigation(workshopOverlay,KeyboardNavigationMode.Cycle);
            close.Focus();UI.Fade(workshopOverlay);nextVisibility=0;
        }
    }
}
