using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Immersion {
    internal static class ClearGlass {
        // A single stroke within the original bounds. No outer shadow or bevel.
        internal static Border Frame(double radius,UIElement content=null){
            var shine=new LinearGradientBrush{StartPoint=new Point(0,.2),EndPoint=new Point(1,.95)};
            shine.GradientStops.Add(new GradientStop(UI.B("#28FFFFFF").Color,0));
            shine.GradientStops.Add(new GradientStop(UI.B("#0EFFFFFF").Color,.22));
            shine.GradientStops.Add(new GradientStop(UI.B("#04FFFFFF").Color,.225));
            shine.GradientStops.Add(new GradientStop(UI.B("#080F2524").Color,.65));
            shine.GradientStops.Add(new GradientStop(UI.B("#13F6FFFF").Color,1));
            shine.Freeze();
            return new Border{CornerRadius=new CornerRadius(radius),Child=content,
                Background=shine,BorderThickness=new Thickness(1.1),BorderBrush=UI.B("#C9EBFAF9")};
        }
        internal static DropShadowEffect TextContrast(){
            return new DropShadowEffect{ShadowDepth=1,BlurRadius=3.5,Opacity=.9,Color=Color.FromRgb(9,22,27)};
        }
    }
    internal partial class Main {
        internal Grid WidgetGlass(int w,int h,int r,bool dark){
            var g=new Grid();
            var shape=new CornerRadius(r);
            g.Children.Add(new Border{CornerRadius=shape,Background=UI.B(dark?"#D50D1629":"#91304C70"),
                Effect=new DropShadowEffect{BlurRadius=18,ShadowDepth=4,Opacity=.35,Color=Color.FromRgb(4,14,36)}});
            g.Children.Add(new Border{CornerRadius=shape,Background=DiffuseImage(),Opacity=dark?.42:.69});
            g.Children.Add(new Border{CornerRadius=shape,Background=dark?
                Gradient(110,"#78163144","#AB050C1F","#9C211837"):
                Gradient(127,"#6082B3D1","#362C4773","#4D423966","#578EADCE")});
            var feather=EdgeMask(w,h,r,dark?12:24);
            g.Children.Add(new Border{CornerRadius=shape,OpacityMask=feather,
                Background=Gradient(117,dark?"#6DD4EEFF":"#A3F1FFFF","#1CD6F5FF","#48BBDFFF","#5899C5F5")});
            g.Children.Add(new Border{CornerRadius=shape,Background=FrostGrain,Opacity=dark?.62:.88,
                BorderBrush=Gradient(120,"#D4F3FDFF","#478ACCEF","#45FFFFFF","#A0D5F4FF"),BorderThickness=new Thickness(1)});
            return g;
        }
    }
    internal class Widget : Window {
        internal readonly Grid Surface;
        protected readonly bool test;
        internal Widget(string title,int w,int h,int radius,int y,bool testing,bool island){
            test=testing;
            Title="Immersion · "+title;Topmost=island;ShowInTaskbar=false;ShowActivated=false;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            WindowStartupLocation=WindowStartupLocation.Manual;AllowsTransparency=true;Background=Brushes.Transparent;
            FontFamily=new FontFamily("Microsoft YaHei UI");
            Width=w+36;Height=h+36;
            var work=SystemParameters.WorkArea;
            Left=test?-5000:work.Left+(work.Width-Width)/2;Top=test?-5000:work.Top+y-18;
            Surface=new Grid();
            Surface.Children.Add(ClearGlass.Frame(radius));
            Surface.Width=w;Surface.Height=h;Surface.VerticalAlignment=VerticalAlignment.Top;
            Surface.Margin=new Thickness(0,18,0,0);Content=Surface;
            var menu=new ContextMenu();
            var close=new MenuItem{Header="关闭"+title};close.Click+=delegate{Close();};
            menu.Items.Add(close);Surface.ContextMenu=menu;
        }
    }

    // Desktop widgets share one stacking rule. Their popups remain ordinary windows.
    internal static class DesktopLayer {
        const int ExStyle=-20,NoActivate=0x08000000,ToolWindow=0x80;
        const int MouseActivate=0x21,WindowPosChanging=0x46;
        const uint NoZOrder=4,NoFocus=0x10,ShowFlag=0x40;
        static readonly IntPtr Bottom=new IntPtr(1);
        [StructLayout(LayoutKind.Sequential)] struct WindowPosition {
            public IntPtr Window,After;
            public int X,Y,Width,Height;
            public uint Flags;
        }
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        internal static void Attach(Window window){
            var h=new WindowInteropHelper(window).Handle;
            SetWindowLong(h,ExStyle,GetWindowLong(h,ExStyle)|NoActivate|ToolWindow);
            HwndSource.FromHwnd(h).AddHook(KeepBehindApps);
            SetWindowPos(h,Bottom,0,0,0,0,NoFocus|3);
        }
        static IntPtr KeepBehindApps(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){
            if(message==MouseActivate){
                handled=true;
                return new IntPtr(3); // MA_NOACTIVATE still delivers drag and menu clicks.
            }
            if(message==WindowPosChanging && l!=IntPtr.Zero){
                var pos=(WindowPosition)Marshal.PtrToStructure(l,typeof(WindowPosition));
                // WPF can raise a non-topmost window on first show or a drag.
                // Adjust only its stacking order, preserving the requested bounds.
                if((pos.Flags&NoZOrder)==0 || (pos.Flags&ShowFlag)!=0){
                    pos.After=Bottom;
                    pos.Flags=(pos.Flags&~NoZOrder)|NoFocus;
                    Marshal.StructureToPtr(pos,l,false);
                }
            }
            return IntPtr.Zero;
        }
    }

    internal sealed class TimeCard : Widget {
        readonly Library data;
        readonly Action savePosition;
        protected override void OnSourceInitialized(EventArgs e){
            base.OnSourceInitialized(e);
            DesktopLayer.Attach(this);
            if(test)return;
            RestorePosition();
            SystemParameters.StaticPropertyChanged+=OnDisplayChanged;
            Closed+=delegate{SystemParameters.StaticPropertyChanged-=OnDisplayChanged;};
        }
        void OnDisplayChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e){
            if(e.PropertyName.StartsWith("VirtualScreen",StringComparison.Ordinal) ||
                e.PropertyName=="PrimaryScreenWidth" || e.PropertyName=="PrimaryScreenHeight")
                Dispatcher.BeginInvoke(new Action(delegate{if(IsVisible)RestorePosition();}));
        }
        void RestorePosition(){
            if(!data.ClockX.HasValue || !data.ClockY.HasValue)return;
            var p=VisiblePosition(data.ClockX.Value,data.ClockY.Value);
            Left=p.X;Top=p.Y;
        }
        Point VisiblePosition(double x,double y){
            // Use the screen nearest the saved center, including monitors to the left of the primary.
            var target=PresentationSource.FromVisual(this).CompositionTarget;
            var center=target.TransformToDevice.Transform(new Point(x+Width/2,y+Height/2));
            // The taskbar can still occupy the work area before its login mode has been restored.
            var area=System.Windows.Forms.Screen.FromPoint(
                new System.Drawing.Point((int)center.X,(int)center.Y)).Bounds;
            var work=Rect.Transform(new Rect(area.Left,area.Top,area.Width,area.Height),target.TransformFromDevice);
            // Only the shadow may extend beyond the screen.
            return new Point(Math.Max(work.Left-18,Math.Min(x,work.Right-Width+18)),
                             Math.Max(work.Top-18,Math.Min(y,work.Bottom-Height+18)));
        }
        internal void MoveByMouse(Action drag){
            if(data.ClockLocked)return;
            var start=new Point(Left,Top);
            drag();
            if(!IsVisible || new Point(Left,Top)==start)return;
            var p=data.ClockLocked?start:VisiblePosition(Left,Top);
            Left=p.X;Top=p.Y;
            if(data.ClockLocked)return;
            data.ClockX=p.X;data.ClockY=p.Y;
            savePosition();
        }
        readonly TextBlock date=UI.T("",21,"#F1F8FF",true), time=UI.T("",84,"#FFFFFF",true);
        readonly TextBlock seconds=UI.T("",34,"#E5F5FF",true);
        internal TimeCard(bool testing,Library library,Action changed):base("桌面时钟",400,190,22,110,testing,false){
            data=library;savePosition=changed;
            Surface.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.LeftButton==MouseButtonState.Pressed)MoveByMouse(DragMove);
            };
            var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            var row=UI.Row();row.HorizontalAlignment=HorizontalAlignment.Center;
            time.FontFamily=seconds.FontFamily=new FontFamily("Segoe UI");time.FontWeight=FontWeights.SemiBold;
            seconds.VerticalAlignment=VerticalAlignment.Bottom;UI.Space(seconds,9,0,0,16);
            row.Children.Add(time);row.Children.Add(seconds);stack.Children.Add(row);
            date.HorizontalAlignment=HorizontalAlignment.Center;UI.Space(date,0,-2,0,13);
            stack.Children.Add(date);
            stack.Effect=new DropShadowEffect{ShadowDepth=1.5,BlurRadius=4.5,Opacity=.76,Color=Color.FromRgb(9,22,27)};
            Surface.Children.Add(stack);
            var timer=new DispatcherTimer();
            Action tick=delegate{
                var now=DateTime.Now;
                Update(now);
                timer.Interval=TimeSpan.FromMilliseconds(1001-now.Millisecond);
            };
            timer.Tick+=delegate{tick();};
            Closed+=delegate{timer.Stop();};tick();if(!test)timer.Start();
        }
        DateTime lastStamp;
        internal void Update(DateTime stamp){
            if(time.Text.Length==0 || stamp.Hour!=lastStamp.Hour || stamp.Minute!=lastStamp.Minute)
                time.Text=stamp.ToString("HH':'mm");
            if(seconds.Text.Length==0 || stamp.Second!=lastStamp.Second)seconds.Text=stamp.ToString("ss");
            if(date.Text.Length==0 || stamp.Date!=lastStamp.Date)
                date.Text=stamp.ToString("M月d日    dddd",CultureInfo.GetCultureInfo("zh-CN"));
            lastStamp=stamp;
        }
    }

    internal sealed partial class MusicPill : Widget {
        readonly NowPlaying reader=new NowPlaying();
        readonly DispatcherTimer poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};
        readonly DispatcherTimer progress=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
        readonly TextBlock title=UI.T("",15,"#FFFFFF",true), line=UI.T("",13,"#CBDEF6");
        readonly Border cover=UI.Box("#556E8EB7",21,null);
        readonly TextBlock note=UI.T("♫",23,"#F3FCFF",true);
        readonly StackPanel bars=UI.Row();
        readonly StackPanel details=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        readonly Border fill=UI.Box("#ADFFF6",2,null);
        readonly Grid view=new Grid{Width=354,Height=60};
        readonly TextBlock idle=UI.T("等待播放",13,"#E7F2FF",true);
        readonly string folder;
        bool busy,closed,expanded,barsMoving;
        Track track;
        TimedLines lyrics;
        string warning;
        DateTime until;
        internal MusicPill(bool testing,string location):base("灵动岛",390,78,39,14,testing,true){
            folder=location;
            SetupEdge();
            note.HorizontalAlignment=HorizontalAlignment.Center;cover.Child=note;
            cover.Background=new LinearGradientBrush(UI.B("#538DB2").Color,UI.B("#7D69AB").Color,130);
            cover.Width=cover.Height=46;cover.HorizontalAlignment=HorizontalAlignment.Left;cover.CornerRadius=new CornerRadius(23);
            view.Children.Add(cover);UI.Space(details,59,0,45,0);
            details.Children.Add(title);UI.Space(line,0,3);details.Children.Add(line);
            details.Effect=ClearGlass.TextContrast();idle.Effect=ClearGlass.TextContrast();
            view.Children.Add(details);
            bars.HorizontalAlignment=HorizontalAlignment.Right;UI.Space(bars,0,0,4);
            for(int i=0;i<5;i++){
                var bar=UI.Box(i<3?"#96F3E3":"#ABCFFF",2,null);
                bar.Width=3;bar.Height=new[]{8,16,23,13,7}[i];UI.Space(bar,3);
                bar.RenderTransformOrigin=new Point(.5,.5);bar.RenderTransform=new ScaleTransform(1,1);
                bars.Children.Add(bar);
            }
            view.Children.Add(bars);
            var rail=UI.Box("#35DDEEFF",1,fill);rail.Height=2;rail.Width=247;
            rail.VerticalAlignment=VerticalAlignment.Bottom;rail.HorizontalAlignment=HorizontalAlignment.Left;
            UI.Space(rail,59,0,0,1);fill.HorizontalAlignment=HorizontalAlignment.Left;fill.Width=0;
            view.Children.Add(rail);Surface.Children.Add(view);
            idle.HorizontalAlignment=HorizontalAlignment.Center;Surface.Children.Add(idle);
            idle.ToolTip="跟随系统播放 · 拖入 LRC 歌词 · 右键关闭";
            Surface.AllowDrop=true;
            Surface.DragOver+=delegate(object sender,DragEventArgs e){
                e.Effects=track!=null && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Link:DragDropEffects.None;e.Handled=true;
            };
            Surface.Drop+=delegate(object sender,DragEventArgs e){
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(track==null || files==null || files.Length!=1)return;
                try{
                    var text=Path.GetExtension(files[0]).Equals(".lrc",StringComparison.OrdinalIgnoreCase)?TimedLines.Read(files[0]):null;
                    if(text==null)throw new InvalidDataException();
                    lyrics=text;warning=track.Timed?"已载入同步歌词":"播放器未提供进度";
                }catch{warning="请拖入带时间标签的 UTF-8 LRC 文件";}
                until=DateTime.UtcNow.AddSeconds(2);RenderProgress();
            };
            poll.Tick+=delegate{Refresh();};progress.Tick+=delegate{RenderProgress();};
            Closed+=delegate{closed=true;poll.Stop();SyncMotion(false);};
            Surface.SizeChanged+=ClipPill;SetSize(false,false);
            Loaded+=delegate{if(!test){poll.Start();Refresh();}};
        }
        void SetSize(bool full,bool animate){
            expanded=full;
            if(!test && !raised)narrow.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(narrow.ScaleX,full?.31:.79,TimeSpan.FromMilliseconds(310)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            view.Visibility=full?Visibility.Visible:Visibility.Collapsed;
            idle.Visibility=full?Visibility.Collapsed:Visibility.Visible;
            double w=full?390:156,h=full?78:44;
            ClipPill(null,null);

            if(!animate || test){Surface.Width=w;Surface.Height=h;return;}
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            Surface.BeginAnimation(WidthProperty,new DoubleAnimation(Surface.ActualWidth,w,TimeSpan.FromMilliseconds(310)){EasingFunction=ease});
            Surface.BeginAnimation(HeightProperty,new DoubleAnimation(Surface.ActualHeight,h,TimeSpan.FromMilliseconds(310)){EasingFunction=ease});
            UI.Fade(full?(UIElement)view:idle);
        }
        void ClipPill(object sender,SizeChangedEventArgs args){
            var h=Surface.ActualHeight;
            Surface.Clip=new RectangleGeometry(new Rect(0,0,Surface.ActualWidth,h),h/2,h/2);
        }
        async void Refresh(){
            if(closed || busy)return;
            busy=true;
            try{
                var next=await Task.Run(()=>reader.Sample());
                if(!closed)SetTrack(next);
            }catch{if(!closed)SetTrack(null);}
            finally{busy=false;}
        }
        internal void SetTrack(Track next){
            if(next==null && track==null)return;
            bool change=next==null || track==null || track.Key!=next.Key;
            bool wasPlaying=track!=null && track.Playing;
            bool started=next!=null && next.Playing && (!wasPlaying || !String.Equals(next.Source,track.Source,StringComparison.OrdinalIgnoreCase));
            track=next;
            if(expanded!=(track!=null))SetSize(track!=null,true);
            if(started && !test)Announce();
            SyncMotion(raised || retreating);
            if(change){
                lyrics=null;until=DateTime.MinValue;
                if(track==null)return;
                title.Text=track.Title+(track.Artist==""?"":"  ·  "+track.Artist);title.ToolTip=title.Text;
                cover.Child=track.Cover==null?note:null;
                cover.Background=track.Cover==null?(Brush)new LinearGradientBrush(UI.B("#538DB2").Color,UI.B("#7D69AB").Color,130)
                    :new ImageBrush(track.Cover){Stretch=Stretch.UniformToFill};
                if(!test)UI.Fade(details);
                foreach(string key in new[]{track.Artist+" - "+track.Title,track.Title}){
                    if(key.Length>160 || key.IndexOfAny(Path.GetInvalidFileNameChars())>=0)continue;
                    try{lyrics=TimedLines.Read(Path.Combine(folder,"Lyrics",key+".lrc"));}catch{}
                    if(lyrics!=null)break;
                }
            }
            if(test || raised || retreating)RenderProgress();
        }
        void SyncMotion(bool visible){
            bool pulse=visible && !closed && !test && track!=null && track.Playing;
            if(pulse && track.Timed)progress.Start();else progress.Stop();
            if(pulse==barsMoving)return;
            barsMoving=pulse;
            for(int i=0;i<bars.Children.Count;i++){
                var scale=(ScaleTransform)bars.Children[i].RenderTransform;
                var a=pulse?new DoubleAnimation(.32,1.1,TimeSpan.FromMilliseconds(230+i*59)){
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever}:null;
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
                scale.ScaleY=pulse?1:.32;
            }
        }
        internal void RenderProgress(){
            if(track==null)return;
            double ms=track.Progress;
            fill.Width=track.Duration>0?Math.Min(247,247*ms/track.Duration):0;
            string caption=lyrics!=null && track.Timed?lyrics.At(ms):track.Line;
            if(String.IsNullOrWhiteSpace(caption))caption=(!track.Playing && track.Timed?"暂停  ·  ":"")+
                (track.SourceOnly?"正在播放":NowPlaying.Label(track.Source))+
                (track.Duration>0?"    "+Stamp(ms)+"  /  "+Stamp(track.Duration):"");
            if(DateTime.UtcNow<until)caption=warning;
            if(line.Text!=caption){
                line.Text=caption;line.ToolTip=caption;
                if(!test && (lyrics!=null || track.Line!=""))UI.Fade(line);
            }
        }
        static string Stamp(double ms){return ((int)(ms/60000)).ToString("00")+":"+((int)(ms/1000)%60).ToString("00");}
        internal string Caption {get{return line.Text;}}
    }

    internal partial class Tools {
        readonly Library data;
        readonly Action changed;
        readonly Action<string> notify;
        readonly bool testing;
        public TimeCard Clock;
        public MusicPill Island;
        public DockWindow Dock;
        public Tools(Library library,Action refresh,Action<string> message,bool test){
            data=library;changed=refresh;notify=message;testing=test;
        }
        public void ToggleClock(){
            if(Clock!=null){Clock.Close();return;}
            Clock=new TimeCard(testing,data,changed);
            Clock.Closed+=delegate{Clock=null;changed();};Clock.Show();changed();
        }
        public void ToggleMusic(){
            if(Island!=null){Island.Close();return;}
            Island=new MusicPill(testing,data.Folder);
            Island.Closed+=delegate{Island=null;changed();};Island.Show();changed();
        }
        public void Close(){
            if(Dock!=null)Dock.Close();if(Clock!=null)Clock.Close();if(Island!=null)Island.Close();
        }
    }
}
