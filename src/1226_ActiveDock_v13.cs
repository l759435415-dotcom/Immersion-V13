using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Immersion {
    internal partial class DockWindow {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr window);
        readonly DispatcherTimer refresh=new DispatcherTimer(DispatcherPriority.Background);
        readonly TimeSpan burst=TimeSpan.FromMilliseconds(65);
        TimeSpan idleRefresh=TimeSpan.FromMilliseconds(500);
        HwndSource shell;
        int shellMessage;
        bool queuedRefresh,refreshAgain;
        List<LiveApp> active=new List<LiveApp>();
        bool refreshing,finished;
        internal void BeginWatching(){
            if(test)return;
            var hwnd=new WindowInteropHelper(this).Handle;
            try{
                shellMessage=RegisterWindowMessage("SHELLHOOK");
                var source=HwndSource.FromHwnd(hwnd);
                if(shellMessage!=0 && source!=null && RegisterShellHookWindow(hwnd)){
                    shell=source;
                    shell.AddHook(AppChanged);
                    idleRefresh=TimeSpan.FromSeconds(2);
                }
            }catch(EntryPointNotFoundException){}
            refresh.Interval=idleRefresh;
            refresh.Tick+=delegate{
                if(queuedRefresh){queuedRefresh=false;refresh.Interval=idleRefresh;}
                RefreshApps();
            };
            refresh.Start();RefreshApps();
        }
        IntPtr AppChanged(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled){
            if(message==shellMessage && !finished && !queuedRefresh){
                // Combine shell notifications from a single launch or close.
                switch(w.ToInt64()&0x7fff){
                    case 1:case 2:case 4:case 13:case 14:
                        queuedRefresh=true;refresh.Interval=burst;break;
                }
            }
            return IntPtr.Zero;
        }
        void EndWatching(){
            finished=true;refresh.Stop();
            if(shell!=null && !shell.IsDisposed){
                shell.RemoveHook(AppChanged);
                DeregisterShellHookWindow(shell.Handle);
            }
            shell=null;
        }
        async void RefreshApps(){
            if(finished)return;
            if(refreshing){refreshAgain=true;return;}
            refreshing=true;
            try{
                var handle=new WindowInteropHelper(this).Handle;
                var prior=active;
                var next=await Task.Run(()=>RunningApps.List(handle));
                // WM_GETICON can block for 55 ms per unresponsive app. Never wait on the UI thread.
                var missing=next.Where(n=>!prior.Any(a=>a.Window==n.Window && a.Pid==n.Pid && a.Key==n.Key)).ToList();
                if(missing.Count!=0)await Task.Run(delegate{
                    foreach(var app in missing)app.Icon=RunningApps.ReadIcon(app.Window);
                });
                if(!finished)SetApps(next);
            }catch(Exception){ /* Retry on the next tick during shell or session changes. */ }
            finally{
                refreshing=false;
                if(refreshAgain && !finished){refreshAgain=false;RefreshApps();}
            }
        }
        internal void SetApps(List<LiveApp> fresh){
            var stable=RunningApps.Stable(active,fresh);
            bool same=stable.Count==active.Count;
            for(int i=0;same && i<stable.Count;i++)
                same=stable[i].Window==active[i].Window && stable[i].Pid==active[i].Pid && stable[i].Key==active[i].Key;
            if(same){
                for(int i=0;i<active.Count;i++){
                    if(active[i].Name==stable[i].Name)continue;
                    active[i].Name=stable[i].Name;
                    if(i>=offset && i<offset+Icons.Children.Count)
                        ((Button)Icons.Children[i-offset]).ToolTip=active[i].Name;
                }
                return;
            }
            active=stable;
            Build();
        }
        void AppSlot(LiveApp app){
            FrameworkElement glyph;
            if(app.Icon==null)glyph=Art(app.Key,offset+Icons.Children.Count);
            else {
                glyph=new Image{Source=app.Icon,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(glyph,BitmapScalingMode.HighQuality);
            }
            var b=Slot(glyph,app.Name,delegate{
                ClosePopup();
                if(!test && !RunningApps.Activate(app))RefreshApps();
            });
            Icons.Children.Add(b);
        }
        internal Action TestStartMenu;
        void OpenStartMenu(){
            ClosePopup();
            if(test){if(TestStartMenu!=null)TestStartMenu();return;}
            // Ctrl+Esc opens native Start independently of the taskbar's visibility.
            if(System.Windows.Input.Keyboard.Modifiers!=System.Windows.Input.ModifierKeys.None){
                say("请松开组合键后再打开开始菜单。");return;
            }
            try{System.Windows.Forms.SendKeys.SendWait("^{ESC}");}
            catch(InvalidOperationException){say("无法打开 Windows 开始菜单。");}
            catch(System.ComponentModel.Win32Exception){say("无法打开 Windows 开始菜单。");}
        }
        void Build(){
            StopTracking();
            motion.Clear();Row.Children.Clear();Icons.Children.Clear();
            Finder=Slot(Rocket(),"快速启动",Search);Row.Children.Add(Finder);
            Row.Children.Add(Slot(AppsGrid(),"Windows 开始菜单",OpenStartMenu));
            if(active.Count>0)Divider();
            offset=Math.Min(offset,Math.Max(0,(active.Count-1)/capacity*capacity));
            Icons.Width=Math.Min(active.Count,capacity)*50;
            foreach(var app in active.Skip(offset).Take(capacity))AppSlot(app);
            Row.Children.Add(Icons);
            Divider();
            TrayButton=Slot(SystemGlyph(false),"系统托盘",ToggleTray);
            CenterButton=Slot(SystemGlyph(true),"控制中心",ToggleCenter);
            Row.Children.Add(TrayButton);Row.Children.Add(CenterButton);
            if(IsLoaded){
                UpdateLayout();Position();Locate();
                if(Row.IsMouseOver && !test)Track(System.Windows.Input.Mouse.GetPosition(Row).X);
            }
        }
        void Page(int delta){
            int last=Math.Max(0,(active.Count-1)/capacity*capacity);
            int dest=Math.Max(0,Math.Min(last,offset+delta*capacity));
            if(dest!=offset){offset=dest;Build();}
        }
    }
}
