using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Immersion {
    // Keep a single, interactive, least-privilege entry for this user and executable.
    internal static class LoginRegistration {
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name="Immersion V13";
        static readonly string exe=Assembly.GetExecutingAssembly().Location;
        static readonly string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        static readonly string taskName=Name+" - "+sid;
        internal static string Command(string path){return "\""+path+"\" --login";}
        static bool Owns(string value){return String.Equals(value,Command(exe),StringComparison.OrdinalIgnoreCase);}
        static dynamic Scheduler(){
            dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            service.Connect();
            return service;
        }
        static dynamic Find(dynamic root){
            try{return root.GetTask(taskName);}
            catch(FileNotFoundException){return null;}
            catch(COMException e){if(e.ErrorCode==unchecked((int)0x80070002))return null;throw;}
        }
        static bool Matches(dynamic task){
            if(task==null)return false;
            dynamic actions=task.Definition.Actions;
            if(actions.Count!=1 || actions[1].Type!=0)return false;
            return String.Equals((string)actions[1].Path,exe,StringComparison.OrdinalIgnoreCase)
                && (string)actions[1].Arguments=="--login";
        }
        // Avoid loading the dynamic C# binder just to check the scheduled
        // action at sign-in. Still verify the exact executable and arguments.
        static object ReadMember(object obj,string name,params object[] args){
            return obj.GetType().InvokeMember(name,BindingFlags.GetProperty|BindingFlags.InvokeMethod,
                null,obj,args);
        }
        internal static bool Enabled(){
            try{using(var key=Registry.CurrentUser.OpenSubKey(Run))
                if(key!=null && Owns(key.GetValue(Name) as string))return true;}
            catch(UnauthorizedAccessException){}
            try{
                var service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
                ReadMember(service,"Connect");
                var task=ReadMember(ReadMember(service,"GetFolder","\\"),"GetTask",taskName);
                if(!(bool)ReadMember(task,"Enabled"))return false;
                var actions=ReadMember(ReadMember(task,"Definition"),"Actions");
                if((int)ReadMember(actions,"Count")!=1)return false;
                var action=ReadMember(actions,"Item",1);
                return Convert.ToInt32(ReadMember(action,"Type"))==0 &&
                    String.Equals((string)ReadMember(action,"Path"),exe,StringComparison.OrdinalIgnoreCase) &&
                    (string)ReadMember(action,"Arguments")=="--login";
            }catch{return false;}
        }
        static void SetTask(bool enable){
            dynamic service=Scheduler(),root=service.GetFolder("\\");
            dynamic task=Find(root);
            if(task!=null && !Matches(task))
                throw new IOException("其他副本已启用登录任务，请先在原副本中关闭。");
            if(!enable){
                if(task!=null)root.DeleteTask(taskName,0);
                return;
            }
            dynamic spec=service.NewTask(0);
            spec.RegistrationInfo.Description="登录后在托盘启动沉浸，恢复桌面壁纸和组件。";
            spec.Principal.UserId=sid;
            spec.Principal.LogonType=3;
            spec.Principal.RunLevel=0;
            spec.Settings.DisallowStartIfOnBatteries=false;
            spec.Settings.StopIfGoingOnBatteries=false;
            spec.Settings.ExecutionTimeLimit="PT0S";
            spec.Settings.MultipleInstances=2;
            spec.Settings.RunOnlyIfNetworkAvailable=false;
            spec.Settings.Priority=5;
            dynamic trigger=spec.Triggers.Create(9);
            trigger.UserId=sid;
            trigger.Delay="PT0S";
            dynamic action=spec.Actions.Create(0);
            action.Path=exe;action.Arguments="--login";action.WorkingDirectory=Path.GetDirectoryName(exe);
            dynamic saved=root.RegisterTaskDefinition(taskName,spec,task==null?2:4,sid,null,3,null);
            if(!Matches(saved) || !saved.Enabled)throw new IOException("登录任务未生效。");
        }
        internal static void Set(bool enable){
            using(var key=Registry.CurrentUser.CreateSubKey(Run)){
                var old=key.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(enable && old!=null && !Owns(old as string))
                    throw new IOException("已有其他副本的启动项，请先在原副本中关闭。");
                try{SetTask(enable);}
                catch(Exception ex){
                    if(!(ex is COMException || ex is UnauthorizedAccessException))throw;
                    if(!enable && !Owns(old as string))throw;
                    if(enable){
                        if(Command(exe).Length>260)throw new IOException("请将程序移到较短的路径。");
                        key.SetValue(Name,Command(exe),RegistryValueKind.String);
                        return;
                    }
                }
                if(Owns(old as string))key.DeleteValue(Name,false);
            }
        }
    }

    // The same portable executable may be opened again while its window is hidden.
    internal sealed class SessionSignal : IDisposable {
        readonly EventWaitHandle signal,home;
        RegisteredWaitHandle listener,homeListener;
        internal readonly bool First;
        internal SessionSignal(){
            string name=Assembly.GetExecutingAssembly().Location.ToUpperInvariant().Replace('\\','|');
            signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Immersion.V13."+name,out First);
            home=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Immersion.V13.Home."+name);
        }
        internal void RequestOpen(bool toHome){(toHome?home:signal).Set();}
        internal void Listen(Main window){
            listener=ThreadPool.RegisterWaitForSingleObject(signal,delegate{
                if(!window.Dispatcher.HasShutdownStarted)
                    window.Dispatcher.BeginInvoke(new Action(window.OpenFromTray));
            },null,Timeout.Infinite,false);
            homeListener=ThreadPool.RegisterWaitForSingleObject(home,delegate{
                if(!window.Dispatcher.HasShutdownStarted)
                    window.Dispatcher.BeginInvoke(new Action(window.OpenHome));
            },null,Timeout.Infinite,false);
        }
        public void Dispose(){
            if(listener!=null)listener.Unregister(null);
            if(homeListener!=null)homeListener.Unregister(null);
            signal.Dispose();home.Dispose();
        }
    }

    internal sealed class LoginState {
        internal bool Dock,Clock,Island,Clear,Icons;
        internal BarMode Mode;
        internal string Wallpaper;
        internal void Read(string value){
            switch(value){
                case "dock":Dock=true;break;
                case "clock":Clock=true;break;
                case "island":Island=true;break;
                case "clear":Clear=true;break;
                case "icons":Icons=true;break;
                case "auto":Mode=BarMode.Auto;break;
                case "hidden":Mode=BarMode.Hidden;break;
                default:if(value.StartsWith("wall=",StringComparison.Ordinal))Wallpaper=value.Substring(5);break;
            }
        }
        internal void Write(List<string> lines){
            if(Dock)lines.Add("@dock");
            if(Clock)lines.Add("@clock");
            if(Island)lines.Add("@island");
            if(Clear)lines.Add("@clear");
            if(Icons)lines.Add("@icons");
            if(Mode!=BarMode.Normal)lines.Add(Mode==BarMode.Auto?"@auto":"@hidden");
            if(!String.IsNullOrEmpty(Wallpaper))lines.Add("@wall="+Wallpaper);
        }
    }

    internal partial class Main {
        bool loginEnabled,restoring;
        Button closeButton;
        Forms.NotifyIcon tray;
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
        static Drawing.Icon TrayIcon(){
            using(var bmp=new Drawing.Bitmap(32,32))
            using(var g=Drawing.Graphics.FromImage(bmp))
            using(var fill=new Drawing.Drawing2D.LinearGradientBrush(new Drawing.Rectangle(0,0,32,32),
                Drawing.Color.FromArgb(57,194,247),Drawing.Color.FromArgb(90,61,220),58f)){
                g.SmoothingMode=Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(fill,1,1,30,30);
                g.FillPolygon(Drawing.Brushes.White,new[]{new Drawing.Point(16,4),new Drawing.Point(19,13),
                    new Drawing.Point(27,16),new Drawing.Point(19,19),new Drawing.Point(16,28),
                    new Drawing.Point(13,19),new Drawing.Point(5,16),new Drawing.Point(13,13)});
                var h=bmp.GetHicon();
                try{using(var icon=Drawing.Icon.FromHandle(h))return (Drawing.Icon)icon.Clone();}
                finally{DestroyIcon(h);}
            }
        }
        void AddTray(){
            if(tray!=null)return;
            var menu=new Forms.ContextMenu();
            menu.MenuItems.Add("打开沉浸",delegate{OpenFromTray();});
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("退出沉浸",delegate{Dispatcher.BeginInvoke(new Action(Close));});
            tray=new Forms.NotifyIcon{Text="Immersion · 沉浸 V13",Icon=TrayIcon(),ContextMenu=menu};
            tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e){
                if(e.Button==Forms.MouseButtons.Left)OpenFromTray();
            };
            tray.Visible=true;
            if(closeButton!=null)closeButton.ToolTip="收起到系统托盘";
        }
        void RemoveTray(){
            if(tray==null)return;
            var icon=tray.Icon;var menu=tray.ContextMenu;
            tray.Visible=false;tray.Dispose();tray=null;
            menu.Dispose();icon.Dispose();
            if(closeButton!=null)closeButton.ToolTip="关闭并停止所有组件";
        }
        internal void OpenHome(){
            if(IsVisible && !closing && preferences==null){
                if(taskSheet!=null)DismissTaskSheet();
                Go(0);
            }
            OpenFromTray();
        }
        internal void OpenFromTray(){
            if(closing)return;
            if(!IsVisible){
                BuildInterface();
                if(closeButton!=null && tray!=null)closeButton.ToolTip="收起到系统托盘";
                index=0;Go(0);Show();
            }
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Activate();
        }
        void CloseOrHide(){
            if(tray==null){Close();return;}
            if(taskSheet!=null)DismissTaskSheet();
            Hide();Clear();refreshHome=null;
            foreach(var item in lib.Items)item.ReleasePreview();
            foreach(var item in workshop)item.Thumb=null;
        }
        void CaptureLogin(){
            var state=lib.Login;
            state.Clock=tools.Clock!=null;state.Dock=tools.Dock!=null;state.Island=tools.Island!=null;
            state.Mode=taskbar.Mode;state.Clear=taskbar.Clear;state.Icons=icons.Enabled;
            state.Wallpaper=applied==null?null:applied.Key;
        }
        void SaveLogin(){if(loginEnabled && !closing && !restoring)Save();}
        void ChangeLogin(bool enable){
            if(enable){
                CaptureLogin();lib.Save();
                try{AddTray();LoginRegistration.Set(true);}
                catch{RemoveTray();throw;}
            }else{
                LoginRegistration.Set(false);RemoveTray();
            }
            loginEnabled=enable;
        }
        DockWindow pendingDock;
        internal void PrepareLoginDock(){
            tools.SetDockMode(lib.Login.Mode);
            try{pendingDock=tools.PrepareBar(testing);}catch{pendingDock=null;}
        }
        internal void StartSession(Task<System.Windows.Media.Imaging.BitmapSource> warm){
            loginEnabled=true;
            restoring=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>RestoreSession(warm)));
        }
        async Task RestoreWallpaper(Scene scene,Task<System.Windows.Media.Imaging.BitmapSource> warm){
            // Decode imported stills off the dispatcher too. A disconnected drive
            // must not block the tray or keep the entire session in restore mode.
            if(scene.Video){
                var exists=Task.Run(()=>File.Exists(scene.FileName));
                if(await Task.WhenAny(exists,Task.Delay(8500))!=exists || !await exists)return;
            }else{
                warm=warm??Program.WarmWallpaper(scene);
                if(!warm.IsCompleted && await Task.WhenAny(warm,Task.Delay(8500))!=warm)return;
                if(await warm==null)return;
            }
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            while(elapsed.ElapsedMilliseconds<8500 && !closing && loginEnabled && applied==null){
                if(Wallpaper.DesktopReady()){
                    Apply(scene);
                    if(applied!=null)break;
                }
                await Task.Delay(elapsed.ElapsedMilliseconds<1500?24:90);
            }
            // Scene caches its decoded bitmap weakly. Retain this one only
            // through the first attach, even if Explorer starts late.
            GC.KeepAlive(warm);
        }
        async Task RestoreWorkshopFile(string path){
            var scene=await Task.Run(()=>SteamWallpaper.RestoreMedia(path));
            if(scene!=null && !closing && loginEnabled && applied==null)await RestoreWallpaper(scene,null);
        }
        async void RestoreSession(Task<System.Windows.Media.Imaging.BitmapSource> warm){
            var state=lib.Login;
            var failed=new List<string>();
            try{
                tools.SetDockMode(state.Mode);
                if(state.Dock)try{tools.OpenBar(testing,pendingDock);}catch{failed.Add("Dock");}
                pendingDock=null;
                Task wallpaper=null;
                if(!testing && state.Wallpaper!=null && applied==null){
                    var scene=lib.Items.FirstOrDefault(s=>s.Key==state.Wallpaper);
                    if(scene!=null)wallpaper=RestoreWallpaper(scene,warm);
                    else wallpaper=RestoreWorkshopFile(state.Wallpaper);
                }
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                if(closing || !loginEnabled)return;
                AddTray();
                // Give a pending first frame priority over widget blur and media discovery.
                if(wallpaper!=null && !wallpaper.IsCompleted){
                    await Task.WhenAny(wallpaper,Task.Delay(300));
                    if(closing || !loginEnabled)return;
                }
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                if(closing || !loginEnabled)return;
                if(state.Clock)try{tools.ToggleClock();}catch{failed.Add("时钟");}
                if(state.Island)try{tools.ToggleMusic();}catch{failed.Add("灵动岛");}
                if(wallpaper!=null){
                    await wallpaper;
                    if(closing || !loginEnabled)return;
                    if(applied==null)failed.Add("壁纸");
                }
                // Legacy @clear must not reapply an accent after TranslucentTB exits.
                bool bar=state.Mode!=BarMode.Normal;
                if(!testing && (bar || state.Icons)){
                    for(int i=0;i<40 && FindWindow("Shell_TrayWnd",null)==IntPtr.Zero;i++){
                        await System.Threading.Tasks.Task.Delay(200);
                        if(closing || !loginEnabled)return;
                    }
                }
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                if(closing || !loginEnabled)return;
                if(bar && !taskbar.Set(false,state.Mode,testing)){
                    await System.Threading.Tasks.Task.Delay(600);
                    if(closing || !loginEnabled)return;
                    if(!taskbar.Set(false,state.Mode,testing))failed.Add("任务栏");
                }
                tools.SetDockMode(taskbar.Mode);
                if(state.Icons && !testing && !icons.Enable(new WindowInteropHelper(this).EnsureHandle()))failed.Add("图标隐藏");
            }catch{failed.Add("桌面组件");}
            finally{
                restoring=false;
                if(!closing && IsVisible){if(page==0 && !detail)ResetHome();Draw();}
                if(!closing && failed.Count!=0 && tray!=null)
                    tray.Text="沉浸 · 未恢复 "+String.Join("、",failed);
            }
        }
    }
}
