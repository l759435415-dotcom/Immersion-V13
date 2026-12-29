using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.Foundation;

namespace Immersion {
    // Windows displays this still before Explorer and the video renderer are ready.
    // Keep two slots so a failed conversion never modifies the active wallpaper.
    internal sealed class LoginBackdrop {
        readonly string folder,original,left,right,receipt;
        readonly Func<string> current;
        readonly Action<string> apply;
        readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
        int revision;
        [ComImport,Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor,[MarshalAs(UnmanagedType.LPWStr)] string file);
        }
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool GetBackground(uint action,uint size,StringBuilder value,uint flags);
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool SetBackground(uint action,uint size,string value,uint flags);
        internal static string Read(){
            var path=new StringBuilder(32768);
            if(!GetBackground(0x73,(uint)path.Capacity,path,0))throw new IOException();
            return path.ToString();
        }
        internal static void Set(string file){
            // Let Explorer refresh its per-desktop image as well as the profile.
            if(!String.IsNullOrEmpty(file)){
                try{
                    var type=Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"),true);
                    var shell=(IDesktopWallpaper)Activator.CreateInstance(type);
                    try{shell.SetWallpaper(null,file);}
                    finally{Marshal.ReleaseComObject(shell);}
                    return;
                }catch(COMException){}catch(InvalidCastException){}
            }
            if(!SetBackground(0x14,0,file,3))throw new IOException("Windows could not set the wallpaper.");
        }
        internal LoginBackdrop(string data,Func<string> read=null,Action<string> write=null){
            folder=Path.Combine(data,"LoginBackdrop");
            original=Path.Combine(folder,"original.txt");
            receipt=Path.Combine(folder,"active-frame.txt");
            left=Path.Combine(folder,"frame-a.png");right=Path.Combine(folder,"frame-b.png");
            current=read??Read;apply=write??Set;
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        bool Owns(string file){return Same(file,left)||Same(file,right);}
        static string Stamp(string path){
            var file=new FileInfo(path);
            return file.FullName+"|"+file.Length+"|"+file.LastWriteTimeUtc.Ticks;
        }
        static string Source(Scene scene){
            if(scene.Id>0)return "resource:"+scene.Id+"|"+typeof(Scene).Module.ModuleVersionId;
            return Stamp(scene.Origin!=null && scene.Origin.EngineProject!=null?scene.Origin.Preview:scene.FileName);
        }
        static string Token(string source,string frame){
            using(var hash=System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(source+"|"+Stamp(frame))));
        }
        bool Matches(string source,string frame){
            return Owns(frame) && File.Exists(frame) && File.Exists(receipt) &&
                File.ReadAllText(receipt)==Token(source,frame);
        }
        async Task<bool> ApplyChecked(string path,string previous,int request){
            // Shell updates can finish asynchronously. Never fight a manual change.
            for(int attempt=0;attempt<2;attempt++){
                if(request!=Volatile.Read(ref revision))return false;
                string before=current();
                if(Same(before,path))return true;
                if(!Same(before,previous))return false;
                apply(path);
                for(int n=0;n<6;n++){
                    await Task.Delay(100);
                    if(request!=Volatile.Read(ref revision))return false;
                    var actual=current();
                    if(Same(actual,path)){
                        if(n>=1)return true;
                    }else if(!Same(actual,previous))return false;
                }
            }
            return false;
        }
        void Remember(string file){
            if(Owns(file)){
                if(!File.Exists(original))throw new IOException("Missing original background.");
                return;
            }
            // Explorer rewrites TranscodedWallpaper when a new image is applied.
            if(file.Length>0 && File.Exists(file)){
                string ext=Path.GetExtension(file);
                if(String.IsNullOrEmpty(ext))ext=".jpg";
                var copy=Path.Combine(folder,"previous"+ext);
                if(!Same(file,copy))File.Copy(file,copy,true);
                if(Path.GetFileName(file).StartsWith("TranscodedWallpaper",StringComparison.OrdinalIgnoreCase))file=copy;
                File.WriteAllText(Path.Combine(folder,"fallback.txt"),Path.GetFileName(copy));
            }else if(file.Length!=0)throw new IOException();
            File.WriteAllText(original,file);
        }
        // The framework compiler binds directly to Windows' individual WinMD files.
        static async Task<T> Result<T>(IAsyncOperation<T> op){
            try{
                for(int n=0;op.Status==AsyncStatus.Started;n++){
                    if(n>=500){op.Cancel();throw new TimeoutException();}
                    await Task.Delay(20);
                }
                return op.GetResults();
            }finally{if(op.Status!=AsyncStatus.Started)op.Close();}
        }
        static async Task<BitmapSource> Picture(Scene scene){
            if(!scene.Video)return scene.Origin!=null && scene.Origin.EngineProject!=null?
                scene.Origin.Load(1920):scene.Load(2560);
            var file=await Result(StorageFile.GetFileFromPathAsync(scene.FileName));
            var clip=await Result(MediaClip.CreateFromFileAsync(file));
            var movie=new MediaComposition();
            movie.Clips.Add(clip);
            var size=clip.GetVideoEncodingProperties();
            double scale=Math.Min(1.0,3840.0/Math.Max(size.Width,size.Height));
            using(var frame=await Result(movie.GetThumbnailAsync(TimeSpan.Zero,(int)(size.Width*scale),(int)(size.Height*scale),VideoFramePrecision.NearestFrame)))
            using(var reader=new DataReader(frame)){
                if(frame.Size<1 || frame.Size>64*1024*1024)throw new IOException();
                var op=reader.LoadAsync((uint)frame.Size);
                for(int n=0;op.Status==AsyncStatus.Started;n++){
                    if(n>=500){op.Cancel();throw new TimeoutException();}
                    await Task.Delay(10);
                }
                var bytes=new byte[op.GetResults()];op.Close();reader.ReadBytes(bytes);
                using(var stream=new MemoryStream(bytes)){
                    var bmp=new BitmapImage();
                    bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=stream;bmp.EndInit();
                    bmp.Freeze();return bmp;
                }
            }
        }
        internal Task<bool> Change(Scene scene){return Update(scene,false);}
        internal Task<bool> Reconcile(Scene scene){return Update(scene,true);}
        Task<bool> Update(Scene scene,bool restoring){
            int request=Interlocked.Increment(ref revision);
            return Task.Run(async delegate{
                try{
                    string initial=current();
                    if(restoring && !Owns(initial))return true;
                    string source=scene==null?null:Source(scene);
                    if(restoring && Matches(source,initial))return true;
                    BitmapSource image=null;
                    if(scene!=null){
                        image=await Picture(scene);
                        if(image==null || image.PixelWidth<1 || image.PixelHeight<1)throw new IOException();
                    }
                    await gate.WaitAsync();
                    try{
                        if(request!=Volatile.Read(ref revision))return true;
                        string previous=current();
                        if(restoring && !Owns(previous))return true;
                        if(scene!=null && !Same(previous,initial) && !Owns(previous))return true;
                        if(scene==null){
                            if(!Owns(previous))return true; // Respect a manual change in Windows.
                            string restore=File.ReadAllText(original);
                            if(restore.Length>0 && !File.Exists(restore)){
                                string backup=File.ReadAllText(Path.Combine(folder,"fallback.txt"));
                                restore=Path.Combine(folder,Path.GetFileName(backup));
                                if(!File.Exists(restore))throw new IOException();
                            }
                            return await ApplyChecked(restore,previous,request) || request!=Volatile.Read(ref revision);
                        }
                        Directory.CreateDirectory(folder);
                        string next=Same(previous,left)?right:left;
                        var png=new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(image));
                        using(var output=new MemoryStream()){
                            png.Save(output);
                            if(request!=Volatile.Read(ref revision) || !Same(current(),previous))return true;
                            if(restoring && File.Exists(previous) && new FileInfo(previous).Length==output.Length &&
                                    File.ReadAllBytes(previous).SequenceEqual(output.ToArray())){
                                File.WriteAllText(receipt,Token(source,previous));
                                return true;
                            }
                            using(var file=File.Create(next))output.WriteTo(file);
                        }
                        if(request!=Volatile.Read(ref revision) || !Same(current(),previous))return true;
                        Remember(previous);
                        if(!await ApplyChecked(next,previous,request))return request!=Volatile.Read(ref revision);
                        File.WriteAllText(receipt,Token(source,next));
                        return true;
                    }finally{gate.Release();}
                }catch(Exception){return request!=Volatile.Read(ref revision);}
            });
        }
    }

    internal static partial class SteamWallpaper {
        internal static WorkshopItem FindEngineProject(string id,string[] roots){
            if(String.IsNullOrEmpty(id) || id.Length>20 || id.Any(c=>c<'0'||c>'9'))return null;
            foreach(var root in Libraries(roots)){
                string dir=Path.Combine(root,"steamapps","workshop","content",AppId,id);
                if(!Directory.Exists(dir))continue;
                var item=ReadProject(dir);
                if(item!=null && item.EngineProject!=null)return item;
            }
            return null;
        }
    }

    internal sealed partial class DesktopEngine {
        // Never launch an engine to stop it, or close a project the user has since changed.
        internal static void CloseProject(string project){
            var target=new DesktopEngine();
            target.executable=Locate(out target.pid);
            if(target.executable==null)return;
            using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    target.executable,"-control getWallpaper -monitor 0"){
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
                    WorkingDirectory=Path.GetDirectoryName(target.executable)})){
                if(p==null || !p.WaitForExit(3000) || p.ExitCode!=0)return;
                string file=p.StandardOutput.ReadToEnd().Trim().Trim('"');
                if(!Path.IsPathRooted(file) || !String.Equals(Path.GetDirectoryName(Path.GetFullPath(file)),
                    Path.GetDirectoryName(project),StringComparison.OrdinalIgnoreCase))return;
            }
            target.Send("closeWallpaper -monitor 0");
        }
    }

    internal partial class Main {
        LoginBackdrop backdrop;
        Task<bool> pendingFrame;
        internal void FinishBackground(){
            // Do not abandon a newly saved selection during exit or self-update.
            if(pendingFrame!=null && !pendingFrame.IsCompleted)pendingFrame.Wait(1800);
        }
        Scene pendingVideo;
        int wallpaperChoice;
        string engineProject;
        bool HasWallpaper { get{return desktop!=null || engineProject!=null || (loginEnabled && (lib.Login.Wallpaper!=null || lib.EngineHomeId!=null));} }
        bool EngineActive(WorkshopItem item){
            return item!=null && engineProject!=null &&
                String.Equals(engineProject,item.EngineProject,StringComparison.OrdinalIgnoreCase);
        }
        async void SyncBackground(Scene scene,bool restoringFrame=false){
            if(backdrop==null)return;
            var task=pendingFrame=restoringFrame?backdrop.Reconcile(scene):backdrop.Change(scene);
            bool ok=await task;
            if(!ok && !closing && task==pendingFrame)Notify(scene==null?"未能恢复原来的 Windows 背景。":"登录背景未能同步，已保留上次的画面。");
        }
        async void CommitNative(Scene item,Task<bool> ready,int choice,bool fromLogin){
            if(!await ready || closing || choice!=wallpaperChoice || item!=applied)return;
            pendingVideo=null;
            if(fromLogin){SyncBackground(item,true);return;}
            ReleaseEngine();
            engineHome=null;lib.EngineHomeId=null;
            lib.Login.Wallpaper=item.Key;
            if(Save())SyncBackground(item);
        }
        async void ReleaseEngine(){
            string previous=engineProject;
            engineProject=null;
            if(previous==null || testing)return;
            try{await Task.Run(()=>DesktopEngine.CloseProject(previous));}
            catch(Exception){if(!closing)Notify("请检查壁纸引擎是否已停止播放。");}
        }
        async Task<bool> SelectEngine(WorkshopItem item,Func<bool> cancelled){
            int choice=wallpaperChoice;
            Func<bool> interrupted=()=>closing || choice!=wallpaperChoice || cancelled();
            if(!await DesktopEngine.ApplyDesktop(item.EngineProject,interrupted) || interrupted())return false;
            ++wallpaperChoice;
            DetachWallpaper();
            RememberEngineHome(item);
            engineProject=item.EngineProject;
            lib.Login.Wallpaper=null;
            if(Save())SyncBackground(engineHome);
            return true;
        }
        async void RestoreEngine(string id,int choice){
            Func<bool> cancelled=()=>closing || !loginEnabled || choice!=wallpaperChoice ||
                applied!=null || lib.EngineHomeId!=id;
            try{
                var item=await Task.Run(()=>SteamWallpaper.FindEngineProject(id,SteamWallpaper.Roots()));
                if(cancelled())return;
                if(item!=null && await DesktopEngine.ApplyDesktop(item.EngineProject,cancelled)){
                    if(cancelled())return;
                    engineProject=item.EngineProject;
                    RememberEngineHome(item);
                    SyncBackground(engineHome,true);
                    if(IsVisible && page==0 && !detail){ResetHome();Draw();}
                    return;
                }
            }catch(Exception){}
            if(!cancelled() && tray!=null)tray.Text="沉浸 · 暂时使用壁纸封面";
        }
    }
}
