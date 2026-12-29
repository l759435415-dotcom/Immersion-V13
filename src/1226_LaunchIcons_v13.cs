using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Immersion {
    // Shell icon extraction runs in a dedicated STA. No thumbnails of target documents.
    internal sealed class LaunchIcons : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Size {public int x,y;}
        [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory {
            [PreserveSig] int GetImage(Size size,uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IImageFactory item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bmp);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path,uint attr,out ShellInfo info,uint size,uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct ShellInfo {
            public IntPtr handle;
            public int index;
            public uint attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string type;
        }
        static BitmapSource Load(string path) {
            IntPtr bitmap=IntPtr.Zero;
            IImageFactory factory=null;
            try {
                var id=typeof(IImageFactory).GUID;
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out factory)==0 && factory!=null &&
                   factory.GetImage(new Size{x=64,y=64},5,out bitmap)==0 && bitmap!=IntPtr.Zero){
                    var result=Imaging.CreateBitmapSourceFromHBitmap(bitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    result.Freeze();return result;
                }
            } catch(ExternalException) {
                // Some links provide only their legacy icon.
            } finally {
                if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
                if(factory!=null)Marshal.ReleaseComObject(factory);
            }
            ShellInfo info;
            SHGetFileInfo(path,0,out info,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x100);
            if(info.handle==IntPtr.Zero)return null;
            try{
                var source=Imaging.CreateBitmapSourceFromHIcon(info.handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();return source;
            }finally{DestroyIcon(info.handle);}
        }

        // The Dock owns this snapshot. A popup only subscribes for its visible page.
        sealed class Entry {
            internal string Path;
            internal long Modified,Length;
            internal BitmapSource Image;
            internal bool Loading;
        }
        readonly Library library;
        readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
        readonly DispatcherTimer debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
        readonly StringComparer paths=StringComparer.OrdinalIgnoreCase;
        Dictionary<string,Entry> cache=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string,Action<BitmapSource>> visible;
        string[] roots;
        bool scanning,again;
        volatile bool stopped;
        internal event Action Changed;
        internal string[] Files {get;private set;}
        internal int Unavailable {get;private set;}

        internal LaunchIcons(Library data){
            library=data;
            debounce.Tick+=delegate{debounce.Stop();Refresh();};
        }
        internal void Start(){
            if(roots!=null || stopped)return;
            roots=DesktopShortcuts.Roots();
            foreach(string root in roots.Distinct(paths)){
                if(String.IsNullOrEmpty(root))continue;
                try{
                    var watch=new FileSystemWatcher(root);
                    watchers.Add(watch);
                    watch.NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size;
                    watch.Created+=OnShortcut;watch.Deleted+=OnShortcut;watch.Changed+=OnShortcut;
                    watch.Renamed+=OnShortcut;watch.Error+=delegate{Schedule();};
                    watch.EnableRaisingEvents=true;
                }catch(Exception){ /* Refresh on open also covers unavailable desktop folders. */ }
            }
            Refresh();
        }
        void OnShortcut(object sender,FileSystemEventArgs e){
            var rename=e as RenamedEventArgs;
            if(DesktopShortcuts.IsLink(e.FullPath) || (rename!=null && DesktopShortcuts.IsLink(rename.OldFullPath)))Schedule();
        }
        void Schedule(){
            if(stopped || ui.HasShutdownStarted)return;
            ui.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                if(stopped)return;
                debounce.Stop();debounce.Start();
            }));
        }
        // Metadata only. Do not discard unchanged Shell images or rebuild an unchanged page.
        internal async void Refresh(){
            if(stopped || roots==null)return;
            if(scanning){again=true;return;}
            scanning=true;
            int failed=0;
            var extra=library.Apps.ToArray();
            Entry[] snapshot;
            try{
                snapshot=await Task.Run(delegate{
                    var links=DesktopShortcuts.Scan(roots,new string[0],out failed);
                    var result=new List<Entry>();
                    foreach(string path in links.Concat(extra.Where(File.Exists)).Distinct(paths)){
                        var item=new Entry{Path=path};
                        try{
                            var info=new FileInfo(path);
                            item.Modified=info.LastWriteTimeUtc.Ticks;item.Length=info.Length;
                        }catch(IOException){continue;}
                         catch(UnauthorizedAccessException){failed++;continue;}
                        result.Add(item);
                    }
                    return result.ToArray();
                });
            }catch(Exception){failed=1;snapshot=new Entry[0];}
            scanning=false;
            if(stopped)return;
            if(again){again=false;Refresh();return;}
            if(failed>0 && snapshot.Length==0 && Files!=null && Files.Length>0)return;
            var next=new Dictionary<string,Entry>(paths);
            var files=snapshot.Select(x=>x.Path).ToArray();
            bool changed=Files==null || !Files.SequenceEqual(files) || Unavailable!=failed;
            var missing=new List<Entry>();
            foreach(var item in snapshot){
                Entry entry;
                if(!cache.TryGetValue(item.Path,out entry) || entry.Modified!=item.Modified || entry.Length!=item.Length){
                    entry=item;changed=true;
                }
                next.Add(item.Path,entry);
                if(entry.Image==null && !entry.Loading){entry.Loading=true;missing.Add(entry);}
            }
            cache=next;Files=files;Unavailable=failed;
            if(changed && Changed!=null)Changed();
            if(missing.Count!=0)Preload(missing);
        }
        internal BitmapSource Get(string path){
            Entry entry;
            return cache.TryGetValue(path,out entry)?entry.Image:null;
        }
        internal void Show(Dictionary<string,Action<BitmapSource>> pending){visible=pending;}

        // One short-lived STA, in launchpad order. Never hold on to a closed window.
        readonly Queue<Entry> queue=new Queue<Entry>();
        bool busy;
        void Preload(List<Entry> missing){
            lock(queue){
                foreach(var entry in missing)queue.Enqueue(entry);
                if(busy)return;
                busy=true;
            }
            var thread=new Thread(Extract){IsBackground=true,Priority=ThreadPriority.BelowNormal};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        void Extract(){
            while(!stopped){
                Entry entry;
                lock(queue){
                    if(queue.Count==0){busy=false;return;}
                    entry=queue.Dequeue();
                }
                BitmapSource image=null;
                try{image=Load(entry.Path);}catch(Exception){ /* Retry unavailable icons on a later refresh. */ }
                if(stopped || ui.HasShutdownStarted)return;
                ui.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    Entry current;
                    if(stopped || !cache.TryGetValue(entry.Path,out current) || current!=entry)return;
                    entry.Loading=false;entry.Image=image;
                    Action<BitmapSource> set;
                    if(image!=null && visible!=null && visible.TryGetValue(entry.Path,out set)){
                        visible.Remove(entry.Path);set(image);
                    }
                }));
            }
        }
        public void Dispose(){
            stopped=true;debounce.Stop();visible=null;Changed=null;
            foreach(var watch in watchers)watch.Dispose();
            watchers.Clear();cache.Clear();
            lock(queue)queue.Clear();
        }
    }
}
