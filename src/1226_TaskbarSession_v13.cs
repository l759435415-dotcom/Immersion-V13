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
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr h,ref Composition data);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [StructLayout(LayoutKind.Sequential)] struct Composition {public int Id;public IntPtr Data;public UIntPtr Size;}
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct OsVersion {
            public int Size,Major,Minor,Build,Platform;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string ServicePack;
        }
        [DllImport("ntdll.dll",CharSet=CharSet.Unicode)] static extern int RtlGetVersion(ref OsVersion version);
        static bool HasXamlTaskbar(){
            var version=new OsVersion{Size=Marshal.SizeOf(typeof(OsVersion))};
            return RtlGetVersion(ref version)!=0 || version.Build>=22621;
        }
        const int Style=-20,Layered=0x80000;
        const uint Alpha=2;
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
        internal sealed class Reveal {
            long until;
            internal void Reset(){until=0;}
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
            internal bool Show(BarMode mode,Area screen,Area bar,Cursor p,long now){
                if(mode!=BarMode.Auto){until=0;return mode==BarMode.Normal;}
                int distance=EdgeDistance(screen,bar,p);
                int size=Math.Min(bar.Bottom-bar.Top,bar.Right-bar.Left);
                if(distance<2 || (now<until && distance<size+3))until=now+550;
                return now<until;
            }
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
            bool requested;
            internal void Prime(){
                if(!HasXamlTaskbar() || NativeBarRetracted() || glass!=null)return;
                glass=new Glass(h);
                glass.Draw(true);
            }
            // Leave the work area and the return animation to Explorer. Only
            // accelerate an edge entry, never push back against a native hide.
            void FastReveal(Area screen,Area bounds,Area path,Cursor p){
                if(Reveal.EdgeDistance(screen,bounds,p)>=2){
                    requested=false;return;
                }
                if(requested || IsHungAppWindow(h))return;
                if(path.Left==bounds.Left && path.Top==bounds.Top){requested=true;return;}
                if(clearRequested && !PrepareColor())return;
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
                Area actual;
                if(glass!=null && GetWindowRect(h,out actual) &&
                    actual.Left==path.Left && actual.Top==path.Top)glass.ShowReady(actual);
            }
            Glass glass;
            internal void RemoveGlass(){
                if(glass!=null){glass.Dispose();glass=null;}
            }
            bool clearRequested;
            bool NativeBarRetracted(){
                if(!IsWindowVisible(h))return true;
                var info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
                Area rect;
                if(!GetMonitorInfo(MonitorFromWindow(h,2),ref info) || !GetWindowRect(h,out rect))return false;
                return Retracted(info.Screen,rect);
            }
            internal bool Repaint(){
                if(!SameWindow()){RemoveGlass();return true;}
                if(!clearRequested)return true;
                if(!PrepareColor())return false;
                if(!usedLayer)return true;
                // Windows can slide a visible HWND off-screen. Pause only the
                // foreground capture, never restore the opaque shell background.
                if(NativeBarRetracted()){
                    if(glass!=null)glass.Hide();
                    return true;
                }
                if(glass==null)glass=new Glass(h);
                return glass.Draw();
            }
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
                    FastReveal(monitor.Screen,bounds,path,p);
                    return true;
                }
                bool show=reveal.Show(mode,monitor.Screen,bounds,p,clock.ElapsedMilliseconds);
                return Visibility(show);
            }
            readonly IntPtr h;
            readonly uint owner;
            readonly bool originalVisible;
            bool appliedHide,appliedClear,usedLayer,wasLayer;
            uint key,flags;
            byte alpha;
            internal Bar(IntPtr handle){
                h=handle;GetWindowThreadProcessId(h,out owner);
                originalVisible=IsWindowVisible(h);
            }
            internal bool SameWindow(){
                uint pid;return IsWindow(h) && GetWindowThreadProcessId(h,out pid)!=0 && pid==owner;
            }
            bool Visibility(bool show){
                if(!show && glass!=null)glass.Hide();
                if(IsWindowVisible(h)==show)return true;
                // The first visible frame must already be transparent, including
                // when transparency was enabled while the taskbar was hidden.
                if(show && clearRequested && !PrepareColor())return false;
                ShowWindowAsync(h,show?8:0);
                for(int i=0;i<25;i++){
                    Thread.Sleep(10);
                    if(IsWindowVisible(h)==show)return true;
                }
                return false;
            }
            bool RestoreColor(){
                RemoveGlass();
                if(!appliedClear)return true;
                bool ok;
                if(!usedLayer)ok=Accent(h,false);
                else if(wasLayer)ok=SetLayeredWindowAttributes(h,key,alpha,flags);
                else{
                    if((GetWindowLong(h,Style)&Layered)!=0){
                        SetLayeredWindowAttributes(h,0,255,Alpha);
                        SetWindowLong(h,Style,GetWindowLong(h,Style)&~Layered);
                    }
                    ok=(GetWindowLong(h,Style)&Layered)==0;
                }
                if(ok)appliedClear=false;
                return ok;
            }
            bool PrepareColor(){
                if(!appliedClear){
                    if(!HasXamlTaskbar() && Accent(h,true)){
                        appliedClear=true;usedLayer=false;return true;
                    }
                    // Newer taskbars draw a XAML fill above the window accent.
                    // Keep native hit testing, paint the foreground at full opacity.
                    usedLayer=true;
                    wasLayer=(GetWindowLong(h,Style)&Layered)!=0;
                    if(wasLayer && !GetLayeredWindowAttributes(h,out key,out alpha,out flags))return false;
                    appliedClear=true;
                }
                if(!usedLayer)return true;
                int style=GetWindowLong(h,Style);
                if((style&Layered)==0)SetWindowLong(h,Style,style|Layered);
                // Zero alpha makes the shell ignore clicks. One is the lowest
                // value that keeps native hit-testing active.
                const byte opacity=1;
                uint currentKey,currentFlags;byte current;
                if(GetLayeredWindowAttributes(h,out currentKey,out current,out currentFlags) &&
                    (currentFlags&Alpha)!=0 && current==opacity)return true;
                return SetLayeredWindowAttributes(h,wasLayer?key:0,opacity,wasLayer?flags|Alpha:Alpha);
            }
            internal bool Apply(bool clear,BarMode mode){
                if(!SameWindow())return false;
                clearRequested=clear;
                if(!(clear?PrepareColor():RestoreColor()))return false;
                if(mode!=BarMode.Auto){reveal.Reset();requested=false;}
                if(mode!=BarMode.Normal){appliedHide=true;return Track(mode);}
                if(!appliedHide)return true;
                if(!Visibility(originalVisible))return false;
                appliedHide=false;return true;
            }
            internal void Restore(){
                if(!SameWindow()){RemoveGlass();return;}
                clearRequested=false;
                try{RestoreColor();}finally{if(appliedHide)Visibility(originalVisible);}
            }
        }
        static readonly Dictionary<IntPtr,Bar> bars=new Dictionary<IntPtr,Bar>();
        static bool Update(bool clear,BarMode mode,bool prime=false){
            bool found=false;
            foreach(string name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr h=IntPtr.Zero;
                while((h=FindWindowEx(IntPtr.Zero,h,name,null))!=IntPtr.Zero){
                    found=true;
                    Bar bar;
                    if(!bars.TryGetValue(h,out bar) || !bar.SameWindow()){
                        if(bar!=null)bar.RemoveGlass();
                        bars[h]=bar=new Bar(h);
                    }
                    if(prime){bar.Prime();continue;}
                    if(!bar.Apply(clear,mode) || !bar.Repaint())return false;
                }
            }
            foreach(var entry in new List<KeyValuePair<IntPtr,Bar>>(bars)){
                if(entry.Value.SameWindow())continue;
                entry.Value.RemoveGlass();bars.Remove(entry.Key);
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
                            while(!command.Wait(mode==BarMode.Hidden?120:mode==BarMode.Auto?6:clear?35:800)){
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
                                    foreach(var bar in bars.Values)bar.Track(mode);
                                }
                                if(clear)foreach(var bar in bars.Values)if(!bar.Repaint())return 4;
                            }
                            var value=command.Result;
                            if(value==null)break;
                            if(value.Length!=2 || "01".IndexOf(value[0])<0 || "012".IndexOf(value[1])<0)return 3;
                            clear=value[0]=='1';mode=(BarMode)(value[1]-'0');
                            if(mode==BarMode.Normal){grid.Dispose();nativeHide=false;}
                            else if(!nativeHide){
                                if(clear && mode==BarMode.Auto)Update(clear,mode,true);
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
