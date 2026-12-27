using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Immersion {
    internal enum BarMode { Normal, Auto, Hidden }
    // This helper owns every change. Closing its input (including a parent crash)
    // runs the same cleanup path as returning to default settings.
    internal sealed class TaskbarClient : IDisposable {
        Process worker;
        internal event Action Stopped;
        void Observe(Process child){
            var ui=System.Windows.Threading.Dispatcher.CurrentDispatcher;
            child.Exited+=delegate{
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(delegate{
                    if(worker!=child)return;
                    Dispose();
                    if(Stopped!=null)Stopped();
                }));
            };
            child.EnableRaisingEvents=true;
        }
        internal bool Clear {get;private set;}
        internal BarMode Mode {get;private set;}
        internal bool Set(bool clear,BarMode mode,bool simulate){
            if(!simulate){
                try{
                    if(worker==null || worker.HasExited){
                        Dispose();
                        if(!clear && mode==BarMode.Normal)return true;
                        string args="--taskbar-session "+Process.GetCurrentProcess().Id;
                        worker=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,args){
                            CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,UseShellExecute=false,
                            RedirectStandardInput=true,RedirectStandardOutput=true});
                        Observe(worker);
                    }
                    worker.StandardInput.WriteLine((clear?"1":"0")+((int)mode).ToString());
                    worker.StandardInput.Flush();
                    var answer=worker.StandardOutput.ReadLineAsync();
                    if(!answer.Wait(2500) || answer.Result!="OK"){Dispose();return false;}
                    if(!clear && mode==BarMode.Normal)Dispose();
                }catch{Dispose();return false;}
            }
            Clear=clear;Mode=mode;
            return true;
        }
        public void Dispose(){
            var w=worker;worker=null;Clear=false;Mode=BarMode.Normal;
            if(w==null)return;
            try{w.StandardInput.Close();}catch{}
            try{w.WaitForExit(1200);}catch{}
            w.Dispose();
        }
    }

    internal static partial class TaskbarSession {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
        // TranslucentTB 2026.4 owns this top-level window while its background
        // worker is active. Only observe its presence, never send it commands.
        internal static bool ExternalBackground {
            get{return FindWindowEx(IntPtr.Zero,IntPtr.Zero,"TTB_WorkerWindow",null)!=IntPtr.Zero;}
        }
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr h,ref Composition data);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [StructLayout(LayoutKind.Sequential)] struct Composition {public int Id;public IntPtr Data;public UIntPtr Size;}
        const int Style=-20;
        static bool Accent(IntPtr handle,bool transparent){
            var values=new int[]{transparent?2:0,transparent?2:0,0,0};
            var pin=GCHandle.Alloc(values,GCHandleType.Pinned);
            try{
                var data=new Composition{Id=19,Data=pin.AddrOfPinnedObject(),Size=new UIntPtr(16)};
                bool ok=SetWindowCompositionAttribute(handle,ref data);
                if(!transparent)PostMessage(handle,0x031E,new IntPtr(1),IntPtr.Zero);
                return ok;
            }finally{pin.Free();}
        }
        [StructLayout(LayoutKind.Sequential)] internal struct Area {internal int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)] internal struct Cursor {internal int X,Y;}
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {internal int Size;internal Area Screen,Work;internal uint Flags;}
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Cursor point);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Area bounds);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo info);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int size);
        [StructLayout(LayoutKind.Sequential)] struct GuiInfo {
            internal int Size,Flags;
            internal IntPtr Active,Focus,Capture,Menu,Move,Caret;
            internal Area CaretBounds;
        }
        static bool Interacting(IntPtr tray){
            if(GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0 || GetAsyncKeyState(4)<0)return true;
            var gui=new GuiInfo{Size=Marshal.SizeOf(typeof(GuiInfo))};
            if(!GetGUIThreadInfo(0,ref gui) || (gui.Flags&30)!=0 ||
               gui.Menu!=IntPtr.Zero || gui.Capture!=IntPtr.Zero || gui.Move!=IntPtr.Zero)return true;
            var front=GetForegroundWindow();
            if(front==tray || front==IntPtr.Zero)return true;
            var name=new System.Text.StringBuilder(128);
            GetClassName(front,name,name.Capacity);
            switch(name.ToString()){
                case "#32768":case "Windows.UI.Core.CoreWindow":case "XamlExplorerHostIslandWindow":
                case "TopLevelWindowForOverflowXamlIsland":case "NotifyIconOverflowWindow":
                case "TaskListThumbnailWnd":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return true;
            }
            return false;
        }
        internal sealed class Reveal {
            internal const int LeaveMs=150;
            bool active;
            long leftAt=-1;
            internal void Reset(){active=false;leftAt=-1;}
            internal static int EdgeDistance(Area screen,Area bar,Cursor p){
                bool horizontal=bar.Right-bar.Left>=bar.Bottom-bar.Top;
                bool end=horizontal?bar.Top+bar.Bottom>=screen.Top+screen.Bottom:
                                    bar.Left+bar.Right>=screen.Left+screen.Right;
                int cross=horizontal?p.X:p.Y;
                int start=horizontal?screen.Left:screen.Top;
                int stop=horizontal?screen.Right:screen.Bottom;
                int distance=horizontal?(end?screen.Bottom-1-p.Y:p.Y-screen.Top):
                                        (end?screen.Right-1-p.X:p.X-screen.Left);
                return cross>=start && cross<stop && distance>=0?distance:int.MaxValue;
            }
            internal bool Show(BarMode mode,Area screen,Area bar,Cursor p,long now,bool busy=false){
                if(mode!=BarMode.Auto){Reset();return mode==BarMode.Normal;}
                int distance=EdgeDistance(screen,bar,p);
                int size=Math.Min(bar.Bottom-bar.Top,bar.Right-bar.Left);
                if(distance<2)active=true;
                if(!active)return false;
                if(distance<size+3 || busy)leftAt=-1;
                else if(leftAt<0)leftAt=now;
                else if(now-leftAt>=LeaveMs)Reset();
                return active;
            }
            internal bool Leaving {get{return leftAt>=0;}}
            internal bool Due(long now){return Leaving && now-leftAt>=LeaveMs;}
        }
        static readonly Stopwatch clock=Stopwatch.StartNew();
        static uint appPid;
        static bool nativeHide;
        // Reserve the full slide path in Z order while the two-pixel edge is idle.
        internal static Area RevealPath(Area screen,Area bar){
            int w=bar.Right-bar.Left,h=bar.Bottom-bar.Top;
            if(w>=h){
                bar.Top=bar.Top+bar.Bottom>screen.Top+screen.Bottom?screen.Bottom-h:screen.Top;
                bar.Bottom=bar.Top+h;
            }else{
                bar.Left=bar.Left+bar.Right>screen.Left+screen.Right?screen.Right-w:screen.Left;
                bar.Right=bar.Left+w;
            }
            return bar;
        }
        internal static bool Retracted(Area screen,Area bar){
            int w=Math.Min(bar.Right,screen.Right)-Math.Max(bar.Left,screen.Left);
            int h=Math.Min(bar.Bottom,screen.Bottom)-Math.Max(bar.Top,screen.Top);
            return w<=2 || h<=2;
        }
        static void KeepDockBehind(IntPtr tray,Area bounds){
            if(appPid==0 || (GetWindowLong(tray,Style)&8)==0)return;
            // Only lower our own overlapping Dock. Leave shell menus, other
            // topmost windows, keyboard focus and Dock coordinates untouched.
            IntPtr dock=IntPtr.Zero;
            while((dock=FindWindowEx(IntPtr.Zero,dock,null,"Immersion · Dock"))!=IntPtr.Zero){
                uint pid;Area r;
                if(GetWindowThreadProcessId(dock,out pid)==0 || pid!=appPid ||
                   !IsWindowVisible(dock) || !GetWindowRect(dock,out r) ||
                   r.Left>=bounds.Right || r.Right<=bounds.Left ||
                   r.Top>=bounds.Bottom || r.Bottom<=bounds.Top)continue;
                IntPtr above=tray;
                for(int i=0;i<128;i++){
                    above=GetWindow(above,3); // GW_HWNDPREV
                    if(above==IntPtr.Zero)break;
                    if(above!=dock)continue;
                    // ASYNCWINDOWPOS | NOOWNERZORDER | NOACTIVATE | NOMOVE | NOSIZE
                    SetWindowPos(dock,tray,0,0,0,0,0x4213);
                    break;
                }
                break;
            }
        }
        sealed class Bar {
            readonly Reveal reveal=new Reveal();
            internal bool LeavePending {get{return reveal.Leaving;}}
            Area tucked;
            bool haveTucked;
            bool requested;
            // Only accelerate a pointer reveal. Do not fight shell-initiated changes.
            void FastReveal(Area screen,Area bounds,Area path,Cursor p){
                if(Reveal.EdgeDistance(screen,bounds,p)>=2){
                    requested=false;return;
                }
                if(requested || IsHungAppWindow(h))return;
                if(path.Left==bounds.Left && path.Top==bounds.Top){requested=true;return;}
                if(clearRequested)PrepareColor();
                // NOSENDCHANGING | NOACTIVATE | NOZORDER | NOSIZE. Tell the
                // shell to resume its XAML content and native leave handling.
                const uint positionOnly=0x0415,wmActivate=6;
                bool placed=SetWindowPos(h,IntPtr.Zero,path.Left,path.Top,0,0,positionOnly);
                requested=PostMessage(h,wmActivate,new IntPtr(1),GetForegroundWindow());
                if(!placed)return;
                if(!requested){
                    SetWindowPos(h,IntPtr.Zero,bounds.Left,bounds.Top,0,0,positionOnly);
                    return;
                }
            }
            void TrackNative(Area screen,Area bounds,Area path,Cursor p){
                bool edge=Reveal.EdgeDistance(screen,bounds,p)<2;
                if(Retracted(screen,bounds)){
                    tucked=bounds;haveTucked=true;
                    if(!edge)reveal.Reset();
                }
                FastReveal(screen,bounds,path,p);
                bool pending=reveal.Leaving;
                long now=clock.ElapsedMilliseconds;
                if(reveal.Show(BarMode.Auto,screen,path,p,now,
                    reveal.Due(now) && Interacting(h)) || !pending || !haveTucked)return;
                // Only return an edge-opened bar to an observed shell position.
                // A different monitor geometry or a slide in progress belongs to Explorer.
                var target=RevealPath(screen,tucked);
                if(bounds.Left!=path.Left || bounds.Top!=path.Top || path.Left!=target.Left ||
                   path.Right!=target.Right || path.Top!=target.Top || path.Bottom!=target.Bottom ||
                   !Retracted(screen,tucked) || IsHungAppWindow(h))return;
                const uint positionOnly=0x0415;
                if(SetWindowPos(h,IntPtr.Zero,tucked.Left,tucked.Top,0,0,positionOnly)){
                    PostMessage(h,6,IntPtr.Zero,GetForegroundWindow());
                }
            }
            bool clearRequested;
            internal bool Track(BarMode mode){
                if(mode==BarMode.Normal)return true;
                if(!SameWindow())return false;
                var monitor=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
                Area bounds;Cursor p;
                if(mode==BarMode.Hidden)return Visibility(false);
                if(!GetMonitorInfo(MonitorFromWindow(h,2),ref monitor) || !GetWindowRect(h,out bounds)
                    || !GetCursorPos(out p))return Visibility(originalVisible);
                Area path=RevealPath(monitor.Screen,bounds);
                KeepDockBehind(h,path);
                if(nativeHide){
                    if(!Visibility(true))return false;
                    TrackNative(monitor.Screen,bounds,path,p);
                    return true;
                }
                long now=clock.ElapsedMilliseconds;
                bool show=reveal.Show(mode,monitor.Screen,bounds,p,now,reveal.Due(now) && Interacting(h));
                return Visibility(show);
            }
            readonly IntPtr h;
            readonly uint owner;
            readonly bool originalVisible;
            bool appliedHide,appliedClear;
            internal Bar(IntPtr handle){
                h=handle;GetWindowThreadProcessId(h,out owner);
                originalVisible=IsWindowVisible(h);
            }
            internal bool SameWindow(){
                uint pid;return IsWindow(h) && GetWindowThreadProcessId(h,out pid)!=0 && pid==owner;
            }
            bool Visibility(bool show){
                if(IsWindowVisible(h)==show)return true;
                // The first visible frame must already be transparent, including
                // when transparency was enabled while the taskbar was hidden.
                if(show && clearRequested)PrepareColor();
                ShowWindowAsync(h,show?8:0);
                for(int i=0;i<25;i++){
                    Thread.Sleep(10);
                    if(IsWindowVisible(h)==show)return true;
                }
                return false;
            }
            bool RestoreColor(){
                if(!appliedClear)return true;
                if(!ExternalBackground && !Accent(h,false))return false;
                appliedClear=false;
                return true;
            }
            // Only request a compositor background change. Some Windows 11
            // themes keep their own fill. Never fade or redraw the shell icons.
            void PrepareColor(){
                if(ExternalBackground){appliedClear=false;return;}
                if(Accent(h,true))appliedClear=true;
            }
            internal bool Apply(bool clear,BarMode mode){
                if(!SameWindow())return false;
                clearRequested=clear;
                if(clear)PrepareColor();else if(!RestoreColor())return false;
                if(mode!=BarMode.Auto){reveal.Reset();requested=false;haveTucked=false;}
                if(mode!=BarMode.Normal){appliedHide=true;return Track(mode);}
                if(!appliedHide)return true;
                if(!Visibility(originalVisible))return false;
                appliedHide=false;return true;
            }
            internal void Restore(){
                if(!SameWindow())return;
                clearRequested=false;
                try{RestoreColor();}finally{if(appliedHide)Visibility(originalVisible);}
            }
        }
        static readonly Dictionary<IntPtr,Bar> bars=new Dictionary<IntPtr,Bar>();
        static bool Update(bool clear,BarMode mode){
            bool found=false;
            foreach(string name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr h=IntPtr.Zero;
                while((h=FindWindowEx(IntPtr.Zero,h,name,null))!=IntPtr.Zero){
                    found=true;
                    Bar bar;
                    if(!bars.TryGetValue(h,out bar) || !bar.SameWindow()){
                        bars[h]=bar=new Bar(h);
                    }
                    if(!bar.Apply(clear,mode))return false;
                }
            }
            foreach(var entry in new List<KeyValuePair<IntPtr,Bar>>(bars)){
                if(entry.Value.SameWindow())continue;
                bars.Remove(entry.Key);
            }
            return found || (!clear && mode==BarMode.Normal);
        }
        internal static int Run(uint parent=0){
            appPid=parent;
            try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){SetProcessDPIAware();}
            using(var gate=new Mutex(false,@"Local\Immersion.Taskbar.v12")){
                try{if(!gate.WaitOne(0))return 2;}catch(AbandonedMutexException){}
                var grid=new IconGrid();
                try{
                    bool clear=false;BarMode mode=BarMode.Normal;
                    using(var input=new StreamReader(Console.OpenStandardInput()))
                    using(var output=new StreamWriter(Console.OpenStandardOutput()){AutoFlush=true}){
                        while(true){
                            var command=input.ReadLineAsync();
                            long nextScan=clock.ElapsedMilliseconds+800;
                            Cursor last=new Cursor();
                            long nextTrack=0;
                            while(!command.Wait(mode==BarMode.Hidden?120:mode==BarMode.Auto?6:800)){
                                Pump();
                                if(mode==BarMode.Auto){
                                    Cursor p;
                                    if(GetCursorPos(out p) && p.X==last.X && p.Y==last.Y &&
                                        clock.ElapsedMilliseconds<nextTrack)continue;
                                    last=p;nextTrack=clock.ElapsedMilliseconds+35;
                                }
                                if(clock.ElapsedMilliseconds>=nextScan){
                                    if(!Update(clear,mode))return 4;
                                    nextScan=clock.ElapsedMilliseconds+800;
                                    continue;
                                }else if(mode!=BarMode.Normal){
                                    foreach(var bar in bars.Values){
                                        bar.Track(mode);
                                        if(bar.LeavePending)nextTrack=0;
                                    }
                                }
                            }
                            var value=command.Result;
                            if(value==null)break;
                            if(value.Length!=2 || "01".IndexOf(value[0])<0 || "012".IndexOf(value[1])<0)return 3;
                            clear=value[0]=='1';mode=(BarMode)(value[1]-'0');
                            if(mode==BarMode.Normal){grid.Dispose();nativeHide=false;}
                            else if(!nativeHide){
                                nativeHide=grid.Enable();
                            }
                            if(!Update(clear,mode)){output.WriteLine("ERROR");return 4;}
                            output.WriteLine("OK");
                            if(!clear && mode==BarMode.Normal)break;
                        }
                    }
                    return 0;
                }catch{return 1;}
                finally{
                    try{grid.Dispose();}catch{}
                    foreach(var bar in bars.Values)try{bar.Restore();}catch{}
                    gate.ReleaseMutex();
                }
            }
        }
    }
}
