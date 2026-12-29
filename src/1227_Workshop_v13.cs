using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Immersion {
    internal enum WorkshopRating { Unrated,Everyone,Questionable,Mature }
    internal sealed class WorkshopItem {
        internal string Id,Title,Type,Preview,VideoPath,ImagePath,EngineProject;
        internal Scene Local;
        internal WorkshopRating Rating;

        internal long Stamp;
        internal BitmapSource Thumb;
        internal string Info {get{return Local!=null?Local.Info:"Wallpaper Engine  ·  "+Type;}}
        internal BitmapSource Load(int width){
            if(Preview==null)return null;
            try{
                using(var file=SteamWallpaper.LocalFile(Preview,24*1024*1024)){
                    if(file==null)return null;
                    var image=new BitmapImage();
                    image.BeginInit();image.StreamSource=file;image.CacheOption=BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth=width;image.EndInit();image.Freeze();return image;
                }
            }catch(Exception){return null;}
        }
    }
    internal static partial class SteamWallpaper {
        sealed class Project {
            public string title{get;set;}
            public string type{get;set;}
            public string preview{get;set;}
            public string file{get;set;}
            public string dependency{get;set;}
            public string contentrating{get;set;}
        }
        // Only explicit, recognized project ratings can appear in a rated list.
        internal static WorkshopRating ReadRating(string rating){
            switch((rating??"").Trim().ToLowerInvariant()){
                case "everyone":return WorkshopRating.Everyone;
                case "13+":case "questionable":return WorkshopRating.Questionable;
                case "18+":case "mature":return WorkshopRating.Mature;
                default:return WorkshopRating.Unrated;
            }
        }
        internal static FileStream LocalFile(string path,int max){
            var info=new FileInfo(path);
            if(!info.Exists || info.Length<4 || info.Length>max || (info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        }
        static string Cover(string dir,string name){
            if(String.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                !new[]{".jpg",".jpeg",".png",".gif",".bmp"}.Contains(Path.GetExtension(name).ToLowerInvariant()))return null;
            string path=Path.Combine(dir,name);
            using(var file=LocalFile(path,24*1024*1024)){
                if(file==null)return null;
                int a=file.ReadByte(),b=file.ReadByte();
                return (a==255 && b==216 || a==71 && b==73 || a==137 && b==80 || a==66 && b==77)?path:null;
            }
        }
        static WorkshopItem ReadProject(string dir){
            string id=Path.GetFileName(dir);
            if(id.Length==0 || id.Length>20 || id.Any(c=>c<'0' || c>'9') ||
                (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return null;
            Project project=null;
            try{
                using(var file=LocalFile(Path.Combine(dir,"project.json"),4*1024*1024)){
                    if(file!=null)using(var reader=new StreamReader(file)){
                        project=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=64}
                            .Deserialize<Project>(reader.ReadToEnd());
                    }
                }
            }catch(Exception){/* Retry incomplete metadata after the next change. */}
            if(project==null)return null;
            string cover=Cover(dir,project.preview);
            if(cover==null)foreach(string ext in new[]{"jpg","gif","png","jpeg","bmp"}){
                cover=Cover(dir,"preview."+ext);
                if(cover!=null)break;
            }
            string title=project.title;
            if(String.IsNullOrWhiteSpace(title))title="创意工坊 "+id;
            title=title.Replace('\r',' ').Replace('\n',' ').Trim();
            string type=project.type;
            string label=String.Equals(type,"video",StringComparison.OrdinalIgnoreCase)?"视频":
                String.Equals(type,"scene",StringComparison.OrdinalIgnoreCase)?"场景":
                String.Equals(type,"web",StringComparison.OrdinalIgnoreCase)?"网页":"壁纸";
            string video=null,engine=null,image=null;
            string name=project.file;
            string media=null;
            if(!String.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars())<0){
                var info=new FileInfo(Path.Combine(dir,name));
                if(info.Exists && info.Length>0 && (info.Attributes&FileAttributes.ReparsePoint)==0)media=info.FullName;
            }
            string extName=(Path.GetExtension(media)??"").ToLowerInvariant();
            if(label=="视频" && extName==".mp4")video=media;
            else if(label=="场景" && (File.Exists(Path.Combine(dir,"scene.pkg")) || media!=null) ||
                    label=="网页" && (extName==".html" || extName==".htm"))
                engine=Path.Combine(dir,"project.json");
            else if(!String.IsNullOrEmpty(project.dependency) && project.dependency.Length<=20 &&
                    project.dependency.All(c=>c>='0' && c<='9')){
                label="预设";engine=Path.Combine(dir,"project.json");
            }else if(new[]{".jpg",".jpeg",".bmp",".png"}.Contains(extName) && !String.Equals(media,cover,StringComparison.OrdinalIgnoreCase)){
                image=media;label="图片";if(cover==null)cover=image;
            }else return null;
            var rating=ReadRating(project.contentrating);
            return new WorkshopItem{Id=id,Title=title,Preview=cover,Type=label,VideoPath=video,ImagePath=image,EngineProject=engine,
                Rating=rating==WorkshopRating.Unrated?WorkshopRatings.Cached(id):rating,
                Stamp=Math.Max(Directory.GetCreationTimeUtc(dir).Ticks,File.GetLastWriteTimeUtc(cover??dir).Ticks)};
        }
        internal static List<WorkshopItem> Scan(string[] paths,CancellationToken token){
            var items=new Dictionary<string,WorkshopItem>();
            var roots=Libraries(paths);
            foreach(string root in roots){
                var folder=Path.Combine(root,"steamapps","workshop","content",AppId);
                try{
                    if(!Directory.Exists(folder))continue;
                    foreach(var dir in Directory.EnumerateDirectories(folder)){
                        token.ThrowIfCancellationRequested();
                        if(items.ContainsKey(Path.GetFileName(dir)))continue;
                        try{
                            var item=ReadProject(dir);
                            if(item!=null)items.Add(item.Id,item);
                        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return items.Values.OrderByDescending(i=>i.Stamp).ToList();
        }
    }

    internal partial class Main {
        List<WorkshopItem> workshop=new List<WorkshopItem>();
        bool workshopBusy,workshopScanned,workshopFailed;
        async void PreloadWorkshop(){
            try{
                var items=await Task.Run(()=>SteamWallpaper.Scan(SteamWallpaper.Roots(),CancellationToken.None));
                if(!closing && !workshopScanned && page!=1)workshop=items;
                if(!closing && applied==null && engineHome==null && lib.EngineHomeId!=null){
                    var last=items.FirstOrDefault(i=>i.Id==lib.EngineHomeId && i.EngineProject!=null);
                    if(last!=null){
                        RememberEngineHome(last);
                        if(page==0 && !detail && !paused && index==0 && IsVisible && preferences==null){ResetHome();Draw();}
                    }
                }
            }catch(Exception){/* A visible scan will report any persistent error. */}
        }
        DateTime workshopDue;
        CancellationTokenSource workshopCancel;
        DispatcherTimer workshopTimer;
        int workshopLimit=36;
        readonly List<FileSystemWatcher> workshopWatches=new List<FileSystemWatcher>();
        DispatcherTimer workshopDebounce;
        bool workshopDirty;
        int notificationQueued;
        void QueueWorkshopRefresh(){
            if(closing || page!=1 || workshopTimer==null)return;
            workshopDirty=true;
            if(workshopDebounce==null){
                workshopDebounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(280)};
                workshopDebounce.Tick+=delegate{
                    workshopDebounce.Stop();
                    if(!workshopDirty || workshopBusy || workshopOverlay!=null)return;
                    workshopDue=DateTime.MinValue;RefreshWorkshop();
                };
            }
            // Coalesce bursts without postponing a finished item behind the next download.
            if(!workshopDebounce.IsEnabled)workshopDebounce.Start();
        }
        void WorkshopEvent(){
            if(Interlocked.Exchange(ref notificationQueued,1)!=0 || Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                Interlocked.Exchange(ref notificationQueued,0);
                QueueWorkshopRefresh();
            }));
        }
        void WatchWorkshop(string[] paths){
            foreach(var old in workshopWatches.ToArray()){
                if(paths.Contains(old.Path,StringComparer.OrdinalIgnoreCase) && old.EnableRaisingEvents)continue;
                old.Dispose();workshopWatches.Remove(old);
            }
            foreach(var folder in paths){
                if(workshopWatches.Any(w=>String.Equals(w.Path,folder,StringComparison.OrdinalIgnoreCase)))continue;
                try{
                    var watcher=new FileSystemWatcher(folder){
                        IncludeSubdirectories=Path.GetFileName(folder)=="workshop",NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName|NotifyFilters.LastWrite
                    };
                    FileSystemEventHandler changed=delegate(object sender,FileSystemEventArgs e){
                        if(SteamWallpaper.IsWorkshopChange(e.Name,e.ChangeType))WorkshopEvent();
                    };
                    watcher.Created+=changed;watcher.Changed+=changed;watcher.Deleted+=changed;
                    watcher.Renamed+=delegate(object sender,RenamedEventArgs e){
                        if(SteamWallpaper.IsWorkshopChange(e.Name,e.ChangeType) ||
                            SteamWallpaper.IsWorkshopChange(e.OldName,e.ChangeType))WorkshopEvent();
                    };
                    watcher.Error+=delegate{try{watcher.EnableRaisingEvents=false;}catch(ObjectDisposedException){}WorkshopEvent();};
                    workshopWatches.Add(watcher);
                    watcher.EnableRaisingEvents=true;
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            }
        }
        WorkshopRating workshopRating=WorkshopRating.Everyone;
        WorkshopRating VisibleRating {
            get{return filter=="Wallpaper Engine" || filter=="收藏" || filter=="视频"?workshopRating:WorkshopRating.Everyone;}
        }
        void ResetWorkshopRating(){
            SetRatingMenu(false);
            workshopLimit=36;
            workshopRating=WorkshopRating.Everyone;
        }
        void CancelWorkshop(){
            if(ratingLookup!=null){ratingLookup.Cancel();ratingLookup=null;}
            foreach(var watcher in workshopWatches)watcher.Dispose();
            workshopWatches.Clear();
            if(workshopDebounce!=null){workshopDebounce.Stop();workshopDebounce=null;}
            workshopDirty=false;
            if(workshopTimer!=null){workshopTimer.Stop();workshopTimer=null;}
            if(workshopCancel!=null){workshopCancel.Cancel();workshopCancel=null;}
            workshopBusy=false;workshopScanned=false;workshopFailed=false;
            workshopDue=DateTime.MinValue;ResetWorkshopRating();
        }
        async void RefreshWorkshop(){
            if(testing || closing || page!=1 || filter==MotionBgsName || workshopBusy || workshopOverlay!=null ||
               !IsVisible || WindowState==WindowState.Minimized || DateTime.UtcNow<workshopDue)return;
            var source=new CancellationTokenSource();
            var token=source.Token;
            workshopCancel=source;workshopBusy=true;
            workshopDirty=false;
            try{
                var prev=workshop.ToDictionary(i=>i.Id);
                int limit=ContinuousGallery?0:workshopLimit;
                var requested=VisibleRating;
                {
                    var folders=await Task.Run(()=>SteamWallpaper.WatchFolders());
                    if(token.IsCancellationRequested)return;
                    WatchWorkshop(folders);
                }
                var result=await Task.Run(delegate{
                    var items=SteamWallpaper.Scan(SteamWallpaper.Roots(),token);
                    foreach(var item in items){
                        WorkshopItem old;
                        if(item.Rating==requested && prev.TryGetValue(item.Id,out old) &&
                            old.Rating==item.Rating && old.Stamp==item.Stamp && old.Preview==item.Preview)
                            item.Thumb=old.Thumb;
                    }

                    foreach(var item in items.Where(i=>i.Rating==requested).Take(limit)){
                        token.ThrowIfCancellationRequested();
                        if(item.Thumb==null)item.Thumb=item.Load(400);
                    }

                    return items;
                });
                if(token.IsCancellationRequested || closing || page!=1)return;
                if(workshopOverlay!=null || filter==MotionBgsName || !IsVisible || WindowState==WindowState.Minimized){workshopDirty=true;return;}
                FetchRatings(result);
                bool changed=workshopFailed || workshop.Count!=result.Count || !workshop.Zip(result,(a,b)=>
                    a.Id==b.Id && a.Rating==b.Rating && a.Stamp==b.Stamp && a.Title==b.Title &&
                    a.Info==b.Info && a.VideoPath==b.VideoPath && a.ImagePath==b.ImagePath && a.EngineProject==b.EngineProject &&
                    a.Preview==b.Preview).All(x=>x);
                // Keep the instances captured by visible card callbacks on unchanged scans.
                workshopScanned=true;workshopFailed=false;
                if(changed)workshop=result;
                workshopBusy=false;
                if(changed || (workshop.Count==0 && workshopDue==DateTime.MinValue &&
                    (filter=="Wallpaper Engine" || filter=="收藏"))){
                    double offset=workshopViewport==null?0:workshopViewport.VerticalOffset;
                    Draw();
                    if(offset>0 && workshopViewport!=null)workshopViewport.ScrollToVerticalOffset(offset);
                }
            }catch(OperationCanceledException){}
            catch(Exception){
                if(!token.IsCancellationRequested && !workshopFailed){
                    workshopFailed=true;
                    if(workshop.Count==0 && filter=="Wallpaper Engine")Draw();
                    Notify("读取 Steam 壁纸失败，请检查库目录。");
                }
            }
            finally{
                if(workshopCancel==source){
                    workshopBusy=false;workshopCancel=null;workshopDue=DateTime.UtcNow.AddSeconds(workshopWatches.Count==0?1:14);
                    if(workshopDirty && workshopOverlay==null)QueueWorkshopRefresh();
                }
                source.Dispose();
            }
        }
        const string MotionBgsName="MotionBGs";
        const string MotionBgsUrl="https://motionbgs.com/";
        void AddMotionBgsTab(Panel filters){
            var tab=UI.Btn(MotionBgsName,delegate{
                if(filter==MotionBgsName)return;
                ResetWorkshopRating();filter=MotionBgsName;Draw();
                if(motionFolder!=null)ScanMotionDownloads();
            },filter==MotionBgsName,116);
            tab.Height=30;UI.Space(tab,8,0,0,12);
            System.Windows.Automation.AutomationProperties.SetName(tab,MotionBgsName);
            filters.Children.Add(tab);
        }
        void MotionBgsPage(Grid section,bool empty){
            var visit=UI.Btn("",delegate{
                BeginMotionVisit();
                if(!OpenLink(MotionBgsUrl))Notify("无法打开浏览器，请访问 "+MotionBgsUrl);
            },false,108);
            visit.Height=34;visit.HorizontalAlignment=HorizontalAlignment.Right;
            UI.Space(visit,0,0,10,12);
            var row=UI.Row();
            row.Children.Add(UI.T("打开官网",13,"#C9F8F1",true));
            var arrow=Glyph("M4 16 L16 4 M5 4 H16 V15",12,"#C9F8F1");
            UI.Space(arrow,7);row.Children.Add(arrow);
            visit.Content=row;visit.ToolTip=MotionBgsUrl;
            System.Windows.Automation.AutomationProperties.SetName(visit,"打开 MotionBGs 官网");
            section.Children.Add(visit);

            if(!empty)return;
            var glass=WidgetGlass(408,218,28,false);
            glass.IsHitTestVisible=false;
            glass.Width=408;glass.Height=218;glass.HorizontalAlignment=HorizontalAlignment.Center;
            glass.VerticalAlignment=VerticalAlignment.Center;Grid.SetRow(glass,1);
            var content=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var mark=Pane(Glyph("M3 8 C9 1 15 15 21 8 M3 14 C9 7 15 21 21 14 M3 20 C9 13 15 27 21 20",30,"#D8F9FF",2.2),17,0,1);
            mark.Width=54;mark.Height=54;content.Children.Add(mark);
            var title=UI.T(MotionBgsName,24,"#FFFFFF",true);
            UI.Space(title,0,10,0,4);title.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(title);
            var address=UI.T("motionbgs.com",13,"#C0EDF9");
            address.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(address);
            string message=!motionReady?"正在检查下载目录…":motionUnavailable?"无法读取 Windows 下载目录":
                search.Text.Trim().Length>0?"没有匹配的壁纸":"官网下载完成后自动移入 MotionBGs 文件夹";
            var hint=UI.T(message,13,"#EDF5FF");
            hint.HorizontalAlignment=HorizontalAlignment.Center;
            UI.Space(hint,0,18);content.Children.Add(hint);
            glass.Children.Add(content);section.Children.Add(glass);
        }
        void WorkshopToolbar(Grid section){
            if(workshopTimer==null && !testing){
                // A brief pass through this tab should not create watchers for every Steam library.
                workshopTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(140)};
                workshopTimer.Tick+=delegate{
                    if(workshopTimer==null)return;
                    if(workshopTimer.Interval.TotalMilliseconds<1000)workshopTimer.Interval=TimeSpan.FromSeconds(1);
                    if(IsVisible && WindowState!=WindowState.Minimized)RefreshWorkshop();
                };
                workshopTimer.Start();
            }
            AddSteamEntry(section);
            if(workshopTab==null){SetRatingMenu(false);return;}

            var options=new StackPanel();
            AddRating(options,WorkshopRating.Everyone,"大众级","Everyone · 作者标为大众级");
            AddRating(options,WorkshopRating.Questionable,"家长指导级","Questionable · 可能含敏感内容");
            AddRating(options,WorkshopRating.Mature,"限制级","Mature · 仅限成人");
            // Sample only the scrolling cards, never the menu itself.
            var glass=new Grid{Background=UI.B("#263653")};
            UI.Round(glass,13);
            var sample=new VisualBrush(workshopViewport){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
            glass.Children.Add(new Border{Background=sample,Opacity=.65,Effect=new System.Windows.Media.Effects.BlurEffect{Radius=19}});
            glass.Children.Add(UI.Box("#64223054",13,null));
            glass.Children.Add(Pane(options,13,6,1));
            ratingMenu=glass;
            glass.Width=178;glass.VerticalAlignment=VerticalAlignment.Top;
            glass.HorizontalAlignment=HorizontalAlignment.Left;
            Grid.SetRow(glass,1);Panel.SetZIndex(glass,5);
            section.Children.Add(glass);
            var anchor=workshopTab;
            glass.SizeChanged+=delegate{
                double x=anchor.TranslatePoint(new Point(),section).X;
                UI.Space(glass,x,-7);
                sample.Viewbox=new Rect(x,-7,glass.ActualWidth,glass.ActualHeight);
            };
            SetRatingMenu(ratingOpen);
        }
        void AddRatingTab(Panel filters,string name,double width){
            bool selected=filter==name;
            var tab=UI.Btn("",delegate{
                if(filter==name){SetRatingMenu(!ratingOpen);return;}
                ResetWorkshopRating();filter=name;ratingOpen=true;
                workshopDue=DateTime.MinValue;RefreshWorkshop();Draw();
            },selected,width);
            var label=UI.Row();
            label.Children.Add(UI.T(name,13,selected?"#13213C":"#F5F8FF",true));
            var arrow=Glyph("M2 3 L8 10 L14 3",12,selected?"#13213C":"#F5F8FF",2);
            arrow.RenderTransformOrigin=new Point(.5,.5);
            var transform=new ScaleTransform(1,1);
            arrow.RenderTransform=transform;
            UI.Space(arrow,9);label.Children.Add(arrow);
            tab.Content=label;tab.ToolTip="展开壁纸分级";
            System.Windows.Automation.AutomationProperties.SetName(tab,name);
            tab.Height=30;UI.Space(tab,8,0,0,12);filters.Children.Add(tab);
            if(selected){workshopTab=tab;ratingArrow=transform;}
        }
        bool ratingOpen;
        Button workshopTab;
        Grid ratingMenu;
        ScaleTransform ratingArrow;
        void SetRatingMenu(bool open){
            ratingOpen=open && ratingMenu!=null;
            if(ratingMenu!=null)ratingMenu.Visibility=ratingOpen?Visibility.Visible:Visibility.Collapsed;
            if(ratingArrow!=null)ratingArrow.ScaleY=ratingOpen?-1:1;
            if(workshopTab!=null)workshopTab.ToolTip=ratingOpen?"收起分级":"展开壁纸分级";
            nextVisibility=0;
        }
        bool InWorkshopGroup(WorkshopItem item,WorkshopRating rating){
            if(item.Rating!=rating)return false;
            if(filter=="视频")return item.Type=="视频";
            if(filter=="收藏")return lib.WorkshopStars.Contains(item.Id);
            if(filter=="图片")return item.ImagePath!=null;
            return true;
        }
        void AddRating(Panel row,WorkshopRating rating,string title,string tip){

            int count=workshop.Count(i=>InWorkshopGroup(i,rating));
            if(filter=="视频" && rating==WorkshopRating.Everyone)count+=lib.Items.Count(i=>i.Video)+ExtraMotionCount();
            if(filter=="收藏" && rating==WorkshopRating.Everyone)count+=lib.Items.Count(i=>i.Starred);
            string text=title+"  "+count;
            bool active=workshopRating==rating;
            var option=UI.Btn(text,delegate{
                SetRatingMenu(false);
                if(workshopRating==rating)return;
                workshopRating=rating;workshopLimit=36;Draw();
            },active,164);
            option.Height=32;option.ToolTip=tip;option.Tag=rating;
            {
                var line=new Grid{Width=140};
                line.Children.Add(new TextBlock{Text=title,HorizontalAlignment=HorizontalAlignment.Left});
                line.Children.Add(new TextBlock{Text=count.ToString(),HorizontalAlignment=HorizontalAlignment.Right});
                option.Content=line;
                if(!active)option.Background=Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetName(option,text);
                UI.Space(option,0,1,0,1);
            }
            row.Children.Add(option);
        }

        Button AddGalleryCard(Panel cards,double width,WorkshopItem item,string caption=null){
            var grid=new Grid{Width=width,Height=width*.5625,Background=UI.B("#22324D")};
            UI.Round(grid,14);
            var pic=new Image{Source=item.Thumb,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Stretch=Stretch.UniformToFill};
            grid.Children.Add(pic);
            AttachLive(item,grid,false,item.Local==null && ContinuousGallery?pic:null);
            if(!ContinuousGallery && item.Thumb==null && item.Preview!=null)LoadWorkshopImage(item,pic,400);
            grid.Children.Add(new Border{Background=UI.Shade()});
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(15,0,12,13)};
            words.Children.Add(UI.T(item.Title,15,"#FFFFFF",true));
            words.Children.Add(UI.T(caption??item.Info,11,"#CEE8FF"));
            grid.Children.Add(words);
            if(item.Local!=null?item.Local.Starred:lib.WorkshopStars.Contains(item.Id)){
                var badge=UI.T("♥",20,"#FFC0D5");badge.HorizontalAlignment=HorizontalAlignment.Right;
                badge.VerticalAlignment=VerticalAlignment.Top;UI.Space(badge,0,8,12);grid.Children.Add(badge);
            }
            var b=UI.Btn("",delegate{WorkshopPreview(item);},false,width);b.Tag=item;
            b.Content=grid;b.Height=grid.Height;b.ToolTip=item.Local==null?item.Title+"\nWallpaper Engine · "+item.Id:item.Title;
            System.Windows.Automation.AutomationProperties.SetName(b,item.Title+" "+item.Info);
            UI.Space(b,9,8,9,12);Hover(b);cards.Children.Add(b);
            return b;
        }
        void WorkshopCards(Panel cards,double width){
            var matches=workshop.Where(i=>InWorkshopGroup(i,VisibleRating) &&
                Matches(i.Title+" "+i.Id+" Wallpaper Engine "+i.Info)).ToList();
            foreach(var entry in ContinuousGallery?matches:matches.Take(workshopLimit)){
                AddGalleryCard(cards,width,entry);
            }
            if(!ContinuousGallery && matches.Count>workshopLimit){
                var more=UI.Btn("再显示 36 张",delegate{workshopLimit+=36;Draw();},false,width);
                UI.Space(more,9,14);cards.Children.Add(more);
            }
            if((filter=="Wallpaper Engine" || filter=="收藏") && cards.Children.Count==0){
                string message=workshopFailed?"读取失败":!workshopScanned?"正在读取…":
                    workshop.Any(i=>i.Rating==WorkshopRating.Unrated)?"正在核对分级…":
                    search.Text.Length>0?"没有匹配的壁纸":filter=="收藏"?"暂无收藏":"无壁纸";
                var panel=WidgetGlass(232,114,24,false);
                panel.Width=232;panel.Height=114;panel.IsHitTestVisible=false;
                panel.VerticalAlignment=VerticalAlignment.Center;panel.HorizontalAlignment=HorizontalAlignment.Center;
                var content=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var icon=Glyph("M5 3 H19 Q22 3 22 6 V18 Q22 21 19 21 H5 Q2 21 2 18 V6 Q2 3 5 3 Z M2 17 L9 10 L15 16 L18 13 L22 17 M16 8 A1.4 1.4 0 1 1 16.01 8",30,"#E3F3FF",1.7);
                content.Children.Add(icon);
                var title=UI.T(message,17,"#FFFFFF",true);title.HorizontalAlignment=HorizontalAlignment.Center;
                UI.Space(title,0,9);content.Children.Add(title);panel.Children.Add(content);
                Grid.SetRow(panel,1);
                ((Grid)workshopViewport.Parent).Children.Add(panel);
            }
        }

        async void LoadWorkshopImage(WorkshopItem item,Image view,int width){
            var bmp=await Task.Run(()=>item.Load(width));
            if(width==400)item.Thumb=bmp;
            view.Source=bmp??item.Thumb;
        }
    }
}
