using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Collections.Generic;

namespace Immersion {
    internal partial class DockWindow {
        readonly DispatcherTimer refresh=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        List<LiveApp> active=new List<LiveApp>();
        bool refreshing,finished;
        internal void BeginWatching(){
            if(test)return;
            refresh.Tick+=delegate{RefreshApps();};
            refresh.Start();RefreshApps();
        }
        async void RefreshApps(){
            if(finished || refreshing)return;
            refreshing=true;
            try{
                var handle=new WindowInteropHelper(this).Handle;
                var next=await System.Threading.Tasks.Task.Run(()=>RunningApps.List(handle));
                if(!finished)SetApps(next);
            }catch(Exception){ /* Retry on the next tick during shell or session changes. */ }
            finally{refreshing=false;}
        }
        internal void SetApps(List<LiveApp> fresh){
            var stable=RunningApps.Stable(active,fresh);
            bool same=stable.Count==active.Count && stable.Select(a=>a.Window).SequenceEqual(active.Select(a=>a.Window));
            if(same){
                for(int i=0;i<active.Count;i++){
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
            if(!test && app.Icon==null)app.Icon=RunningApps.ReadIcon(app.Window);
            FrameworkElement glyph;
            if(app.Icon==null)glyph=Art(app.Key,offset+Icons.Children.Count);
            else {
                glyph=new Image{Source=app.Icon,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(glyph,BitmapScalingMode.HighQuality);
            }
            var b=Slot(glyph,app.Name,delegate{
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
