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
        readonly string folder,original,left,right;
        readonly Func<string> current;
        readonly Action<string> apply;
        readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
        int revision;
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
            if(!SetBackground(0x14,0,file,3))throw new IOException("Windows could not set the wallpaper.");
        }
        internal LoginBackdrop(string data,Func<string> read=null,Action<string> write=null){
            folder=Path.Combine(data,"LoginBackdrop");
            original=Path.Combine(folder,"original.txt");
            left=Path.Combine(folder,"frame-a.png");right=Path.Combine(folder,"frame-b.png");
            current=read??Read;apply=write??Set;
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        bool Owns(string file){return Same(file,left)||Same(file,right);}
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
        internal Task<bool> Change(Scene scene){
            int request=Interlocked.Increment(ref revision);
            return Task.Run(async delegate{
                try{
                    BitmapSource image=null;
                    if(scene!=null){
                        image=await Picture(scene);
                        if(image==null || image.PixelWidth<1 || image.PixelHeight<1)throw new IOException();
                    }
                    await gate.WaitAsync();
                    try{
                        if(request!=Volatile.Read(ref revision))return true;
                        string previous=current();
                        if(scene==null){
                            if(!Owns(previous))return true; // Respect a manual change in Windows.
                            string restore=File.ReadAllText(original);
                            if(restore.Length>0 && !File.Exists(restore)){
                                string backup=File.ReadAllText(Path.Combine(folder,"fallback.txt"));
                                restore=Path.Combine(folder,Path.GetFileName(backup));
                                if(!File.Exists(restore))throw new IOException();
                            }
                            if(request==Volatile.Read(ref revision))apply(restore);
                            return true;
                        }
                        Directory.CreateDirectory(folder);
                        string next=Same(previous,left)?right:left;
                        var png=new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(image));
                        using(var output=File.Create(next))png.Save(output);
                        if(request!=Volatile.Read(ref revision) || !Same(current(),previous))return true;
                        Remember(previous);
                        apply(next);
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
        Scene pendingVideo;
        int wallpaperChoice;
        string engineProject;
        bool HasWallpaper { get{return desktop!=null || engineProject!=null || (loginEnabled && (lib.Login.Wallpaper!=null || lib.EngineHomeId!=null));} }
        bool EngineActive(WorkshopItem item){
            return item!=null && engineProject!=null &&
                String.Equals(engineProject,item.EngineProject,StringComparison.OrdinalIgnoreCase);
        }
        async void SyncBackground(Scene scene){
            if(backdrop==null)return;
            bool ok=await backdrop.Change(scene);
            if(!ok && !closing)Notify(scene==null?"未能恢复原来的 Windows 背景。":"登录背景未能同步，已保留上次的画面。");
        }
        async void CommitNative(Scene item,Task<bool> ready,int choice,bool fromLogin){
            if(!await ready || closing || choice!=wallpaperChoice || item!=applied)return;
            pendingVideo=null;
            if(fromLogin)return;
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
                    if(IsVisible && page==0 && !detail){ResetHome();Draw();}
                    return;
                }
            }catch(Exception){}
            if(!cancelled() && tray!=null)tray.Text="沉浸 · 暂时使用壁纸封面";
        }
    }
}
