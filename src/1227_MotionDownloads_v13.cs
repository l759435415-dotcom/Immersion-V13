using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace Immersion {
    // Only read the browser's origin metadata for MP4s in the Windows Downloads folder.
    internal static class MotionDownloads {
        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr result);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,IntPtr security,
            FileMode mode,uint flags,IntPtr template);

        internal static string Folder(){
            var id=new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr result;
            int hr=SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out result);
            try{return hr==0?Marshal.PtrToStringUni(result):null;}
            finally{Marshal.FreeCoTaskMem(result);}
        }
        internal static bool FromSite(string path){
            // .NET Framework FileStream does not accept NTFS stream names as paths.
            using(var handle=CreateFileW(path+":Zone.Identifier",0x80000000,FileShare.ReadWrite|FileShare.Delete,
                  IntPtr.Zero,FileMode.Open,0,IntPtr.Zero)){
                if(handle.IsInvalid)return false;
                using(var input=new FileStream(handle,FileAccess.Read)){
                    if(input.Length>32768)return false;
                    using(var reader=new StreamReader(input,Encoding.UTF8,true)){
                        bool zone=false,referrer=false;
                        string line;
                        while((line=reader.ReadLine())!=null){
                            line=line.Trim();
                            if(line.StartsWith("[")){zone=line.Equals("[ZoneTransfer]",StringComparison.OrdinalIgnoreCase);continue;}
                            if(!zone)continue;
                            int eq=line.IndexOf('=');
                            if(eq<0)continue;
                            string key=line.Substring(0,eq).Trim();
                            bool host=key.Equals("HostUrl",StringComparison.OrdinalIgnoreCase);
                            if(!host && !key.Equals("ReferrerUrl",StringComparison.OrdinalIgnoreCase))continue;
                            string value=line.Substring(eq+1).Trim().TrimEnd('\0');
                            if(value.StartsWith("blob:",StringComparison.OrdinalIgnoreCase))value=value.Substring(5);
                            Uri url;
                            if(!Uri.TryCreate(value,UriKind.Absolute,out url))continue;
                            bool match=(url.Scheme=="https" || url.Scheme=="http") &&
                                (url.Host=="motionbgs.com" || url.Host.EndsWith(".motionbgs.com",StringComparison.OrdinalIgnoreCase));
                            // CDN downloads can carry an unrelated HostUrl and the official page as ReferrerUrl.
                            if(match)referrer=true;
                        }
                        return referrer;
                    }
                }
            }
        }
        // Read only top-level box headers. A partial download can already have a final .mp4 name.
        internal static bool Complete(FileInfo file){
            // A browser may leave a sibling temporary file. A final file still has
            // to pass its own origin, writer-lock and MP4 container checks.
            if(File.Exists(file.FullName+".part"))return false;
            using(var s=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                var h=new byte[8];
                bool type=false,movie=false,data=false;
                for(int i=0;i<4096 && s.Position<s.Length;i++){
                    long start=s.Position;
                    if(s.Read(h,0,8)!=8)return false;
                    long size=((long)h[0]<<24)+((long)h[1]<<16)+((long)h[2]<<8)+h[3];
                    string kind=Encoding.ASCII.GetString(h,4,4);
                    if(size==1){
                        if(s.Read(h,0,8)!=8 || h[0]>=128)return false;
                        size=0;foreach(byte b in h)size=(size<<8)|b;
                    }else if(size==0)size=s.Length-start;
                    if(size<s.Position-start || size>s.Length-start)return false;
                    if(kind=="ftyp")type=true;
                    if(kind=="moov")movie=true;
                    if(kind=="mdat" && size>s.Position-start)data=true;
                    s.Position=start+size;
                }
                return type && movie && data && s.Position==s.Length;
            }
        }
        internal static string EdgeFolder(){
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp","MicrosoftEdgeDownloads");
        }
        internal static FileInfo[] Scan(string folder,string edge){
            var downloads=ScanFolder(folder);
            var files=new List<FileInfo>(downloads??new FileInfo[0]);
            // Edge can open a download directly from a per-download GUID directory.
            // Compare content in MotionArchive, even when names and lengths match.
            try{
                if(!String.IsNullOrEmpty(edge) && Directory.Exists(edge) &&
                    (File.GetAttributes(edge)&FileAttributes.ReparsePoint)==0){
                    foreach(var dir in new DirectoryInfo(edge).EnumerateDirectories()){
                        Guid id;
                        if(!Guid.TryParseExact(dir.Name,"D",out id) || (dir.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                        foreach(var file in ScanFolder(dir.FullName)??new FileInfo[0]){
                            if(!files.Any(f=>String.Equals(f.FullName,file.FullName,StringComparison.OrdinalIgnoreCase)))
                                files.Add(file);
                        }
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            if(downloads==null && files.Count==0)return null;
            return files.OrderByDescending(f=>f.LastWriteTimeUtc).ThenBy(f=>f.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        static FileInfo[] ScanFolder(string folder){
            var found=new List<FileInfo>();
            if(String.IsNullOrEmpty(folder))return null;
            try{
                foreach(var f in new DirectoryInfo(folder).EnumerateFiles("*.mp4",SearchOption.TopDirectoryOnly)){
                    try{
                        if(!String.Equals(f.Extension,".mp4",StringComparison.OrdinalIgnoreCase) ||
                           (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Temporary))!=0 ||
                           f.Length==0 || !FromSite(f.FullName) || !Complete(f))continue;
                        found.Add(f);
                    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
                }
                return found.ToArray();
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(ArgumentException){return null;}
        }
    }

    internal partial class Main {
        readonly DispatcherTimer motionScanTimer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Dictionary<string,FileSystemWatcher> motionWatches=new Dictionary<string,FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        string motionFolder,motionEdge,motionWaiting;
        bool systemDownloads;
        DateTime motionTrackingUntil;
        void BeginMotionVisit(){
            motionTrackingUntil=DateTime.UtcNow.AddMinutes(15);
            if(motionFolder!=null)MotionFileChanged();
        }
        FileInfo[] motionFiles=new FileInfo[0];
        bool motionBusy,motionPending,motionReady,motionUnavailable,motionRedraw;
        int motionQueued,motionRetries;
        bool motionNeedsSave;
        FileSystemWatcher edgeParent;
        bool MotionPage {
            get{return page==1 && (filter==MotionBgsName ||
                ((filter=="全部" || filter=="视频") && VisibleRating==WorkshopRating.Everyone));}
        }
        internal async void StartMotionDownloads(string folder=null,string edge=null){
            if(folder==null){
                systemDownloads=true;
                edge=MotionDownloads.EdgeFolder();
                folder=await Task.Run(()=>MotionDownloads.Folder());
            }
            if(closing)return;
            motionFolder=folder;motionEdge=edge;
            motionScanTimer.Tick+=delegate{ScanMotionDownloads();};
            Closed+=delegate{
                motionScanTimer.Stop();
                foreach(var watch in motionWatches.Values)watch.Dispose();
                motionWatches.Clear();
                if(edgeParent!=null)edgeParent.Dispose();
            };
            ScanMotionDownloads();
        }
        void MotionFileChanged(){
            if(Interlocked.Exchange(ref motionQueued,1)!=0 || Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                Interlocked.Exchange(ref motionQueued,0);
                if(closing)return;
                // A rename can precede browser metadata and closure of its write handle.
                motionRetries=4;
                if(motionBusy){motionPending=true;return;}
                if(motionScanTimer.IsEnabled && motionScanTimer.Interval.TotalMilliseconds<=400)return;
                ScheduleMotionScan(100);
            }));
        }
        void ScheduleMotionScan(int ms){
            motionScanTimer.Stop();
            motionScanTimer.Interval=TimeSpan.FromMilliseconds(ms);
            motionScanTimer.Start();
        }
        void WatchEdgeRoot(){
            if(String.IsNullOrEmpty(motionEdge) || edgeParent!=null)return;
            // Only observe the creation/removal of this directory, never other temp contents.
            try{
                var root=new DirectoryInfo(motionEdge);
                if(root.Parent==null || !root.Parent.Exists)return;
                edgeParent=new FileSystemWatcher(root.Parent.FullName,root.Name){NotifyFilter=NotifyFilters.DirectoryName};
                FileSystemEventHandler changed=delegate{ResetEdgeWatch();};
                edgeParent.Created+=changed;edgeParent.Deleted+=changed;
                edgeParent.Renamed+=delegate{ResetEdgeWatch();};
                edgeParent.Error+=delegate{ResetEdgeWatch();};
                edgeParent.EnableRaisingEvents=true;
            }catch(Exception){if(edgeParent!=null)edgeParent.Dispose();edgeParent=null;}
        }
        void ResetEdgeWatch(){
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                if(closing)return;
                FileSystemWatcher old;
                if(motionWatches.TryGetValue(motionEdge,out old)){
                    motionWatches.Remove(motionEdge);old.Dispose();
                }
                if(edgeParent!=null){edgeParent.Dispose();edgeParent=null;}
                MotionFileChanged();
            }));
        }
        void WatchMotionFolder(string path,bool nested){
            if(String.IsNullOrEmpty(path) || !Directory.Exists(path) || motionWatches.ContainsKey(path))return;
            FileSystemWatcher watch=null;
            try{
                if((nested || String.Equals(path,Path.Combine(lib.Folder,MotionBgsName),StringComparison.OrdinalIgnoreCase)) &&
                   (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
                watch=new FileSystemWatcher(path){
                    IncludeSubdirectories=nested,NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size|
                        NotifyFilters.Attributes|(nested?NotifyFilters.DirectoryName:0)};
                FileSystemEventHandler changed=delegate(object sender,FileSystemEventArgs e){
                    if(MotionEvent(e.Name,nested))MotionFileChanged();
                };
                watch.Created+=changed;watch.Changed+=changed;watch.Deleted+=changed;
                watch.Renamed+=delegate(object sender,RenamedEventArgs e){
                    if(MotionEvent(e.Name,nested) || MotionEvent(e.OldName,nested))MotionFileChanged();
                };
                watch.Error+=delegate{Dispatcher.BeginInvoke(new Action(delegate{
                    if(closing)return;
                    FileSystemWatcher active;
                    if(motionWatches.TryGetValue(path,out active) && active==watch){
                        motionWatches.Remove(path);watch.Dispose();
                    }
                    MotionFileChanged();
                }));};
                watch.EnableRaisingEvents=true;
                motionWatches.Add(path,watch);
            }catch(Exception){
                if(watch!=null)watch.Dispose();
            }
        }
        static bool MotionEvent(string name,bool nested){
            if(String.IsNullOrEmpty(name))return false;
            Guid id;
            return name.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith(".mp4.part",StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith(".mp4.crdownload",StringComparison.OrdinalIgnoreCase) ||
                   (nested && Guid.TryParseExact(name,"D",out id));
        }
        async void ScanMotionDownloads(){
            motionScanTimer.Stop();
            if(closing)return;
            if(motionBusy){motionPending=true;return;}
            motionBusy=true;
            try{
                if(systemDownloads && (String.IsNullOrEmpty(motionFolder) || !Directory.Exists(motionFolder))){
                    motionFolder=await Task.Run(()=>MotionDownloads.Folder());
                    if(closing)return;
                }
                WatchMotionFolder(motionFolder,false);
                var archivePath=Path.Combine(lib.Folder,MotionBgsName);
                WatchMotionFolder(archivePath,false);
                WatchEdgeRoot();
                WatchMotionFolder(motionEdge,true);
                var result=await Task.Run(()=>motionArchive.Sync(lib.Folder,motionFolder,motionEdge));
                if(closing)return;
                // The initial sync may have created the archive on a clean installation.
                WatchMotionFolder(archivePath,false);
                var files=result.Files;
                bool unavailable=result.Unavailable;
                RememberMotionPaths(result.Saved);
                if(!restoring && workshopOverlay==null)MigrateMotionPaths(motionPaths);
                bool statusChanged=motionWaiting!=result.Waiting || !motionUnsaved.SetEquals(result.Pending);
                statusChanged|=motionNeedsSave!=result.NeedsSave;
                motionWaiting=result.Waiting;motionNeedsSave=result.NeedsSave;
                motionUnsaved.Clear();motionUnsaved.UnionWith(result.Pending);

                bool changed=!motionReady || motionUnavailable!=unavailable || files.Length!=motionFiles.Length ||
                    !files.Zip(motionFiles,(a,b)=>a.FullName==b.FullName && a.LastWriteTimeUtc==b.LastWriteTimeUtc && a.Length==b.Length).All(x=>x);
                motionReady=true;motionUnavailable=unavailable;motionFiles=files;
                if((changed || (statusChanged && filter==MotionBgsName)) && IsVisible && MotionPage){
                    motionRedraw=true;RefreshMotionList();
                }
            }catch(Exception){
                if(!closing && !motionUnavailable){
                    motionUnavailable=true;motionReady=true;
                    Notify("MotionBGs 保存失败，请检查磁盘空间或文件夹权限。");
                }
            }finally{
                motionBusy=false;
                if(!closing){
                    bool retry=motionSavePending || motionUnsaved.Count!=0 || motionPaths.Count!=0;
                    bool missing=motionFolder==null || !motionWatches.ContainsKey(motionFolder) ||
                        (motionEdge!=null && edgeParent==null && !motionWatches.ContainsKey(motionEdge));
                    int delay=60000;
                    if(retry || missing)delay=4000;
                    if(motionWaiting!=null || DateTime.UtcNow<motionTrackingUntil)delay=motionNeedsSave?5000:2000;
                    if(motionPending)delay=100;
                    else if(motionRetries>0){
                        delay=Math.Min(delay,350<<(4-motionRetries));motionRetries--;
                    }
                    ScheduleMotionScan(delay);
                }
                motionPending=false;
            }
        }
        void RefreshMotionList(){
            if(!motionRedraw || workshopOverlay!=null || closing || !IsVisible || !MotionPage ||
               WindowState==System.Windows.WindowState.Minimized)return;
            double offset=workshopViewport==null?0:workshopViewport.VerticalOffset;
            Draw();
            if(workshopViewport!=null && offset>0)workshopViewport.ScrollToVerticalOffset(offset);
        }
        int ExtraMotionCount(){
            if(motionFiles.Length==0)return 0;
            var known=new HashSet<string>(lib.Items.Where(s=>s.Video).Select(s=>s.FileName),StringComparer.OrdinalIgnoreCase);
            return motionFiles.Count(f=>!known.Contains(f.FullName));
        }
        void AddMotionCard(Panel cards,double width,WorkshopItem item,bool localMenu){
            if(!Matches(item.Title+" MotionBGs 视频 "+item.Info))return;
            var button=AddGalleryCard(cards,width,item,"MotionBGs  ·  已保存");
            if(localMenu)button.ContextMenu=LocalMenu(item.Local);
        }
        Dictionary<Scene,WorkshopItem> MotionCards(Panel cards,double width){
            motionRedraw=false;
            if(filter==MotionBgsName && (motionWaiting!=null || motionUnsaved.Count!=0)){
                bool waiting=motionWaiting!=null;
                var label=waiting?(motionNeedsSave?"请在浏览器中确认保存":"正在下载壁纸"):"暂时无法移入，稍后重试";
                var tile=WidgetGlass((int)width,(int)(width*.5625),14,false);
                tile.Width=width;tile.Height=width*.5625;UI.Space(tile,9,8,9,12);
                var content=new StackPanel{VerticalAlignment=System.Windows.VerticalAlignment.Center,Margin=new System.Windows.Thickness(14)};
                var title=UI.T(label,15,"#FFFFFF",true);
                title.TextWrapping=System.Windows.TextWrapping.Wrap;
                content.Children.Add(title);
                var detail=UI.T(motionWaiting??"已保留原文件",12,"#C9F8F1");
                detail.TextTrimming=System.Windows.TextTrimming.CharacterEllipsis;
                UI.Space(detail,0,7);content.Children.Add(detail);
                if(waiting && motionNeedsSave){
                    var help=UI.T("按 Ctrl + J 查看下载，若有「保存」请点击。保存后会自动加入。",12,"#E1EFFB");
                    help.TextWrapping=System.Windows.TextWrapping.Wrap;
                    UI.Space(help,0,6);content.Children.Add(help);
                }
                tile.Children.Add(content);cards.Children.Add(tile);
            }
            // Both views use the verified archive. In mixed lists, keep existing
            // library entries in their original slots without emitting a second card.
            var registered=new Dictionary<Scene,WorkshopItem>();
            var known=new Dictionary<string,Scene>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in lib.Items)if(entry.Video)known[entry.FileName]=entry;
            foreach(var file in motionFiles){
                Scene scene;
                bool inLibrary=known.TryGetValue(file.FullName,out scene);
                if(!inLibrary)scene=new Scene{Title=Path.GetFileNameWithoutExtension(file.Name),
                    FileName=file.FullName,Video=true,Category="视频"};
                var item=LocalItem(scene);
                if(inLibrary && filter!=MotionBgsName)registered[scene]=item;
                else AddMotionCard(cards,width,item,false);
            }
            return registered;
        }
    }
}