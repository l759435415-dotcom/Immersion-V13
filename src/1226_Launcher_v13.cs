using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Interop;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using Microsoft.Win32;
using Vector=System.Windows.Shapes.Path;

namespace Immersion {
    internal partial class DockWindow : Window {
        internal readonly StackPanel Row=UI.Row(),Icons=UI.Row();
        internal Button Finder;
        readonly Action<string> say;
        readonly bool test;
        readonly int capacity;
        int offset;
        bool dragged,manualHeight;
        internal BarMode Mode {get;private set;}
        internal Launchpad pad;
        readonly Library library;
        readonly Action saveLibrary;
        readonly Dictionary<string,BitmapSource> cache=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);

        public DockWindow(Action<string> notify,bool testing,Library data,Action save){
            library=data;saveLibrary=save;
            say=notify;test=testing;
            capacity=test?9:Math.Min(20,Math.Max(1,(int)((SystemParameters.WorkArea.Width-334)/50)));
            Title="Immersion · Dock";
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            SizeToContent=SizeToContent.WidthAndHeight;
            ShowInTaskbar=false;ShowActivated=false;Topmost=true;
            AllowsTransparency=true;Background=Brushes.Transparent;
            FontFamily=new FontFamily("Microsoft YaHei UI");
            var container=new Grid{Margin=new Thickness(14,24,14,12)};
            var shadow=UI.Box("#AF050E23",25,null);
            shadow.Effect=new DropShadowEffect{BlurRadius=18,ShadowDepth=3,Opacity=.48,Color=Colors.Black};
            container.Children.Add(shadow);
            var well=UI.Box("#BB11192B",25,null);
            well.Background=Blend("#B151617D","#97243656","#A1091230","#B0203153");
            well.BorderThickness=new Thickness(1.45);
            well.BorderBrush=Blend("#F2E6F5FF","#6081B3EA","#517FA3D7","#B8B1D9FF");
            container.Children.Add(well);
            var lip=UI.Box("#00000000",23,null);lip.Margin=new Thickness(2);
            lip.BorderThickness=new Thickness(1);
            lip.BorderBrush=Blend("#5881BAFF","#00FFFFFF","#405678AF");
            container.Children.Add(lip);
            Row.Height=66;Row.Margin=new Thickness(10,0,10,0);
            // Keep pointer tracking continuous in the temporary gaps between moving icons.
            Row.Background=Brushes.Transparent;
            container.Children.Add(Row);Content=container;
            Row.MouseMove+=delegate(object o,MouseEventArgs e){if(!test)Track(e.GetPosition(Row).X);};
            Row.MouseLeave+=delegate{if(!test)Track(-1);};
            container.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
                if(e.LeftButton==MouseButtonState.Pressed){
                    dragged=true;manualHeight=Mode==BarMode.Normal;
                    DragMove();Position();Locate();
                }
            };
            PreviewMouseWheel+=delegate(object o,MouseWheelEventArgs e){
                if(active.Count>capacity){Page(e.Delta<0?1:-1);e.Handled=true;}
            };
            PreviewKeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Escape)ClosePopup();};
            Loaded+=delegate{
                Position();Locate();BeginWatching();
                if(!test)SystemParameters.StaticPropertyChanged+=OnDesktopGeometry;
            };
            SizeChanged+=delegate{if(IsLoaded){Position();Locate();}};
            Closed+=delegate{if(!test)SystemParameters.StaticPropertyChanged-=OnDesktopGeometry;finished=true;refresh.Stop();StopTracking();ClosePopup();};
            Build();
        }
        internal void SetBarMode(BarMode value){
            if(Mode==value)return;
            bool targetChanged=(Mode==BarMode.Normal)!=(value==BarMode.Normal);
            Mode=value;
            if(!targetChanged)return;
            manualHeight=false;
            if(IsLoaded){Position();Locate();}
        }
        void OnDesktopGeometry(object sender,System.ComponentModel.PropertyChangedEventArgs e){
            if(e.PropertyName=="PrimaryScreenHeight" || e.PropertyName=="PrimaryScreenWidth" ||
               (e.PropertyName=="WorkArea" && Mode==BarMode.Normal)){
                Dispatcher.BeginInvoke(new Action(delegate{if(IsVisible){Position();Locate();}}));
            }
        }
        // The visible shell ends 12 DIPs before the transparent window does.
        // Use the monitor bottom in both hidden modes, independent of taskbar hover.
        internal static double DockTop(BarMode mode,double workBottom,double screenBottom,double height,double padding){
            return mode==BarMode.Normal?workBottom-height-2:screenBottom-height+padding-2;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string caption);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
        [StructLayout(LayoutKind.Sequential)]
        struct DockPosition {
            internal IntPtr Window,After;
            internal int X,Y,Width,Height;
            internal uint Flags;
        }
        protected override void OnSourceInitialized(EventArgs e){
            base.OnSourceInitialized(e);
            if(!test)HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(KeepBelowTray);
        }
        IntPtr KeepBelowTray(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled){
            const int WindowPosChanging=0x46,ExStyle=-20,TopmostStyle=8;
            const uint NoZOrder=4;
            if(message!=WindowPosChanging || Mode!=BarMode.Auto || l==IntPtr.Zero)return IntPtr.Zero;
            var pos=(DockPosition)Marshal.PtrToStructure(l,typeof(DockPosition));
            if((pos.Flags&NoZOrder)!=0 || (pos.After!=IntPtr.Zero && pos.After!=new IntPtr(-1)))return IntPtr.Zero;
            // Avoid raising the Dock above the tray during a click or WPF resize.
            var tray=FindWindow("Shell_TrayWnd",null);
            if(tray!=IntPtr.Zero && (GetWindowLong(tray,ExStyle)&TopmostStyle)!=0){
                pos.After=tray;
                Marshal.StructureToPtr(pos,l,false);
            }
            return IntPtr.Zero;
        }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out TaskbarSession.Area bounds);
        double NormalBottom(Rect work,double screenBottom){
            // Native auto-hide can extend the work area to the full screen.
            // Reserve the tray's full height, ignoring its transient slide position.
            TaskbarSession.Area bounds;
            var source=PresentationSource.FromVisual(this);
            if(source==null || source.CompositionTarget==null ||
               !GetWindowRect(FindWindow("Shell_TrayWnd",null),out bounds))return work.Bottom;
            var toDip=source.CompositionTarget.TransformFromDevice;
            double h=(bounds.Bottom-bounds.Top)*toDip.M22;
            if(h<=0 || h>screenBottom*.4 || bounds.Right-bounds.Left<=bounds.Bottom-bounds.Top ||
                bounds.Bottom*toDip.M22<screenBottom-2)return work.Bottom;
            return Math.Min(work.Bottom,screenBottom-h);
        }
        internal static double DockLeft(Rect area,double width,int alignment){
            double free=Math.Max(0,area.Width-width);
            return area.Left+(alignment<0?0:alignment>0?free:Math.Round(free/2));
        }
        internal void ApplyAlignment(){
            dragged=false;
            if(IsLoaded){Position();Locate();}
        }
        void Position(){
            if(test){Left=-5000;Top=-5000;return;}
            Rect work=SystemParameters.WorkArea;
            if(!dragged)Left=DockLeft(work,ActualWidth,library.DockAlign);
            else Left=Math.Max(work.Left,Math.Min(Left,work.Right-ActualWidth));
            if(!manualHeight){
                var padding=((FrameworkElement)Content).Margin.Bottom;
                double bottom=SystemParameters.PrimaryScreenHeight;
                double anchor=Mode==BarMode.Normal?NormalBottom(work,bottom):bottom;
                Top=DockTop(Mode,anchor,bottom,ActualHeight,padding);
            }
        }
        static LinearGradientBrush Blend(params string[] stops){
            var b=new LinearGradientBrush(Colors.White,Colors.Black,90);b.GradientStops.Clear();
            for(int j=0;j<stops.Length;j++)b.GradientStops.Add(new GradientStop(UI.B(stops[j]).Color,(double)j/(stops.Length-1)));
            b.Freeze();return b;
        }
        static Vector Shape(string points,double size,Brush color,bool stroke){
            var path=new Vector{Data=Geometry.Parse(points),Width=size,Height=size,Stretch=Stretch.Uniform,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            if(stroke){
                path.StrokeThickness=2;path.Stroke=color;path.StrokeStartLineCap=path.StrokeEndLineCap=PenLineCap.Round;
                path.StrokeLineJoin=PenLineJoin.Round;
            }else path.Fill=color;
            return path;
        }
        static Border Tile(UIElement content,string top="#444D65",string bottom="#111628"){
            var tile=UI.Box("#00000000",10,content);
            tile.BorderThickness=new Thickness(.65);tile.BorderBrush=UI.B("#66DEEFFF");
            tile.Background=Blend(top,bottom);return tile;
        }
        static FrameworkElement Rocket(){
            var surface=new Canvas{Width=32,Height=32,RenderTransformOrigin=new Point(.5,.5),
                RenderTransform=new RotateTransform(37)};
            Action<string,Brush> layer=delegate(string path,Brush brush){
                surface.Children.Add(new Vector{Data=Geometry.Parse(path),Fill=brush,Stretch=Stretch.None});
            };
            layer("M12.5 22 Q11 26 16 31 Q21 26 19.5 22 Z",Blend("#FFF4A0","#FF7C3F"));
            layer("M14.7 22 Q14 25 16 28 Q18 25 17.3 22 Z",Brushes.White);
            layer("M11 13 Q5 17 6 24 L13 21 L19 21 L26 24 Q27 17 21 13 Z",Blend("#B6F1FF","#5188F4"));
            layer("M16 1 Q8 8 11 21 Q16 23 21 21 Q24 8 16 1 Z",Blend("#FFFFFF","#E7F5FF","#B8D3FF"));
            layer("M16 1 Q21 11 17.5 21.7 L21 21 Q24 8 16 1 Z",UI.B("#79A1C4F3"));
            layer("M13 12 A3 3 0 1 1 19 12 A3 3 0 1 1 13 12",UI.B("#1C386B"));
            layer("M14 12 A2 2 0 1 1 18 12 A2 2 0 1 1 14 12",Blend("#2EA9FF","#ADFBFF"));
            layer("M12 21 Q16 22 20 21 L19 23 H13 Z",UI.B("#7290CE"));
            return Tile(surface,"#424D72","#111832");
        }
        static FrameworkElement AppsGrid(){
            return Shape("M0 0 H11 V11 H0 Z M12.5 0 H23.5 V11 H12.5 Z M0 12.5 H11 V23.5 H0 Z M12.5 12.5 H23.5 V23.5 H12.5 Z",32,Blend("#65DCFF","#0585FF"),false);
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfoShell{
            public IntPtr icon;
            public int index;
            public uint attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string display;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string type;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path,uint flags,out FileInfoShell info,uint size,uint request);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        FrameworkElement Art(string file,int ordinal){
            BitmapSource bmp;
            if(!test && Path.IsPathRooted(file) && !cache.TryGetValue(file,out bmp)){
                FileInfoShell info;
                SHGetFileInfo(file,0,out info,(uint)Marshal.SizeOf(typeof(FileInfoShell)),0x100);
                if(info.icon!=IntPtr.Zero){
                    try{
                        bmp=Imaging.CreateBitmapSourceFromHIcon(info.icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                        bmp.Freeze();cache[file]=bmp;
                    }catch{bmp=null;}
                    finally{DestroyIcon(info.icon);}
                }
            }
            if(!test && cache.TryGetValue(file,out bmp)){
                var image=new Image{Source=bmp,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);return image;
            }
            // Generated offline test fixtures have no associated application.
            string[] from={"#68C6FF","#FFB170","#CE94FF","#5AD8D8","#FF8FAF","#82A4FE","#AFE781","#FFC75D","#74B1FF"};
            string[] to={"#2369DA","#F15D43","#7245D5","#008586","#D2367B","#4452D4","#169B57","#EE8123","#1C579D"};
            var name=Path.GetFileNameWithoutExtension(file);
            var text=UI.T(String.IsNullOrEmpty(name)?"↗":name.Substring(0,1),18,"#FFFFFF",true);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            return Tile(text,from[ordinal%from.Length],to[ordinal%to.Length]);
        }
        Button Slot(FrameworkElement glyph,string label,Action action) {
            var b=new Button{Width=50,Height=64,Cursor=Cursors.Hand,Background=Brushes.Transparent,BorderThickness=new Thickness(0),ToolTip=label};
            ToolTipService.SetInitialShowDelay(b,300);
            ToolTipService.SetPlacement(b,PlacementMode.Top);
            var template=new ControlTemplate(typeof(Button));
            var holder=new FrameworkElementFactory(typeof(Border));
            holder.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            holder.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            template.VisualTree=holder;b.Template=template;
            var surface=new Grid{IsHitTestVisible=false};
            var graphic=new Grid{Width=36,Height=36,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,12,0,0)};
            graphic.Children.Add(glyph);
            graphic.Effect=new DropShadowEffect{Opacity=.53,ShadowDepth=2,BlurRadius=4,Direction=270};
            var mirror=new Border{Width=36,Height=36,VerticalAlignment=VerticalAlignment.Top,
                Background=new VisualBrush(glyph),RenderTransformOrigin=new Point(.5,.5),RenderTransform=new ScaleTransform(1,-1)};
            var reflection=new Grid{Height=12,Width=36,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,50,0,0),
                OpacityMask=Blend("#5AFFFFFF","#00FFFFFF"),ClipToBounds=true};
            var canvas=new Canvas();canvas.Children.Add(mirror);reflection.Children.Add(canvas);
            surface.Children.Add(reflection);surface.Children.Add(graphic);
            b.Content=surface;b.Click+=delegate{action();};
            motion.Add(new Motion(b,graphic));return b;
        }
        void Divider(){
            var handle=UI.Box("#00000000",0,null);handle.Width=16;handle.Height=54;handle.Cursor=Cursors.SizeAll;
            var rule=UI.Box("#00000000",1,null);rule.Width=1.2;rule.Height=48;
            rule.Background=Blend("#0077ABFF","#A8C3DCFF","#0077ABFF");handle.Child=rule;
            handle.ToolTip="拖动 Dock";Row.Children.Add(handle);
        }
        void ClosePopup(){
            if(pad!=null)pad.Dismiss();
        }
        internal List<string> TestLinks;
        internal bool AnimateTest;
        void Search(){
            if(pad!=null){pad.Toggle();return;}
            var panel=new Launchpad(this,library,saveLibrary,test?TestLinks:null,say);
            pad=panel;
            panel.Closed+=delegate{if(pad==panel)pad=null;};
            panel.Show();
            if(!test)panel.Activate();
        }
    }
}
