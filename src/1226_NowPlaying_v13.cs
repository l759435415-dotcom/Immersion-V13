using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace Immersion {
    internal sealed class Track {
        public string Title="", Artist="", Source="", Line="";
        public bool Playing,Timed,SourceOnly;
        public double Position, Duration;
        public DateTime Received=DateTime.UtcNow;
        public double Rate=1;
        public BitmapSource Cover;
        public string Key {get{return Source+"\n"+Artist+"\n"+Title;}}
        public double Progress {get{
            double pos=Position+(Timed && Playing?(DateTime.UtcNow-Received).TotalMilliseconds*Rate:0);
            return Math.Max(0,Duration>0?Math.Min(Duration,pos):pos);
        }}
    }

    // Windows supplies transport metadata. No audio is read or played here.
    internal sealed class NowPlaying {
        GlobalSystemMediaTransportControlsSessionManager manager;
        Track previous;
        readonly AudioSources audio=new AudioSources();
        readonly Stopwatch cloudCheck=new Stopwatch();
        internal static string Label(string id){
            if(string.IsNullOrWhiteSpace(id))return "系统媒体";
            if(NetEase(id))return "网易云音乐";
            var key=id.ToLowerInvariant();
            if(key.Contains("qqmusic"))return "QQ 音乐";
            if(key.Contains("kugou"))return "酷狗音乐";
            if(key.Contains("kuwo") || key.Contains("kwmusic"))return "酷我音乐";
            if(key.Contains("spotify"))return "Spotify";
            if(key.Contains("msedge") || key.Contains("microsoftedge"))return "Microsoft Edge";
            if(key.Contains("chrome"))return "Google Chrome";
            if(key.Contains("firefox"))return "Firefox";
            if(key.Contains("brave"))return "Brave";
            if(key.Contains("vlc"))return "VLC";
            if(key.Contains("potplayer"))return "PotPlayer";
            if(key.Contains("zunemusic") || key.Contains("wmplayer"))return "媒体播放器";
            if(key.Contains("applemusic"))return "Apple Music";
            if(key.Contains("bilibili"))return "哔哩哔哩";
            if(key.Contains("foobar"))return "foobar2000";
            var app=id.Substring(id.LastIndexOf('\\')+1).Split('!')[0].Split('_')[0];
            if(app.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))app=app.Substring(0,app.Length-4);
            return app.Length>0 && app.Length<38 && !app.Contains("{")?app:"系统媒体";
        }
        internal static Track UseFallback(Track result,string active){
            if(result!=null && result.Playing || String.IsNullOrEmpty(active))return result;
            var label=Label(active);
            if(result!=null && Label(result.Source)==label){
                result.Playing=true;return result;
            }
            return new Track{Playing=true,Title=label,Source=active,SourceOnly=true};
        }
        internal static bool NetEase(string id){
            return id.IndexOf("cloudmusic",StringComparison.OrdinalIgnoreCase)>=0 ||
                   id.IndexOf("netease",StringComparison.OrdinalIgnoreCase)>=0 || id.Contains("网易云");
        }
        static bool Playing(GlobalSystemMediaTransportControlsSession session){
            try{return session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;}catch{return false;}
        }
        // The built-in .NET Framework compiler uses the individual system .winmd files.
        static async Task<T> Read<T>(IAsyncOperation<T> operation){
            try{
                for(int n=0;operation.Status==AsyncStatus.Started;n++){
                    if(n>=100){operation.Cancel();throw new TimeoutException();}
                    await Task.Delay(20);
                }
                return operation.GetResults();
            }finally{if(operation.Status!=AsyncStatus.Started)operation.Close();}
        }
        static async Task<BitmapSource> Artwork(IRandomAccessStreamReference image){
            if(image==null)return null;
            using(var stream=await Read(image.OpenReadAsync())){
                if(stream.Size==0 || stream.Size>5*1024*1024)return null;
                using(var reader=new DataReader(stream)){
                    var bytes=new byte[await ReadBytes(reader,(uint)stream.Size)];
                    reader.ReadBytes(bytes);
                    using(var src=new MemoryStream(bytes)){
                        var bmp=new BitmapImage();bmp.BeginInit();bmp.DecodePixelWidth=124;
                        bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=src;bmp.EndInit();bmp.Freeze();return bmp;
                    }
                }
            }
        }
        static async Task<uint> ReadBytes(DataReader reader,uint count){
            var op=reader.LoadAsync(count);
            for(int n=0;op.Status==AsyncStatus.Started;n++){
                if(n>=100){op.Cancel();throw new TimeoutException();}
                await Task.Delay(12);
            }
            try{return op.GetResults();}finally{op.Close();}
        }
        public async Task<Track> Sample(){
            Track result=null;
            try{
                if(manager==null)manager=await Read(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                var current=manager.GetCurrentSession();
                var sessions=manager.GetSessions();
                var ordered=sessions.OrderByDescending(x=>Playing(x))
                    .ThenByDescending(x=>x==current).ToList();
                foreach(var s in ordered){
                    try{
                        var meta=await Read(s.TryGetMediaPropertiesAsync());
                        var info=s.GetPlaybackInfo();
                        bool playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                        bool missing=meta==null || string.IsNullOrWhiteSpace(meta.Title);
                        if(missing && !playing)continue;
                        if(!playing && info.PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)continue;
                        var source=s.SourceAppUserModelId??"";
                        result=new Track{Title=missing?Label(source):meta.Title,Artist=missing?"":meta.Artist??"",Source=source,
                            Playing=playing,SourceOnly=missing,Rate=info.PlaybackRate??1};
                        try{
                        var time=s.GetTimelineProperties();
                        result.Duration=(time.EndTime-time.StartTime).TotalMilliseconds;
                        result.Timed=result.Duration>0 || time.Position>TimeSpan.Zero;
                        result.Position=(time.Position-time.StartTime).TotalMilliseconds;
                        var delta=(result.Received-time.LastUpdatedTime.UtcDateTime).TotalMilliseconds;
                        if(result.Playing && delta>0 && delta<Math.Max(60000,result.Duration))result.Position+=delta*result.Rate;
                        }catch{result.Timed=false;result.Duration=0;}
                        if(previous!=null && result.Key==previous.Key)result.Cover=previous.Cover;
                        else if(meta!=null)try{result.Cover=await Artwork(meta.Thumbnail);}catch{}
                        break;
                    }catch{result=null;}
                }
            }catch{manager=null;}
            if(result==null || !result.Playing){
                var active=audio.Active();
                // Skip repeated full process snapshots when the optional player is absent.
                // Real playback via Core Audio or a Windows media session bypasses this cache.
                if(result==null && (NetEase(active) || (active=="" &&
                    (!cloudCheck.IsRunning || cloudCheck.ElapsedMilliseconds>=4000)))){
                    bool running;
                    result=CloudDisplay.WindowTitle(out running);
                    if(running)cloudCheck.Reset();else cloudCheck.Restart();
                }
                result=UseFallback(result,active);
            }
            if(result!=null && NetEase(result.Source))result.Line=CloudDisplay.Lyric();
            previous=result;
            return result;
        }
    }

    // Optional fallback for versions of NetEase that expose their title / lyric text.
    internal static class CloudDisplay {
        delegate bool Callback(IntPtr window,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Callback handler,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder buf,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder buf,int size);
        internal static Track WindowTitle(out bool running){
            var players=Process.GetProcessesByName("cloudmusic");
            running=players.Length!=0;
            try{foreach(var p in players){
                try{
                    var title=p.MainWindowTitle.Replace(" - 网易云音乐","").Trim();
                    int split=title.LastIndexOf(" - ",StringComparison.Ordinal);
                    if(split>0 && !title.StartsWith("网易云音乐"))
                        return new Track{Title=title.Substring(0,split),Artist=title.Substring(split+3),Source="cloudmusic"};
                }catch{}
            }}finally{foreach(var p in players)p.Dispose();}
            return null;
        }
        internal static string Lyric(){
            string value="";
            try{
                var ids=Process.GetProcessesByName("cloudmusic").Select(p=>{using(p)return p.Id;}).ToArray();
                if(ids.Length==0)return "";
                EnumWindows(delegate(IntPtr h,IntPtr data){
                    int id;GetWindowThreadProcessId(h,out id);
                    if(!ids.Contains(id) || !IsWindowVisible(h))return true;
                    var name=new StringBuilder(256);var type=new StringBuilder(256);
                    GetWindowText(h,name,256);GetClassName(h,type,256);
                    var identity=(name+" "+type).ToLowerInvariant();
                    if(!identity.Contains("lyric") && !identity.Contains("桌面歌词"))return true;
                    try{
                        var root=AutomationElement.FromHandle(h);
                        var texts=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text));
                        foreach(AutomationElement text in texts){
                            string line=(text.Current.Name??"").Trim();
                            if(!text.Current.IsOffscreen && line.Length>0 && line.Length<=240 && !line.Contains("桌面歌词")){
                                value=line;return false;
                            }
                        }
                    }catch{}
                    return true;
                },IntPtr.Zero);
            }catch{}
            return value;
        }
    }
}
