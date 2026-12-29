using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Threading;

namespace Immersion {
    internal partial class DockWindow {
        internal Button TrayButton,CenterButton;
        internal ControlCenter Center;
        internal bool TestTrayOpen;
        bool trayBusy;
        int request;
        IntPtr openedTray;

        static FrameworkElement SystemGlyph(bool controls){return ActionGlyph(controls?2:1);}
        // The three Dock actions share a 36-DIP grid, with independent color ramps.
        static FrameworkElement ActionGlyph(int index){
            string[][] colors={
                new[]{"#48D8FF","#3873FA","#7947F5","#F067D8"},
                new[]{"#65F4C9","#07C5AD","#009BD1","#2162ED"},
                new[]{"#FFCC53","#FF7251","#EE387F","#A039EE"}
            };
            var canvas=new Canvas{Width=36,Height=36};
            var gradient=new LinearGradientBrush{StartPoint=new Point(.04,0),EndPoint=new Point(.9,1)};
            for(int i=0;i<4;i++)gradient.GradientStops.Add(new GradientStop(UI.B(colors[index][i]).Color,i/3.0));
            gradient.Freeze();
            var icon=new Grid{Width=36,Height=36};
            icon.Children.Add(new Border{CornerRadius=new CornerRadius(10),Background=gradient,
                BorderThickness=new Thickness(.6),BorderBrush=Blend("#B3FFFFFF","#36FFFFFF","#56D8EEFF")});
            icon.Children.Add(canvas);
            Action<string,Brush> fill=(d,b)=>canvas.Children.Add(new System.Windows.Shapes.Path{
                Data=Geometry.Parse(d),Fill=b,Stretch=Stretch.None});
            Action<string,Brush,double> line=(d,b,w)=>canvas.Children.Add(new System.Windows.Shapes.Path{
                Data=Geometry.Parse(d),Stroke=b,StrokeThickness=w,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            Action<double,double,double,Brush> dot=(x,y,r,b)=>{
                var circle=new System.Windows.Shapes.Ellipse{Width=2*r,Height=2*r,Fill=b};
                Canvas.SetLeft(circle,x-r);Canvas.SetTop(circle,y-r);canvas.Children.Add(circle);
            };
            var white=Blend("#FFFFFF","#E9FAFF");
            if(index==0){
                fill("M12.4 21.8 Q7 22 5.2 30.8 Q14.6 29.1 14.8 24 Z",Blend("#FFF8BA","#FFAD35","#FF7361"));
                fill("M12 23 L8.8 27.2 L13.1 25 Z",Brushes.White);
                fill("M15.3 13.6 Q10 12.5 6.2 18.3 L12.1 18.9 Z M22.7 20.6 Q23.6 26 17.7 29.9 L17.1 24 Z",Blend("#FAF9FF","#87D9FF"));
                fill("M11.4 19.2 C15.5 10.7 22.1 6.2 29.7 6.3 C29.6 14.4 25.1 20.6 16.6 24.6 Z",white);
                dot(21.9,14.1,3.35,UI.B("#4A57E5"));dot(21.9,14.1,2.3,Blend("#80EDFF","#278BF8"));
                line("M11.2 21.6 L14.4 24.8",Brushes.White,1.55);
            }else if(index==1){
                line("M12.1 13.7 L18 7.7 L23.9 13.7 M18 8.4 L18 19.7",Brushes.White,2.65);
                line("M10.7 16 L7 21.4 L7 25.8 Q7 28 9.3 28 L26.7 28 Q29 28 29 25.8 L29 21.4 L25.3 16",white,2.3);
                line("M7.8 21.4 H13 L15 23.9 H21 L23 21.4 H28.2",Brushes.White,2.4);
            }else{
                line("M8 12 H28 M8 24 H28",Brushes.White,3.3);
                dot(13,12,5.35,UI.B("#F97157"));dot(23,24,5.35,UI.B("#E13C90"));
                dot(13,12,4.05,white);dot(23,24,4.05,white);
            }
            return icon;
        }
        void CloseSystemPanels(){
            request++;
            if(Center!=null)Center.Close();
            CloseTray();
        }
        void CloseTray(){
            TestTrayOpen=false;
            var old=openedTray;openedTray=IntPtr.Zero;
            if(old!=IntPtr.Zero && NativeTray.Visible()==old)
                Task.Run(()=>NativeTray.SetOpen(false));
        }
        void DismissLaunchpad(){
            if(pad==null)return;
            // Hide immediately on a panel switch so its closing animation cannot overlap the next panel.
            pad.Hide();pad.Dismiss();
        }
        async void ToggleTray(){
            if(finished || trayBusy)return;
            int ticket=++request;
            if(Center!=null)Center.Close();
            DismissLaunchpad();
            if(test){TestTrayOpen=!TestTrayOpen;return;}
            trayBusy=true;
            try{
                bool open=NativeTray.Visible()==IntPtr.Zero;
                var h=await Task.Run(()=>NativeTray.SetOpen(open));
                openedTray=IntPtr.Zero;
                if(!open)return;
                if(finished || ticket!=request){
                    if(h!=IntPtr.Zero && NativeTray.Visible()==h)await Task.Run(()=>NativeTray.SetOpen(false));
                    return;
                }
                if(h==IntPtr.Zero){
                    ControlCenter.OpenSettings("taskbar");
                    return;
                }
                openedTray=h;
                if(IsLoaded && IsVisible)NativeTray.Place(h,this);
            }finally{trayBusy=false;}
        }
        async void ToggleCenter(){
            if(finished)return;
            int ticket=++request;
            if(Center!=null){Center.Close();return;}
            DismissLaunchpad();
            TestTrayOpen=false;
            if(!test && (trayBusy || NativeTray.Visible()!=IntPtr.Zero)){
                openedTray=IntPtr.Zero;
                if(await Task.Run(()=>NativeTray.SetOpen(false))!=IntPtr.Zero || finished || ticket!=request)return;
            }
            var sheet=new ControlCenter(this,test);
            Center=sheet;
            sheet.Closed+=delegate{if(Center==sheet)Center=null;};
            sheet.Show();
            if(!test)sheet.Activate();
        }
    }

    // Ask Explorer to display its own live notification area. Explorer owns every icon,
    // updated tooltip, left/right click, menu and the lifetime of this popup.
    internal static class NativeTray {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string caption);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string cls,string name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out TaskbarSession.Area rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        internal static IntPtr Visible(){
            uint shell,owner;
            if(GetWindowThreadProcessId(FindWindow("Shell_TrayWnd",null),out shell)==0)return IntPtr.Zero;
            foreach(string cls in new[]{"TopLevelWindowForOverflowXamlIsland","NotifyIconOverflowWindow"}){
                IntPtr h=FindWindow(cls,null);
                if(h!=IntPtr.Zero && IsWindowVisible(h) && GetWindowThreadProcessId(h,out owner)!=0 && shell==owner)return h;
            }
            return IntPtr.Zero;
        }
        static InvokePattern Chevron(){
            var shell=FindWindow("Shell_TrayWnd",null);
            if(shell==IntPtr.Zero)return null;
            var bridge=FindWindowEx(shell,IntPtr.Zero,"Windows.UI.Composition.DesktopWindowContentBridge",null);
            foreach(var h in new[]{bridge,shell}){
                if(h==IntPtr.Zero)continue;
                var root=AutomationElement.FromHandle(h);
                var found=root.FindAll(TreeScope.Descendants,new OrCondition(
                    new PropertyCondition(AutomationElement.AutomationIdProperty,"SystemTrayIcon"),
                    new PropertyCondition(AutomationElement.ClassNameProperty,"Button")));
                foreach(AutomationElement item in found){
                    var name=item.Current.Name??"";
                    if(name!="显示隐藏的图标" && name!="显示隐藏图标" &&
                       !name.Equals("Show hidden icons",StringComparison.OrdinalIgnoreCase) &&
                       name!="顯示隱藏的圖示" && name!="顯示隱藏圖示")continue;
                    object invoke;
                    if(item.TryGetCurrentPattern(InvokePattern.Pattern,out invoke))return (InvokePattern)invoke;
                }
            }
            return null;
        }
        static readonly object gate=new object();
        internal static IntPtr SetOpen(bool open){
            lock(gate)try{
                var old=Visible();
                if((old!=IntPtr.Zero)==open)return old;
                var button=Chevron();
                if(button==null)return IntPtr.Zero;
                if((Visible()!=IntPtr.Zero)!=open)button.Invoke();
                for(int n=0;n<50;n++){
                    var current=Visible();
                    if((current!=IntPtr.Zero)==open)return current;
                    Thread.Sleep(20);
                }
            }catch(Exception){}
            return Visible();
        }
        internal static void Place(IntPtr popup,DockWindow dock){
            TaskbarSession.Area r;
            if(popup==IntPtr.Zero || Visible()!=popup || !GetWindowRect(popup,out r))return;
            int w=r.Right-r.Left,h=r.Bottom-r.Top;
            if(w<=0 || h<=0)return;
            var toPixels=PresentationSource.FromVisual(dock).CompositionTarget.TransformToDevice;
            var work=Rect.Transform(SystemParameters.WorkArea,toPixels);
            var anchor=dock.TrayButton.TranslatePoint(new Point(25,0),dock);
            var top=dock.PointToScreen(new Point(anchor.X,14));
            int x=(int)Math.Round(Math.Max(work.Left+4,Math.Min(top.X-w*.5,work.Right-w-4)));
            int y=(int)Math.Round(top.Y-h);
            if(y<work.Top)y=(int)Math.Min(work.Bottom-h-4,dock.PointToScreen(new Point(0,dock.ActualHeight)).Y);
            // Move only the just-opened overflow popup, never the taskbar or user cursor.
            SetWindowPos(popup,IntPtr.Zero,x,Math.Max((int)work.Top,y),0,0,0x4015);
        }
    }
}
