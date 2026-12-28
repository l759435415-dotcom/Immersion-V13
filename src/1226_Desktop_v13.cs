using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Immersion {
    // The shell owns the desktop. We own only a native host and its WPF child.
    internal sealed class Wallpaper {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr last,string cls,string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,IntPtr wp,IntPtr lp,uint flags,uint wait,out IntPtr result);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateWindowEx(uint ex,string cls,string name,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr module,IntPtr data);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint cmd);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        delegate void OrderEvent(IntPtr hook,uint kind,IntPtr window,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,OrderEvent handler,uint pid,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [StructLayout(LayoutKind.Sequential)] struct Box {public int left,top,right,bottom;}
        readonly Border root=new Border{Background=Brushes.Black,ClipToBounds=true};
        readonly Action<string> report;
        readonly DispatcherTimer check=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        readonly OrderEvent orderChanged;
        readonly DispatcherTimer repair=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(16)};
        IntPtr host,parent,icons,observer;
        HwndSource surface;
        bool closed,waitingForVideo;
        Player player;
        internal System.Threading.Tasks.Task<bool> VideoReady {get{return player.VideoReady;}}
        public Wallpaper(Scene scene,bool fx,Action<string> fail){
            report=fail;
            orderChanged=OnDesktopOrder;
            Replace(scene,fx);
            check.Tick+=delegate{Maintain();};
            repair.Tick+=delegate{repair.Stop();Maintain();};
        }
        void OnDesktopOrder(IntPtr hook,uint kind,IntPtr window,int obj,int child,uint thread,uint time){
            if(closed || repair.IsEnabled || window==IntPtr.Zero || window==host)return;
            if(window==parent || GetParent(window)==parent)repair.Start();
        }
        void Maintain(){
            if(!closed && !Place(false)){
                check.Stop();
                report("桌面环境已改变，请重新设置壁纸。");
            }
        }
        internal void SetSound(bool enabled){
            if(!closed)player.SetSound(enabled);
        }
        internal void SetEffects(bool enabled){
            if(!closed)player.SetEffects(enabled);
        }
        public void Replace(Scene scene,bool fx){
            Player next=null;
            next=new Player(scene,fx,msg=>root.Dispatcher.BeginInvoke(new Action(delegate{
                if(!closed && player==next)report(msg);
            })),desktop:true);
            var old=player;
            root.Child=next;player=next;
            if(old!=null)old.Dispose();
            if(waitingForVideo)RevealVideo(next);
        }
        async void RevealVideo(Player source){
            // Keep the matching system still visible while WPF initializes its decoder.
            if(!await source.VideoReady || closed || source!=player)return;
            await Dispatcher.Yield(DispatcherPriority.Background);
            if(closed || source!=player || !waitingForVideo)return;
            waitingForVideo=false;
            SetLayeredWindowAttributes(host,0,255,2);
        }
        bool Place(bool first){
            Box box,own;
            if(host==IntPtr.Zero || GetParent(host)!=parent || !GetClientRect(parent,out box) || !GetClientRect(host,out own))return false;
            if(icons!=IntPtr.Zero && GetParent(icons)!=parent)return false;
            if(box.right<100 || box.bottom<100)return !first;
            bool resize=own.right!=box.right || own.bottom!=box.bottom;
            if(!first && !resize && GetWindow(host,3)==icons)return true;
            if(resize && !SetWindowPos(surface.Handle,IntPtr.Zero,0,0,box.right,box.bottom,0x14))return false;
            return SetWindowPos(host,icons,0,0,box.right,box.bottom,first?0x50u:resize?0x10u:0x13u);
        }
        internal static bool DesktopReady(){
            foreach(string name in new[]{"Progman","WorkerW"}){
                IntPtr p=IntPtr.Zero;
                while((p=FindWindowEx(IntPtr.Zero,p,name,null))!=IntPtr.Zero){
                    if(FindWindowEx(p,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero)return true;
                }
            }
            return false;
        }
        public bool Attach(bool restoring=false){
            IntPtr prog=FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Progman",null),result;
            if(prog==IntPtr.Zero)return false;
            if(FindWindowEx(prog,IntPtr.Zero,"WorkerW",null)==IntPtr.Zero)
                SendMessageTimeout(prog,0x052c,new IntPtr(13),new IntPtr(1),2,restoring?100u:1000u,out result);
            var view=FindWindowEx(prog,IntPtr.Zero,"SHELLDLL_DefView",null);
            if(view!=IntPtr.Zero && FindWindowEx(prog,IntPtr.Zero,"WorkerW",null)!=IntPtr.Zero){
                parent=prog;icons=view;
            }else{
                IntPtr p=IntPtr.Zero;
                while((p=FindWindowEx(IntPtr.Zero,p,null,null))!=IntPtr.Zero){
                    if(FindWindowEx(p,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero)continue;
                    parent=FindWindowEx(IntPtr.Zero,p,"WorkerW",null);break;
                }
            }
            Box box;
            if(parent==IntPtr.Zero || !GetClientRect(parent,out box) || box.right<100 || box.bottom<100)return false;
            // On Windows 11 the native parent owns constant opacity. Only
            // its ordinary WPF child renders the image and moving stars.
            uint ex=0x08000080u | (icons!=IntPtr.Zero?0x80000u:0);
            host=CreateWindowEx(ex,"STATIC","Immersion.Wallpaper",0x46000000,0,0,box.right,box.bottom,parent,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            waitingForVideo=restoring && icons!=IntPtr.Zero && !VideoReady.IsCompleted;
            if(host==IntPtr.Zero || (icons!=IntPtr.Zero && !SetLayeredWindowAttributes(host,0,(byte)(waitingForVideo?0:255),2)))return false;
            var options=new HwndSourceParameters("Immersion.Scene",box.right,box.bottom){
                WindowStyle=0x56000000,ParentWindow=host,PositionX=0,PositionY=0};
            surface=new HwndSource(options);
            surface.SizeToContent=SizeToContent.Manual;
            surface.CompositionTarget.BackgroundColor=Colors.Black;
            surface.RootVisual=root;
            root.UpdateLayout();
            if(!Place(true))return false;
            observer=SetWinEventHook(0x8002,0x8004,IntPtr.Zero,orderChanged,0,0,2);
            if(waitingForVideo)RevealVideo(player);
            check.Start();return true;
        }
        public void Close(){
            if(closed)return;
            closed=true;check.Stop();repair.Stop();
            if(observer!=IntPtr.Zero)UnhookWinEvent(observer);
            player.Dispose();
            if(surface!=null)surface.Dispose();
            if(host!=IntPtr.Zero && GetParent(host)==parent)DestroyWindow(host);
            host=IntPtr.Zero;
        }
    }
}
